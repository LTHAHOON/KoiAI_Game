using System;
using UnityEngine;

namespace KoiAI.AI
{

    [Serializable]
    public class AISightConditionData
    {
        [Header("감지 위치")]
        [SerializeField]
        private Transform _eyeTransform;

        [Header("거리")]
        [Min(0f)]
        [SerializeField]
        private float _detectionDistance = 12f;

        [Tooltip("한번 발견한 타깃을 놓치는 거리")]
        [Min(0f)]
        [SerializeField]
        private float _loseDistance = 13f;

        [Header("시야각")]
        [Range(0f, 360f)]
        [SerializeField]
        private float _sightAngle = 120f;

        [Header("탐색")]
        [Min(0.01f)]
        [SerializeField]
        private float _scanInterval = 0.1f;

        [Min(1)]
        [SerializeField]
        private int _maxDetectionCount = 16;

        [SerializeField]
        private LayerMask _targetLayerMask;

        [SerializeField]
        private LayerMask _obstacleLayerMask;

        [Header("Gizmo")]
        [SerializeField]
        private bool _useGizmos = true;

        [SerializeField]
        private Color _gizmosColor = Color.yellow;

        public Transform EyeTransform => _eyeTransform;
        public float DetectionDistance => _detectionDistance;

        public float LoseDistance =>
            Mathf.Max(_loseDistance, _detectionDistance);

        public float SightAngle => _sightAngle;
        public float ScanInterval => _scanInterval;

        public int MaxDetectionCount =>
            Mathf.Max(1, _maxDetectionCount);

        public LayerMask TargetLayerMask => _targetLayerMask;
        public LayerMask ObstacleLayerMask => _obstacleLayerMask;

        public bool UseGizmos => _useGizmos;
        public Color GizmosColor => _gizmosColor;
    }

    public sealed class AISightCondition
    {
        private readonly AISightConditionData _data;
        private readonly Collider[] _overlapResults;

        private Collider _targetCollider;
        private GameObject _target;

        private float _distance = float.MaxValue;
        private float _scanTimer;

        public AISightCondition(
            AISightConditionData data)
        {
            _data = data;

            int bufferSize = data?.MaxDetectionCount ?? 1;

            _overlapResults = new Collider[bufferSize];
        }


        public GameObject Target => _target;

        public bool IsTargetInLineOfSight(AIBrain brain, Transform target)
        {
            if (_data == null || !brain || !target)
            {
                return false;
            }

            Vector3 eyePosition = GetEyePosition(brain);
            Vector3 targetPosition = target.TryGetComponent(out Collider targetCollider)
                ? targetCollider.bounds.center
                : target.position;

            Vector3 direction = targetPosition - eyePosition;
            float distance = direction.magnitude;

            if (distance > _data.LoseDistance)
            {
                return false;
            }

            if (distance <= Mathf.Epsilon)
            {
                return true;
            }

            direction /= distance;
            bool blocked = Physics.Raycast(
                eyePosition,
                direction,
                distance,
                _data.ObstacleLayerMask,
                QueryTriggerInteraction.Ignore);

            return !blocked;
        }

        /// <summary>
        /// EnemyAI에서 프레임당 한 번만 호출합니다.
        /// </summary>
        public void Tick(AIBrain brain)
        {
            if (_data == null || !brain)
            {
                ClearTarget();
                return;
            }

            UpdateCurrentTargetDistance(brain);

            // LoseDistance를 벗어나면 즉시 타깃 해제
            if (_target &&
                _distance > _data.LoseDistance)
            {
                ClearTarget();
            }

            _scanTimer -= Time.deltaTime;

            if (_scanTimer > 0f)
                return;

            _scanTimer = _data.ScanInterval;

            // 기존 타깃이 여전히 유효한지 확인
            if (_targetCollider &&
                (!brain.IsCompanion || brain.CanEngageCompanionTarget(_targetCollider.transform)) &&
                IsVisibleTarget(
                    brain,
                    _targetCollider,
                    _data.LoseDistance))
            {
                SetTarget(brain, _targetCollider);
                return;
            }

            ClearTarget();
            FindTarget(brain);
        }

