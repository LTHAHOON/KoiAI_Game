using Cysharp.Threading.Tasks;
using KoiAI.AnimatorSystem;
using UnityEngine;

namespace KoiAI.AI
{
    public class AIPatrolMovement : AIFeature
    {
        private AIMovementValueData _valueData;
        private AIMovementExtensionData _extensionData;
        private AnimatorParamData _animParamData;
        private AIPatrolRoute _route;
        private int _currentPointIndex;
        private int _detourPointIndex;
        private int _pointDirection = 1;
        private float _waitTimer;
        private bool _isWaiting;
        private bool _useIdleAnimationDuringWait;
        private AIPatrolDetourData _activeDetour;

        public override void InitFeature(
            AIFeatureValueData aiFeatureValueData = null,
            AIFeatureExtensionData aiFeatureExtensionData = null)
        {
            if (aiFeatureValueData is not AIMovementValueData valueData ||
                aiFeatureExtensionData is not AIMovementExtensionData extensionData)
            {
                Debug.LogError("AIPatrolMovement requires AIMovementValueData and AIMovementExtensionData.", Brain);
                return;
            }

            _valueData = valueData;
            _extensionData = extensionData;
            _route = Brain.PatrolRoute;

            if (Brain.AIAnimatorData.IsValid())
            {
                _animParamData = Brain.AIAnimatorData.AnimParamData;
            }
        }

        public override void EnterFeature()
        {
            _route = Brain.PatrolRoute;
            _currentPointIndex = 0;
            _detourPointIndex = 0;
            _pointDirection = 1;
            _waitTimer = 0f;
            _isWaiting = false;
            _useIdleAnimationDuringWait = false;
            _activeDetour = null;
            Brain.SetPatrolWaitingDirection(false, Vector3.zero);

            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, false);
                _animParamData.SetRunParameter(Brain.AIAnimator, false);
            }

            if (!_route || !_route.IsValid)
            {
                Brain.AgentController.StopMovement_Force();
                Debug.LogWarning("AIPatrolMovement was enabled without a valid AIPatrolRoute.", Brain);
                return;
            }

