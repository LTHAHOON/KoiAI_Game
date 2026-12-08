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
        
        private void Awake()
        {
            QuestEvents.OnQuestAccpeted += SubscribeOpen;
        }

        private void OnDestroy()
        {
            QuestEvents.OnQuestAccpeted -= SubscribeOpen;
            QuestEvents.OnQuestCleared -= OnQuestCleared;
            _disposableInteract?.Dispose();
        }

        public void SubscribeOpen(QuestData questData)
        {
            if (questData == null || questData.QuestIndex != _stageIndex)
            {
                return;
            }
            _disposableInteract = OnInteract.Subscribe(questData =>
            {
                //열기
                Open();
                _disposableInteract.Dispose();
            });
            QuestEvents.OnQuestAccpeted -= SubscribeOpen;
            QuestEvents.OnQuestCleared += OnQuestCleared;
        }

        private void OnQuestCleared(QuestData questData)
        {
            if (questData == null || questData.QuestIndex != _stageIndex)
            {
                return;
            }

            QuestEvents.OnQuestCleared -= OnQuestCleared;
            Interact(questData);
        }
        
        public void Open()
        {
            transform.DOLocalRotate(_targetRotation, _openDuration).SetEase(_openEaseType);
        }
    }
}
