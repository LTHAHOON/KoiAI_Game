using System.Threading;
using Cysharp.Threading.Tasks;
using NaughtyAttributes;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using static KoiAI.AI.AIFeature;

namespace KoiAI.AI
{
    using KoiAI.Health;
    using KoiAI.AnimatorSystem;
    using KoiAI.Nav;
    using KoiAI.Core;
    using KoiAI.KoiCamera;

    public abstract class AIFeatureExtensionData { }
    public abstract class AIFeatureValueData { }

    /// <summary>
    /// AI 두뇌(판단) 클래스
    /// </summary>
    [RequireComponent(typeof(EntityIdentity))]
    public class AIBrain : MonoBehaviour
    {
        [SerializeField]
        private AISightConditionData _sightConditionData;
        private AISightCondition _sightCondition;

        [Header("Aggro Share")]
        [SerializeField]
        private bool _useAggroShare = true;
        [SerializeField, Min(0f)]
        private float _aggroShareRadius = 25f;
        [SerializeField, Min(0.05f)]
        private float _aggroShareInterval = 0.25f;
        [SerializeField]
        private bool _ignoreYAxisForAggroShare = true;
        [SerializeField, Min(0f)]
        private float _loseTargetSightDelay = 2f;
        [SerializeField, Min(0f)]
        private float _sharedAggroCooldownAfterLost = 3f;

        [Header("Companion")]
        [SerializeField]
        private bool _isCompanion;
        [SerializeField]
        private Transform _followTarget;
        [SerializeField]
        private AIStatData _companionStatDataOverride;

        [SerializeField]
        private bool _useDebugState = true;
        [SerializeField]
        private NavigationController _agentController;
        [SerializeField]
        private AIBrainData _aiBrainData;
        [SerializeField]
        private AIPatrolRoute _patrolRoute;
        [ReadOnly]
        [SerializeField]
        private List<AIFeatureTransitionRuntimeDebug> _aiRuntimeDebugs;
        [SerializeField]
        private AIFeatureTransitionRuntimeSettings _aiRuntimeSettings;
        
        private static readonly List<AIBrain> _activeBrains = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActiveBrains()
        {
            _activeBrains.Clear();
        }

        private AIStatData _aiStatData;
        private readonly AITargetContext _targetContext = new();
        private Action[] _aiDecisionLogics;
        private int _aiDecisionLogicIndex = -1;
        private List<AIFeature> _aiFeatures;
        private Dictionary<AIFeatureProperty, Func<AIFeature>> _dicAIFeatureCreator;
        private AIStateController _aiStateController;
        private readonly HashSet<AIFeatureProperty> _initializedFeatures = new();
        private readonly HashSet<AIFeatureProperty> _activeFeatures = new();
        private readonly HashSet<AIFeatureProperty> _enteredFeatures = new();
        private readonly HashSet<AIFeatureProperty> _transitioningFeatures = new();
        private readonly Dictionary<AIFeatureProperty, bool> _featureTransitionDirections = new();
        private readonly Dictionary<AIFeatureProperty, bool> _featureRequests = new();
        private readonly Dictionary<AIFeatureProperty, CancellationTokenSource> _featureTransitionCts = new();
        private Vector3 _originPosition;
        private KoiAI.Player.PlayerMovement _companionFollowMovement;
        private Animator _aiAnimator;
        private Health _health;
        private Transform _lockedTarget;
        private Health _lockedTargetHealth;
        private Transform _leaderSharedTarget;
        private Health _leaderSharedTargetHealth;
        private Transform _recentlyLostTarget;
        private float _aggroShareTimer;
        private float _sightLostTimer;
        private int _companionSightTimerFrame = -1;
        private float _sharedAggroIgnoreUntil;
        private CancellationTokenSource _movementAnimationStopCts;
        private Coroutine _decisionCoroutine;
        private bool _isInitialized;
        private bool _hasSystemStarted;
        private bool _isStarted;
        private bool _hasPatrolWaitingDirection;
        private Vector3 _patrolWaitingDirection;

        private const float CompanionGuardDuration = 0.65f;
        private const float CompanionDodgeDuration = 0.45f;
        private const float CompanionDefenseCooldown = 2.0f;
        private const float CompanionDodgeDistance = 4.0f;
        private const float CompanionDodgeLeadTime = 0.9f;
        private const float CompanionDodgeArrivalDistance = 0.45f;
        private bool _isCompanionDefending;
        private bool _isCompanionGuarding;
        private bool _isCompanionDodging;
        private Vector3 _companionDodgeDestination;
        private bool _hasCompanionDodgeGoal;
        private float _companionDefenseEndTime;
        private float _companionDefenseCooldownUntil;
        private int _companionDefenseCount;
        private Transform _companionDefenseTarget;
        private FinalBossCombat _companionBoss;
        private FinalBossCombat.CompanionHazard _companionHazard;
        private KoiAI.Item.SwordController _companionGuardSword;
        private float _companionDodgeSpeed;
        private bool _companionDodgeBlocked;
        private FinalBossCombat.CompanionHazard _companionDodgePathHazard;
        private enum DodgeRejectionReason { None, Destination, WorldSweep, Steering, Route }
        private readonly List<(Vector3 Goal, Vector3 Origin, FinalBossCombat.CompanionHazard Hazard,
            DodgeRejectionReason Reason, double CheckedAt, bool FixedStep, bool RouteUnavailable)>
            _blockedCompanionDodgeGoals = new();
        
        public CancellationToken BeginMovementAnimationStop()
        {
            CancelMovementAnimationStop();
            _movementAnimationStopCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            return _movementAnimationStopCts.Token;
        }

        public void CancelMovementAnimationStop()
        {
            if (_movementAnimationStopCts == null) return;
            _movementAnimationStopCts.Cancel();
            _movementAnimationStopCts.Dispose();
            _movementAnimationStopCts = null;
        }

        private void OnDestroy()
        {
            _activeBrains.Remove(this);
            if (_health)
            {
                _health.OnDamaged -= OnHealthDamaged;
            }

            EndCompanionDefense();
            CancelAllFeatureTransitions();

            if (_aiFeatures != null)
            {
                foreach (AIFeature feature in _aiFeatures)
                {
                    if (_enteredFeatures.Remove(feature.FeatureProperty))
                    {
                        feature.ExitFeature();
                    }
                }
            }

            EndCompanionDefense();
            CancelMovementAnimationStop();
        }

        public void AwakeAIBrain()
        {
            if (_aiBrainData == null)
            {
                Debug.LogError("AIBrainData is not assigned.", this);
                return;
            }

            if (_agentController == null)
            {
                Debug.LogError("NavigationController is not assigned.", this);
                return;
            }

            EntityData entityData = GetComponent<EntityIdentity>().EntityData;
            if (entityData is not AIStatData aiStatData)
            {
                aiStatData = _companionStatDataOverride;
            }
            if (aiStatData == null)
            {
                Debug.LogError("Error: EntityData를 AIStatData로 변환할 수 없습니다.");
                return;
            }
            _aiStatData = aiStatData;

            _originPosition = transform.position;
            _sightCondition = new AISightCondition(_sightConditionData);

            _aiFeatures = new();
            _dicAIFeatureCreator = new()
            {
                { AIFeatureProperty.Idle, () => new AIIdle()},
                { AIFeatureProperty.Movement, () => new AIMovement()},
                { AIFeatureProperty.Rotation, () => new AIRotation()},
                { AIFeatureProperty.Attack, () => new AIAttack()},
                { AIFeatureProperty.Return, () => new AIReturn()},
                { AIFeatureProperty.Patrol, () => new AIPatrolMovement()}

            };
            _aiDecisionLogics = new Action[]
            {
                DecisionDisableLogic,
                DecisionEnableLogic,
            };
            _aiStateController = new AIStateController(this, _aiBrainData.AIStateProfile);
            TryGetComponent(out _aiAnimator);
            _aiAnimator = ResolveAnimator(_aiAnimator);
            TryGetComponent(out _health);
            if (_health)
            {
                _health.OnDamaged -= OnHealthDamaged;
                _health.OnDamaged += OnHealthDamaged;
            }
            _isInitialized = true;
        }

