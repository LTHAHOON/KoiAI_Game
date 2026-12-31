using R3;
using System;
using UnityEngine;

namespace KoiAI.Health
{
    using Cysharp.Threading.Tasks;
    using KoiAI.Core;
    using KoiAI.Interact;
    using KoiAI.Item;
    using KoiAI.KoiCamera;
    using KoiAI.Utilities;

    public class Health : UIFollowHandle, IHealthProvider
    {
        [SerializeField]
        private HealthData _healthData;
        [SerializeField]
        private bool _hasHealthBar = true;
        private ReactiveProperty<float> _currentHealth = new(0);
        private bool _isDelayChanging = false;
        public Func<EntityIdentity,  UniTask> OnDeath;
        public event Action<float, CameraImpulseData> OnDamaged;
        public event Action<float> OnHealed;
        public static event Action<Health, EntityIdentity> OnAnyDamaged;
        public static event Action<Health, EntityIdentity, uint> OnAnyDamagedWithSequence;
        public static event Action<Health, EntityIdentity> OnAnyDied;
        private bool _isDead = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEvents()
        {
            OnAnyDamaged = null;
            OnAnyDamagedWithSequence = null;
            OnAnyDied = null;
        }

        //체력에 영향을 주는 상대 데이터
        private EntityIdentity _lastInstigator;
        private IDisposable _delayedChange;
        private Func<EntityIdentity, Vector3?, bool> _incomingDamageValidator;
        private Func<EntityIdentity, Vector3?, Vector3?, bool> _incomingDamagePreview;
        private Func<Vector3, bool> _impactPositionValidator;
        private Func<Vector3, bool> _impactPositionPreview;
        private Func<float, EntityIdentity, Vector3?, float> _incomingDamageModifier;

        public void SetIncomingDamageValidator(Func<EntityIdentity, Vector3?, bool> validator,
            Func<EntityIdentity, Vector3?, Vector3?, bool> preview = null,
            Func<Vector3, bool> impactPositionValidator = null,
            Func<Vector3, bool> impactPositionPreview = null)
        {
            _incomingDamageValidator = validator;
            _incomingDamagePreview = preview;
            _impactPositionValidator = impactPositionValidator;
            _impactPositionPreview = impactPositionPreview;
        }

        internal bool CanPreviewDamage(EntityIdentity instigator, Vector3? attackOrigin, Vector3? sourceFloor, Vector3? impactPosition = null)
        {
            if (_isDead)
            {
                return false;
            }

            if (impactPosition.HasValue && _impactPositionPreview != null && !_impactPositionPreview(impactPosition.Value))
            {
                return false;
            }

            return _incomingDamagePreview?.Invoke(instigator, attackOrigin, sourceFloor) ??
                CanAcceptDamage(instigator, attackOrigin, impactPosition);
        }

        public void SetIncomingDamageModifier(Func<float, EntityIdentity, Vector3?, float> modifier)
        {
            _incomingDamageModifier = modifier;
        }

        public bool CanAcceptDamage(EntityIdentity instigator = null, Vector3? attackOrigin = null, Vector3? impactPosition = null)
        {
            if (_isDead)
            {
                return false;
            }

            if (impactPosition.HasValue && _impactPositionValidator != null && !_impactPositionValidator(impactPosition.Value))
            {
                return false;
            }

            return _incomingDamageValidator == null || _incomingDamageValidator(instigator, attackOrigin);
        }

        public void RestoreFullHealth()
        {
            _delayedChange?.Dispose();
            _delayedChange = null;
            _isDelayChanging = false;
            bool wasDead = _isDead;
            _isDead = false;
            _lastInstigator = null;
            _currentHealth.Value = MaxHealth;
            if (wasDead && _hasHealthBar)
                HealthBarManager.Instance.CreateOrGetHealthBar(this);
        }

