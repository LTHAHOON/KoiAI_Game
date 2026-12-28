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
        private Vector3 _installedDodgeDestination;
        private bool _hasDodgePath;
        private Vector3 _dodgeSteeringVelocity;
        private int _dodgeSteeringSteps;
        private Func<int?> _validateDodgeStep;
        private Action _retryDodgePath;
        private bool? _autoBrakingAfterDodge;
        private readonly RaycastHit[] _dodgeSweepHits = new RaycastHit[16];
        private float _nextRepathTime;

        private bool _isInitialized;
        private bool _usesCompanionPhysics;
        private bool _previousUseGravity;
        private float _previousLinearDamping;

        private bool IsAgentReady => _navMeshAgent && _navMeshAgent.isActiveAndEnabled && _navMeshAgent.isOnNavMesh;
        public bool UsesAgentRotation => _navMeshAgent != null && _navMeshAgent.enabled && _navMeshAgent.updateRotation;
        internal bool HasPendingDodgeRetry => _retryDodgePath != null && !_hasDodgePath;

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
            if (_hasDodgePath)
            {
                // Refresh the lock from this command's validation before consuming a step.
                int? steeringSteps = HasActiveDodgePath(_currentDestination) ? _validateDodgeStep?.Invoke() : null;
                if (steeringSteps.HasValue)
                    _dodgeSteeringSteps = steeringSteps.Value;
                else
                    StopDodgeMovement();
            }
            else if (_retryDodgePath != null)
            {
                // Rejection consumes its tick. A replacement is validated before installation
                // and may command this tick even if the NavMesh has not updated for rendering.
                _retryDodgePath.Invoke();
                if (_hasDodgePath && !HasActiveDodgePath(_currentDestination))
                    StopDodgeMovement();
            }

            if (!IsAgentReady || (!_hasDestination && !_usesCompanionPhysics))
            {
                return;
            }

            if (IsRigidPhysics && _rigidBody && !_rigidBody.isKinematic)
            {
                if (_hasDestination)
                {
                    _rigidBody.linearVelocity = GetBodyCommand(GetSteeringVelocity(), _maxMoveSpeed);
                    if (_dodgeSteeringSteps > 0)
                        _dodgeSteeringSteps--;
                }

                // A companion can be pushed by the player even when it has no path.
                _navMeshAgent.nextPosition = _rigidBody.position;
            }
        }

        private void OnDisable()
        {
            if (_retryDodgePath != null)
                StopMovement_Force();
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
            if (_retryDodgePath != null)
            {
                // Preserve the braking used to validate the active dodge route.
                _autoBrakingAfterDodge = autoBraking;
                return;
            }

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
            
            TrySetPath(path, destination, maxMoveSpeed);
        }

        //강제로 멈추기
        public void StopMovement_Force()
        {
            _retryDodgePath = null;
            StopDodgeMovement();
            if (_autoBrakingAfterDodge is bool autoBraking)
            {
                _autoBrakingAfterDodge = null;
                SetAutoBraking(autoBraking);
            }
        }

        internal void SetDodgeRetry(Action retry)
        {
            _retryDodgePath = retry;
        }

        internal void StopDodgeMovement()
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
            _hasDodgePath = false;
            _currentDestination = default;
            _installedDodgeDestination = default;
            _dodgeSteeringVelocity = default;
            _dodgeSteeringSteps = 0;
            _validateDodgeStep = null;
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

        internal int GetCompletePathCorners(Vector3 destination, out Vector3[] corners,
            out NavMeshPath path, bool useActiveDodgePath)
        {
            corners = _pathCornersBuffer;
            path = null;
            if (!IsAgentReady)
                return 0;

            if (useActiveDodgePath && HasActiveDodgePath(destination))
                path = _navMeshAgent.path;
            else if (!TryGetNavMeshPath(out path, destination))
                return 0;

            int count = path.GetCornersNonAlloc(corners);
            return count < corners.Length ? count : 0;
        }

        internal bool TrySamplePosition(Vector3 position, float radius, out Vector3 sampledPosition)
        {
            sampledPosition = default;
            if (!IsAgentReady)
                return false;

            NavMeshQueryFilter filter = new()
            {
                agentTypeID = _navMeshAgent.agentTypeID,
                areaMask = _navMeshAgent.areaMask
            };
            if (!NavMesh.SamplePosition(position, out NavMeshHit hit, radius, filter))
                return false;

            sampledPosition = hit.position;
            return true;
        }

        internal bool TryGetAgentFloor(out Vector3 floor)
        {
            floor = default;
            return IsAgentReady &&
                TrySamplePosition(_navMeshAgent.nextPosition - Vector3.up * _navMeshAgent.baseOffset, 1.25f, out floor);
        }

        internal bool HasActiveDodgePath(Vector3 destination)
        {
            return IsAgentReady && _hasDodgePath && _hasDestination && _currentDestination == destination &&
                _navMeshAgent.hasPath && !_navMeshAgent.pathPending && !_navMeshAgent.isStopped &&
                !_navMeshAgent.isPathStale && _navMeshAgent.pathStatus == NavMeshPathStatus.PathComplete &&
                _navMeshAgent.destination == _installedDodgeDestination;
        }

        internal bool TrySetDodgePath(NavMeshPath path, Vector3 destination, float speed,
            Vector3 steeringVelocity, int steeringSteps, Func<int?> validateStep)
        {
            if (!TrySetPath(path, destination, speed, dodge: true))
                return false;

            _dodgeSteeringVelocity = steeringVelocity;
            _dodgeSteeringSteps = steeringSteps;
            _validateDodgeStep = validateStep;
            return true;
        }

        private Vector3 GetSteeringVelocity()
        {
            return _dodgeSteeringSteps > 0 ? _dodgeSteeringVelocity : _navMeshAgent.desiredVelocity;
        }

        private Vector3 GetBodyCommand(Vector3 steering, float speed)
        {
            Vector3 velocity = Vector3.ClampMagnitude(steering, speed);
            velocity.y = CurrentMoveVelocity.y;
            return velocity;
        }

        private bool TrySetPath(NavMeshPath path, Vector3 destination, float speed, bool dodge = false)
        {
            if (path == null || !IsAgentReady)
                return false;

            if (!_navMeshAgent.SetPath(path))
            {
                if (dodge)
                    StopDodgeMovement();
                else
                    StopMovement_Force();
                return false;
            }

            if (!dodge)
                _retryDodgePath = null;
            _navMeshAgent.isStopped = false;
            _maxMoveSpeed = speed;
            _currentDestination = destination;
            _installedDodgeDestination = dodge ? _navMeshAgent.destination : default;
            _hasDodgePath = dodge;
            _dodgeSteeringVelocity = default;
            _dodgeSteeringSteps = 0;
            _validateDodgeStep = null;
            _nextRepathTime = Time.time + 0.15f;
            _navMeshAgent.speed = speed;
            _hasDestination = true;
            return true;
        }

        internal readonly struct DodgeMotion
        {
            internal readonly Vector3 Velocity;
            internal readonly float StepTime;
            private readonly float _gravityStep;
            private readonly float _damping;

            internal DodgeMotion(Vector3 velocity, Rigidbody body)
            {
                Velocity = velocity;
                StepTime = Time.fixedDeltaTime;
                _gravityStep = body && body.useGravity ? Physics.gravity.y * StepTime : 0f;
                _damping = body ? Mathf.Max(0f, 1f - body.linearDamping * StepTime) : 1f;
            }

            // Predict free motion. FixedUpdate keeps the actual vertical velocity after contacts.
            internal Vector3 GetStep(ref float verticalVelocity)
            {
                Vector3 velocity = Velocity;
                verticalVelocity = (verticalVelocity + _gravityStep) * _damping;
                velocity.y = verticalVelocity;
                velocity.x *= _damping;
                velocity.z *= _damping;
                return velocity * StepTime;
            }
        }

        internal DodgeMotion GetCandidateDodgeMotion(Vector3 steering, float speed)
        {
            return new DodgeMotion(GetBodyCommand(steering, speed), _rigidBody);
        }

        internal bool IsDodgeSteeringClear(Vector3 floor, DodgeMotion motion, int steps)
        {
            if (!_rigidBody || !_rigidBody.TryGetComponent(out CapsuleCollider capsule) ||
                !capsule.enabled || capsule.isTrigger || capsule.direction != 1)
                return false;

            Vector3 scale = capsule.transform.lossyScale;
            float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfSegment = Mathf.Max(0f, capsule.height * Mathf.Abs(scale.y) * 0.5f - radius);
            Vector3 center = _rigidBody.position + _rigidBody.rotation * Vector3.Scale(capsule.center, scale);
            Vector3 axis = _rigidBody.rotation * Vector3.up * halfSegment;
            NavMeshQueryFilter filter = new()
            {
                agentTypeID = _navMeshAgent.agentTypeID,
                areaMask = _navMeshAgent.areaMask
            };
            float walkableNormal = Mathf.Cos(NavMesh.GetSettingsByID(filter.agentTypeID).agentSlope * Mathf.Deg2Rad);
            float verticalVelocity = motion.Velocity.y;
            Vector3 offset = Vector3.zero;
            for (int step = 0; step < steps; step++)
            {
                Vector3 displacement = motion.GetStep(ref verticalVelocity);
                Vector3 next = offset + displacement;
                Vector3 horizontal = Vector3.ProjectOnPlane(displacement, Vector3.up);
                Vector3 stepFloor = floor + Vector3.ProjectOnPlane(offset, Vector3.up);
                if (horizontal.sqrMagnitude > 0f && NavMesh.Raycast(stepFloor, stepFloor + horizontal, out _, filter))
                    return false;

                float length = displacement.magnitude;
                if (length > 0.0001f)
                {
                    int count = Physics.CapsuleCastNonAlloc(center + offset - axis, center + offset + axis,
                        radius, displacement / length, _dodgeSweepHits, length,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore);
                    if (count == _dodgeSweepHits.Length)
                        return false;
                    for (int i = 0; i < count; i++)
                    {
                        RaycastHit hit = _dodgeSweepHits[i];
                        Collider other = hit.collider;
                        Rigidbody otherBody = other.attachedRigidbody;
                        if (otherBody == _rigidBody ||
                            Physics.GetIgnoreLayerCollision(capsule.gameObject.layer, other.gameObject.layer) ||
                            Physics.GetIgnoreCollision(capsule, other))
                            continue;

                        // The solver handles walkable support. The NavMesh ray checks walkable boundaries.
                        if (hit.normal.y < walkableNormal || (otherBody && !otherBody.isKinematic))
                            return false;
                    }
                }
                offset = next;
            }
            return true;
        }

        internal void GetDodgeMotion(Vector3 destination, bool activeRoute, out DodgeMotion motion,
            out int steeringSteps, out float acceleration, out float stoppingDistance, out bool autoBraking)
        {
            motion = GetCandidateDodgeMotion(Vector3.zero, 0f);
            steeringSteps = 0;
            acceleration = 0f;
            stoppingDistance = 0f;
            autoBraking = false;
            if (!IsAgentReady)
                return;

            acceleration = _navMeshAgent.acceleration;
            stoppingDistance = _navMeshAgent.stoppingDistance;
            autoBraking = _navMeshAgent.autoBraking;
            if (!activeRoute || !HasActiveDodgePath(destination))
                return;

            steeringSteps = _dodgeSteeringSteps;
            motion = GetCandidateDodgeMotion(GetSteeringVelocity(), _maxMoveSpeed);
        }

        internal bool TryMoveWithinHorizontalRadius(Vector3 destination, float speed, Vector3 center, float radius)
        {
            if (!TryGetNavMeshPath(out NavMeshPath path, destination) ||
                !IsPathWithinHorizontalRadius(path, center, radius))
                return false;

            return TrySetPath(path, destination, speed);
        }

        internal bool IsPathWithinHorizontalRadius(Vector3 destination, Vector3 center, float radius)
        {
            return TryGetNavMeshPath(out NavMeshPath path, destination) &&
                IsPathWithinHorizontalRadius(path, center, radius);
        }

        private bool IsPathWithinHorizontalRadius(NavMeshPath path, Vector3 center, float radius)
        {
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

        internal bool TrySetCompanionAttackPath(NavMeshPath path, Vector3 destination, float speed)
        {
            if (path == null || path.status != NavMeshPathStatus.PathComplete || !IsAgentReady)
                return false;

            if (_hasDestination && !_hasDodgePath && _currentDestination == destination &&
                _navMeshAgent.hasPath && !_navMeshAgent.pathPending && !_navMeshAgent.isStopped &&
                !_navMeshAgent.isPathStale && _navMeshAgent.pathStatus == NavMeshPathStatus.PathComplete &&
                Mathf.Approximately(_maxMoveSpeed, speed))
                return true;

            return TrySetPath(path, destination, speed);
        }

        internal bool TryGetNavMeshPath(out NavMeshPath path, Vector3 destination, bool allowPartialPath = false)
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
                if (_retryDodgePath != null)
                    StopMovement_Force();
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
