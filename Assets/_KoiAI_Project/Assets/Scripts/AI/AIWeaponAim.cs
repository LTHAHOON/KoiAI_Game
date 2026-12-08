using UnityEngine;
using System;

namespace KoiAI.AI
{
    using KoiAI.Item;

    [DisallowMultipleComponent]
    [RequireComponent(typeof(AIBrain), typeof(Animator))]
    public class AIWeaponAim : MonoBehaviour
    {
        #region 조준 데이터

        [SerializeField]
        private WeaponControllerBase _weapon;
        [SerializeField]
        private Transform _weaponPivot;
        [SerializeField]
        private Transform _firePoint;
        [Min(0.01f)]
        [SerializeField]
        private float _blendSpeed = 6f;
        [Range(0f, 120f)]
        [SerializeField]
        private float _maxAimAngle = 100f;
        [Range(0f, 1f)]
        [SerializeField]
        private float _bodyClearance = 0.12f;

        [Header("Non-Humanoid Bone Overrides (Optional)")]
        [SerializeField]
        private Transform _hipsBone;
        [SerializeField]
        private Transform _chestBone;
        [SerializeField]
        private Transform _leftUpperArmBone;
        [SerializeField]
        private Transform _leftLowerArmBone;
        [SerializeField]
        private Transform _leftHandBone;
        [SerializeField]
        private Transform _rightUpperArmBone;
        [SerializeField]
        private Transform _rightLowerArmBone;
        [SerializeField]
        private Transform _rightHandBone;
        #endregion

        private AIBrain _brain;
        private Animator _animator;
        private Transform _hips;
        private Transform _chest;
        private Arm _leftArm;
        private Arm _rightArm;
        private Transform _cachedTarget;
        private Collider _targetCollider;
        private Vector3 _weaponLocalPosition;
        private Quaternion _weaponLocalRotation;
        private bool _restoreWeapon;
        private bool _weaponAttachedToHand;
        private float _weight;

        public WeaponControllerBase Weapon => _weapon;
        public event Action OnAimUpdated;

        private bool CanAim => _brain && _brain.isActiveAndEnabled && !_brain.IsDead
            && _brain.TargetContext.HasTarget && _weapon && _weapon.IsAiming() && !_weapon.IsFireLoading();

        private sealed class Arm
        {
            public Transform Upper;
            public Transform Lower;
            public Transform Hand;
            private Quaternion _upperRotation;
            private Quaternion _lowerRotation;
            private Quaternion _handRotation;

            public void SavePose()
            {
                _upperRotation = Upper.localRotation;
                _lowerRotation = Lower.localRotation;
                _handRotation = Hand.localRotation;
            }

            public void RestorePose()
            {
                Upper.localRotation = _upperRotation;
                Lower.localRotation = _lowerRotation;
                Hand.localRotation = _handRotation;
            }

            public bool IsValid => Upper && Lower && Hand;

            public float Length => Vector3.Distance(Upper.position, Lower.position)
                + Vector3.Distance(Lower.position, Hand.position);
        }