        private Animator ResolveAnimator(Animator currentAnimator)
        {
            if (currentAnimator != null && currentAnimator.runtimeAnimatorController != null)
            {
                return currentAnimator;
            }

            foreach (Animator childAnimator in GetComponentsInChildren<Animator>(true))
            {
                if (childAnimator != null && childAnimator.runtimeAnimatorController != null)
                {
                    return childAnimator;
                }
            }

            return currentAnimator;
        }
        
        private void OnEnable()
        {
            if (_hasSystemStarted && _isInitialized && !_isStarted)
            {
                StartAIBrain();
            }
            else if (_isStarted && _decisionCoroutine == null)
            {
                _decisionCoroutine = StartCoroutine(AIDecisionLogic());
            }
        }

        private void OnDisable()
        {
            if (_decisionCoroutine != null)
            {
                StopCoroutine(_decisionCoroutine);
                _decisionCoroutine = null;
            }
            EndCompanionDefense();
            if (_isCompanion)
                ClearCompanionEngagement();
            CancelMovementAnimationStop();
        }

        public void StartAIBrain()
        {
            _hasSystemStarted = true;
            if (!_isInitialized || _isStarted || !isActiveAndEnabled)
            {
                return;
            }

            if (!_activeBrains.Contains(this))
            {
                _activeBrains.Add(this);
            }

            InitFeatures();
            if (_aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }
            _isStarted = true;
            _decisionCoroutine = StartCoroutine(AIDecisionLogic());
        }

        public void UpdateAIBrain()
        {
            if (!_isStarted || !isActiveAndEnabled)
            {
                return;
            }

            _sightCondition.Tick(this);

            //SightCondition 결과를 Context에 복사
            UpdateTargetContext(advanceCompanionSightTimer: true);

            if (_aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }

            UpdateAggroShare();
            UpdateCompanionDefense();
            UpdateActiveFeature();
            if (_isCompanionDefending && _agentController && !(_isCompanionDodging && _companionHazard != null))
            {
                if (_isCompanionDodging && !HasReachedCompanionDodgeDestination() &&
                    _agentController.TryGetPathDistance(_companionDodgeDestination, out _))
                {
                    _agentController.MoveToDest(_companionDodgeDestination, _companionDodgeSpeed);
                }
                else
                {
                    _agentController.StopMovement_Force();
                }
            }
        }

        private void UpdateTargetContext(bool advanceCompanionSightTimer = false)
        {
            if (IsDead)
            {
                ClearLockedTarget();
                ClearLeaderSharedTargetInternal();
                _targetContext.Clear();
                return;
            }

            ValidateLeaderSharedTarget();
            ValidateLockedTarget(advanceCompanionSightTimer);

            Transform sightTarget = _sightCondition.Target ? _sightCondition.Target.transform : null;
            if (sightTarget && !IsTransformAlive(sightTarget))
            {
                _sightCondition.ClearTargetIfMatches(sightTarget);
                sightTarget = null;
            }

            Transform resolvedTarget = _isCompanion
                ? ResolveCompanionTarget(sightTarget)
                : (_lockedTarget ? _lockedTarget : sightTarget);

            if (_isCompanionDefending && _companionHazard == null &&
                !IsSameTargetEntity(_companionDefenseTarget, resolvedTarget))
            {
                EndCompanionDefense();
            }

            if (resolvedTarget)
            {
                _targetContext.SetTarget(transform, resolvedTarget);
            }
            else
            {
                _targetContext.Clear();
            }
        }

        private Transform ResolveCompanionTarget(Transform sightTarget)
        {
            if (CanEngageCompanionTarget(_leaderSharedTarget))
                return _leaderSharedTarget;
            if (CanApproachCompanionTarget(_lockedTarget))
                return _lockedTarget;
            if (CanApproachCompanionTarget(sightTarget))
                return sightTarget;

            foreach (AIFeature feature in _aiFeatures)
            {
                if (feature is not AIAttack attack)
                    continue;
                if (attack.CanEngageFromHere(_lockedTarget))
                    return _lockedTarget;
                return attack.CanEngageFromHere(sightTarget) ? sightTarget : null;
            }
            return null;
        }

        internal bool CanApproachCompanionTarget(Transform target)
        {
            if (!target || !_followTarget)
                return false;

            foreach (AIFeature feature in _aiFeatures)
            {
                if (feature is AIMovement movement)
                    return movement.TryGetCompanionAttackPosition(target.gameObject, out _);
            }
            return false;
        }

        internal bool IsCompanionAttackDestinationSafe(Vector3 offset)
        {
            return !_companionBoss ||
                _companionBoss.FindCompanionDestinationHazard(_health, offset, float.PositiveInfinity) == null;
        }

        internal AIAttack GetCompanionAttackFeature()
        {
            foreach (AIFeature feature in _aiFeatures)
            {
                if (feature is AIAttack attack)
                    return attack;
            }
            return null;
        }

        internal bool CanEngageCompanionTarget(Transform target)
        {
            if (!target)
                return false;

            AIAttack attack = GetCompanionAttackFeature();
            return attack != null && (attack.CanEngageFromHere(target) || CanApproachCompanionTarget(target));
        }

        public void SetLeaderSharedTarget(Transform target)
        {
            if (!_isCompanion || IsDead)
            {
                ClearLeaderSharedTargetInternal();
                return;
            }

            if (!IsValidCompanionSharedTarget(target))
            {
                bool hadShared = _leaderSharedTarget != null;
                Transform previousShared = _leaderSharedTarget;
                ClearLeaderSharedTargetInternal();
                if (previousShared && _lockedTarget && IsSameTargetEntity(_lockedTarget, previousShared))
                {
                    ClearLockedTarget();
                }

                if (hadShared && _isStarted)
                {
                    UpdateTargetContext();
                    if (_aiStateController != null && _aiStateController.TryUpdateState())
                    {
                        ReconcileStateFeatures();
                    }
                }
                return;
            }

            if (!target.TryGetComponent(out Health targetHealth))
            {
                targetHealth = target.GetComponentInParent<Health>();
            }

            if (_leaderSharedTarget != target)
            {
                _leaderSharedTarget = target;
                _leaderSharedTargetHealth = targetHealth;
                if (_lockedTarget && !IsSameTargetEntity(_lockedTarget, target) &&
                    CanEngageCompanionTarget(target))
                {
                    ClearLockedTarget();
                }
            }
            else
            {
                _leaderSharedTargetHealth = targetHealth;
            }

            if (_isStarted)
            {
                UpdateTargetContext();
                if (_aiStateController != null && _aiStateController.TryUpdateState())
                {
                    ReconcileStateFeatures();
                }
            }
        }

        public void ClearLeaderSharedTargetIfMatches(Transform target)
        {
            if (!_leaderSharedTarget || !target)
            {
                return;
            }

            if (IsSameTargetEntity(_leaderSharedTarget, target))
            {
                SetLeaderSharedTarget(null);
            }
        }

        internal static bool IsSameTargetEntity(Transform a, Transform b)
        {
            if (!a || !b)
            {
                return false;
            }

            if (a == b)
            {
                return true;
            }

            Health healthA = ResolveTargetHealth(a);
            Health healthB = ResolveTargetHealth(b);
            if (healthA || healthB)
            {
                return healthA == healthB;
            }

            EntityIdentity idA = ResolveTargetIdentity(a);
            EntityIdentity idB = ResolveTargetIdentity(b);
            if (idA || idB)
            {
                return idA == idB;
            }

            return a.IsChildOf(b) || b.IsChildOf(a);
        }

        private static Health ResolveTargetHealth(Transform target)
        {
            if (!target)
            {
                return null;
            }

            return target.TryGetComponent(out Health health)
                ? health
                : target.GetComponentInParent<Health>(true);
        }

        private static EntityIdentity ResolveTargetIdentity(Transform target)
        {
            if (!target)
            {
                return null;
            }

            return target.TryGetComponent(out EntityIdentity identity)
                ? identity
                : target.GetComponentInParent<EntityIdentity>(true);
        }

        private void ClearLeaderSharedTargetInternal()
        {
            _leaderSharedTarget = null;
            _leaderSharedTargetHealth = null;
        }

