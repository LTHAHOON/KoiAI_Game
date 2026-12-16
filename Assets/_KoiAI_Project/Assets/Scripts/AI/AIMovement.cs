using Cysharp.Threading.Tasks;
using System;
using UnityEngine;

namespace KoiAI.AI
{
    using KoiAI.A_Star;
    using KoiAI.AnimatorSystem;
    using KoiAI.Audio;
    using KoiAI.CustomPhysics;
    using KoiAI.SurroundPos;

    [Serializable]
    public class AIMovementExtensionData : AIFeatureExtensionData
    {
        #region 보정값 및 추가 이동 데이터
        [SerializeField]
        private SurroundPosContext _surroundPosContext;
        [SerializeField]
        private AudioData _stepAuidoData;
        [SerializeField]
        private AudioData _stopStepAudioData;
        [SerializeField]
        private AudioData _jumpAudioData;
        [SerializeField]
        private float _moveSpeedMod = 10f;
        [SerializeField, Min(0.1f)]
        private float _chaseSpeedMultiplier = 1f;
        [SerializeField]
        private float _jumpForceMod = 10f;
        [SerializeField]
        private int _jumpMaxCountMod = 1;
        [SerializeField]
        private float _stepAudioThresold;
        [SerializeField]
        private float _sizeForMoveStopMod;

        #endregion

        #region 물리 데이터
        [SerializeField]
        private RigidbodyData _rigidData;
        [SerializeField]
        private CapsuleColliderData _colliderData;
        #endregion
        
        public RigidbodyData RigidData => _rigidData;
        public CapsuleColliderData ColliderData => _colliderData;
        public AudioData StepAuidoData => _stepAuidoData;
        public AudioData StopStepAudioData => _stopStepAudioData;
        public AudioData JumpAudioData => _jumpAudioData;
        public float MoveSpeedMod => _moveSpeedMod;
        public float ChaseSpeedMultiplier =>
            _chaseSpeedMultiplier > 0f ? _chaseSpeedMultiplier : 1f;
        public float JumpForceMod => _jumpForceMod;
        public int JumpMaxCountMod => _jumpMaxCountMod;
        public float StepAudioThresold => _stepAudioThresold;
        public float SizeForMoveStopMod => _sizeForMoveStopMod;
        public SurroundPosContext SurroundPosContext => _surroundPosContext;
    }

    [Serializable]
    public class AIMovementValueData : AIFeatureValueData
    {
        #region 이동 데이터

        [SerializeField]
        private float _moveSpeed = 10f;
        [SerializeField]
        private float _jumpForce = 10f;
        [SerializeField]
        private int _jumpMaxCount = 1;
        [SerializeField]
        private float _sizeForMoveStop = 3f;

        [SerializeField]
        private WayPointData _moveWapointData;

        #endregion

        public float MoveSpeed => _moveSpeed;
        public float JumpForce => _jumpForce;
        public int JumpMaxCount => _jumpMaxCount;
        public float SizeForMoveStop => _sizeForMoveStop;
        public WayPointData MoveWayPointData => _moveWapointData;
    }

    public class AIMovement : AIFeature
    {
        private AIMovementValueData _valueData;
        private AIMovementExtensionData _extensionData;
        private AnimatorParamData _animParamData;
        private GameObject _target;
        private float _ratioStopDistance = 0f;
        public override void InitFeature(AIFeatureValueData enemyFeatureValueData = null,
            AIFeatureExtensionData enemyFeatureExtensionData = null)
        {
            if (enemyFeatureValueData is not AIMovementValueData valueData
                || enemyFeatureExtensionData is not AIMovementExtensionData extensionData)
            {
                return;
            }
            _valueData = valueData;
            _extensionData = extensionData;
            if (Brain.AIAnimatorData.IsValid())
            {
                //애니메이터 파라미터 데이터 초기화
                _animParamData = Brain.AIAnimatorData.AnimParamData;
            }
            else
            {
                Debug.Log("Check: EnemyAnimatorData is not valid.");
            }
        }

