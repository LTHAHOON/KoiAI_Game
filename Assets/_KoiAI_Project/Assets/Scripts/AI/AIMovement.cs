using Cysharp.Threading.Tasks;
using System;
using UnityEngine;
using UnityEngine.AI;

namespace KoiAI.AI
{
    using KoiAI.A_Star;
    using KoiAI.AnimatorSystem;
    using KoiAI.Audio;
    using KoiAI.CustomPhysics;
    using KoiAI.SurroundPos;
    using KoiAI.Utilities;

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

        private ulong? _reservedTargetId;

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
            ReleaseSlot();
            _target = null;
            if (Brain.CurrentAIState == AIStateType.Return && Brain.IsBossDodgeControllingMovement)
                return;

            Brain.AgentController.StopMovement_Force();
            if (_animParamData && Brain.AIAnimator)
            {
                _animParamData.StopMovementParametersAsync(Brain.AIAnimator, Brain.BeginMovementAnimationStop())
                    .SuppressCancellationThrow().Forget();
            }
        }

        public override void UpdateFeature()
        {
            GameObject currentTarget = Brain.TargetContext.Target ? Brain.TargetContext.Target.gameObject : null;
            if (_target != currentTarget)
            {
                ReleaseSlot();
                _target = currentTarget;
            }

            float maxMoveSpeed = (_valueData.MoveSpeed + _extensionData.MoveSpeedMod) *
                _extensionData.ChaseSpeedMultiplier;
            if (Brain.IsCompanionDefending)
            {
                SetMovementAnimation(Brain.AgentController.CurrentMoveVelocity, maxMoveSpeed);
                return;
            }

            if (!_target)
            {
                Brain.AgentController.StopMovement_Force();
            }
            else if (Brain.IsCompanion && Brain.FollowTarget)
            {
                if (TryFindCompanionAttackGoal(_target, out Vector3 goal, out NavMeshPath path, reserve: true))
                {
                    Brain.AgentController.TrySetCompanionAttackPath(path, goal, maxMoveSpeed);
                }
                else
                {
                    ReleaseSlot();
                    Brain.AgentController.StopMovement_Force();
                }
            }
            else
            {
                Brain.AgentController.MoveToDest(GetApproachPosition(_target, reserve: true), maxMoveSpeed);
            }

            SetMovementAnimation(Brain.AgentController.CurrentMoveVelocity, maxMoveSpeed);
        }

        internal bool TryGetCompanionAttackPosition(GameObject target, out Vector3 goal)
        {
            return TryFindCompanionAttackGoal(target, out goal, out _, reserve: false);
        }

        private bool TryFindCompanionAttackGoal(GameObject target, out Vector3 goal, out NavMeshPath path,
            bool reserve)
        {
            goal = default;
            path = null;
            AIAttack attack = Brain.GetCompanionAttackFeature();
            if (!target || !Brain.FollowTarget || !Brain.AgentController || attack == null ||
                !attack.TryGetCompanionAttackRadius(out float radius, out bool ranged) ||
                !Brain.AgentController.TrySamplePosition(Brain.transform.position, 3f, out Vector3 floor))
                return false;

            // The rigidbody's standing height can differ from the baked NavMesh.
            Vector3 heightOffset = Vector3.up * (Brain.transform.position.y - floor.y);
            Transform targetTransform = target.transform;
            Vector3 targetPosition = targetTransform.position;
            Vector3 center = new(targetPosition.x, floor.y, targetPosition.z);
            Vector3 outward = Vector3.ProjectOnPlane(floor - center, Vector3.up);
            float distance = outward.magnitude;
            Vector3 heading = distance > 0.001f ? outward / distance : -Brain.transform.forward;

            // Holding a clear firing lane avoids movement between shots. At melee range,
            // keep closing until the sword is at its preferred distance.
            float minimumStandoff = radius * 0.65f;
            bool canAttackHere = attack.CanEngageFromHere(targetTransform);
            if (canAttackHere && (ranged ? distance >= minimumStandoff : distance <= radius))
            {
                goal = floor;
                return !reserve;
            }

            bool TryAttackGoal(Vector3 desired, float minimumDistance, out Vector3 point,
                out NavMeshPath candidatePath)
            {
                candidatePath = null;
                return Brain.AgentController.TrySamplePosition(desired, 2f, out point) &&
                    Vector3.ProjectOnPlane(point - center, Vector3.up).sqrMagnitude >=
                        minimumDistance * minimumDistance &&
                    Brain.IsCompanionAttackDestinationSafe(point - floor) &&
                    attack.CanEngageFromPosition(targetTransform, point + heightOffset) &&
                    Brain.AgentController.TryGetNavMeshPath(out candidatePath, point);
            }

            bool TryAttackRing(float searchRadius, float minimumDistance, out Vector3 point,
                out NavMeshPath candidatePath)
            {
                // Try the near side first, then alternate shoulders up to the far side.
                for (int angle = 0; angle < 8; angle++)
                {
                    int signedStep = (angle + 1) / 2 * (angle % 2 == 0 ? -1 : 1);
                    Vector3 offset = Quaternion.AngleAxis(signedStep * 45f, Vector3.up) * heading * searchRadius;
                    if (TryAttackGoal(center + offset, minimumDistance, out point, out candidatePath))
                        return true;
                }

                point = default;
                candidatePath = null;
                return false;
            }

            float innerRadius = ranged ? minimumStandoff : radius * 0.5f;
            if (TryAttackRing(radius, ranged ? radius * 0.8f : 0f, out goal, out path) ||
                TryAttackRing(innerRadius, ranged ? innerRadius * 0.8f : 0f, out goal, out path))
                return true;

            if (canAttackHere)
            {
                goal = floor;
                path = null;
                return !reserve;
            }

            if (ranged && TryAttackRing(innerRadius * 0.5f, 0f, out goal, out path))
                return true;

            return TryAttackGoal(center, 0f, out goal, out path);
        }

        private Vector3 GetApproachPosition(GameObject target, bool reserve)
        {
            Vector3 center = target.transform.position;
            Vector3 outward = Vector3.ProjectOnPlane(Brain.transform.position - center, Vector3.up);
            if (outward.sqrMagnitude <= 0.0001f)
                outward = -Brain.transform.forward;

            if (SurroundPosManager.Instance && SurroundPosManager.Instance.TryGetSurroundPos(
                _extensionData.SurroundPosContext, Brain.gameObject, target, out SurroundPosSlot slot, reserve))
            {
                if (reserve)
                    _reservedTargetId = target.GetEntityULongID();
                float stopDistance = _valueData.SizeForMoveStop + _extensionData.SizeForMoveStopMod;
                return slot.Position + (slot.Position - center).normalized * stopDistance * _ratioStopDistance;
            }

            return center + outward.normalized * _extensionData.SurroundPosContext.SurroundRadius;
        }

        internal void ReleaseSlot()
        {
            if (_reservedTargetId is not ulong targetId)
                return;
            SurroundPosManager.Instance?.ReleaseSurroundPos(Brain.gameObject, targetId);
            _reservedTargetId = null;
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
