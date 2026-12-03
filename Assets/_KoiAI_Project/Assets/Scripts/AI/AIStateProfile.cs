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
        [SerializeField]
        [Tooltip("이 상태에서 허용하되 AIBrainData의 Enable/Disable 조건으로 제어할 Feature 목록입니다.")]
        private List<AIFeatureProperty> _transitionControlledFeatureProperties = new();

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
        public IReadOnlyList<AIFeatureProperty> TransitionControlledFeatureProperties =>
            _transitionControlledFeatureProperties;
    }

    [CreateAssetMenu(fileName = "new AIStateProfile", menuName = "KoiAI/AI/AIStateProfile")]
    public class AIStateProfile : ScriptableObject
    {
        [SerializeField, Min(0f)]
        private float _returnStartDistance = 1f;
        [SerializeField, Min(0f)]
        private float _returnArrivalDistance = 0.5f;

        [SerializeField]
        [Tooltip("각 상태에서 StateProfile이 직접 활성/비활성할 Feature 목록입니다. 여기 등록된 Feature는 AIBrainData의 조건 전이보다 우선합니다.")]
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
