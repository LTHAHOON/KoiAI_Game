using System;
using UnityEngine;

namespace KoiAI.AI
{
    using KoiAI.Utilities;
    using R3;

    [Serializable]
    public class AIRotationExtensionData : AIFeatureExtensionData
    {
        #region 보정값 및 추가 회전 데이터

        [SerializeField]
        private float _lookSpeedMod;
        [SerializeField]
        private float _surfaceCheckDistanceMod;
        [SerializeField]
        private LayerMask _surfaceLayerMask;
        
        #endregion
        public float LookSpeedMod => _lookSpeedMod;
        public float SurfaceCheckDistanceMod => _surfaceCheckDistanceMod;
        public LayerMask SurfaceLayerMask => _surfaceLayerMask;
    }

    [Serializable]
    public class AIRotationValueData : AIFeatureValueData
    {
        #region 회전 데이터

        [SerializeField]
        private float _lookSpeed = 10f;
        [SerializeField]
        private float _surfaceCheckDistance = 3f;

        #endregion
        public float LookSpeed => _lookSpeed;
        public float SurfaceCheckDistance => _surfaceCheckDistance;
    }

    public class AIRotation : AIFeature
    {
        private AIRotationValueData _valueData;
        private AIRotationExtensionData _extensionData;

        private SurfaceAngleFinder _surfaceAngleFinder;
        private Vector3 _targetAngle = Vector3.zero;
        private GameObject _target;
        private bool _bHasTarget = false;
        private bool _isEntered;
        private bool _hasCompanionMoveDirection;
        private bool CanFaceCombatTarget =>
            !Brain.IsCompanion || !Brain.FollowTarget || Brain.CurrentAIState == AIStateType.Chase;

        public override void InitFeature(AIFeatureValueData aiFeatureValueData = null,
            AIFeatureExtensionData aiFeatureExtensionData = null)
        {
            if (aiFeatureValueData is not AIRotationValueData valueData
             || aiFeatureExtensionData is not AIRotationExtensionData extensionData)
            {
                return;
            }
            _valueData = valueData;
            _extensionData = extensionData;
            _surfaceAngleFinder = new(_valueData.SurfaceCheckDistance + _extensionData.SurfaceCheckDistanceMod);

            Observable.EveryUpdate(UnityFrameProvider.Update).Where(_ => _isEntered && Brain.isActiveAndEnabled).Subscribe(_ =>
            {
                if (Brain.IsCompanionGuarding || ShouldUseNavMeshAgentRotation() || ShouldUseCompanionRigidbodyRotation() ||
                    (Brain.IsCompanion && !_bHasTarget && !_hasCompanionMoveDirection))
                {
                    return;
                }

                Quaternion quat = Quaternion.Euler(_targetAngle.x, _targetAngle.y, _targetAngle.z);
                float speed = _valueData.LookSpeed + _extensionData.LookSpeedMod;
                Brain.transform.rotation = Quaternion.Slerp(Brain.transform.rotation, quat, Time.deltaTime * speed);   
            }).AddTo(Brain);

            // Apply after physics so interpolated Rigidbody updates do not overwrite the rotation.
            Observable.EveryUpdate(UnityFrameProvider.PostFixedUpdate)
                .Where(_ => _isEntered && Brain.isActiveAndEnabled && !Brain.IsCompanionGuarding && ShouldUseCompanionRigidbodyRotation() && _hasCompanionMoveDirection)
                .Subscribe(_ =>
                {
                    Rigidbody body = Brain.AgentController.Rigidbody;
                    Quaternion targetRotation = Quaternion.Euler(_targetAngle.x, _targetAngle.y, _targetAngle.z);
                    if (Quaternion.Angle(body.rotation, targetRotation) > 0.05f)
                    {
                        float speed = _valueData.LookSpeed + _extensionData.LookSpeedMod;
                        body.rotation = Quaternion.Slerp(body.rotation, targetRotation, Time.fixedDeltaTime * speed);
                    }
                }).AddTo(Brain);
        }

        private bool ShouldUseNavMeshAgentRotation()
        {
            return !_bHasTarget && Brain.AgentController != null && Brain.AgentController.UsesAgentRotation;
        }

        private bool ShouldUseCompanionRigidbodyRotation()
        {
            return Brain.IsCompanion && !_bHasTarget && Brain.AgentController != null &&
                Brain.AgentController.IsRigidPhysics && Brain.AgentController.Rigidbody != null;
        }

        public override void EnterFeature()
        {
            _bHasTarget = CanFaceCombatTarget && TryGetTarget(out _target);
            _hasCompanionMoveDirection = false;
            _isEntered = true;
        }

        public override void UpdateFeature()
        {
            _surfaceAngleFinder.TryGetWorldSurfaceAngle(out Vector3 surfaceAngle, Brain.transform);
            _bHasTarget = CanFaceCombatTarget && TryGetTarget(out _target);

            Vector3 dir;
            if (_bHasTarget)
            {
                _hasCompanionMoveDirection = false;
                dir = _target.transform.position - Brain.transform.position;
            }
            else if (Brain.IsCompanion)
            {
                dir = Brain.AgentController.CurrentMoveVelocity;
                dir.y = 0f;
                if (dir.sqrMagnitude <= 0.0001f)
                {
                    return;
                }
                _hasCompanionMoveDirection = true;
            }
            else if (Brain.TryGetPatrolWaitingDirection(out Vector3 waitingDirection))
            {
                dir = waitingDirection;
            }
            else if (Brain.IsFeatureActive(AIFeatureProperty.Patrol))
            {
                dir = Brain.AgentController.CurrentMoveVelocity;
                if (dir.sqrMagnitude <= 0.0001f)
                {
                    _targetAngle = surfaceAngle;
                    return;
                }
            }
            else if (Brain.IsFeatureActive(AIFeatureProperty.Return))
            {
                dir = Brain.OriginPosition - Brain.transform.position;
            }
            else
            {
                _targetAngle = surfaceAngle;
                return;
            }

            _targetAngle = surfaceAngle;
            float angle = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            _targetAngle.y = angle;
        }

        public override void ExitFeature()
        {
            _isEntered = false;
            _bHasTarget = false;
            _hasCompanionMoveDirection = false;
        }
    }
}
