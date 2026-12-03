using System.Threading;
using Cysharp.Threading.Tasks;
using NaughtyAttributes;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static KoiAI.AI.AIFeature;

namespace KoiAI.AI
{
    using KoiAI.Health;
    using KoiAI.AnimatorSystem;
    using KoiAI.Nav;
    using KoiAI.Core;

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
        private Animator _aiAnimator;
        private Health _health;
        private CancellationTokenSource _movementAnimationStopCts;
        private bool _isInitialized;
        private bool _isStarted;
        private bool _hasPatrolWaitingDirection;
        private Vector3 _patrolWaitingDirection;
        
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
            if(entityData is not AIStatData aiStatData)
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
            TryGetComponent(out _health);
            _isInitialized = true;
        }
        
        public void StartAIBrain()
        {
            if (!_isInitialized || _isStarted)
            {
                return;
            }

            InitFeatures();
            if (_aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }
            _isStarted = true;
            StartCoroutine(AIDecisionLogic());
        }

        public void UpdateAIBrain()
        {
            if (!_isStarted)
            {
                return;
            }

            _sightCondition.Tick(this);

            //SightCondition 결과를 Context에 복사
            UpdateTargetContext();

            if (_aiStateController.TryUpdateState())
            {
                ReconcileStateFeatures();
            }

            UpdateActiveFeature();
        }

        private void UpdateTargetContext()
        {
            GameObject target = _sightCondition.Target;

            if (target)
            {
                _targetContext.SetTarget(transform, target.transform);
            }
            else
            {
                _targetContext.Clear();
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
                    SetFeatureRequest(feature, _aiStateController.IsFeatureDesired(feature.FeatureProperty));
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
                    SetFeatureRequest(feature, _aiStateController.IsFeatureDesired(feature.FeatureProperty));
                }
                else if (_aiStateController.IsTransitionControlledFeature(feature.FeatureProperty))
                {
                    if (_aiStateController.IsTransitionFeatureAllowed(feature.FeatureProperty) &&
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
                     !_aiStateController.IsFeatureDesired(feature.FeatureProperty)) ||
                    (_aiStateController.IsTransitionControlledFeature(feature.FeatureProperty) &&
                     !_aiStateController.IsTransitionFeatureAllowed(feature.FeatureProperty)))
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
                    _aiStateController.IsFeatureDesired(feature.FeatureProperty))
                {
                    SetFeatureRequest(feature, true);
                }
            }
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
                bool isCanceled = await UniTask.Delay(
                    TimeSpan.FromSeconds(delayTime),
                    cancellationToken: token).SuppressCancellationThrow();

                if (isCanceled ||
                    !_featureRequests.TryGetValue(property, out bool isRequested) ||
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
                }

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
            if (_sightConditionData == null || !_sightConditionData.UseGizmos)
            {
                return;
            }

            Transform eye = _sightConditionData.EyeTransform ? _sightConditionData.EyeTransform : transform;

            Gizmos.color = _sightConditionData.GizmosColor;

            Gizmos.DrawWireSphere(eye.position, _sightConditionData.DetectionDistance);

            Gizmos.DrawWireSphere(eye.position, _sightConditionData.LoseDistance);
        }

        public bool IsDead => _health && _health.IsDead;
        public AITargetContext TargetContext => _targetContext;
        public AIStateType CurrentAIState => _aiStateController?.CurrentState ?? AIStateType.None;
        public NavigationController AgentController => _agentController;
        public AIPatrolRoute PatrolRoute => _patrolRoute;
        public AnimatorData AIAnimatorData => _aiStatData.AnimatorData;
        public Animator AIAnimator => _aiAnimator;
        public Vector3 OriginPosition => _originPosition;
    }
}