        private void FindTarget(AIBrain brain)
        {
            Vector3 eyePosition = GetEyePosition(brain);

            int count = Physics.OverlapSphereNonAlloc(eyePosition, _data.DetectionDistance, _overlapResults, _data.TargetLayerMask, QueryTriggerInteraction.Ignore);

            Collider nearestCollider = null;
            float nearestSqrDistance = float.MaxValue;
            bool nearestReachable = false;

            for (int i = 0; i < count; i++)
            {
                Collider candidate = _overlapResults[i];

                if (!candidate)
                {
                    continue;
                }

                // 자기 자신의 Collider 제외
                if (candidate.transform.root == brain.transform.root)
                {
                    continue;
                }

                if (!IsVisibleTarget(brain, candidate, _data.DetectionDistance))
                {
                    continue;
                }

                Vector3 targetPosition = candidate.bounds.center;

                float sqrDistance = (targetPosition - eyePosition).sqrMagnitude;

                bool reachable = brain.IsCompanion && brain.CanEngageCompanionTarget(candidate.transform);
                if ((nearestReachable && !reachable) ||
                    (nearestReachable == reachable && sqrDistance >= nearestSqrDistance))
                {
                    continue;
                }

                nearestReachable = reachable;
                nearestSqrDistance = sqrDistance;
                nearestCollider = candidate;
            }

            if (nearestCollider)
            {
                SetTarget(brain, nearestCollider);
            }
        }

        public void ClearTargetIfMatches(Transform deadTarget)
        {
            if (!deadTarget)
            {
                return;
            }

            if ((_target && AIBrain.IsSameTargetEntity(_target.transform, deadTarget)) ||
                (_targetCollider && AIBrain.IsSameTargetEntity(_targetCollider.transform, deadTarget)))
            {
                ClearTarget();
            }
        }

        private static bool IsCandidateAlive(Collider candidate)
        {
            if (!candidate || !candidate.enabled || !candidate.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (!candidate.TryGetComponent(out Health.Health health))
            {
                health = candidate.GetComponentInParent<Health.Health>();
            }

            return !health || !health.IsDead;
        }

        private bool IsVisibleTarget(AIBrain brain, Collider candidate, float maxDistance)
        {
            if (!IsCandidateAlive(candidate))
            {
                return false;
            }

            Transform eyeTransform = GetEyeTransform(brain);
            Vector3 eyePosition = eyeTransform.position;
            Vector3 targetPosition = candidate.bounds.center;

            Vector3 direction =
                targetPosition - eyePosition;

            float distance = direction.magnitude;

            if (distance <= Mathf.Epsilon || distance > maxDistance)
            {
                return false;
            }

            direction /= distance;

            // SightAngle을 전체 각도로 사용하므로 절반과 비교
            float halfSightAngle = _data.SightAngle * 0.5f;

            float dot = Mathf.Clamp(Vector3.Dot(eyeTransform.forward, direction), -1f, 1f);

            float angle = Mathf.Acos(dot) * Mathf.Rad2Deg;

            if (angle > halfSightAngle)
            {
                return false;
            }

            // 타깃과 눈 사이에 장애물이 있으면 실패
            bool blocked = Physics.Raycast(eyePosition, direction, distance, _data.ObstacleLayerMask, QueryTriggerInteraction.Ignore);

            return !blocked;
        }

        private void SetTarget(AIBrain brain, Collider targetCollider)
        {
            _targetCollider = targetCollider;
            _target = targetCollider.gameObject;

            Vector3 eyePosition = GetEyePosition(brain);

            _distance = Vector3.Distance(eyePosition, targetCollider.bounds.center);
        }

        private void UpdateCurrentTargetDistance(AIBrain brain)
        {
            if (!_targetCollider || !IsCandidateAlive(_targetCollider))
            {
                ClearTarget();
                return;
            }

            _distance = Vector3.Distance(GetEyePosition(brain), _targetCollider.bounds.center);
        }

        internal void ResetTarget()
        {
            ClearTarget();
            _scanTimer = 0f;
        }

        private void ClearTarget()
        {
            _targetCollider = null;
            _target = null;
            _distance = float.MaxValue;
        }

        private Transform GetEyeTransform(AIBrain brain)
        {
            return _data.EyeTransform ? _data.EyeTransform : brain.transform;
        }

        private Vector3 GetEyePosition(AIBrain brain)
        {
            return GetEyeTransform(brain).position;
        }
  
    }
}
