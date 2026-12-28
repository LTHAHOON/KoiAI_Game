using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Item
{
    using KoiAI.AI;
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Player;
    using KoiAI.Utilities;

    public class SwordController : WeaponControllerBase
    {
        private enum AttackPhase
        {
            Idle,
            Swing1,
            Swing2
        }

        private const int SwordWeaponTypeValue = 3;
        private const int DefaultWeaponTypeValue = 0;
        private const int UpperBodyLayerIndex = 1;

        private static readonly int WeaponTypeHash = Animator.StringToHash("WeaponType");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int AttackComboHash = Animator.StringToHash("AttackCombo");
        private static readonly int IsBlockingHash = Animator.StringToHash("IsBlocking");
        private static readonly int SwordAttackStateHash = Animator.StringToHash("Sword_Attack");
        private static readonly int SwordComboAttackStateHash = Animator.StringToHash("Sword_ComboAttack");
        private static readonly int SwordBlockingStateHash = Animator.StringToHash("Sword_Blocking");
        private static readonly int UpperBodyEmptyStateHash = Animator.StringToHash("Empty");
        private static readonly int TargetHitStateHash = Animator.StringToHash("Hit");
        private static readonly int TargetBaseHitStateHash = Animator.StringToHash("Base Layer.Hit");

        [SerializeField]
        private PlayerController _ownerPlayer;
        [SerializeField]
        private Transform _bladeOrigin;

        private sealed class PooledHitVfx
        {
            public GameObject Root;
            public ParticleSystem[] Systems;
            public float ReturnTime;
            public bool IsActive;
        }

        private readonly Collider[] _hitBuffer = new Collider[32];
        private readonly HashSet<Health.Health> _hitTargetsThisSwing = new();
        private readonly List<PooledHitVfx> _hitVfxPool = new();
        private GameObject _pooledHitVfxSource;

        private SwordData _swordData;
        private Animator _ownerAnimator;
        private Health.Health _ownerHealth;
        private AIBrain _ownerBrain;
        private Transform _companionSwingTarget;
        private PlayerController _subscribedOwnerPlayer;
        private bool _isInputConnected;
        private bool _hasWeaponTypeParam;
        private bool _hasAttackParam;
        private bool _hasAttackComboParam;
        private bool _hasIsBlockingParam;
        private AttackPhase _attackPhase = AttackPhase.Idle;
        private bool _comboQueued;
        private bool _hasEnteredAttackState;
        private float _phaseStartTime;
        private int _totalHitCount;
        private int _totalHitVfxSpawned;
        private int _totalHitReactionsTriggered;
        private Vector3 _lastHitVfxPosition;
        private uint _currentAttackSequence;
        private bool _isBlocking;
        private bool _isBlockingFromInput;

        public event Action<Health.Health, float> OnSwordHit;

        public bool IsAttacking => _attackPhase != AttackPhase.Idle;
        public bool IsBlocking => _isBlocking;
        public float GuardDamageMultiplier => _swordData ? _swordData.GuardDamageMultiplier : 1f;
        public int TotalHitCount => _totalHitCount;
        public int TotalHitVfxSpawned => _totalHitVfxSpawned;
        public int TotalHitReactionsTriggered => _totalHitReactionsTriggered;
        public Vector3 LastHitVfxPosition => _lastHitVfxPosition;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeOwnerWeaponChanged();
            ResetAttackState(exitAnimatorState: false);
            SetBlockingInternal(false, fromInput: false);
            ApplySwordAnimatorMode(true);
            RegisterDamageModifier();
            ConnectInput();
            SyncBlockingFromInput();
        }

        private void OnDisable()
        {
            UnsubscribeOwnerWeaponChanged();
            DisconnectInput();
            SetBlockingInternal(false, fromInput: false);
            UnregisterDamageModifier();
            ResetAttackState(exitAnimatorState: true);
            ApplySwordAnimatorMode(false);
            ReleaseActiveHitVfx();
        }

        protected override void OnDestroy()
        {
            UnsubscribeOwnerWeaponChanged();
            DisconnectInput();
            UnregisterDamageModifier();
            DestroyHitVfxPool();
            base.OnDestroy();
        }

        private void Update()
        {
            UpdateHitVfxPool();

            InputAction guardAction = InputService.PlayerIA != null
                ? InputService.PlayerIA.Player.StartProjectileAiming
                : null;
            bool isGuardPressed = guardAction != null && guardAction.enabled && guardAction.IsPressed();

            if (_isBlocking)
            {
                if (_isBlockingFromInput)
                {
                    if (!CanPlayerInputControlSword() || !isGuardPressed)
                    {
                        SetBlockingInternal(false, fromInput: false);
                    }
                }
                else if (!CanUseSword())
                {
                    SetBlockingInternal(false, fromInput: false);
                }
            }
            else if (isGuardPressed && CanPlayerInputControlSword())
            {
                SetBlockingInternal(true, fromInput: true);
            }

            if (_attackPhase == AttackPhase.Idle)
            {
                return;
            }

            if (!CanUseSword() || !IsCompanionSwingTargetStillValid())
            {
                CancelActiveAttack(exitAnimatorState: true);
                return;
            }

            UpdateActiveSwing();
        }

        public void SyncBlockingFromInput()
        {
            ResolveReferences();
            if (InputService.PlayerIA == null)
            {
                return;
            }

            InputAction guardAction = InputService.PlayerIA.Player.StartProjectileAiming;
            bool isGuardPressed = guardAction != null && guardAction.enabled && guardAction.IsPressed();
            if (isGuardPressed && CanPlayerInputControlSword())
            {
                if (!_isBlocking || !_isBlockingFromInput)
                {
                    SetBlockingInternal(true, fromInput: true);
                }
            }
            else if (_isBlockingFromInput)
            {
                SetBlockingInternal(false, fromInput: false);
            }
        }

        public void SetBlocking(bool isBlocking)
        {
            ResolveReferences();
            SetBlockingInternal(isBlocking, fromInput: false);
        }

        public void CancelActiveAttack(bool exitAnimatorState = true)
        {
            ResolveReferences();
            SetBlockingInternal(false, fromInput: false);
            ResetAttackState(exitAnimatorState);
        }

        public override void Init(WeaponBase weaponItem)
        {
            ResolveOwnerIdentity(weaponItem);
            ResolveReferences();
            if (isActiveAndEnabled)
            {
                SubscribeOwnerWeaponChanged();
                SyncBlockingFromInput();
            }
        }

        public override bool Activate()
        {
            return TryStartAttack(allowComboQueue: true);
        }

        public override bool ActivateWithSpread(float spreadAngle)
        {
            return Activate();
        }

        public override bool ActivateWithDirection(Vector3 direction, float spreadAngle = 0f)
        {
            ResolveReferences();
            if (IsCompanionAIControllingSword() && _ownerPlayer)
            {
                Vector3 planar = Vector3.ProjectOnPlane(direction, Vector3.up);
                if (planar.sqrMagnitude > 0.0001f)
                {
                    _ownerPlayer.transform.rotation = Quaternion.LookRotation(planar.normalized);
                }
            }

            return Activate();
        }

        public bool IsTargetInMeleeHitRange(Transform target, Collider targetCollider = null)
        {
            return TryGetMeleeHitPoint(target, out _);
        }

        public bool TryGetMeleeHitPoint(Transform target, out Vector3 hitPoint)
        {
            return TryGetMeleeHitPoint(target, null, out hitPoint);
        }

        internal bool CanHitFromPosition(Transform target, Vector3 position)
        {
            return TryGetMeleeHitPoint(target, position, out _);
        }

        private bool TryGetMeleeHitPoint(Transform target, Vector3? position, out Vector3 hitPoint)
        {
            hitPoint = default;
            ResolveReferences();
            if (!_swordData || !target || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            Transform attackerTransform = _ownerPlayer ? _ownerPlayer.transform : transform;
            Vector3 attackCenter = (position ?? attackerTransform.position) + Vector3.up * 4.5f;
            float range = _swordData.AttackRange;

            int hitCount = Physics.OverlapSphereNonAlloc(
                attackCenter,
                range,
                _hitBuffer,
                _swordData.TargetLayerMask,
                QueryTriggerInteraction.Collide);

            float bestDistSqr = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _hitBuffer[i];
                if (!col || !col.enabled || !col.gameObject.activeInHierarchy || col.CompareTag(GameTags.Player))
                {
                    continue;
                }

                if (!col.TryGetComponent(out Health.Health health))
                {
                    health = col.GetComponentInParent<Health.Health>();
                }

                if (!health || health.IsDead || !AIBrain.IsSameTargetEntity(health.transform, target))
                {
                    continue;
                }

                Vector3 closestPoint = col.ClosestPoint(attackCenter);
                Vector3 toTarget = closestPoint - attackCenter;
                float distSqr = toTarget.sqrMagnitude;
                if (distSqr > range * range || Mathf.Abs(toTarget.y) > _swordData.MaxVerticalDistance)
                {
                    continue;
                }

                float planarDistance = new Vector2(toTarget.x, toTarget.z).magnitude;
                if (planarDistance <= range && distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    hitPoint = closestPoint;
                    found = true;
                }
            }

            return found;
        }

        public override Vector3 GetShotOriginPosition()
        {
            if (_bladeOrigin)
            {
                return _bladeOrigin.position;
            }
            return _ownerPlayer ? _ownerPlayer.transform.position : transform.position;
        }

        public override void SetAim(Vector2 aim) { }

        public override void StartAiming(float startPitchAngle = 0, float startYawAngle = 0) { }

        public override void EndAiming() { }

        protected override void InitSkin() { }

        public override void ChangeSkin() { }

        private void ResolveReferences()
        {
            if (!_swordData)
            {
                _swordData = GetWeaponData<SwordData>();
            }

            if (!_ownerPlayer)
            {
                _ownerPlayer = GetComponentInParent<PlayerController>(true);
            }

            if (_ownerPlayer)
            {
                _ownerIdentity = _ownerPlayer.EntityIdentity
                    ? _ownerPlayer.EntityIdentity
                    : _ownerPlayer.GetComponent<EntityIdentity>();
                _ownerAnimator = _ownerPlayer.PlayerAnimator
                    ? _ownerPlayer.PlayerAnimator
                    : _ownerPlayer.GetComponentInChildren<Animator>(true);
                _ownerHealth = _ownerPlayer.GetComponent<Health.Health>();
                _ownerBrain = _ownerPlayer.GetComponent<AIBrain>();
            }
            else
            {
                if (!_ownerIdentity)
                {
                    _ownerIdentity = GetComponentInParent<EntityIdentity>(true);
                }
                if (!_ownerHealth)
                {
                    _ownerHealth = GetComponentInParent<Health.Health>(true);
                }
                if (!_ownerBrain)
                {
                    _ownerBrain = GetComponentInParent<AIBrain>(true);
                }
            }

            CacheAnimatorParameters();
        }

        private void CacheAnimatorParameters()
        {
            _hasWeaponTypeParam = false;
            _hasAttackParam = false;
            _hasAttackComboParam = false;
            _hasIsBlockingParam = false;

            if (!_ownerAnimator || !_ownerAnimator.runtimeAnimatorController)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = _ownerAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter param = parameters[i];
                if (param.nameHash == WeaponTypeHash && param.type == AnimatorControllerParameterType.Int)
                {
                    _hasWeaponTypeParam = true;
                }
                else if (param.nameHash == AttackHash && param.type == AnimatorControllerParameterType.Trigger)
                {
                    _hasAttackParam = true;
                }
                else if (param.nameHash == AttackComboHash && param.type == AnimatorControllerParameterType.Trigger)
                {
                    _hasAttackComboParam = true;
                }
                else if (param.nameHash == IsBlockingHash && param.type == AnimatorControllerParameterType.Bool)
                {
                    _hasIsBlockingParam = true;
                }
            }
        }

        private void ApplySwordAnimatorMode(bool equipped)
        {
            if (!_ownerAnimator || !_ownerAnimator.runtimeAnimatorController ||
                !_ownerAnimator.isActiveAndEnabled || !_ownerAnimator.gameObject.activeInHierarchy)
            {
                return;
            }

            if (_hasWeaponTypeParam)
            {
                _ownerAnimator.SetInteger(WeaponTypeHash, equipped ? SwordWeaponTypeValue : DefaultWeaponTypeValue);
            }

            if (!equipped)
            {
                if (_hasAttackParam)
                {
                    _ownerAnimator.ResetTrigger(AttackHash);
                }
                if (_hasAttackComboParam)
                {
                    _ownerAnimator.ResetTrigger(AttackComboHash);
                }
                if (_hasIsBlockingParam)
                {
                    _ownerAnimator.SetBool(IsBlockingHash, false);
                }
            }
        }

        private void SubscribeOwnerWeaponChanged()
        {
            if (_subscribedOwnerPlayer == _ownerPlayer)
            {
                return;
            }

            UnsubscribeOwnerWeaponChanged();
            if (_ownerPlayer)
            {
                _subscribedOwnerPlayer = _ownerPlayer;
                _subscribedOwnerPlayer.WeaponControllerChanged += OnOwnerWeaponControllerChanged;
            }
        }

        private void UnsubscribeOwnerWeaponChanged()
        {
            if (_subscribedOwnerPlayer)
            {
                _subscribedOwnerPlayer.WeaponControllerChanged -= OnOwnerWeaponControllerChanged;
                _subscribedOwnerPlayer = null;
            }
        }

        private void OnOwnerWeaponControllerChanged(WeaponControllerBase weaponController)
        {
            if (weaponController == this)
            {
                SyncBlockingFromInput();
            }
        }

        private void ConnectInput()
        {
            if (_isInputConnected || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Fire.performed += OnFirePerformed;
            InputService.PlayerIA.Player.StartProjectileAiming.started += OnGuardInput;
            InputService.PlayerIA.Player.StartProjectileAiming.performed += OnGuardInput;
            InputService.PlayerIA.Player.StartProjectileAiming.canceled += OnGuardInput;
            _isInputConnected = true;

            if (InputService.PlayerIA.Player.StartProjectileAiming.enabled &&
                InputService.PlayerIA.Player.StartProjectileAiming.IsPressed() &&
                CanPlayerInputControlSword())
            {
                SetBlockingInternal(true, fromInput: true);
            }
        }

        private void DisconnectInput()
        {
            if (!_isInputConnected || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Fire.performed -= OnFirePerformed;
            InputService.PlayerIA.Player.StartProjectileAiming.started -= OnGuardInput;
            InputService.PlayerIA.Player.StartProjectileAiming.performed -= OnGuardInput;
            InputService.PlayerIA.Player.StartProjectileAiming.canceled -= OnGuardInput;
            _isInputConnected = false;
        }

        private void OnGuardInput(InputAction.CallbackContext context)
        {
            if (context.canceled)
            {
                SetBlockingInternal(false, fromInput: false);
                return;
            }

            if ((context.started || context.performed) && CanPlayerInputControlSword())
            {
                SetBlockingInternal(true, fromInput: true);
            }
        }

        private void SetBlockingInternal(bool blocking, bool fromInput)
        {
            bool canBlock = fromInput ? CanPlayerInputControlSword() : CanUseSword();
            bool nextBlocking = blocking && canBlock;
            _isBlockingFromInput = nextBlocking && fromInput;

            if (nextBlocking && _attackPhase != AttackPhase.Idle)
            {
                ResetAttackState(exitAnimatorState: true);
            }

            _isBlocking = nextBlocking;

            if (_ownerAnimator && _ownerAnimator.runtimeAnimatorController &&
                _ownerAnimator.isActiveAndEnabled && _ownerAnimator.gameObject.activeInHierarchy)
            {
                if (nextBlocking && _hasWeaponTypeParam)
                {
                    _ownerAnimator.SetInteger(WeaponTypeHash, SwordWeaponTypeValue);
                }
                if (_hasIsBlockingParam)
                {
                    _ownerAnimator.SetBool(IsBlockingHash, nextBlocking);
                }
            }
        }

        private void RegisterDamageModifier()
        {
            if (_ownerHealth)
            {
                _ownerHealth.SetIncomingDamageModifier(ModifyIncomingDamage);
            }
        }

        private void UnregisterDamageModifier()
        {
            if (_ownerHealth)
            {
                _ownerHealth.SetIncomingDamageModifier(null);
            }
        }

        private float ModifyIncomingDamage(float incomingDamage, EntityIdentity instigator, Vector3? attackOrigin)
        {
            if (_isBlocking && CanUseSword() && _swordData)
            {
                return incomingDamage * _swordData.GuardDamageMultiplier;
            }

            return incomingDamage;
        }

        private void OnFirePerformed(InputAction.CallbackContext context)
        {
            if (!context.performed || !CanPlayerInputControlSword())
            {
                return;
            }

            TryStartAttack(allowComboQueue: true);
        }

        private bool IsOwnerAliveAndEquipped()
        {
            if (!isActiveAndEnabled || !_ownerPlayer || !_ownerPlayer.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (_ownerPlayer.CurrentWeaponController != this)
            {
                return false;
            }

            if (_ownerHealth && _ownerHealth.IsDead)
            {
                return false;
            }

            return true;
        }

        private bool CanPlayerInputControlSword()
        {
            return IsOwnerAliveAndEquipped() &&
                   _ownerPlayer.isActiveAndEnabled &&
                   !_ownerPlayer.IsCutScenePlaying;
        }

        private bool IsCompanionAIControllingSword()
        {
            return IsOwnerAliveAndEquipped() &&
                   !_ownerPlayer.isActiveAndEnabled &&
                   _ownerBrain != null &&
                   _ownerBrain.isActiveAndEnabled &&
                   _ownerBrain.IsCompanion;
        }

        private bool IsOwnerAnimatorReady =>
            _ownerAnimator &&
            _ownerAnimator.runtimeAnimatorController &&
            _ownerAnimator.isActiveAndEnabled &&
            _ownerAnimator.gameObject.activeInHierarchy;

        private bool IsCompanionSwingTargetStillValid()
        {
            if (!IsCompanionAIControllingSword())
            {
                return true;
            }

            if (!_companionSwingTarget || !_ownerBrain || !_ownerBrain.TargetContext.HasTarget || !_ownerBrain.TargetContext.Target)
            {
                return false;
            }

            Transform currentTarget = _ownerBrain.TargetContext.Target;
            if (!currentTarget.gameObject.activeInHierarchy ||
                !AIBrain.IsSameTargetEntity(_companionSwingTarget, currentTarget))
            {
                return false;
            }

            if (!currentTarget.TryGetComponent(out Health.Health targetHealth))
            {
                targetHealth = currentTarget.GetComponentInParent<Health.Health>();
            }

            return targetHealth && !targetHealth.IsDead;
        }

        private bool CanUseSword()
        {
            return CanPlayerInputControlSword() || IsCompanionAIControllingSword();
        }

        private bool TryStartAttack(bool allowComboQueue)
        {
            ResolveReferences();
            if (!_swordData || !CanUseSword() || _isBlocking)
            {
                return false;
            }

            if (_attackPhase == AttackPhase.Swing1 && allowComboQueue && !_comboQueued && _hasAttackComboParam)
            {
                _comboQueued = true;
                if (IsOwnerAnimatorReady)
                {
                    _ownerAnimator.SetTrigger(AttackComboHash);
                }
                return true;
            }

            if (_attackPhase != AttackPhase.Idle || !CanAttack())
            {
                return false;
            }

            ConsumeAttackCooldown();
            _currentAttackSequence = NextAttackSequence();
            bool isPlayerControlled = CanPlayerInputControlSword();
            _companionSwingTarget = !isPlayerControlled && _ownerBrain && _ownerBrain.TargetContext.HasTarget
                ? _ownerBrain.TargetContext.Target
                : null;
            if (isPlayerControlled)
            {
                NotifyAttackIntent(_ownerIdentity, ResolveSwordAttackIntentTarget(), _currentAttackSequence, clearWhenNull: true);
            }
            _hitTargetsThisSwing.Clear();
            _attackPhase = AttackPhase.Swing1;
            _comboQueued = false;
            _hasEnteredAttackState = false;
            _phaseStartTime = Time.time;

            if (IsOwnerAnimatorReady)
            {
                if (_hasWeaponTypeParam)
                {
                    _ownerAnimator.SetInteger(WeaponTypeHash, SwordWeaponTypeValue);
                }
                if (_hasAttackComboParam)
                {
                    _ownerAnimator.ResetTrigger(AttackComboHash);
                }
                if (_hasAttackParam)
                {
                    _ownerAnimator.ResetTrigger(AttackHash);
                    _ownerAnimator.SetTrigger(AttackHash);
                }
            }

            if (isPlayerControlled && _swordData.FireImpulseData)
            {
                Vector3 impulseOrigin = GetShotOriginPosition();
                Vector3 forward = _ownerPlayer ? _ownerPlayer.transform.forward : transform.forward;
                _swordData.FireImpulseData.PlayImpulse(impulseOrigin, forward);
            }

            return true;
        }

        private void UpdateActiveSwing()
        {
            if (!_swordData)
            {
                ResetAttackState();
                return;
            }

            float elapsed = Time.time - _phaseStartTime;
            float fallbackDuration = _attackPhase == AttackPhase.Swing1
                ? _swordData.Attack1Duration
                : _swordData.Attack2Duration;

            bool hasUpperLayer = IsOwnerAnimatorReady &&
                                 _ownerAnimator.layerCount > UpperBodyLayerIndex;

            if (hasUpperLayer)
            {
                AnimatorStateInfo stateInfo = _ownerAnimator.GetCurrentAnimatorStateInfo(UpperBodyLayerIndex);
                bool inSwing1State = stateInfo.shortNameHash == SwordAttackStateHash;
                bool inSwing2State = stateInfo.shortNameHash == SwordComboAttackStateHash;

                if (_attackPhase == AttackPhase.Swing1)
                {
                    if (inSwing2State)
                    {
                        BeginSwing2();
                        return;
                    }

                    if (inSwing1State)
                    {
                        _hasEnteredAttackState = true;
                        float norm = stateInfo.normalizedTime;
                        if (norm >= _swordData.Attack1HitStart && norm <= _swordData.Attack1HitEnd)
                        {
                            EvaluateMeleeHits(_swordData.WeaponDamage);
                        }
                        if (norm >= 0.95f && !_comboQueued)
                        {
                            ResetAttackState();
                        }
                        return;
                    }

                    if (_hasEnteredAttackState)
                    {
                        ResetAttackState();
                        return;
                    }
                }
                else if (_attackPhase == AttackPhase.Swing2)
                {
                    if (inSwing2State)
                    {
                        _hasEnteredAttackState = true;
                        float norm = stateInfo.normalizedTime;
                        if (norm >= _swordData.Attack2HitStart && norm <= _swordData.Attack2HitEnd)
                        {
                            EvaluateMeleeHits(_swordData.WeaponDamage * _swordData.ComboDamageMultiplier);
                        }
                        if (norm >= 0.95f)
                        {
                            ResetAttackState();
                        }
                        return;
                    }

                    if (_hasEnteredAttackState)
                    {
                        ResetAttackState();
                        return;
                    }
                }

                // Wait briefly for the Animator transition into Sword_Attack/Sword_ComboAttack
                // instead of firing fallback hits during the Empty -> Sword_Attack blend.
                if (!_hasEnteredAttackState && elapsed < 0.25f)
                {
                    return;
                }
            }

            // Fallback timing when animator state has not yet transitioned or has no upper body layer
            float fallbackNorm = fallbackDuration > 0f ? elapsed / fallbackDuration : 1f;
            float hitStart = _attackPhase == AttackPhase.Swing1 ? _swordData.Attack1HitStart : _swordData.Attack2HitStart;
            float hitEnd = _attackPhase == AttackPhase.Swing1 ? _swordData.Attack1HitEnd : _swordData.Attack2HitEnd;
            float damage = _attackPhase == AttackPhase.Swing1
                ? _swordData.WeaponDamage
                : _swordData.WeaponDamage * _swordData.ComboDamageMultiplier;

            if (fallbackNorm >= hitStart && fallbackNorm <= hitEnd)
            {
                EvaluateMeleeHits(damage);
            }

            if (elapsed >= fallbackDuration + 0.15f)
            {
                ResetAttackState();
            }
        }

        private void BeginSwing2()
        {
            _attackPhase = AttackPhase.Swing2;
            _comboQueued = false;
            _hasEnteredAttackState = true;
            _phaseStartTime = Time.time;
            _currentAttackSequence = NextAttackSequence();
            bool isPlayerControlled = CanPlayerInputControlSword();
            if (isPlayerControlled)
            {
                NotifyAttackIntent(_ownerIdentity, ResolveSwordAttackIntentTarget(), _currentAttackSequence, clearWhenNull: true);
            }
            _hitTargetsThisSwing.Clear();

            if (isPlayerControlled && _swordData && _swordData.FireImpulseData)
            {
                Vector3 impulseOrigin = GetShotOriginPosition();
                Vector3 forward = _ownerPlayer ? _ownerPlayer.transform.forward : transform.forward;
                _swordData.FireImpulseData.PlayImpulse(impulseOrigin, forward);
            }
        }

        private void EvaluateMeleeHits(float damage)
        {
            if (!_swordData || damage <= 0f || !CanUseSword())
            {
                return;
            }

            if (!IsCompanionSwingTargetStillValid())
            {
                CancelActiveAttack(exitAnimatorState: true);
                return;
            }

            Transform attackerTransform = _ownerPlayer ? _ownerPlayer.transform : transform;
            Vector3 attackerPos = attackerTransform.position;
            Vector3 attackCenter = attackerPos + Vector3.up * 4.5f;
            Vector3 forward = Vector3.ProjectOnPlane(attackerTransform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = attackerTransform.forward;
            }
            forward.Normalize();

            float range = _swordData.AttackRange;
            float minDot = Mathf.Cos(_swordData.AttackArcAngle * 0.5f * Mathf.Deg2Rad);
            Vector3 attackOrigin = GetAttackerOriginPosition();

            int hitCount = Physics.OverlapSphereNonAlloc(
                attackCenter,
                range,
                _hitBuffer,
                _swordData.TargetLayerMask,
                QueryTriggerInteraction.Collide);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _hitBuffer[i];
                if (!col || col.CompareTag(GameTags.Player))
                {
                    continue;
                }

                if (!col.TryGetComponent(out Health.Health health))
                {
                    health = col.GetComponentInParent<Health.Health>();
                }

                if (!health || health.IsDead || _hitTargetsThisSwing.Contains(health))
                {
                    continue;
                }

                if (health.CompareTag(GameTags.Player) ||
                    (_ownerIdentity != null && health.gameObject == _ownerIdentity.gameObject))
                {
                    continue;
                }

                if (IsCompanionAIControllingSword() &&
                    (!_companionSwingTarget || !AIBrain.IsSameTargetEntity(health.transform, _companionSwingTarget)))
                {
                    continue;
                }

                Vector3 closestPoint = col.ClosestPoint(attackCenter);
                Vector3 toTarget = closestPoint - attackCenter;
                if (Mathf.Abs(toTarget.y) > _swordData.MaxVerticalDistance)
                {
                    continue;
                }

                Vector3 planar = new Vector3(toTarget.x, 0f, toTarget.z);
                float planarDistance = planar.magnitude;
                if (planarDistance > range)
                {
                    continue;
                }

                if (planarDistance > 0.25f)
                {
                    float dot = Vector3.Dot(planar / planarDistance, forward);
                    if (dot < minDot)
                    {
                        continue;
                    }
                }

                if (!health.CanAcceptDamage(_ownerIdentity, attackOrigin))
                {
                    continue;
                }

                float healthBefore = health.CurrentHealth;
                _hitTargetsThisSwing.Add(health);
                health.ChangeHealth(-damage, _ownerIdentity, hitImpulseData: _swordData.HitImpulseData, attackOrigin: attackOrigin, attackSequence: _currentAttackSequence);
                if (health.CurrentHealth < healthBefore || health.IsDead)
                {
                    _totalHitCount++;
                    SpawnHitVfx(closestPoint, attackCenter);
                    if (!health.IsDead)
                    {
                        TryPlayTargetHitReaction(health);
                    }
                    OnSwordHit?.Invoke(health, damage);
                    if (!IsCompanionSwingTargetStillValid())
                    {
                        CancelActiveAttack(exitAnimatorState: true);
                        return;
                    }
                }
            }
        }

        private void SpawnHitVfx(Vector3 hitPosition, Vector3 attackCenter)
        {
            if (!_swordData || !_swordData.HitVfxPrefab)
            {
                return;
            }

            GameObject prefab = _swordData.HitVfxPrefab;
            if (_pooledHitVfxSource != prefab)
            {
                DestroyHitVfxPool();
                _pooledHitVfxSource = prefab;
            }

            Vector3 normal = hitPosition - attackCenter;
            Quaternion rotation = normal.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(normal.normalized)
                : Quaternion.identity;

            PooledHitVfx instance = AcquireHitVfxInstance(prefab);
            if (instance == null || !instance.Root)
            {
                return;
            }

            float scale = Mathf.Max(0.1f, _swordData.HitVfxScale);
            instance.Root.transform.SetPositionAndRotation(hitPosition, rotation);
            instance.Root.transform.localScale = prefab.transform.localScale * scale;
            instance.Root.SetActive(true);
            instance.IsActive = true;
            instance.ReturnTime = Time.time + Mathf.Max(0.1f, _swordData.HitVfxLifetime);

            for (int i = 0; i < instance.Systems.Length; i++)
            {
                ParticleSystem ps = instance.Systems[i];
                if (ps)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Play(true);
                }
            }

            _totalHitVfxSpawned++;
            _lastHitVfxPosition = hitPosition;
        }

        private PooledHitVfx AcquireHitVfxInstance(GameObject prefab)
        {
            for (int i = _hitVfxPool.Count - 1; i >= 0; i--)
            {
                PooledHitVfx entry = _hitVfxPool[i];
                if (entry == null || !entry.Root)
                {
                    _hitVfxPool.RemoveAt(i);
                    continue;
                }

                if (!entry.IsActive)
                {
                    return entry;
                }
            }

            GameObject created = Instantiate(prefab);
            if (!created)
            {
                return null;
            }

            var pooled = new PooledHitVfx
            {
                Root = created,
                Systems = created.GetComponentsInChildren<ParticleSystem>(true),
                IsActive = false,
                ReturnTime = 0f
            };
            _hitVfxPool.Add(pooled);
            return pooled;
        }

        private void UpdateHitVfxPool()
        {
            if (_hitVfxPool.Count == 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = _hitVfxPool.Count - 1; i >= 0; i--)
            {
                PooledHitVfx entry = _hitVfxPool[i];
                if (entry == null || !entry.Root)
                {
                    _hitVfxPool.RemoveAt(i);
                    continue;
                }

                if (entry.IsActive && now >= entry.ReturnTime)
                {
                    entry.IsActive = false;
                    for (int s = 0; s < entry.Systems.Length; s++)
                    {
                        if (entry.Systems[s])
                        {
                            entry.Systems[s].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        }
                    }
                    entry.Root.SetActive(false);
                }
            }
        }

        private void ReleaseActiveHitVfx()
        {
            for (int i = _hitVfxPool.Count - 1; i >= 0; i--)
            {
                PooledHitVfx entry = _hitVfxPool[i];
                if (entry == null || !entry.Root)
                {
                    _hitVfxPool.RemoveAt(i);
                    continue;
                }

                if (entry.IsActive || entry.Root.activeSelf)
                {
                    entry.IsActive = false;
                    for (int s = 0; s < entry.Systems.Length; s++)
                    {
                        if (entry.Systems[s])
                        {
                            entry.Systems[s].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        }
                    }
                    entry.Root.SetActive(false);
                }
            }
        }

        private void DestroyHitVfxPool()
        {
            for (int i = 0; i < _hitVfxPool.Count; i++)
            {
                PooledHitVfx entry = _hitVfxPool[i];
                if (entry != null && entry.Root)
                {
                    Destroy(entry.Root);
                }
            }
            _hitVfxPool.Clear();
            _pooledHitVfxSource = null;
        }

        private void TryPlayTargetHitReaction(Health.Health targetHealth)
        {
            if (!targetHealth || targetHealth.IsDead)
            {
                return;
            }

            if (targetHealth.TryGetComponent(out FinalBossCombat bossCombat))
            {
                if (bossCombat.TryPlayHitReaction())
                {
                    _totalHitReactionsTriggered++;
                }
                return;
            }

            Animator targetAnimator = targetHealth.GetComponent<Animator>();
            if (!targetAnimator || !targetAnimator.runtimeAnimatorController)
            {
                Animator[] childAnimators = targetHealth.GetComponentsInChildren<Animator>(true);
                for (int i = 0; i < childAnimators.Length; i++)
                {
                    if (childAnimators[i] && childAnimators[i].runtimeAnimatorController)
                    {
                        targetAnimator = childAnimators[i];
                        break;
                    }
                }
            }

            if (!targetAnimator || !targetAnimator.isActiveAndEnabled || !targetAnimator.runtimeAnimatorController)
            {
                return;
            }

            if (targetAnimator.HasState(0, TargetBaseHitStateHash))
            {
                targetAnimator.CrossFadeInFixedTime(TargetBaseHitStateHash, 0.05f, 0, 0f);
                _totalHitReactionsTriggered++;
            }
            else if (targetAnimator.HasState(0, TargetHitStateHash))
            {
                targetAnimator.CrossFadeInFixedTime(TargetHitStateHash, 0.05f, 0, 0f);
                _totalHitReactionsTriggered++;
            }
        }

        private Transform ResolveSwordAttackIntentTarget()
        {
            if (!_swordData)
            {
                return null;
            }

            Transform attackerTransform = _ownerPlayer ? _ownerPlayer.transform : transform;
            Vector3 attackerPos = attackerTransform.position;
            Vector3 attackCenter = attackerPos + Vector3.up * 4.5f;
            Vector3 forward = Vector3.ProjectOnPlane(attackerTransform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = attackerTransform.forward;
            }
            forward.Normalize();

            const float intentSearchRange = 50f;
            float meleeRange = _swordData.AttackRange;
            float meleeMinDot = Mathf.Cos(_swordData.AttackArcAngle * 0.5f * Mathf.Deg2Rad);
            float intentMinDot = Mathf.Cos(Mathf.Max(_swordData.AttackArcAngle * 0.5f, 45f) * Mathf.Deg2Rad);

            Collider[] cols = Physics.OverlapSphere(
                attackCenter,
                intentSearchRange,
                _swordData.TargetLayerMask,
                QueryTriggerInteraction.Collide);

            Transform bestMeleeTarget = null;
            float bestMeleeDistSqr = float.MaxValue;
            Transform bestForwardTarget = null;
            float bestForwardScore = float.MinValue;

            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                Transform candidate = ResolveEnemyHealthTransform(col, _ownerIdentity);
                if (!candidate)
                {
                    continue;
                }

                Vector3 closestPoint = col.ClosestPoint(attackCenter);
                Vector3 toTarget = closestPoint - attackCenter;
                Vector3 planar = new Vector3(toTarget.x, 0f, toTarget.z);
                float planarDist = planar.magnitude;
                float dot = planarDist > 0.25f ? Vector3.Dot(planar / planarDist, forward) : 1f;

                if (planarDist <= meleeRange &&
                    Mathf.Abs(toTarget.y) <= _swordData.MaxVerticalDistance &&
                    dot >= meleeMinDot)
                {
                    float distSqr = planar.sqrMagnitude;
                    if (distSqr < bestMeleeDistSqr)
                    {
                        bestMeleeDistSqr = distSqr;
                        bestMeleeTarget = candidate;
                    }
                    continue;
                }

                if (dot >= intentMinDot)
                {
                    float score = dot / (1f + planarDist * 0.05f);
                    if (score > bestForwardScore)
                    {
                        bestForwardScore = score;
                        bestForwardTarget = candidate;
                    }
                }
            }

            if (bestMeleeTarget)
            {
                return bestMeleeTarget;
            }

            if (bestForwardTarget)
            {
                return bestForwardTarget;
            }

            UnityEngine.Camera aimCamera = _ownerPlayer ? _ownerPlayer.WeaponAimCamera : null;
            if (aimCamera)
            {
                Ray aimRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(aimRay, out RaycastHit aimHit, 60f, _swordData.TargetLayerMask))
                {
                    return ResolveEnemyHealthTransform(aimHit.collider, _ownerIdentity);
                }
            }

            return null;
        }

        private void ResetAttackState(bool exitAnimatorState = false)
        {
            _attackPhase = AttackPhase.Idle;
            _comboQueued = false;
            _hasEnteredAttackState = false;
            _phaseStartTime = 0f;
            _companionSwingTarget = null;
            _hitTargetsThisSwing.Clear();
            Array.Clear(_hitBuffer, 0, _hitBuffer.Length);

            if (_ownerAnimator && _ownerAnimator.runtimeAnimatorController &&
                _ownerAnimator.isActiveAndEnabled && _ownerAnimator.gameObject.activeInHierarchy)
            {
                if (_hasAttackParam)
                {
                    _ownerAnimator.ResetTrigger(AttackHash);
                }
                if (_hasAttackComboParam)
                {
                    _ownerAnimator.ResetTrigger(AttackComboHash);
                }
                if (_hasIsBlockingParam)
                {
                    _ownerAnimator.SetBool(IsBlockingHash, false);
                }
                if (exitAnimatorState && _ownerAnimator.layerCount > UpperBodyLayerIndex)
                {
                    AnimatorStateInfo upperState = _ownerAnimator.GetCurrentAnimatorStateInfo(UpperBodyLayerIndex);
                    AnimatorStateInfo nextUpperState = _ownerAnimator.GetNextAnimatorStateInfo(UpperBodyLayerIndex);
                    if (upperState.shortNameHash == SwordAttackStateHash ||
                        upperState.shortNameHash == SwordComboAttackStateHash ||
                        upperState.shortNameHash == SwordBlockingStateHash ||
                        nextUpperState.shortNameHash == SwordAttackStateHash ||
                        nextUpperState.shortNameHash == SwordComboAttackStateHash ||
                        nextUpperState.shortNameHash == SwordBlockingStateHash)
                    {
                        _ownerAnimator.Play(UpperBodyEmptyStateHash, UpperBodyLayerIndex, 0f);
                    }
                }
            }
        }
    }
}
