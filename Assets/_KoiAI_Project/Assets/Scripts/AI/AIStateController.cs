using System.Collections.Generic;
using UnityEngine;
using static KoiAI.AI.AIFeature;

namespace KoiAI.AI
{
    public sealed class AIStateController
    {
        private readonly AIBrain _brain;
        private readonly AIStateProfile _profile;
        private readonly Dictionary<AIStateType, HashSet<AIFeatureProperty>> _stateFeatures = new();
        private readonly Dictionary<AIStateType, HashSet<AIFeatureProperty>> _stateTransitionFeatures = new();
        private readonly HashSet<AIFeatureProperty> _managedFeatures = new();
        private readonly HashSet<AIFeatureProperty> _transitionControlledFeatures = new();

        public AIStateController(AIBrain brain, AIStateProfile profile)
        {
            _brain = brain;
            _profile = profile;

            if (_profile == null)
            {
                return;
            }

            if (_profile.StateFeatures == null)
            {
                return;
            }

            foreach (AIStateFeatureData stateData in _profile.StateFeatures)
            {
                if (stateData == null)
                {
                    continue;
                }

                if (!_stateFeatures.TryGetValue(stateData.StateType, out HashSet<AIFeatureProperty> features))
                {
                    features = new HashSet<AIFeatureProperty>();
                    _stateFeatures.Add(stateData.StateType, features);
                }

                if (stateData.FeatureProperties != null)
                {
                    foreach (AIFeatureProperty featureProperty in stateData.FeatureProperties)
                    {
                        if (featureProperty == AIFeatureProperty.None)
                        {
                            continue;
                        }

                        features.Add(featureProperty);
                        _managedFeatures.Add(featureProperty);
                    }
                }

                if (!_stateTransitionFeatures.TryGetValue(
                        stateData.StateType,
                        out HashSet<AIFeatureProperty> transitionFeatures))
                {
                    transitionFeatures = new HashSet<AIFeatureProperty>();
                    _stateTransitionFeatures.Add(
                        stateData.StateType,
                        transitionFeatures);
                }

                if (stateData.TransitionControlledFeatureProperties != null)
                {
                    foreach (AIFeatureProperty featureProperty in
                             stateData.TransitionControlledFeatureProperties)
                    {
                        if (featureProperty == AIFeatureProperty.None ||
                            features.Contains(featureProperty))
                        {
                            continue;
                        }

                        transitionFeatures.Add(featureProperty);
                        _transitionControlledFeatures.Add(featureProperty);
                    }
                }
            }
        }

        public bool TryUpdateState()
        {
            if (_profile == null || !_brain)
            {
                return false;
            }

            AIStateType nextState = ResolveState();
            if (CurrentState == nextState)
            {
                return false;
            }

            CurrentState = nextState;
            StateGeneration++;
            return true;
        }

        public bool IsManagedFeature(AIFeatureProperty featureProperty)
        {
            return _managedFeatures.Contains(featureProperty);
        }

        public bool IsFeatureDesired(AIFeatureProperty featureProperty)
        {
            return _stateFeatures.TryGetValue(CurrentState, out HashSet<AIFeatureProperty> features) &&
                   features.Contains(featureProperty);
        }

        public bool IsTransitionControlledFeature(AIFeatureProperty featureProperty)
        {
            return _transitionControlledFeatures.Contains(featureProperty);
        }

        public bool IsTransitionFeatureAllowed(AIFeatureProperty featureProperty)
        {
            return _stateTransitionFeatures.TryGetValue(
                       CurrentState,
                       out HashSet<AIFeatureProperty> features) &&
                   features.Contains(featureProperty);
        }

        private AIStateType ResolveState()
        {
            if (_brain.IsDead)
            {
                return AIStateType.Dead;
            }

            bool followsLeader = _brain.IsCompanion && _brain.FollowTarget;
            bool hasTarget = _brain.TargetContext.HasTarget;
            bool canReturn = followsLeader ||
                (!hasTarget && (CurrentState == AIStateType.Return ||
                                CurrentState == AIStateType.Chase ||
                                _brain.IsCompanion));

            if (canReturn)
            {
                float originDistance = GetOriginDistance();
                float returnThreshold = CurrentState == AIStateType.Return
                    ? _profile.ReturnArrivalDistance
                    : _profile.ReturnStartDistance;

                if (originDistance > returnThreshold ||
                    (CurrentState == AIStateType.Return && WillFollowTargetCoastBeyond(returnThreshold)))
                {
                    return AIStateType.Return;
                }
            }

            // Sight can detect enemies on a floor the companion cannot reach.
            if (hasTarget && (!followsLeader ||
                (_brain.AgentController &&
                 _brain.AgentController.TryGetPathDistance(_brain.TargetContext.Target.position, out _))))
            {
                return AIStateType.Chase;
            }

            if (_brain.PatrolRoute && _brain.PatrolRoute.IsValid)
            {
                return AIStateType.Patrol;
            }

            return AIStateType.Idle;
        }

        private bool WillFollowTargetCoastBeyond(float arrivalDistance)
        {
            if (!_brain.IsCompanion || !_brain.FollowTarget ||
                !_brain.FollowTarget.TryGetComponent(out KoiAI.Player.PlayerMovement movement))
            {
                return false;
            }

            // Keep following until the leader's coast after input release stays inside arrival range.
            float maxCoastDistance = Mathf.Max(0f, _profile.ReturnStartDistance - arrivalDistance);
            Vector3 offset = _brain.OriginPosition - _brain.transform.position;
            offset.y = 0f;
            offset += movement.EstimateGroundedCoastDisplacement(maxCoastDistance);
            return offset.sqrMagnitude > arrivalDistance * arrivalDistance;
        }

        private float GetOriginDistance()
        {
            Vector3 origin = _brain.OriginPosition;
            float pathDistance = 0f;
            bool hasPath = _brain.AgentController &&
                _brain.AgentController.TryGetPathDistance(origin, out pathDistance);
            if (hasPath && !_brain.IsCompanion)
            {
                return pathDistance;
            }

            Vector3 offset = origin - _brain.transform.position;
            offset.y = 0f;
            float horizontalDistance = offset.magnitude;

            // Projecting the leader onto the NavMesh can shorten the path at a doorway.
            return hasPath ? Mathf.Max(pathDistance, horizontalDistance) : horizontalDistance;
        }

        public AIStateType CurrentState { get; private set; } = AIStateType.None;
        public long StateGeneration { get; private set; }
        public IEnumerable<AIFeatureProperty> ManagedFeatures => _managedFeatures;
        public IEnumerable<AIFeatureProperty> TransitionControlledFeatures =>
            _transitionControlledFeatures;
    }
}