        private void ValidateLeaderSharedTarget()
        {
            if (!_leaderSharedTarget)
            {
                _leaderSharedTargetHealth = null;
                return;
            }

            if (!_isCompanion || !IsTargetAlive(_leaderSharedTarget, _leaderSharedTargetHealth))
            {
                Transform stale = _leaderSharedTarget;
                ClearLeaderSharedTargetInternal();
                if (stale)
                {
                    _sightCondition?.ClearTargetIfMatches(stale);
                }
            }
        }

        private bool IsValidCompanionSharedTarget(Transform target)
        {
            if (!target || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (target.root == transform.root || target.CompareTag(KoiAI.Utilities.GameTags.Player))
            {
                return false;
            }

            if (_followTarget && target.root == _followTarget.root)
            {
                return false;
            }

            return IsTransformAlive(target);
        }

        public void HandleTargetDeath(Transform deadTarget, Transform livingReplacement)
        {
            if (!_isStarted || IsDead || !deadTarget)
            {
                return;
            }

            bool wasTargetingDead =
                (_leaderSharedTarget && IsSameTargetEntity(_leaderSharedTarget, deadTarget)) ||
                (_lockedTarget && IsSameTargetEntity(_lockedTarget, deadTarget)) ||
                (_targetContext.Target && IsSameTargetEntity(_targetContext.Target, deadTarget)) ||
                (_sightCondition?.Target && IsSameTargetEntity(_sightCondition.Target.transform, deadTarget));

            if (!wasTargetingDead)
            {
                return;
            }

            if (_leaderSharedTarget && IsSameTargetEntity(_leaderSharedTarget, deadTarget))
            {
                ClearLeaderSharedTargetInternal();
            }
            ClearLockedTarget();
            _sightCondition?.ClearTargetIfMatches(deadTarget);
            _targetContext.Clear();
            if (_isCompanion)
                UpdateTargetContext();

            if (!_isCompanion && livingReplacement && livingReplacement.root != transform.root && IsTransformAlive(livingReplacement))
            {
                SetLockedTarget(livingReplacement);
                _targetContext.SetTarget(transform, livingReplacement);
            }

            if (_aiStateController != null && _aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }
        }

        private void OnHealthDamaged(float damage, CameraImpulseData impulseData)
        {
            if (!_isStarted || !isActiveAndEnabled || IsDead)
            {
                return;
            }

            EntityIdentity instigator = _health ? _health.LastInstigator : null;
            Transform attacker = ResolveAttackerTransform(instigator);
            if (!attacker)
            {
                return;
            }

            if (_isCompanion && CanEngageCompanionTarget(_leaderSharedTarget))
            {
                if (IsSameTargetEntity(_targetContext.Target, attacker))
                    TryStartCompanionDefense(attacker.position);
                return;
            }

            bool keepCurrentLock = _isCompanion &&
                IsTargetAlive(_lockedTarget, _lockedTargetHealth) &&
                !CanEngageCompanionTarget(attacker) &&
                CanEngageCompanionTarget(_lockedTarget);
            if (!keepCurrentLock)
            {
                SetLockedTarget(attacker);
            }

            UpdateTargetContext();
            if (_isCompanion && IsSameTargetEntity(_targetContext.Target, attacker))
                TryStartCompanionDefense(attacker.position);
            if (_aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }

            ShareAggroWithNearbyBrains(attacker);
        }

        private Transform ResolveAttackerTransform(EntityIdentity instigator)
        {
            if (instigator && instigator.transform.root != transform.root)
            {
                if (instigator.EntityData != null)
                {
                    if (_isCompanion && instigator.EntityType == EntityType.PlayerCharacter)
                    {
                        return null;
                    }

                    if (!_isCompanion && instigator.EntityType == EntityType.EnemyCharacter)
                    {
                        return null;
                    }
                }

                return instigator.transform;
            }

            if (_targetContext.HasTarget && _targetContext.Target)
            {
                return _targetContext.Target;
            }

            return null;
        }

        public void ReceiveSharedAggro(Transform target)
        {
            if (!_isStarted || !isActiveAndEnabled || IsDead || !IsTransformAlive(target))
            {
                return;
            }

            if (target.root == transform.root)
            {
                return;
            }

            if (_recentlyLostTarget == target && Time.time < _sharedAggroIgnoreUntil)
            {
                return;
            }

            if (_lockedTarget == target)
            {
                return;
            }

            if (_lockedTarget && IsTargetAlive(_lockedTarget, _lockedTargetHealth))
            {
                return;
            }

            SetLockedTarget(target);
            UpdateTargetContext();
            if (_aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }
        }

        private void SetLockedTarget(Transform target)
        {
            if (!target || !target.gameObject.activeInHierarchy)
            {
                return;
            }

            if (!target.TryGetComponent(out Health targetHealth))
            {
                targetHealth = target.GetComponentInParent<Health>();
            }

            if (targetHealth && targetHealth.IsDead)
            {
                return;
            }

            ResetLockedTargetSightTimer();
            if (_recentlyLostTarget == target)
            {
                _recentlyLostTarget = null;
            }
            if (_lockedTarget == target)
            {
                _lockedTargetHealth = targetHealth;
                return;
            }

            _lockedTarget = target;
            _lockedTargetHealth = targetHealth;
        }

        private void ClearLockedTarget()
        {
            _lockedTarget = null;
            _lockedTargetHealth = null;
            _sightLostTimer = 0f;
            _companionSightTimerFrame = -1;
        }

        private void ResetLockedTargetSightTimer()
        {
            _sightLostTimer = 0f;
            _companionSightTimerFrame = Time.frameCount;
        }

        private void ValidateLockedTarget(bool advanceCompanionSightTimer)
        {
            if (!_lockedTarget)
            {
                ClearLockedTarget();
                return;
            }

            if (!IsTargetAlive(_lockedTarget, _lockedTargetHealth))
            {
                ClearLockedTarget();
                return;
            }

            if (_sightCondition != null && _sightCondition.IsTargetInLineOfSight(this, _lockedTarget))
            {
                ResetLockedTargetSightTimer();
                return;
            }

            // Damage can validate during physics steps. Only the regular update
            // adds elapsed time for companions, and a reset already covers its frame.
            if (!_isCompanion || (advanceCompanionSightTimer && _companionSightTimerFrame != Time.frameCount))
            {
                _sightLostTimer += Time.deltaTime;
                _companionSightTimerFrame = Time.frameCount;
            }
            if (_sightLostTimer >= _loseTargetSightDelay)
            {
                _recentlyLostTarget = _lockedTarget;
                _sharedAggroIgnoreUntil = Time.time + _sharedAggroCooldownAfterLost;
                ClearLockedTarget();
            }
        }

        private static bool IsTransformAlive(Transform target)
        {
            if (!target || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (!target.TryGetComponent(out Health targetHealth))
            {
                targetHealth = target.GetComponentInParent<Health>();
            }

            return !targetHealth || !targetHealth.IsDead;
        }

        private static bool IsTargetAlive(Transform target, Health targetHealth)
        {
            if (!target || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            return !targetHealth || !targetHealth.IsDead;
        }

        private void UpdateAggroShare()
        {
            if (!_useAggroShare || _aggroShareRadius <= 0f || IsDead || !_targetContext.HasTarget || !_targetContext.Target)
            {
                _aggroShareTimer = 0f;
                return;
            }

            if (_sightCondition != null && !_sightCondition.IsTargetInLineOfSight(this, _targetContext.Target))
            {
                return;
            }

            _aggroShareTimer -= Time.deltaTime;
            if (_aggroShareTimer > 0f)
            {
                return;
            }

            _aggroShareTimer = _aggroShareInterval;
            ShareAggroWithNearbyBrains(_targetContext.Target);
        }

        private void ShareAggroWithNearbyBrains(Transform target)
        {
            if (!_useAggroShare || _aggroShareRadius <= 0f || !target)
            {
                return;
            }

            float maxSqrRadius = _aggroShareRadius * _aggroShareRadius;
            Vector3 origin = transform.position;

            for (int i = 0; i < _activeBrains.Count; i++)
            {
                AIBrain other = _activeBrains[i];
                if (!other || other == this || other.IsDead || !other._isStarted || other._isCompanion != _isCompanion)
                {
                    continue;
                }

                if (other._lockedTarget == target)
                {
                    continue;
                }

                Vector3 diff = other.transform.position - origin;
                if (_ignoreYAxisForAggroShare)
                {
                    diff.y = 0f;
                }

                if (diff.sqrMagnitude <= maxSqrRadius)
                {
                    other.ReceiveSharedAggro(target);
                }
            }
        }

        private void InitFeatures()
        {
            _aiRuntimeDebugs ??= new List<AIFeatureTransitionRuntimeDebug>();

            foreach (AIFeatureTransition transition in _aiBrainData.FeatureTransitions)
            {
                CreateFeature(transition);
            }

            foreach (AIFeatureProperty featureProperty in _aiStateController.ManagedFeatures)
            {
                if (_initializedFeatures.Contains(featureProperty))
                {
                    continue;
                }

                CreateFeature(AIFeatureTransition.CreateStateManaged(featureProperty));
            }

            foreach (AIFeatureProperty featureProperty in
                     _aiStateController.TransitionControlledFeatures)
            {
                if (!_initializedFeatures.Contains(featureProperty))
                {
                    Debug.LogError(
                        $"AIStateProfile transition-controlled feature requires an AIFeatureTransition: {featureProperty}",
                        this);
                }
            }

            foreach (AIFeatureProperty featureProperty in _aiStateController.ManagedFeatures)
            {
                if (!_initializedFeatures.Contains(featureProperty))
                {
                    Debug.LogError($"AIStateProfile requires unsupported feature: {featureProperty}", this);
                }
            }
        }

        private void CreateFeature(AIFeatureTransition transition)
        {
            AIFeatureProperty property = transition.FeatureProperty;
            if (!_initializedFeatures.Add(property))
            {
                return;
            }

            AIFeatureValueData valueData = _aiStatData.GetAIFeatureValueData(property);
            AIFeatureExtensionData extensionData = _aiStatData.GetAIFeatureExtensionData(property);

            if (!_dicAIFeatureCreator.TryGetValue(property, out Func<AIFeature> featureCreator))
            {
                _initializedFeatures.Remove(property);
                return;
            }

            AIFeature aiFeature = featureCreator?.Invoke();
            if (aiFeature == null)
            {
                _initializedFeatures.Remove(property);
                return;
            }

            aiFeature.Brain = this;
            aiFeature.Init(transition, valueData, extensionData);
            _aiFeatures.Add(aiFeature);

            if (_useDebugState)
            {
                AIFeatureTransitionRuntimeDebug runtimeDebug = new();
                _aiRuntimeDebugs.Add(runtimeDebug);
                runtimeDebug.AssignDebug(aiFeature);
            }
        }

        private static WaitForSeconds _waitForSeconds0_1 = new WaitForSeconds(0.1f);
        private IEnumerator AIDecisionLogic()
        {
            while (true)
            {
                NextAIDecisionLogic();
                yield return _waitForSeconds0_1;
            }
        }

        private void NextAIDecisionLogic()
        {
            ++_aiDecisionLogicIndex;
            _aiDecisionLogicIndex = _aiDecisionLogicIndex % _aiDecisionLogics.Length;
            _aiDecisionLogics[_aiDecisionLogicIndex]?.Invoke();
        }

        /// <summary>
        /// Feature 비활성화 판단 로직
        /// </summary>
        private void DecisionDisableLogic()
        {
            foreach (AIFeature feature in _aiFeatures)
            {
                bool isStateManaged = _aiStateController.IsManagedFeature(feature.FeatureProperty);
                if (_aiStateController.CurrentState == AIStateType.Dead)
                {
                    SetFeatureRequest(feature, false);
                }
                else if (isStateManaged)
                {
                    SyncStateManagedFeature(feature);
                }
                else if (_aiStateController.IsTransitionControlledFeature(feature.FeatureProperty))
                {
                    if (!_aiStateController.IsTransitionFeatureAllowed(feature.FeatureProperty))
                    {
                        SetFeatureRequest(feature, false);
                    }
                    else if (_activeFeatures.Contains(feature.FeatureProperty) ||
                             _enteredFeatures.Contains(feature.FeatureProperty))
                    {
                        if (feature.CheckDisable())
                        {
                            SetFeatureRequest(feature, false);
                        }
                    }
                }
                else if (_activeFeatures.Contains(feature.FeatureProperty)
                    || _enteredFeatures.Contains(feature.FeatureProperty))
                {
                    if(feature.CheckDisable())
                    {
                        SetFeatureRequest(feature, false);
                    }
                }
            }
        }

        /// <summary>
        /// Feature 활성화 판단 로직
        /// </summary>
        private void DecisionEnableLogic()
        {
            foreach (AIFeature feature in _aiFeatures)
            {
                if (_aiStateController.CurrentState == AIStateType.Dead)
                {
                    continue;
                }

                bool isStateManaged = _aiStateController.IsManagedFeature(feature.FeatureProperty);
                if (isStateManaged)
                {
                    SyncStateManagedFeature(feature);
                }
                else if (_aiStateController.IsTransitionControlledFeature(feature.FeatureProperty))
                {
                    if (_aiStateController.IsTransitionFeatureAllowed(feature.FeatureProperty) &&
                        !ShouldWaitForIdleDisable(feature.FeatureProperty) &&
                        !_activeFeatures.Contains(feature.FeatureProperty) &&
                        !_enteredFeatures.Contains(feature.FeatureProperty) &&
                        feature.CheckEnable())
                    {
                        SetFeatureRequest(feature, true);
                    }
                }
                else if (!_activeFeatures.Contains(feature.FeatureProperty)
                    && !_enteredFeatures.Contains(feature.FeatureProperty))
                {
                    if (feature.CheckEnable())
                    {
                        SetFeatureRequest(feature, true);
                    }
                }
            }
        }

        /// <summary>
        /// 활성화된 Feature 업데이트 로직
        /// </summary>
        private void UpdateActiveFeature()
        {
            foreach (AIFeature feature in _aiFeatures)
            {
                if (_activeFeatures.Contains(feature.FeatureProperty))
                {
                    feature.UpdateFeature();
                }
            }
        }

        private void ReconcileStateFeatures()
        {
            foreach (AIFeature feature in _aiFeatures)
            {
                if (_aiStateController.CurrentState == AIStateType.Dead ||
                    (_aiStateController.IsManagedFeature(feature.FeatureProperty) &&
                     (!_aiStateController.IsFeatureDesired(feature.FeatureProperty) ||
                      ShouldWaitForIdleDisable(feature.FeatureProperty))) ||
                    (_aiStateController.IsTransitionControlledFeature(feature.FeatureProperty) &&
                     (!_aiStateController.IsTransitionFeatureAllowed(feature.FeatureProperty) ||
                      ShouldWaitForIdleDisable(feature.FeatureProperty))))
                {
                    SetFeatureRequest(feature, false);
                }
            }

            if (_aiStateController.CurrentState == AIStateType.Dead)
            {
                return;
            }

            foreach (AIFeature feature in _aiFeatures)
            {
                if (_aiStateController.IsManagedFeature(feature.FeatureProperty) &&
                    _aiStateController.IsFeatureDesired(feature.FeatureProperty) &&
                    !ShouldWaitForIdleDisable(feature.FeatureProperty))
                {
                    SetFeatureRequest(feature, true);
                }
            }
        }

        private void SyncStateManagedFeature(AIFeature feature)
        {
            bool desired = _aiStateController.IsFeatureDesired(feature.FeatureProperty);
            if (desired && ShouldWaitForIdleDisable(feature.FeatureProperty))
            {
                return;
            }

            SetFeatureRequest(feature, desired);
        }

        private bool ShouldWaitForIdleDisable(AIFeatureProperty property)
        {
            return property != AIFeatureProperty.Idle &&
                   IsIdleWaitingToDisable();
        }

        private bool IsIdleWaitingToDisable()
        {
            return (_activeFeatures.Contains(AIFeatureProperty.Idle) ||
                    _enteredFeatures.Contains(AIFeatureProperty.Idle)) &&
                   (!_featureRequests.TryGetValue(AIFeatureProperty.Idle, out bool isIdleRequested) ||
                    !isIdleRequested);
        }

        private void SetFeatureRequest(AIFeature feature, bool shouldBeActive)
        {
            AIFeatureProperty property = feature.FeatureProperty;
            if (_featureRequests.TryGetValue(property, out bool previousRequest) &&
                previousRequest == shouldBeActive)
            {
                return;
            }

            _featureRequests[property] = shouldBeActive;
            if (shouldBeActive &&
                _activeFeatures.Contains(property) &&
                IsTransitioningInDirection(property, false))
            {
                CancelFeatureTransition(property);
                return;
            }

            if (shouldBeActive)
            {
                EnableFeature(feature).Forget();
            }
            else
            {
                DisableFeature(feature).Forget();
            }
        }

        private async UniTask EnableFeature(AIFeature feature)
        {
            AIFeatureProperty property = feature.FeatureProperty;
            if (_activeFeatures.Contains(property) ||
                IsTransitioningInDirection(property, true))
            {
                return;
            }

            CancellationToken token = ReplaceFeatureTransition(property, true, out CancellationTokenSource transitionCts);

            try
            {
                if (_enteredFeatures.Add(property))
                {
                    feature.EnterFeature();
                }

                float delayTime = _aiRuntimeSettings?.GetEnableDelayTime(feature) ?? 0f;
                if (delayTime > 0f)
                {
                    bool isCanceled = await UniTask.Delay(
                        TimeSpan.FromSeconds(delayTime),
                        cancellationToken: token).SuppressCancellationThrow();

                    if (isCanceled)
                    {
                        return;
                    }
                }

                if (!_featureRequests.TryGetValue(property, out bool isRequested) ||
                    !isRequested)
                {
                    return;
                }

                _activeFeatures.Add(property);
            }
            finally
            {
                CompleteFeatureTransition(property, transitionCts);
            }
        }

        public async UniTask DisableFeature(AIFeature feature)
        {
            AIFeatureProperty property = feature.FeatureProperty;
            _featureRequests[property] = false;

            if ((!_activeFeatures.Contains(property) &&
                 !_enteredFeatures.Contains(property)) ||
                IsTransitioningInDirection(property, false))
            {
                return;
            }

            CancellationToken token = ReplaceFeatureTransition(property, false, out CancellationTokenSource transitionCts);

            try
            {
                bool wasActive = _activeFeatures.Contains(property);
                float delayTime = wasActive
                    ? (_aiRuntimeSettings?.GetDisableDelayTime(feature) ?? 0f)
                    : 0f;
                if (delayTime > 0f)
                {
                    feature.OnDisableRequested();

                    bool isCanceled = await UniTask.Delay(
                        TimeSpan.FromSeconds(delayTime),
                        cancellationToken: token).SuppressCancellationThrow();

                    if (isCanceled)
                    {
                        if (this)
                        {
                            feature.OnDisableCanceled();
                        }
                        return;
                    }
                }

                if (!_featureRequests.TryGetValue(property, out bool isRequested) ||
                    isRequested)
                {
                    feature.OnDisableCanceled();
                    return;
                }

                _activeFeatures.Remove(property);
                if (_enteredFeatures.Remove(property))
                {
                    feature.ExitFeature();
                }

                if (property == AIFeatureProperty.Idle && this && _isStarted)
                {
                    ReconcileStateFeatures();
                }
            }
            finally
            {
                CompleteFeatureTransition(property, transitionCts);
            }
        }

        private bool IsTransitioningInDirection(
            AIFeatureProperty property,
            bool enable)
        {
            return _transitioningFeatures.Contains(property) &&
                   _featureTransitionDirections.TryGetValue(property, out bool direction) &&
                   direction == enable;
        }

        private CancellationToken ReplaceFeatureTransition(
            AIFeatureProperty property,
            bool enable,
            out CancellationTokenSource transitionCts)
        {
            if (_featureTransitionCts.Remove(property, out CancellationTokenSource previousCts))
            {
                previousCts.Cancel();
                previousCts.Dispose();
            }

            transitionCts = CancellationTokenSource.CreateLinkedTokenSource(
                destroyCancellationToken);
            _featureTransitionCts[property] = transitionCts;
            _featureTransitionDirections[property] = enable;
            _transitioningFeatures.Add(property);
            return transitionCts.Token;
        }

        private void CompleteFeatureTransition(
            AIFeatureProperty property,
            CancellationTokenSource transitionCts)
        {
            if (!_featureTransitionCts.TryGetValue(property, out CancellationTokenSource currentCts) ||
                currentCts != transitionCts)
            {
                return;
            }

            _featureTransitionCts.Remove(property);
            _featureTransitionDirections.Remove(property);
            _transitioningFeatures.Remove(property);
            transitionCts.Dispose();
        }

        private void CancelFeatureTransition(AIFeatureProperty property)
        {
            if (_featureTransitionCts.Remove(property, out CancellationTokenSource transitionCts))
            {
                transitionCts.Cancel();
                transitionCts.Dispose();
            }

            _featureTransitionDirections.Remove(property);
            _transitioningFeatures.Remove(property);
        }

        private void CancelAllFeatureTransitions()
        {
            foreach (CancellationTokenSource transitionCts in _featureTransitionCts.Values)
            {
                transitionCts.Cancel();
                transitionCts.Dispose();
            }

            _featureTransitionCts.Clear();
            _featureTransitionDirections.Clear();
            _transitioningFeatures.Clear();
        }

        public bool IsFeatureActive(AIFeatureProperty property)
        {
            return _activeFeatures.Contains(property);
        }

        public void SetPatrolWaitingDirection(bool hasDirection, Vector3 direction)
        {
            _hasPatrolWaitingDirection = hasDirection;
            _patrolWaitingDirection = direction;
            _patrolWaitingDirection.y = 0f;
            if (_hasPatrolWaitingDirection &&
                _patrolWaitingDirection.sqrMagnitude <= 0.0001f)
            {
                _hasPatrolWaitingDirection = false;
            }
        }

        public bool TryGetPatrolWaitingDirection(out Vector3 direction)
        {
            direction = _patrolWaitingDirection;
            return _hasPatrolWaitingDirection;
        }


        private void OnDrawGizmosSelected()
        {
            if (_useAggroShare && _aggroShareRadius > 0f)
            {
                Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.9f);
                Gizmos.DrawWireSphere(transform.position, _aggroShareRadius);
            }

            if (_sightConditionData == null || !_sightConditionData.UseGizmos)
            {
                return;
            }

            Transform eye = _sightConditionData.EyeTransform ? _sightConditionData.EyeTransform : transform;

            Gizmos.color = _sightConditionData.GizmosColor;

            Gizmos.DrawWireSphere(eye.position, _sightConditionData.DetectionDistance);

            Gizmos.DrawWireSphere(eye.position, _sightConditionData.LoseDistance);
        }

        public bool IsCompanion => _isCompanion;
        public bool IsCompanionDefending => _isCompanionDefending;
        public bool IsCompanionGuarding => _isCompanionGuarding;
        public bool IsCompanionDodging => _isCompanionDodging;
        internal bool IsBossDodgeControllingMovement => CanRunCompanionDodge();
        public Vector3 CompanionDodgeDestination => _companionDodgeDestination;
        public int CompanionDefenseCount => _companionDefenseCount;
        public Transform FollowTarget => _followTarget;
        public Transform LeaderSharedTarget => _leaderSharedTarget;
        public float CompanionAttackRange => _sightConditionData != null ? _sightConditionData.DetectionDistance : 18f;
        internal AIStateProfile StateProfile => _aiBrainData.AIStateProfile;
        public bool IsDead => _health && _health.IsDead;
        public AITargetContext TargetContext => _targetContext;
        public AIStateType CurrentAIState => _aiStateController?.CurrentState ?? AIStateType.None;
        public NavigationController AgentController => _agentController;
        public AIPatrolRoute PatrolRoute => _patrolRoute;
        public AnimatorData AIAnimatorData => _aiStatData.AnimatorData;
        public Animator AIAnimator => _aiAnimator;
        public Vector3 OriginPosition => _isCompanion && _followTarget ? _followTarget.position : _originPosition;

        public void SetCompanionFollowMovement(KoiAI.Player.PlayerMovement movement)
        {
            _companionFollowMovement = movement;
        }

        public float GetCompanionFollowSpeed(float defaultSpeed)
        {
            return _companionFollowMovement ? _companionFollowMovement.MoveSpeed : defaultSpeed;
        }

        public void SetCompanionMode(bool isCompanion, Transform followTarget = null)
        {
            _isCompanion = isCompanion;
            if (followTarget)
            {
                _followTarget = followTarget;
            }
            EndCompanionDefense();
            _companionDefenseCooldownUntil = 0f;
            ClearCompanionEngagement();
        }

        private void ClearCompanionEngagement()
        {
            ClearLeaderSharedTargetInternal();
            ClearLockedTarget();
            _targetContext.Clear();
            _sightCondition?.ResetTarget();
            if (_aiFeatures == null)
                return;
            foreach (AIFeature feature in _aiFeatures)
            {
                if (feature is AIMovement movement)
                    movement.ReleaseSlot();
            }
        }

        internal void SetCompanionBoss(FinalBossCombat boss)
        {
            if (_companionBoss != boss && _companionHazard != null)
                EndCompanionDefense();
            _companionBoss = boss;
        }

        public bool TryStartCompanionDefense(Vector3 threatPosition)
        {
            Transform target = _targetContext.Target;
            return Time.time >= _companionDefenseCooldownUntil && IsTransformAlive(target) &&
                TryStartCompanionDefense(threatPosition, target, null);
        }

        private KoiAI.Item.SwordController GetGuardSword()
        {
            return TryGetComponent(out KoiAI.Player.PlayerController playerController) &&
                   playerController.CurrentWeaponController is KoiAI.Item.SwordController sword &&
                   sword.isActiveAndEnabled ? sword : null;
        }

        private bool TryStartCompanionDefense(Vector3 threatPosition, Transform target, FinalBossCombat.CompanionHazard hazard)
        {
            if (!_isCompanion || !_isStarted || !isActiveAndEnabled || IsDead || _isCompanionDefending)
                return false;

            KoiAI.Item.SwordController sword = GetGuardSword();
            if (sword)
            {
                sword.SetBlocking(true);
                if (!sword.IsBlocking)
                    return false;

                Vector3 toThreat = Vector3.ProjectOnPlane(threatPosition - transform.position, Vector3.up);
                if (toThreat.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(toThreat);

                _companionGuardSword = sword;
                _isCompanionGuarding = true;
                _companionDefenseEndTime = Time.time + CompanionGuardDuration;
            }
            else
            {
                float duration = hazard == null ? CompanionDodgeDuration : Mathf.Max(0.85f, hazard.ImpactAt - Time.time);
                _companionDodgeSpeed = GetCompanionFollowSpeed(6f) * 1.6f;
                bool foundRoute = TryResolveCompanionDodgeDestination(threatPosition, hazard, duration, out Vector3 destination);
                if (!foundRoute && hazard == null)
                    return false;

                if (foundRoute)
                {
                    _companionDodgeDestination = destination;
                    _hasCompanionDodgeGoal = true;
                }
                else
                {
                    StopCompanionDodgePath();
                }
                _isCompanionDodging = true;
                _companionDefenseEndTime = Time.time + duration;
            }

            _isCompanionDefending = true;
            _companionDefenseTarget = target;
            _companionHazard = hazard;
            _companionDefenseCount++;
            if (!_isCompanionDodging || hazard == null)
                _agentController?.StopMovement_Force();
            return true;
        }

        private void UpdateCompanionDefense()
        {
            if (!_isCompanion || !_isStarted || IsDead)
            {
                EndCompanionDefense();
                return;
            }

            KoiAI.Item.SwordController sword = GetGuardSword();
            FinalBossCombat.CompanionHazard hazard = _companionBoss
                ? _companionBoss.FindCompanionHazard(_health, sword ? 0.35f : CompanionDodgeLeadTime)
                : null;

            if (_isCompanionDefending)
            {
                if (_isCompanionDodging && _companionHazard != null && _companionBoss)
                {
                    if (_agentController && !_agentController.HasPendingDodgeRetry)
                        UpdateCompanionDodge();
                    if (!_companionHazard.IsActive)
                        _companionHazard = hazard ?? _companionBoss.GetActiveCompanionHazard() ?? _companionHazard;
                }

                bool invalidWeapon = _isCompanionGuarding && (!_companionGuardSword ||
                    _companionGuardSword != sword || !_companionGuardSword.IsBlocking);
                bool stale = _companionHazard != null
                    ? !_companionHazard.IsActive ||
                      (_isCompanionGuarding && hazard != _companionHazard) ||
                      (_isCompanionDodging && !_companionDodgeBlocked &&
                       Time.time >= _companionDefenseEndTime && hazard == null &&
                       HasReachedCompanionDodgeDestination())
                    : Time.time >= _companionDefenseEndTime || hazard != null ||
                      !IsTransformAlive(_companionDefenseTarget) ||
                      !IsSameTargetEntity(_companionDefenseTarget, _targetContext.Target);
                if (!stale && !invalidWeapon)
                    return;
                EndCompanionDefense();
            }

            if (hazard != null)
            {
                Vector3 source = hazard.Speed > 0f ? hazard.Start : hazard.Source;
                TryStartCompanionDefense(source, null, hazard);
            }
        }

        private bool CanRunCompanionDodge()
        {
            return _isCompanionDefending && _isCompanionDodging && _isCompanion && _isStarted &&
                isActiveAndEnabled && !IsDead && _companionBoss && _companionHazard != null;
        }

        private void RetryCompanionDodge()
        {
            if (!CanRunCompanionDodge())
            {
                _agentController.StopMovement_Force();
                return;
            }

            var fallbackThreat = _companionHazard.IsActive ? _companionHazard : _companionBoss.GetActiveCompanionHazard();
            if (fallbackThreat == null)
            {
                EndCompanionDefense();
                return;
            }

            if (!TryGetDodgeFloor(out Vector3 floor))
                return;

            ExpireCompanionDodgeExclusions(floor);
            var currentThreat = _companionBoss.FindCompanionHazard(_health, CompanionDodgeLeadTime) ?? fallbackThreat;
            var routeHazard = _companionDodgePathHazard is { IsActive: true } ? _companionDodgePathHazard : currentThreat;
            FinalBossCombat.CompanionHazard threat = null;
            if (HasReachedCompanionDodgeDestination())
            {
                if (TryValidateCompanionDodgeRoute(floor, _companionDodgeDestination,
                        out _, out var rejection, out _, out _, activeRoute: true))
                {
                    _agentController.StopMovement_Force();
                    return;
                }
                threat = rejection.Hazard;
                RecordCompanionDodgeExclusion(_companionDodgeDestination, floor, rejection);
            }
            // A lost native path leaves a previous goal, but no authority to steer toward it.
            else if (_hasCompanionDodgeGoal)
            {
                if (TryValidateCompanionDodgeCandidate(floor, _companionDodgeDestination, routeHazard,
                        out _, out threat, out NavMeshPath replacement, out var steering) &&
                    TryApplyCompanionDodgePath(_companionDodgeDestination, replacement, steering, routeHazard))
                    return;
            }

            threat ??= currentThreat;
            _companionHazard = threat;
            float duration = Mathf.Clamp(threat.ImpactAt - Time.time + 0.25f, 0.25f, 0.85f);
            Vector3 source = threat.Speed > 0f ? threat.Start : threat.Source;
            if (!TryResolveCompanionDodgeDestination(source, threat, duration, out _, replan: true))
                StopCompanionDodgePath();
            else
                _companionDefenseEndTime = Mathf.Max(_companionDefenseEndTime, Time.time + duration);
        }

        private void UpdateCompanionDodge()
        {
            if (TryGetDodgeFloor(out Vector3 floor))
            {
                ExpireCompanionDodgeExclusions(floor);
                bool reached = HasReachedCompanionDodgeDestination();
                if (reached || _agentController.HasActiveDodgePath(_companionDodgeDestination))
                {
                    if (TryValidateCompanionDodgeRoute(floor, _companionDodgeDestination,
                            out _, out var rejection, out _, out _, activeRoute: true))
                    {
                        if (reached)
                            _agentController.StopMovement_Force();
                        return;
                    }
                    RecordCompanionDodgeExclusion(_companionDodgeDestination, floor, rejection);
                }
            }
            StopCompanionDodgePath();
        }

        private void StopCompanionDodgePath()
        {
            _agentController?.SetDodgeRetry(RetryCompanionDodge);
            _agentController?.StopDodgeMovement();
            _companionDodgeBlocked = true;
        }

        private void ExpireCompanionDodgeExclusions(Vector3 floor)
        {
            float threshold = CompanionDodgeArrivalDistance * CompanionDodgeArrivalDistance;
            _blockedCompanionDodgeGoals.RemoveAll(entry =>
                !entry.Hazard.IsActive || (entry.Origin - floor).sqrMagnitude > threshold);
        }

        private bool TryValidateCompanionDodgeCandidate(Vector3 floor, Vector3 goal,
            FinalBossCombat.CompanionHazard routeHazard, out float distance,
            out FinalBossCombat.CompanionHazard blockingHazard, out NavMeshPath path,
            out (Vector3 Velocity, int Steps) steering)
        {
            blockingHazard = null;
            if (routeHazard == null)
                return TryValidateCompanionDodgeRoute(floor, goal, out distance, out _, out path, out steering);

            int previousIndex = -1;
            for (int i = 0; i < _blockedCompanionDodgeGoals.Count; i++)
            {
                var entry = _blockedCompanionDodgeGoals[i];
                if (!entry.Goal.Equals(goal))
                    continue;

                if (entry.CheckedAt == Time.timeAsDouble && entry.FixedStep == Time.inFixedTimeStep)
                {
                    if (!entry.RouteUnavailable)
                        blockingHazard = entry.Hazard;
                    distance = 0f;
                    path = null;
                    steering = default;
                    return false;
                }

                if (previousIndex < 0)
                    previousIndex = i;
            }

            var previous = previousIndex >= 0 ? _blockedCompanionDodgeGoals[previousIndex] : default;
            var sweepOwner = previous.Reason == DodgeRejectionReason.WorldSweep ? previous.Hazard : routeHazard;
            if (TryValidateCompanionDodgeRoute(floor, goal, out distance, out var rejection, out path, out steering,
                    routeHazard: sweepOwner))
            {
                if (previousIndex >= 0)
                    _blockedCompanionDodgeGoals.RemoveAll(entry => entry.Goal.Equals(goal));
                return true;
            }

            blockingHazard = rejection.Hazard;
            if (blockingHazard != null)
                RecordCompanionDodgeExclusion(goal, floor, rejection);
            else if (previousIndex >= 0)
            {
                // Keep the earlier rejection unresolved and skip exact repeats until the next tick.
                _blockedCompanionDodgeGoals[previousIndex] = (goal, previous.Origin, previous.Hazard, previous.Reason,
                    Time.timeAsDouble, Time.inFixedTimeStep, true);
            }
            return false;
        }

        private void RecordCompanionDodgeExclusion(Vector3 goal, Vector3 floor,
            (FinalBossCombat.CompanionHazard Hazard, DodgeRejectionReason Reason) rejection)
        {
            if (rejection.Hazard == null)
                return;

            for (int i = 0; i < _blockedCompanionDodgeGoals.Count; i++)
            {
                var entry = _blockedCompanionDodgeGoals[i];
                if (!entry.Goal.Equals(goal) || entry.Hazard != rejection.Hazard)
                    continue;

                _blockedCompanionDodgeGoals[i] = (goal, entry.Origin, rejection.Hazard, rejection.Reason,
                    Time.timeAsDouble, Time.inFixedTimeStep, false);
                return;
            }
            _blockedCompanionDodgeGoals.Add((goal, floor, rejection.Hazard, rejection.Reason,
                Time.timeAsDouble, Time.inFixedTimeStep, false));
        }

        private bool TryApplyCompanionDodgePath(Vector3 destination, NavMeshPath path,
            (Vector3 Velocity, int Steps) steering, FinalBossCombat.CompanionHazard routeHazard)
        {
            if (!_agentController.TrySetDodgePath(path, destination, _companionDodgeSpeed,
                    steering.Velocity, steering.Steps, ValidateCompanionDodgeStep))
            {
                if (!_agentController.HasActiveDodgePath(_companionDodgeDestination))
                    _companionDodgeBlocked = true;
                return false;
            }

            _companionDodgeDestination = destination;
            _companionDodgePathHazard = routeHazard;
            _agentController.SetDodgeRetry(RetryCompanionDodge);
            _hasCompanionDodgeGoal = true;
            _companionDodgeBlocked = false;
            return true;
        }

        private int? ValidateCompanionDodgeStep()
        {
            if (!CanRunCompanionDodge() ||
                (!_companionHazard.IsActive && _companionBoss.GetActiveCompanionHazard() == null) ||
                HasReachedCompanionDodgeDestination() || !TryGetDodgeFloor(out Vector3 floor))
                return null;

            ExpireCompanionDodgeExclusions(floor);
            // Preserve the rejected goal before NavigationController clears the native path.
            bool safe = TryValidateCompanionDodgeRoute(floor, _companionDodgeDestination,
                out _, out var rejection, out _, out var steering, activeRoute: true);
            if (!safe && rejection.Hazard != null)
            {
                RecordCompanionDodgeExclusion(_companionDodgeDestination, floor, rejection);
                _companionDodgeBlocked = true;
            }
            return safe ? steering.Steps : null;
        }

        private bool HasReachedCompanionDodgeDestination()
        {
            Vector3 remaining = Vector3.ProjectOnPlane(_companionDodgeDestination - transform.position, Vector3.up);
            return _hasCompanionDodgeGoal && !_companionDodgeBlocked &&
                remaining.sqrMagnitude <= CompanionDodgeArrivalDistance * CompanionDodgeArrivalDistance;
        }

        private void EndCompanionDefense()
        {
            if (!_isCompanionDefending)
                return;

            if (_companionGuardSword)
                _companionGuardSword.SetBlocking(false);
            if (_isCompanionDodging)
                _agentController?.StopMovement_Force();

            _companionGuardSword = null;
            _companionDefenseTarget = null;
            _companionHazard = null;
            _isCompanionDefending = false;
            _isCompanionGuarding = false;
            _isCompanionDodging = false;
            _companionDodgeDestination = default;
            _hasCompanionDodgeGoal = false;
            _companionDodgeBlocked = false;
            _companionDodgePathHazard = null;
            _blockedCompanionDodgeGoals.Clear();
            _companionDefenseCooldownUntil = Time.time + CompanionDefenseCooldown;
        }

        private bool TryResolveCompanionDodgeDestination(Vector3 threatPosition, FinalBossCombat.CompanionHazard hazard,
            float duration, out Vector3 destination, bool replan = false)
        {
            destination = transform.position;
            bool sweptShot = hazard != null && hazard.Speed > 0f;
            if (!TryGetDodgeFloor(out Vector3 floor, sweptShot))
                return false;

            Vector3 away = Vector3.ProjectOnPlane(transform.position - threatPosition, Vector3.up);
            if (sweptShot)
            {
                Vector3 shotDirection = Vector3.ProjectOnPlane(hazard.End - hazard.Start, Vector3.up).normalized;
                away -= Vector3.Project(away, shotDirection);
                if (away.sqrMagnitude < 0.0001f)
                    away = Vector3.Cross(Vector3.up, shotDirection);
            }
            if (away.sqrMagnitude < 0.0001f)
                away = -Vector3.ProjectOnPlane(transform.forward, Vector3.up);

            away.Normalize();
            float maxPath = _companionDodgeSpeed * duration;
            float distance = hazard == null
                ? CompanionDodgeDistance
                : Mathf.Clamp(maxPath * 0.85f, 2f, 10f);

            // Prefer clearance from the sweep or blast and try shorter routes near a boundary.
            bool searchAllDirections = sweptShot || replan;
            int headings = searchAllDirections ? 16 : 5;
            float headingStep = searchAllDirections ? 22.5f : 45f;
            int distanceSamples = searchAllDirections ? 3 : 2;
            for (int step = 0; step < distanceSamples; step++)
            {
                for (int i = 0; i < headings; i++)
                {
                    float angle = ((i + 1) / 2) * headingStep * (i % 2 == 0 ? -1f : 1f);
                    Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * away;
                    Vector3 desired = floor + direction * (distance / (step + 1));
                    if (!_agentController.TrySamplePosition(desired, 1.25f, out Vector3 point) ||
                        (searchAllDirections &&
                            Vector3.ProjectOnPlane(point - floor, Vector3.up).sqrMagnitude <=
                            CompanionDodgeArrivalDistance * CompanionDodgeArrivalDistance) ||
                        (!searchAllDirections &&
                            Vector3.ProjectOnPlane(point - threatPosition, Vector3.up).magnitude <=
                            Vector3.ProjectOnPlane(floor - threatPosition, Vector3.up).magnitude + 0.75f))
                        continue;

                    if (!TryValidateCompanionDodgeCandidate(floor, point, hazard, out float pathDistance,
                            out _, out NavMeshPath path, out var steering))
                        continue;

                    if (pathDistance > Mathf.Max(CompanionDodgeDistance, maxPath) ||
                        (hazard != null && !TryApplyCompanionDodgePath(point, path, steering, hazard)))
                        continue;

                    destination = point;
                    return true;
                }
            }

            return false;
        }

        private bool TryValidateCompanionDodgeRoute(Vector3 floor, Vector3 destination, out float distance,
            out (FinalBossCombat.CompanionHazard Hazard, DodgeRejectionReason Reason) rejection, out NavMeshPath path,
            out (Vector3 Velocity, int Steps) steering, bool activeRoute = false,
            FinalBossCombat.CompanionHazard routeHazard = null)
        {
            rejection = default;
            path = null;
            steering = default;
            distance = 0f;
            _agentController.GetDodgeMotion(destination, activeRoute, out var motion, out int steeringSteps,
                out float acceleration, out float stoppingDistance, out bool autoBraking);
            bool reached = activeRoute && HasReachedCompanionDodgeDestination();
            if (activeRoute && _companionBoss && reached)
            {
                var threat = _companionBoss.FindCompanionDestinationHazard(_health, Vector3.zero, float.PositiveInfinity);
                if (threat != null)
                    rejection = (threat, DodgeRejectionReason.Destination);
                return threat == null;
            }

            int count = _agentController.GetCompletePathCorners(destination, out Vector3[] corners, out path, activeRoute);
            if (count == 0)
                return false;

            // The first corner is the path's origin. With several fixed ticks before the next
            // agent update, that origin can still be behind the Rigidbody.
            int firstCorner = count > 1 ? 1 : 0;
            while (firstCorner < count - 1 && (corners[firstCorner] - floor).sqrMagnitude <= 0.000001f)
                firstCorner++;
            Vector3 previous = floor;
            for (int i = firstCorner; i < count; i++)
            {
                distance += Vector3.Distance(previous, corners[i]);
                previous = corners[i];
            }
            if (_companionBoss)
            {
                var threat = _companionBoss.FindCompanionDestinationHazard(_health, destination - floor, float.PositiveInfinity);
                if (threat != null)
                {
                    rejection = (threat, DodgeRejectionReason.Destination);
                    return false;
                }

                float arrivalDistance = Mathf.Max(CompanionDodgeArrivalDistance, stoppingDistance);
                Vector3 leg = Vector3.ProjectOnPlane(corners[firstCorner] - floor, Vector3.up);
                var flightMotion = motion;
                bool fixedReplacement = !activeRoute && Time.inFixedTimeStep;
                bool sweepBlocked;
                if (!activeRoute)
                {
                    // Carry existing horizontal speed into a clear first leg for an imminent shot.
                    float speed = Mathf.Min(_companionDodgeSpeed,
                        Vector3.ProjectOnPlane(_agentController.CurrentMoveVelocity, Vector3.up).magnitude);
                    flightMotion = _agentController.GetCandidateDodgeMotion(leg.normalized * speed, _companionDodgeSpeed);

                    // A new native route can accelerate from rest. Sweep its entry command even
                    // without momentum. A fixed retry can apply that command immediately.
                    float probeSpeed = Mathf.Min(leg.magnitude / motion.StepTime,
                        Mathf.Min(_companionDodgeSpeed, Mathf.Max(speed, acceleration * motion.StepTime)));
                    var entryMotion = _agentController.GetCandidateDodgeMotion(leg.normalized * probeSpeed, _companionDodgeSpeed);
                    sweepBlocked = !_agentController.IsDodgeSteeringClear(floor, entryMotion, 1);
                    if (fixedReplacement)
                        flightMotion = entryMotion;
                }
                else
                    sweepBlocked = !_agentController.IsDodgeSteeringClear(floor, motion, 1);

                if (sweepBlocked)
                {
                    // A world collision has no hazard object. Fall back to the current threat if the route owner expired.
                    threat = activeRoute ? _companionDodgePathHazard : routeHazard;
                    if (threat is not { IsActive: true })
                    {
                        threat = _companionBoss.FindCompanionHazard(_health, CompanionDodgeLeadTime) ??
                            (_companionHazard is { IsActive: true } ? _companionHazard : _companionBoss.GetActiveCompanionHazard());
                    }
                    rejection = (threat, DodgeRejectionReason.WorldSweep);
                    return false;
                }

                bool lockedSteering = steeringSteps > 0;
                Vector3 horizontal = Vector3.ProjectOnPlane(flightMotion.Velocity, Vector3.up);
                float firstLeg = Vector3.ProjectOnPlane(corners[firstCorner] - floor, Vector3.up).magnitude;
                float verticalVelocity = flightMotion.Velocity.y;
                float stepDistance = Vector3.ProjectOnPlane(flightMotion.GetStep(ref verticalVelocity), Vector3.up).magnitude;
                int steps = 0;
                FinalBossCombat.CompanionHazard steeringHazard = null;
                bool steeringCoversFlight = (!activeRoute || lockedSteering) &&
                    (lockedSteering || horizontal.sqrMagnitude > 0.0001f) &&
                    _companionBoss.TryGetSafeCompanionSteering(_health, flightMotion, out steps, out steeringHazard) &&
                    horizontal.sqrMagnitude > 0.0001f &&
                    stepDistance * steps < Mathf.Min(firstLeg, distance - arrivalDistance);
                if (steeringCoversFlight && !_agentController.IsDodgeSteeringClear(floor, flightMotion, steps))
                {
                    rejection = (steeringHazard, DodgeRejectionReason.WorldSweep);
                    return false;
                }
                if (steeringCoversFlight)
                    steering = (horizontal, steps);
                else if (lockedSteering)
                {
                    if (steeringHazard != null)
                    {
                        rejection = (steeringHazard, DodgeRejectionReason.Steering);
                        return false;
                    }
                    steering = (horizontal, steeringSteps);
                }
                else if (fixedReplacement)
                {
                    // Apply this swept entry command now. The next fixed tick validates native steering.
                    steering = (horizontal, 1);
                }

                threat = _companionBoss.FindCompanionRouteHazard(_health, floor, corners, firstCorner, count, distance,
                        _companionDodgeSpeed, fixedReplacement ? flightMotion : motion, activeRoute, acceleration,
                        arrivalDistance, autoBraking, steeringCoversFlight);
                if (threat != null)
                    rejection = (threat, DodgeRejectionReason.Route);
            }
            return rejection.Hazard == null;
        }

        private bool TryGetDodgeFloor(out Vector3 floor, bool allowAgentFloor = true)
        {
            floor = default;
            return _agentController && (_agentController.TrySamplePosition(transform.position, 3f, out floor) ||
                (allowAgentFloor && _agentController.TryGetAgentFloor(out floor) &&
                 Vector3.ProjectOnPlane(floor - transform.position, Vector3.up).sqrMagnitude <= 1.25f * 1.25f));
        }
    }
}
