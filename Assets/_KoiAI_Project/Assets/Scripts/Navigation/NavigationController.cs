using R3;
using System;
using UnityEngine;
using UnityEngine.AI;

namespace KoiAI.Nav
{

    public class NavigationController : MonoBehaviour
    {
        private const float CompanionLinearDampingLimit = 0.5f;

        [SerializeField] 
        private NavMeshAgent _navMeshAgent;
        [SerializeField] 
        private NavigationData _navigationData;

        private float _maxMoveSpeed = 0f;
        private NavMeshPath _navMeshPath;
        private readonly Vector3[] _pathCornersBuffer = new Vector3[64];
        private Rigidbody _rigidBody;
        private bool _hasDestination;
        private Vector3 _currentDestination;
        private float _nextRepathTime;

        private bool _isInitialized;
        private bool _usesCompanionPhysics;
        private bool _previousUseGravity;
        private float _previousLinearDamping;

        private bool IsAgentReady => _navMeshAgent && _navMeshAgent.isActiveAndEnabled && _navMeshAgent.isOnNavMesh;
        public bool UsesAgentRotation => _navMeshAgent != null && _navMeshAgent.enabled && _navMeshAgent.updateRotation;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Start()
        {
            EnsureInitialized();
        }

        private void FixedUpdate()
        {
            if (!IsAgentReady || (!_hasDestination && !_usesCompanionPhysics))
            {
                return;
            }

            if (IsRigidPhysics && _rigidBody && !_rigidBody.isKinematic)
            {
                if (_hasDestination)
                {
                    Vector3 targetVelocity = Vector3.ClampMagnitude(_navMeshAgent.desiredVelocity, _maxMoveSpeed);
                    targetVelocity.y = _rigidBody.linearVelocity.y;
                    _rigidBody.linearVelocity = targetVelocity;
                }

                // A companion can be pushed by the player even when it has no path.
                _navMeshAgent.nextPosition = _rigidBody.position;
            }
        }

        public void EnsureInitialized()
        {
            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;
            Initialize();
        }

        private void Initialize()
        {
            if (!_navMeshAgent || !_navigationData)
            {
                return;
            }

            _navMeshPath = new();
            _navMeshAgent.agentTypeID = _navigationData.GetAgentTypeID();
            _navMeshAgent.avoidancePriority = _navigationData.AvoidancePriority;
            _navMeshAgent.speed = _navigationData.MoveSpeed;
            _navMeshAgent.angularSpeed = _navigationData.AngularSpeed;
            _navMeshAgent.acceleration = _navigationData.Acceleration;
            _navMeshAgent.stoppingDistance = _navigationData.StoppingDistance;

            switch (_navigationData.AgentPhyscisType)
            {
                case AgentPhysicsType.AgentPhysicsUpdate:
                    _navMeshAgent.updatePosition = true;
                    _navMeshAgent.updateRotation = true;
                    if (TryGetComponent(out _rigidBody))
                    {
                        if (!_rigidBody.isKinematic)
                        {
                            _rigidBody.linearVelocity = Vector3.zero;
                            _rigidBody.angularVelocity = Vector3.zero;
                        }
                        _rigidBody.useGravity = false;
                        _rigidBody.isKinematic = true;
                    }
                    break;

                case AgentPhysicsType.RigidPhysicsUpdate:
                    _navMeshAgent.updatePosition = false;
                    _navMeshAgent.updateRotation = false;
                    TryGetComponent(out _rigidBody);
                    break;
            }
        }

        public void SetAutoBraking(bool autoBraking)
        {
            EnsureInitialized();
            if (_navMeshAgent)
            {
                _navMeshAgent.autoBraking = autoBraking;
            }
        }

        public void MoveToDest(Vector3 destination, float maxMoveSpeed, bool allowPartialPath = false)
        {
            EnsureInitialized();
            if (!IsAgentReady)
            {
                return;
            }

            if (_hasDestination && _navMeshAgent.hasPath)
            {
                float sqrMoved = (_currentDestination - destination).sqrMagnitude;
                float sqrThreshold = _navMeshAgent.remainingDistance <= 2.5f ? 0.25f : 2.25f;
                if ((sqrMoved <= sqrThreshold || Time.time < _nextRepathTime) &&
                    Mathf.Approximately(_maxMoveSpeed, maxMoveSpeed))
                {
                    return;
                }
            }

            if (!TryGetNavMeshPath(out NavMeshPath path, destination, allowPartialPath))
            {
                NavMeshQueryFilter filter = new()
                {
                    agentTypeID = _navMeshAgent.agentTypeID,
                    areaMask = _navMeshAgent.areaMask
                };
                if (!NavMesh.SamplePosition(destination, out NavMeshHit navMeshHit, 10f, filter)
                    || !TryGetNavMeshPath(out path, navMeshHit.position, allowPartialPath))
                {
                    StopMovement_Force();
                    return;
                }
            }
            
            if (!_navMeshAgent.SetPath(path))
            {
                StopMovement_Force();
                return;
            }
            _maxMoveSpeed = maxMoveSpeed;
            _currentDestination = destination;
            _nextRepathTime = Time.time + 0.15f;
            _navMeshAgent.speed = maxMoveSpeed;
            _hasDestination = true;
        }

