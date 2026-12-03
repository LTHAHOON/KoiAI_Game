using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.AI
{
    [CreateAssetMenu(fileName = "new AIBrainData", menuName = "KoiAI/AI/AIBrainData")]
    public class AIBrainData : ScriptableObject
    {
        [SerializeField]
        [Tooltip("StateProfile에서 관리하지 않는 Feature의 조건부 Enable/Disable 규칙입니다.")]
        private List<AIFeatureTransition> _aiFeatureTransitions;

        [SerializeField]
        [Tooltip("상태를 선택하고 각 상태에서 활성화할 Feature 목록을 관리합니다.")]
        private AIStateProfile _aiStateProfile;

        public IReadOnlyList<AIFeatureTransition> FeatureTransitions =>
            _aiFeatureTransitions ?? new List<AIFeatureTransition>();
        public AIStateProfile AIStateProfile => _aiStateProfile;
    }
}