            MoveToCurrentPoint();
        }

        public override void UpdateFeature()
        {
            if (Brain.TargetContext.HasTarget)
            {
                Brain.AgentController.StopMovement_Force();
                SetMovementAnimation(Vector3.zero, 0f);
                return;
            }

            if (!_route || !_route.IsValid ||
                _valueData == null || _extensionData == null)
            {
                Brain.AgentController.StopMovement_Force();
                SetMovementAnimation(Vector3.zero, 0f);
                return;
            }

            if (_isWaiting)
            {
                SetWaitingAnimation();
                _waitTimer -= Time.deltaTime;
                if (_waitTimer <= 0f)
                {
                    _isWaiting = false;
                    ContinueAfterWait();
                }
                return;
            }

            if (!TryGetCurrentPoint(out Transform point))
            {
                AdvanceRoute();
                MoveToCurrentPoint();
                return;
            }

            float arrivalSqrDistance = _route.ArrivalDistance * _route.ArrivalDistance;
            Vector3 offset = Brain.transform.position - point.position;
            offset.y = 0f;

            if (Brain.AgentController.IsAgentArrived() &&
                offset.sqrMagnitude <= arrivalSqrDistance)
            {
                OnArrivedAtPoint();
                return;
            }

            MoveToCurrentPoint();
        }

        public override void ExitFeature()
        {
            Brain.AgentController.StopMovement_Force();
            ClearWaitingDirection();
            SetMovementAnimation(Vector3.zero, 0f);

            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.StopMovementParametersAsync(
                    Brain.AIAnimator,
                    Brain.BeginMovementAnimationStop()).SuppressCancellationThrow().Forget();
            }
        }

        private void MoveToCurrentPoint()
        {
            if (_valueData == null || _extensionData == null ||
                !_route || !TryGetCurrentPoint(out Transform point))
            {
                Brain.AgentController.StopMovement_Force();
                SetMovementAnimation(Vector3.zero, 0f);
                return;
            }

            float maxMoveSpeed =
                (_valueData.MoveSpeed + _extensionData.MoveSpeedMod) * _route.MoveSpeedMultiplier;
            SetIdleAnimation(false);
            Brain.AgentController.MoveToDest(point.position, maxMoveSpeed);
            SetMovementAnimation(Brain.AgentController.CurrentMoveVelocity, maxMoveSpeed);
        }

        private void OnArrivedAtPoint()
        {
            if (_activeDetour != null)
            {
                AIPatrolWaypointData waypoint =
                    _activeDetour.Waypoints[_detourPointIndex];
                BeginWait(waypoint.WaitTime, waypoint.UseIdleAnimation);
                return;
            }

            ContinueAfterWait();
        }

        private void BeginWait(float waitTime, bool useIdleAnimation)
        {
            _waitTimer = Mathf.Max(0f, waitTime);
            _useIdleAnimationDuringWait = useIdleAnimation;
            _isWaiting = _waitTimer > 0f;
            if (!_isWaiting)
            {
                ContinueAfterWait();
                return;
            }

            SetWaitingAnimation();
        }

        private void ContinueAfterWait()
        {
            SetIdleAnimation(false);
            ClearWaitingDirection();
            if (_activeDetour != null)
            {
                _detourPointIndex++;
                if (_detourPointIndex >= _activeDetour.Waypoints.Count)
                {
                    _activeDetour = null;
                    _detourPointIndex = 0;
                    _currentPointIndex = 0;
                }
                else
                {
                    SkipInvalidDetourPoints();
                }

                MoveToCurrentPoint();
                return;
            }

            AdvanceRoute();
            MoveToCurrentPoint();
        }

        private void AdvanceRoute()
        {
            if (!_route || _route.PointCount == 0)
            {
                return;
            }

            if (_route.PointCount == 1)
            {
                _currentPointIndex = 0;
                return;
            }

            if (_route.RouteMode == AIPatrolRouteMode.Loop)
            {
                if (_currentPointIndex >= _route.PointCount - 1)
                {
                    if (_route.TrySelectDetour(out AIPatrolDetourData detour))
                    {
                        _activeDetour = detour;
                        _detourPointIndex = 0;
                        SkipInvalidDetourPoints();
                        return;
                    }

                    _currentPointIndex = 0;
                }
                else
                {
                    _currentPointIndex++;
                }

                return;
            }

            if (_currentPointIndex + _pointDirection >= _route.PointCount ||
                _currentPointIndex + _pointDirection < 0)
            {
                _pointDirection *= -1;
            }

            _currentPointIndex += _pointDirection;
        }

        private void SkipInvalidDetourPoints()
        {
            while (_activeDetour != null &&
                   _detourPointIndex < _activeDetour.Waypoints.Count &&
                   !_activeDetour.Waypoints[_detourPointIndex]?.Point)
            {
                _detourPointIndex++;
            }

            if (_activeDetour != null &&
                _detourPointIndex >= _activeDetour.Waypoints.Count)
            {
                _activeDetour = null;
                _detourPointIndex = 0;
                _currentPointIndex = 0;
            }
        }

        private bool TryGetCurrentPoint(out Transform point)
        {
            point = null;
            if (!_route)
            {
                return false;
            }

            if (_activeDetour != null)
            {
                if (_detourPointIndex < 0 ||
                    _detourPointIndex >= _activeDetour.Waypoints.Count)
                {
                    return false;
                }

                point = _activeDetour.Waypoints[_detourPointIndex]?.Point;
                return point;
            }

            return _route.TryGetPoint(_currentPointIndex, out point);
        }

        private AIPatrolWaypointData GetCurrentWaypoint()
        {
            if (_activeDetour == null ||
                _detourPointIndex < 0 ||
                _detourPointIndex >= _activeDetour.Waypoints.Count)
            {
                return null;
            }

            return _activeDetour.Waypoints[_detourPointIndex];
        }

        private void SetWaitingAnimation()
        {
            Brain.AgentController.StopMovement_Force();
            Brain.SetPatrolWaitingDirection(
                GetCurrentWaypoint()?.FacePointForwardWhileWaiting == true,
                GetCurrentWaypoint()?.Point.forward ?? Vector3.zero);
            Brain.CancelMovementAnimationStop();
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.ResetMovementParameters(Brain.AIAnimator);
            }
            SetIdleAnimation(_useIdleAnimationDuringWait);
        }

        private void ClearWaitingDirection()
        {
            Brain.SetPatrolWaitingDirection(false, Vector3.zero);
        }

        private void SetIdleAnimation(bool isIdle)
        {
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, isIdle);
            }
        }

        private void SetMovementAnimation(Vector3 velocity, float maxMoveSpeed)
        {
            Brain.CancelMovementAnimationStop();
            if (_animParamData && Brain.AIAnimator)
            {
                Vector3 localVelocity = Brain.transform.InverseTransformDirection(velocity);
                _animParamData.SetMovementParameters(Brain.AIAnimator, localVelocity, maxMoveSpeed);
            }
        }

        public int CurrentPointIndex => _currentPointIndex;
        public bool IsWaiting => _isWaiting;
        public string ActiveDetourName => _activeDetour?.Name;
        public int DetourPointIndex => _detourPointIndex;
    }
}
