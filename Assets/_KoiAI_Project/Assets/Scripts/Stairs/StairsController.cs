using System;
using R3;
using UnityEngine;

namespace KoiAI.Interact
{
    using DG.Tweening;
    using KoiAI.Quest;

    public class StairsController : BaseInteractable<QuestData>
    {
        [SerializeField]
        private int _stageIndex = 0;
        [SerializeField]
        private float _openDuration = 5f;
        [SerializeField]
        private Ease _openEaseType = Ease.Linear;
        [SerializeField]
        private Vector3 _targetRotation;

        private IDisposable _disposableInteract;
        private bool _isOpened;
        
        private void Awake()
        {
            QuestEvents.OnQuestAccpeted += SubscribeOpen;
            QuestEvents.OnQuestCleared += OnQuestCleared;
            QuestEvents.OnStageCleared += OnStageCleared;
        }

        private void Start()
        {
            if (QuestSystem.Instance != null && QuestSystem.Instance.IsStageCleared(_stageIndex))
            {
                Open();
            }
        }

        private void OnDestroy()
        {
            QuestEvents.OnQuestAccpeted -= SubscribeOpen;
            QuestEvents.OnQuestCleared -= OnQuestCleared;
            QuestEvents.OnStageCleared -= OnStageCleared;
            _disposableInteract?.Dispose();
        }

        public void SubscribeOpen(QuestData questData)
        {
            if (questData == null || questData.QuestIndex != _stageIndex || _isOpened)
            {
                return;
            }
            _disposableInteract?.Dispose();
            _disposableInteract = OnInteract.Subscribe(_ =>
            {
                //열기
                Open();
                _disposableInteract?.Dispose();
            });
            QuestEvents.OnQuestAccpeted -= SubscribeOpen;
        }

        private void OnQuestCleared(QuestData questData)
        {
            if (questData == null || questData.QuestIndex != _stageIndex)
            {
                return;
            }

            QuestEvents.OnQuestCleared -= OnQuestCleared;
            if (_disposableInteract != null)
            {
                Interact(questData);
            }
            else
            {
                Open();
            }
        }

        private void OnStageCleared(int stageIndex)
        {
            if (stageIndex != _stageIndex)
            {
                return;
            }

            QuestEvents.OnStageCleared -= OnStageCleared;
            Open();
        }
        
        public void Open()
        {
            if (_isOpened)
            {
                return;
            }

            _isOpened = true;
            QuestEvents.OnQuestAccpeted -= SubscribeOpen;
            QuestEvents.OnQuestCleared -= OnQuestCleared;
            QuestEvents.OnStageCleared -= OnStageCleared;
            _disposableInteract?.Dispose();
            transform.DOLocalRotate(_targetRotation, _openDuration)
                .SetEase(_openEaseType)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }
    }
}
