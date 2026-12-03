using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.AI
{
    public enum AIPatrolRouteMode
    {
        Loop,
        PingPong
    }

    public class AIPatrolRoute : MonoBehaviour
    {
        [SerializeField]
        private List<Transform> _patrolPoints = new();
        [SerializeField]
        private AIPatrolRouteMode _routeMode = AIPatrolRouteMode.Loop;
        [SerializeField, Min(0f)]
        private float _arrivalDistance = 0.5f;
        [SerializeField, Min(0f)]
        private float _waitTime = 1f;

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
        public float WaitTime => _waitTime;
        public int PointCount => _patrolPoints?.Count ?? 0;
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