        //강제로 멈추기
        public void StopMovement_Force()
        {
            if (IsAgentReady)
            {
                _navMeshAgent.ResetPath();
            }

            if (_navigationData && _navigationData.AgentPhyscisType == AgentPhysicsType.RigidPhysicsUpdate && _rigidBody && !_rigidBody.isKinematic)
            {
                _rigidBody.linearVelocity = new Vector3(0f, _rigidBody.linearVelocity.y, 0f);
            }

            _maxMoveSpeed = 0f;
            _hasDestination = false;
            _nextRepathTime = 0f;
        }

        public bool IsAgentArrived()
        {
            if (!IsAgentReady)
            {
                return true;
            }

            if (_navMeshAgent.pathPending)
            {
                return false;
            }

            if (_navMeshAgent.hasPath && _navMeshAgent.remainingDistance > _navMeshAgent.stoppingDistance)
            {
                return false;
            }

            return true;
        }

        public bool TryGetPathDistance(Vector3 destination, out float distance)
        {
            distance = 0f;

            if (!IsAgentReady)
            {
                return false;
            }

            if (!TryGetNavMeshPath(out NavMeshPath path, destination))
            {
                return false;
            }

            int cornerCount = path.GetCornersNonAlloc(_pathCornersBuffer);

            for (int i = 1; i < cornerCount; i++)
            {
                distance += Vector3.Distance(_pathCornersBuffer[i - 1], _pathCornersBuffer[i]);
            }

            return true;
        }

        internal bool IsPathWithinHorizontalRadius(Vector3 destination, Vector3 center, float radius)
        {
            if (!TryGetNavMeshPath(out NavMeshPath path, destination))
                return false;

            int cornerCount = path.GetCornersNonAlloc(_pathCornersBuffer);
            if (cornerCount == 0 || cornerCount == _pathCornersBuffer.Length)
                return false;

            float radiusSquared = radius * radius;
            for (int i = 0; i < cornerCount; i++)
            {
                Vector3 offset = _pathCornersBuffer[i] - center;
                offset.y = 0f;
                if (offset.sqrMagnitude > radiusSquared)
                    return false;
            }

            return true;
        }

        private bool TryGetNavMeshPath(out NavMeshPath path, Vector3 destination, bool allowPartialPath = false)
        {
            path = default;
            if (_navMeshPath == null || !IsAgentReady)
            {
                return false;
            }

            if (_navMeshAgent.CalculatePath(destination, _navMeshPath))
            {
                if (_navMeshPath.status == NavMeshPathStatus.PathInvalid)
                {
                    return false;
                }

                if (_navMeshPath.status == NavMeshPathStatus.PathPartial &&
                    (!allowPartialPath || _navMeshPath.corners.Length < 2))
                {
                    return false;
                }

                path = _navMeshPath;
                return true;
            }
            return false;
        }

        public bool IsRigidPhysics =>
            _navigationData != null && _navigationData.AgentPhyscisType == AgentPhysicsType.RigidPhysicsUpdate;

        internal void SetCompanionPhysics(bool enabled)
        {
            if (_usesCompanionPhysics == enabled)
                return;

            EnsureInitialized();
            if (!IsRigidPhysics || !_rigidBody)
                return;

            if (enabled)
            {
                _previousUseGravity = _rigidBody.useGravity;
                _previousLinearDamping = _rigidBody.linearDamping;
                _rigidBody.useGravity = true;
                // Player damping limits downward speed enough that a running companion leaves the ramp.
                _rigidBody.linearDamping = Mathf.Min(_previousLinearDamping, CompanionLinearDampingLimit);
            }
            else
            {
                _rigidBody.useGravity = _previousUseGravity;
                _rigidBody.linearDamping = _previousLinearDamping;
            }

            _usesCompanionPhysics = enabled;
        }

        public void EnsureOnNavMesh(float sampleRadius = 5f)
        {
            EnsureInitialized();
            if (!_navMeshAgent || !_navMeshAgent.enabled || _navMeshAgent.isOnNavMesh)
            {
                return;
            }

            NavMeshQueryFilter filter = new()
            {
                agentTypeID = _navMeshAgent.agentTypeID,
                areaMask = NavMesh.AllAreas
            };
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, sampleRadius, filter))
            {
                Vector3 warpPosition = hit.position;
                warpPosition.y += _navMeshAgent.baseOffset;
                _navMeshAgent.Warp(warpPosition);
            }
        }
        public Vector3 CurrentMoveVelocity =>
            _navigationData && _navigationData.AgentPhyscisType == AgentPhysicsType.RigidPhysicsUpdate && _rigidBody
                ? _rigidBody.linearVelocity
                : (_navMeshAgent ? _navMeshAgent.velocity : Vector3.zero);
        public float CurrentXMove => CurrentMoveVelocity.x;
        public float CurrentZMove => CurrentMoveVelocity.z;
        public float CurrentMoveSpeed => CurrentMoveVelocity.magnitude;
        public Rigidbody Rigidbody=> _rigidBody;
    }
}
