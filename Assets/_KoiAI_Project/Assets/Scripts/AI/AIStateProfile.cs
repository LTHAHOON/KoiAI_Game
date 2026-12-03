using System;
using System.Collections.Generic;
using UnityEngine;
using static KoiAI.AI.AIFeature;

namespace KoiAI.AI
{
    public enum AIStateType
    {
        None,
        Idle,
        Patrol,
        Chase,
        Return,
        Dead
    }

    [Serializable]
    public class AIStateFeatureData
    {
        [SerializeField]
        private AIStateType _stateType;
        [SerializeField]
        private List<AIFeatureProperty> _featureProperties = new();

        public AIStateFeatureData()
        {
        }

        public AIStateFeatureData(AIStateType stateType, params AIFeatureProperty[] featureProperties)
        {
            _stateType = stateType;
            _featureProperties = new List<AIFeatureProperty>(featureProperties);
        }

        public AIStateType StateType => _stateType;
        public IReadOnlyList<AIFeatureProperty> FeatureProperties => _featureProperties;
    }

    [CreateAssetMenu(fileName = "new AIStateProfile", menuName = "KoiAI/AI/AIStateProfile")]
    public class AIStateProfile : ScriptableObject
    {
        [SerializeField, Min(0f)]
        private float _returnStartDistance = 1f;
        [SerializeField, Min(0f)]
        private float _returnArrivalDistance = 0.5f;

        [SerializeField]
        private List<AIStateFeatureData> _stateFeatures = new()
        {
            new AIStateFeatureData(AIStateType.Idle, AIFeatureProperty.Idle),
            new AIStateFeatureData(AIStateType.Patrol, AIFeatureProperty.Patrol),
            new AIStateFeatureData(AIStateType.Chase, AIFeatureProperty.Movement),
            new AIStateFeatureData(AIStateType.Return, AIFeatureProperty.Return),
            new AIStateFeatureData(AIStateType.Dead)
        };

        private void OnEnable()
        {
            if (_stateFeatures == null)
            {
                _stateFeatures = new List<AIStateFeatureData>();
            }
        }

        public float ReturnStartDistance => _returnStartDistance;
        public float ReturnArrivalDistance => _returnArrivalDistance;
        public IReadOnlyList<AIStateFeatureData> StateFeatures => _stateFeatures;
    }
}
