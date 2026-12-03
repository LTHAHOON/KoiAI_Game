using System;
using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.AI
{
    public enum AIPatrolRouteMode
    {
        Loop,
        PingPong
    }

    [Serializable]
    public class AIPatrolWaypointData
    {
        [SerializeField]
        private Transform _point;
        [SerializeField, Min(0f)]
        private float _waitTime;
        [SerializeField]
        private bool _useIdleAnimation = true;
        [SerializeField]
        [Tooltip("대기 중 이 포인트 Transform의 +Z 방향을 바라봅니다.")]
        private bool _facePointForwardWhileWaiting;

        public Transform Point => _point;
        public float WaitTime => Mathf.Max(0f, _waitTime);
        public bool UseIdleAnimation => _useIdleAnimation;
        public bool FacePointForwardWhileWaiting => _facePointForwardWhileWaiting;
    }

    [Serializable]
    public class AIPatrolDetourData
    {
        [SerializeField]
        private string _name = "Detour";
        [SerializeField, Min(0f)]
        private float _selectionWeight = 1f;
        [SerializeField]
        private List<AIPatrolWaypointData> _waypoints = new();

        public string Name => _name;
        public float SelectionWeight => Mathf.Max(0f, _selectionWeight);
        public IReadOnlyList<AIPatrolWaypointData> Waypoints => _waypoints;

        public bool IsValid
        {
            get
            {
                if (_waypoints == null || _waypoints.Count == 0)
                {
                    return false;
                }

                for (int i = 0; i < _waypoints.Count; i++)
                {
                    if (_waypoints[i]?.Point)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    public class AIPatrolRoute : MonoBehaviour
    {
        [SerializeField]
        private List<Transform> _patrolPoints = new();
        [SerializeField]
        private AIPatrolRouteMode _routeMode = AIPatrolRouteMode.Loop;
        [SerializeField, Min(0f)]
        private float _arrivalDistance = 0.5f;
        [SerializeField, Range(0f, 1f)]
        private float _moveSpeedMultiplier = 0.5f;
        [SerializeField, Range(0f, 1f)]
        private float _waitRouteChance = 0.35f;
        [SerializeField]
        private List<AIPatrolDetourData> _detourRoutes = new();

        public bool TryGetPoint(int index, out Transform point)
        {
            point = null;
            if (_patrolPoints == null ||
                index < 0 ||
                index >= _patrolPoints.Count)
            {
                return false;
            }

            point = _patrolPoints[index];
            return point;
        }

        public IReadOnlyList<Transform> PatrolPoints => _patrolPoints;
        public AIPatrolRouteMode RouteMode => _routeMode;
        public float ArrivalDistance => _arrivalDistance;
        public float MoveSpeedMultiplier => _moveSpeedMultiplier;
        public float WaitRouteChance => _waitRouteChance;
        public IReadOnlyList<AIPatrolDetourData> DetourRoutes => _detourRoutes;
        public int PointCount => _patrolPoints?.Count ?? 0;

        public bool TrySelectDetour(out AIPatrolDetourData detour)
        {
            detour = null;
            if (UnityEngine.Random.value >= _waitRouteChance)
            {
                return false;
            }

            float totalWeight = 0f;
            int detourCount = _detourRoutes?.Count ?? 0;
            for (int i = 0; i < detourCount; i++)
            {
                if (_detourRoutes[i]?.IsValid == true)
                {
                    totalWeight += _detourRoutes[i].SelectionWeight;
                }
            }

            if (totalWeight > 0f)
            {
                float roll = UnityEngine.Random.Range(0f, totalWeight);
                for (int i = 0; i < _detourRoutes.Count; i++)
                {
                    AIPatrolDetourData candidate = _detourRoutes[i];
                    if (candidate?.IsValid != true)
                    {
                        continue;
                    }

                    roll -= candidate.SelectionWeight;
                    if (roll < 0f)
                    {
                        detour = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        public bool IsValid
        {
            get
            {
                if (_patrolPoints == null)
                {
                    return false;
                }

                for (int i = 0; i < _patrolPoints.Count; i++)
                {
                    if (_patrolPoints[i])
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
