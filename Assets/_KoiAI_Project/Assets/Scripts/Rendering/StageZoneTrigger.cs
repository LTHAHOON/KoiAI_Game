using System;
using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.Rendering
{
    using KoiAI.Core;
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
        [SerializeField]
        private List<GameObject> _prebakedDetectables = new();

        private bool _hasTriggeredQuest;
        private bool _pendingQuestTriggerAfterCutScene;

        public event Action<int> PlayerEntered;
        public int StageIndex => _stageIndex;
        public QuestData StageQuest => _stageQuest;
        public IReadOnlyList<GameObject> PrebakedDetectables => _prebakedDetectables;

        private void OnEnable()
        {
            DetectMaskRendererFeature.RegisterStageZone(this);
        }

        private void OnDisable()
        {
            DetectMaskRendererFeature.UnregisterStageZone(this);
            UnsubscribeCutSceneEnded();
        }

        private void OnDestroy()
        {
            UnsubscribeCutSceneEnded();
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

            TriggerStageQuestOrDefer();

            PlayerEntered?.Invoke(_stageIndex);
        }

        public void TriggerStageQuestIfReady()
        {
            if (_hasTriggeredQuest || QuestSystem.Instance == null)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.IsCutScenePlaying)
            {
                DeferTriggerUntilCutSceneEnded();
                return;
            }

            _hasTriggeredQuest = true;
            _pendingQuestTriggerAfterCutScene = false;
            UnsubscribeCutSceneEnded();

            if (_stageQuest != null)
            {
                QuestSystem.Instance.EnsureQuestAccepted(_stageQuest);
            }
            else
            {
                QuestSystem.Instance.CompleteStageWithoutQuest(_stageIndex);
            }
        }

        private void TriggerStageQuestOrDefer()
        {
            if (_hasTriggeredQuest)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.IsCutScenePlaying)
            {
                DeferTriggerUntilCutSceneEnded();
                return;
            }

            TriggerStageQuestIfReady();
        }

        private void DeferTriggerUntilCutSceneEnded()
        {
            if (_pendingQuestTriggerAfterCutScene || GameManager.Instance == null)
            {
                return;
            }

            _pendingQuestTriggerAfterCutScene = true;
            GameManager.Instance.OnCutSceneEnded -= OnCutSceneEnded;
            GameManager.Instance.OnCutSceneEnded += OnCutSceneEnded;
        }

        private void OnCutSceneEnded()
        {
            UnsubscribeCutSceneEnded();
            if (_pendingQuestTriggerAfterCutScene)
            {
                _pendingQuestTriggerAfterCutScene = false;
                TriggerStageQuestIfReady();
            }
        }

        private void UnsubscribeCutSceneEnded()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnCutSceneEnded -= OnCutSceneEnded;
            }
        }
    }
}
