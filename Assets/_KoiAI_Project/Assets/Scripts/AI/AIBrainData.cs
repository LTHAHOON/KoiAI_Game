using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.AI
{
    [CreateAssetMenu(fileName = "new AIBrainData", menuName = "KoiAI/AI/AIBrainData")]
    public class AIBrainData : ScriptableObject
    {
        [SerializeField]
        private List<AIFeatureTransition> _aiFeatureTransitions;

        [SerializeField]
        private AIStateProfile _aiStateProfile;

        public IReadOnlyList<AIFeatureTransition> FeatureTransitions =>
            _aiFeatureTransitions ?? new List<AIFeatureTransition>();
        public AIStateProfile AIStateProfile => _aiStateProfile;
    }
}
