using System;
using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Core;
    using KoiAI.Pool;
    using KoiAI.Skin;
    using KoiAI.Utilities;

    public abstract class WeaponControllerBase : MonoBehaviour
    {
        [SerializeField]
        private WeaponData _weaponData;
        [SerializeField]
        private bool _isSkinPrefab;
        [SerializeField]
        private Skin _skin;

        protected bool _isAiming = false;
        protected EntityIdentity _ownerIdentity;
        private float _nextAttackTime;

        private static uint _attackSequenceCounter;
        public static event Action<EntityIdentity, Transform, uint, bool> OnAnyAttackIntent;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAttackEvents()
        {
            _attackSequenceCounter = 0;
            OnAnyAttackIntent = null;
        }

        public static uint NextAttackSequence() => ++_attackSequenceCounter;

        protected internal static void NotifyAttackIntent(
            EntityIdentity instigator,
            Transform intendedTarget,
            uint attackSequence,
            bool clearWhenNull = true)
        {
            if (!instigator)
            {
                return;
            }

            OnAnyAttackIntent?.Invoke(instigator, intendedTarget, attackSequence, clearWhenNull);
        }

        protected internal static Transform ResolveEnemyHealthTransform(Collider col, EntityIdentity instigator)
        {
            if (!col || col.CompareTag(GameTags.Player))
            {
                return null;
            }

            if (!col.TryGetComponent(out Health.Health health))
            {
                health = col.GetComponentInParent<Health.Health>();
            }

            if (!health || health.IsDead || health.CompareTag(GameTags.Player))
            {
                return null;
            }

            if (instigator && health.transform.root == instigator.transform.root)
            {
                return null;
            }

            return health.transform;
        }

        public event Action<bool> OnReloadStateChanged;
        public event Action<bool> AimStateChanged;

        protected virtual void OnDestroy() => ReleaseProjectilePool();

        internal void ReleaseProjectilePool()
        {
            if (PoolManager.Instance)
                PoolManager.Instance.RemoveOwnedPool(gameObject.GetEntityULongID());
        }

        protected void NotifyAimStateChanged(bool isAiming)
        {
            if (_isAiming == isAiming)
            {
                return;
            }

            _isAiming = isAiming;
            AimStateChanged?.Invoke(isAiming);
        }

        protected void NotifyReloadStateChanged(bool isReloading)
        {
            OnReloadStateChanged?.Invoke(isReloading);
        }

        public virtual bool IsFireLoading() => false;
        public virtual float AttackDelayTime => _weaponData ? _weaponData.AttackDelayTime : 0f;
        public bool CanAttack() => Time.time >= _nextAttackTime;

        protected void ConsumeAttackCooldown()
        {
            float delay = Mathf.Max(0f, AttackDelayTime);
            _nextAttackTime = delay > 0f ? Time.time + delay : 0f;
        }

        /// <summary>
        /// 장전된 탄을 유지하고 중단합니다. 중단했다면 해당 공격 입력은 소모합니다.
        /// </summary>
        public virtual bool TryInterruptReload() => false;


        /// <summary>
        /// 풀링 또는 값 초기화를 위한 함수
        /// </summary>
        public abstract void Init(WeaponBase wepaonItem);

        public void UpdateOwnerIdentity(WeaponBase weaponItem)
        {
            ResolveOwnerIdentity(weaponItem);
        }

        protected void ResolveOwnerIdentity(WeaponBase weaponItem)
        {
            if (weaponItem && weaponItem.ItemOwner)
            {
                _ownerIdentity = weaponItem.ItemOwner.EntityIdentity;
            }
            else
            {
                _ownerIdentity = GetComponentInParent<EntityIdentity>();
            }
        }

        /// <summary>
        /// 발동 함수
        /// </summary>
        /// <returns>발동 못할 시 False</returns>
        public abstract bool Activate();

        public virtual bool ActivateWithSpread(float spreadAngle) => Activate();

        public virtual bool ActivateWithDirection(Vector3 direction, float spreadAngle = 0f) => ActivateWithSpread(spreadAngle);

        public virtual Vector3 GetShotOriginPosition() => transform.position;

        protected Vector3 GetAttackerOriginPosition()
        {
            if (!_ownerIdentity)
            {
                _ownerIdentity = GetComponentInParent<EntityIdentity>();
            }

            if (_ownerIdentity)
            {
                Vector3 pos = _ownerIdentity.transform.position;
                if (_ownerIdentity.TryGetComponent<Collider>(out var col) && col.enabled)
                {
                    pos.y = col.bounds.min.y;
                }
                return pos;
            }

            return GetShotOriginPosition();
        }

        protected static Vector3 ApplySpread(Vector3 direction, Vector3 up, float spreadAngle)
        {
            if (spreadAngle <= 0f)
            {
                return direction;
            }

            direction.Normalize();
            Vector3 right = Vector3.Cross(up, direction);
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.Cross(Vector3.right, direction);
            }
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.Cross(Vector3.forward, direction);
            }
            right.Normalize();
            Vector3 spreadUp = Vector3.Cross(direction, right).normalized;
            Vector2 offset = UnityEngine.Random.insideUnitCircle
                * Mathf.Tan(spreadAngle * Mathf.Deg2Rad);
            return (direction + right * offset.x + spreadUp * offset.y).normalized;
        }

        /// <summary>
        /// 에임 설정 함수
        /// </summary>
        public abstract void SetAim(Vector2 aim);
    
    
        /// <summary>
        /// 예외) Sword같은 경우 조준선(위치) 설정
        /// </summary>
        public abstract void StartAiming(float startPitchAngle = 0, float startYawAngle = 0);
        public abstract void EndAiming();

        /// <summary>
        /// 스킨 초기 설정하는 함수
        /// </summary>
        protected abstract void InitSkin();
    
        /// <summary>
        /// 스킨 바꾸는 함수
        /// </summary>
        public abstract void ChangeSkin();

        public virtual bool TryGetYawPitch(Vector3 hitPoint, out float yawDeg, out float pitchDeg)
        {
            yawDeg = 0f;
            pitchDeg = 0f;
            return true;
        }

        public bool IsAiming() => _isAiming;
        public WeaponData GetWeaponData() => _weaponData;
        protected T GetWeaponData<T>() where T : WeaponData => (T)_weaponData;
        protected bool IsSkinPrefab() => _isSkinPrefab;
        protected Skin GetSkin() => _skin;
    }
}