        public override void EnterFeature()
        {
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.SetIdleParameter(Brain.AIAnimator, false);
                _animParamData.SetRunParameter(Brain.AIAnimator, true);
            }

            SetMovementAnimation(Vector3.zero, 0f);

            TryGetTarget(out _target);
            _ratioStopDistance = UnityEngine.Random.Range(-1f, 1f);
        }

        public override void ExitFeature()
        {
            SurroundPosManager.Instance.ReleaseSurroundPos(Brain.gameObject, _target);
            Brain.AgentController.StopMovement_Force();
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.StopMovementParametersAsync(Brain.AIAnimator, Brain.BeginMovementAnimationStop())
                    .SuppressCancellationThrow().Forget();
            }

            _target = null;
        }

        public override void UpdateFeature()
        {
            if (!Brain.TargetContext.HasTarget || !Brain.TargetContext.Target)
            {
                Brain.AgentController.StopMovement_Force();
                SetMovementAnimation(Vector3.zero, 0f);
                return;
            }

            GameObject currentTarget = Brain.TargetContext.Target.gameObject;
            if (_target != currentTarget)
            {
                if (_target)
                {
                    SurroundPosManager.Instance?.ReleaseSurroundPos(Brain.gameObject, _target);
                }
                _target = currentTarget;
            }

            float stopDistance = _valueData.SizeForMoveStop + _extensionData.SizeForMoveStopMod;
            float maxMoveSpeed =
                (_valueData.MoveSpeed + _extensionData.MoveSpeedMod) *
                _extensionData.ChaseSpeedMultiplier;
            Vector3 targetPos;
            if (SurroundPosManager.Instance &&
                SurroundPosManager.Instance.TryGetSurroundPos(
                    _extensionData.SurroundPosContext,
                    Brain.gameObject,
                    _target,
                    out SurroundPosSlot surroundPosSlot))
            {
                Vector3 moveDir = (surroundPosSlot.Position - _target.transform.position).normalized;
                //약간의 랜덤 위치 분포
                targetPos = surroundPosSlot.Position +
                            moveDir * stopDistance * _ratioStopDistance;
            }
            else
            {
                Vector3 targetToBrain = Brain.transform.position - _target.transform.position;
                targetToBrain.y = 0f;
                if (targetToBrain.sqrMagnitude <= 0.0001f)
                {
                    targetToBrain = -Brain.transform.forward;
                }

                targetPos = _target.transform.position +
                            targetToBrain.normalized *
                            _extensionData.SurroundPosContext.SurroundRadius;
            }

            if (Brain.IsCompanion && Brain.FollowTarget)
            {
                Vector3 leaderPosition = Brain.OriginPosition;
                AIStateProfile profile = Brain.StateProfile;
                Vector3 offset = targetPos - leaderPosition;
                offset.y = 0f;
                // Leave room inside the follow threshold for steering and braking.
                Vector3 combatPosition = leaderPosition +
                    Vector3.ClampMagnitude(offset, profile.ReturnArrivalDistance);
                combatPosition.y = targetPos.y;

                if (!Brain.AgentController.IsPathWithinHorizontalRadius(
                        combatPosition, leaderPosition, profile.ReturnStartDistance))
                {
                    Brain.AgentController.StopMovement_Force();
                    SetMovementAnimation(Vector3.zero, 0f);
                    return;
                }

                targetPos = combatPosition;
            }

            Brain.AgentController.MoveToDest(targetPos, maxMoveSpeed);

            SetMovementAnimation(Brain.AgentController.CurrentMoveVelocity, maxMoveSpeed);

        }

        private void SetMovementAnimation(Vector3 velocity, float maxMoveSpeed)
        {
            Brain.CancelMovementAnimationStop();
            if (_animParamData)
            {
                Vector3 localVelocity = Brain.transform.InverseTransformDirection(velocity);
                _animParamData.SetMovementParameters(Brain.AIAnimator, localVelocity, maxMoveSpeed);
            }
        }
    }
}
