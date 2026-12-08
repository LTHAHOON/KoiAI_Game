using System;
using UnityEngine;

namespace KoiAI.Rendering
{
    using KoiAI.Quest;
    using KoiAI.Utilities;

    [RequireComponent(typeof(Collider))]
    public class StageZoneTrigger : MonoBehaviour
    {
        [SerializeField]
        private int _stageIndex = 1;
        [SerializeField]
        private bool _setOnStart;
        [SerializeField]
        private QuestData _stageQuest;

        private bool _hasTriggeredQuest;

        public event Action<int> PlayerEntered;
        public int StageIndex => _stageIndex;

        private void OnEnable()
        {
            DetectMaskRendererFeature.RegisterStageZone(this);
        }

        private void OnDisable()
        {
            DetectMaskRendererFeature.UnregisterStageZone(this);
        }

        private void Start()
        {
            if (_setOnStart)
            {
                DetectMaskRendererFeature.SetActiveStageIndex(_stageIndex);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag(GameTags.Player))
            {
                return;
            }

            if (DetectMaskRendererFeature.ActiveStageIndex != _stageIndex)
            {
                DetectMaskRendererFeature.SetActiveStageIndex(_stageIndex);
            }

            if (!_hasTriggeredQuest && _stageQuest != null && QuestSystem.Instance != null)
            {
                _hasTriggeredQuest = true;
                QuestSystem.Instance.EnsureQuestAccepted(_stageQuest);
            }

            PlayerEntered?.Invoke(_stageIndex);
        }
    }
}