        private void Awake()
        {
            _brain = GetComponent<AIBrain>();
            _animator = ResolveAnimator(GetComponent<Animator>());
            if (!_weapon || !_weaponPivot || !_firePoint)
            {
                Debug.LogError("AIWeaponAim에는 무기 컨트롤러, 무기 회전축, 발사 위치가 필요합니다.", this);
                enabled = false;
                return;
            }

            _hips = _hipsBone ? _hipsBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Hips) : null);
            _chest = _chestBone ? _chestBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Chest) : null);
            if (!_chest && _animator.isHuman)
            {
                _chest = _animator.GetBoneTransform(HumanBodyBones.Spine);
            }
            _leftArm = new()
            {
                Upper = _leftUpperArmBone ? _leftUpperArmBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null),
                Lower = _leftLowerArmBone ? _leftLowerArmBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm) : null),
                Hand = _leftHandBone ? _leftHandBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.LeftHand) : null)
            };
            _rightArm = new()
            {
                Upper = _rightUpperArmBone ? _rightUpperArmBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.RightUpperArm) : null),
                Lower = _rightLowerArmBone ? _rightLowerArmBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.RightLowerArm) : null),
                Hand = _rightHandBone ? _rightHandBone : (_animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.RightHand) : null)
            };

            if (!_hips || !_chest || !_leftArm.IsValid || !_rightArm.IsValid)
            {
                Debug.LogError("AIWeaponAim에는 Humanoid Animator 또는 상체/양팔 본 참조가 필요합니다.", this);
                enabled = false;
                return;
            }

            _weaponAttachedToHand = _weaponPivot.IsChildOf(_rightArm.Hand) || _weaponPivot.IsChildOf(_leftArm.Hand);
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

        private void Update()
        {
            RestorePose();
            _weight = Mathf.MoveTowards(_weight, CanAim ? 1f : 0f, _blendSpeed * Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (_weight > 0f && !_brain.IsDead && _brain.TargetContext.HasTarget && !_weapon.IsFireLoading())
            {
                if (CanAim)
                {
                    UpdateAim();
                    OnAimUpdated?.Invoke();
                }
            }

        }

        private void UpdateAim()
        {
            Transform target = _brain.TargetContext.Target;
            if (_cachedTarget != target)
            {
                _cachedTarget = target;
                _targetCollider = target.GetComponent<Collider>();
                if (!_targetCollider)
                {
                    _targetCollider = target.GetComponentInChildren<Collider>();
                }
            }
            Vector3 targetPoint = _targetCollider ? _targetCollider.bounds.center : target.position;
            Vector3 leftHand = _leftArm.Hand.position;
            Vector3 rightHand = _rightArm.Hand.position;
            Vector3 pivot = (leftHand + rightHand) * 0.5f;
            Vector3 muzzleOffset = _firePoint.position - pivot;
            Vector3 forward = _firePoint.forward;
            Vector3 up = transform.up;
            Vector3 side = Vector3.ProjectOnPlane(_rightArm.Upper.position - _leftArm.Upper.position, up).normalized;
            Vector3 bodyForward = Vector3.Cross(side, up).normalized;
            if (Vector3.Dot(bodyForward, transform.forward) < 0f)
            {
                bodyForward = -bodyForward;
            }
            float armLength = Mathf.Min(_leftArm.Length, _rightArm.Length);
            float halfWidth = Vector3.Distance(_leftArm.Upper.position, _rightArm.Upper.position) * 0.5f;
            float clearance = armLength * _bodyClearance;
            Vector3 shift = Vector3.zero;
            Quaternion correction = Quaternion.identity;

            //양손의 무기 파지 위치를 유지하면서 몸통 안쪽으로 들어간 무기를 밀어내기
            for (int i = 0; i < 8; i++)
            {
                Vector3 toTarget = targetPoint - pivot - shift;
                float along = Vector3.Dot(muzzleOffset, forward);
                float perpendicularSquared = Mathf.Max(0f, muzzleOffset.sqrMagnitude - along * along);
                float rayDistance = Mathf.Sqrt(Mathf.Max(0.0001f, toTarget.sqrMagnitude - perpendicularSquared)) - along;
                correction = Quaternion.FromToRotation(muzzleOffset + forward * rayDistance, toTarget);
                correction = Quaternion.RotateTowards(Quaternion.identity, correction, _maxAimAngle);
                Vector3 leftGoal = pivot + shift + correction * (leftHand - pivot);
                Vector3 rightGoal = pivot + shift + correction * (rightHand - pivot);
                float push = Mathf.Max(GetBodyPushDistance(leftGoal, side, bodyForward, halfWidth, clearance),
                    GetBodyPushDistance(rightGoal, side, bodyForward, halfWidth, clearance));
                float lift = Mathf.Max(0f, Vector3.Dot(_hips.position - up * (armLength * 0.15f)
                    - (Vector3.Dot(leftGoal, up) < Vector3.Dot(rightGoal, up) ? leftGoal : rightGoal), up));
                if (push + lift < 0.001f)
                {
                    break;
                }
                shift += bodyForward * push + up * lift;
            }
            correction = Quaternion.Slerp(Quaternion.identity, correction, _weight);
            shift *= _weight;
            Vector3 leftPosition = pivot + shift + correction * (leftHand - pivot);
            Vector3 rightPosition = pivot + shift + correction * (rightHand - pivot);
            Quaternion leftRotation = correction * _leftArm.Hand.rotation;
            Quaternion rightRotation = correction * _rightArm.Hand.rotation;
            if (!_weaponAttachedToHand)
            {
                _weaponLocalPosition = _weaponPivot.localPosition;
                _weaponLocalRotation = _weaponPivot.localRotation;
            }
            _leftArm.SavePose();
            _rightArm.SavePose();
            _restoreWeapon = true;
            if (!_weaponAttachedToHand)
            {
                _weaponPivot.SetPositionAndRotation(pivot + shift + correction * (_weaponPivot.position - pivot),
                    correction * _weaponPivot.rotation);
            }
            SolveArm(_leftArm, leftPosition, leftRotation, -side, bodyForward);
            SolveArm(_rightArm, rightPosition, rightRotation, side, bodyForward);
        }

        private float GetBodyPushDistance(Vector3 hand, Vector3 side, Vector3 forward, float halfWidth, float clearance)
        {
            float height = Vector3.Dot(hand - _hips.position, transform.up);
            if (height < -clearance || Vector3.Dot(hand - _chest.position, transform.up) > clearance)
            {
                return 0f;
            }
            Vector3 center = Vector3.Lerp(_hips.position, _chest.position,
                Mathf.Clamp01(height / Mathf.Max(0.01f, Vector3.Dot(_chest.position - _hips.position, transform.up))));
            float lateral = Vector3.Dot(hand - center, side) / (halfWidth + clearance);
            if (Mathf.Abs(lateral) >= 1f)
            {
                return 0f;
            }
            float front = (halfWidth * 0.65f + clearance) * Mathf.Sqrt(1f - lateral * lateral);
            return Mathf.Max(0f, front - Vector3.Dot(hand - center, forward));
        }

        private void SolveArm(Arm arm, Vector3 goal, Quaternion rotation, Vector3 outside, Vector3 forward)
        {
            Vector3 shoulder = arm.Upper.position;
            float upperLength = Vector3.Distance(shoulder, arm.Lower.position);
            float lowerLength = Vector3.Distance(arm.Lower.position, arm.Hand.position);
            Vector3 direction = goal - shoulder;
            float distance = Mathf.Clamp(direction.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.001f,
                upperLength + lowerLength - 0.001f);
            direction.Normalize();
            //팔꿈치가 몸통 바깥쪽으로 굽혀지도록 방향을 보정하기
            Vector3 pole = arm.Lower.position - shoulder + outside * (upperLength + lowerLength) * (0.6f * _weight)
                + forward * upperLength * (0.2f * _weight);
            pole = Vector3.ProjectOnPlane(pole, direction).normalized;
            if (pole.sqrMagnitude < 0.001f)
            {
                pole = Vector3.ProjectOnPlane(outside, direction).normalized;
            }
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float bend = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 elbow = shoulder + direction * along + pole * bend;
            Vector3 hand = shoulder + direction * distance;
            arm.Upper.rotation = Quaternion.FromToRotation(arm.Lower.position - shoulder, elbow - shoulder) * arm.Upper.rotation;
            arm.Lower.rotation = Quaternion.FromToRotation(arm.Hand.position - arm.Lower.position, hand - arm.Lower.position) * arm.Lower.rotation;
            arm.Hand.rotation = rotation;
        }

        private void RestorePose()
        {
            if (!_restoreWeapon || !_weaponPivot)
            {
                return;
            }
            if (!_weaponAttachedToHand)
            {
                _weaponPivot.SetLocalPositionAndRotation(_weaponLocalPosition, _weaponLocalRotation);
            }
            _leftArm.RestorePose();
            _rightArm.RestorePose();
            _restoreWeapon = false;
        }

        private void OnDisable()
        {
            RestorePose();
            _weight = 0f;
        }
    }
}