        private void Awake()
        {
            _currentHealth.Value = _healthData.MaxHealth;
            _currentHealth
                .Skip(1)
                .Subscribe(healthValue =>
                {
                    if (!_isDead && healthValue <= 0)
                    {
                        _isDead = true;
                        if (_hasHealthBar)
                        {
                            HealthBarManager.Instance.RemoveHealthBar(this);
                        }
                        OnDeath?.Invoke(_lastInstigator);
                    }
                }).AddTo(this);
        }

        private void Start()
        {
            if (_hasHealthBar)
            {
                HealthBarManager.Instance.CreateOrGetHealthBar(this);
            }
        }

        public void ChangeHealth(float amount, EntityIdentity instigator = null, CameraImpulseData hitImpulseData = null, Vector3? attackOrigin = null, uint attackSequence = 0, Vector3? impactPosition = null)
        {
            if (_isDead || Mathf.Approximately(amount, 0f))
            {
                return;
            }

            if (amount < 0f && !CanAcceptDamage(instigator, attackOrigin, impactPosition))
            {
                return;
            }

            if (amount < 0f && _incomingDamageModifier != null)
            {
                float modifiedDamage = Mathf.Max(0f, _incomingDamageModifier(-amount, instigator, attackOrigin));
                amount = -modifiedDamage;
                if (Mathf.Approximately(amount, 0f))
                {
                    return;
                }
            }

            if (amount < 0f)
            {
                _lastInstigator = instigator;
            }

            float previousHealth = _currentHealth.Value;
            float nextHealth = Mathf.Clamp(previousHealth + amount, 0f, MaxHealth);
            if (Mathf.Approximately(nextHealth, previousHealth))
            {
                return;
            }

            _currentHealth.Value = nextHealth;

            if (amount < 0f)
            {
                if (!_isDead)
                {
                    OnDamaged?.Invoke(previousHealth - nextHealth, hitImpulseData);
                    OnAnyDamaged?.Invoke(this, instigator);
                    OnAnyDamagedWithSequence?.Invoke(this, instigator, attackSequence);
                }
                else
                {
                    OnAnyDied?.Invoke(this, instigator);
                }
            }
            else if (amount > 0f && !_isDead)
            {
                OnHealed?.Invoke(nextHealth - previousHealth);
            }
        }

        public void ChangeDelayHealth(float amount, float delayTime, EntityIdentity instigator = null)
        {
            if (_isDelayChanging || _isDead)
            {
                return;
            }
            _isDelayChanging = true;
            _delayedChange = Observable.Timer(TimeSpan.FromSeconds(delayTime))
                .Subscribe(_ =>
                {
                    _delayedChange = null;
                    _isDelayChanging = false;
                    ChangeHealth(amount, instigator);
                });
            _delayedChange.AddTo(this);
        }


        public void RefreshItemPickUpCondition(ItemPickUpCondition currentConditionData, ItemPickUpCondition compareCondition)
        {
            CompareValueCondition<float> conditionData = currentConditionData.hpCompareCondition;

            conditionData.SetCompareValue(CurrentHealthRatio);
            currentConditionData.hpCompareCondition = conditionData;
        }

        public override FollowableUI RegisterUIFollowHandle()
        {
            return HealthBarManager.Instance.CreateOrGetHealthBar(this);
        }

        public float CurrentHealthRatio => Mathf.Clamp01(CurrentHealth / MaxHealth);
        public float CurrentHealth => _currentHealth.CurrentValue;
        public float MaxHealth => _healthData.MaxHealth;
        public bool IsFullHealth => _healthData != null && CurrentHealth >= MaxHealth;
        public bool IsDead => _isDead;
        public HealthData HealthData => _healthData;
        public EntityIdentity LastInstigator => _lastInstigator;
        //Observable<float> 대신 ReadOnlyReactiveProperty<float> 사용
        public ReadOnlyReactiveProperty<float> CurrentHealthReactive => _currentHealth;
    }
}
