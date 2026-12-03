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
        private readonly HashSet<AIFeatureProperty> _managedFeatures = new();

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

                if (stateData.FeatureProperties == null)
                {
                    continue;
                }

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

        private AIStateType ResolveState()
        {
            if (_brain.IsDead)
            {
                return AIStateType.Dead;
            }

            float originDistance = GetOriginDistance();
            float returnThreshold = CurrentState == AIStateType.Return
                ? _profile.ReturnArrivalDistance
                : _profile.ReturnStartDistance;
            bool isReturning = !_brain.TargetContext.HasTarget &&
                               originDistance > returnThreshold;

            if (isReturning)
            {
                return AIStateType.Return;
            }

            if (_brain.TargetContext.HasTarget)
            {
                return AIStateType.Chase;
            }

            if (_brain.PatrolRoute && _brain.PatrolRoute.IsValid)
            {
                return AIStateType.Patrol;
            }

            return AIStateType.Idle;
        }

        private float GetOriginDistance()
        {
            if (_brain.AgentController &&
                _brain.AgentController.TryGetPathDistance(_brain.OriginPosition, out float pathDistance))
            {
                return pathDistance;
            }

            Vector3 origin = _brain.OriginPosition;
            Vector3 position = _brain.transform.position;
            origin.y = 0f;
            position.y = 0f;
            return Vector3.Distance(origin, position);
        }

        public AIStateType CurrentState { get; private set; } = AIStateType.None;
        public long StateGeneration { get; private set; }
        public IEnumerable<AIFeatureProperty> ManagedFeatures => _managedFeatures;
    }
}
