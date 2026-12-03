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
        private int _pointDirection = 1;
        private float _waitTimer;
        private bool _isWaiting;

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
            _pointDirection = 1;
            _waitTimer = 0f;
            _isWaiting = false;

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
                _waitTimer -= Time.deltaTime;
                if (_waitTimer <= 0f)
                {
                    SelectNextPoint();
                    _isWaiting = false;
                    MoveToCurrentPoint();
                }
                return;
            }

            if (!_route.TryGetPoint(_currentPointIndex, out Transform point) || !point)
            {
                SelectNextPoint();
                MoveToCurrentPoint();
                return;
            }

            float arrivalSqrDistance = _route.ArrivalDistance * _route.ArrivalDistance;
            Vector3 offset = Brain.transform.position - point.position;
            offset.y = 0f;

            if (Brain.AgentController.IsAgentArrived() &&
                offset.sqrMagnitude <= arrivalSqrDistance)
            {
                Brain.AgentController.StopMovement_Force();
                SetMovementAnimation(Vector3.zero, 0f);
                _waitTimer = _route.WaitTime;
                _isWaiting = _waitTimer > 0f;

                if (!_isWaiting)
                {
                    SelectNextPoint();
                    MoveToCurrentPoint();
                }
                return;
            }

            MoveToCurrentPoint();
        }

        public override void ExitFeature()
        {
            Brain.AgentController.StopMovement_Force();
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
                !_route || !_route.TryGetPoint(_currentPointIndex, out Transform point) || !point)
            {
                Brain.AgentController.StopMovement_Force();
                SetMovementAnimation(Vector3.zero, 0f);
                return;
            }

            float maxMoveSpeed = _valueData.MoveSpeed + _extensionData.MoveSpeedMod;
            Brain.AgentController.MoveToDest(point.position, maxMoveSpeed);
            SetMovementAnimation(Brain.AgentController.CurrentMoveVelocity, maxMoveSpeed);
        }

        private void SelectNextPoint()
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
                _currentPointIndex = (_currentPointIndex + 1) % _route.PointCount;
                return;
            }

            if (_currentPointIndex + _pointDirection >= _route.PointCount ||
                _currentPointIndex + _pointDirection < 0)
            {
                _pointDirection *= -1;
            }

            _currentPointIndex += _pointDirection;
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
    }
}
