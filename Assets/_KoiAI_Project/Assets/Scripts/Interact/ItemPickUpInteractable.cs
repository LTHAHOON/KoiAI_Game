using System;
using R3;
using UnityEngine;
using NaughtyAttributes;

namespace KoiAI.Interact
{
    using KoiAI.Audio;
    using KoiAI.Core;
    using KoiAI.Item;

    [RequireComponent(typeof(EntityIdentity))]
    public class ItemPickUpInteractable : BaseInteractable<ItemPickUpEvent>
    {
        [SerializeField]
        private ItemPickUpConditionBinder _itemPickUpConditionBinder;
        [SerializeField]
        [BoxGroup("오직 데이터만 필요")]
        private ItemPickUpCondition _itemPickUpConditionData;
        [SerializeField]
        private AudioSFXTarget _mainSFXTarget;

        private EntityIdentity _myIdentity;
        private bool _lastInteractionAccepted;

        public override void Interact(ItemPickUpEvent dataEvent)
        {
            _lastInteractionAccepted = false;
            if (EndingSequenceController.IsGameplayInteractionSuppressed)
            {
                return;
            }

            base.Interact(dataEvent);
            if (!_lastInteractionAccepted)
            {
                return;
            }

            if (AudioManager.Instance != null && _mainSFXTarget != null && dataEvent.ItemAudioData != null)
            {
                AudioManager.Instance.PlaySFX(_mainSFXTarget, dataEvent.ItemAudioData, transform.position);
            }
            GameplayEvents.OnCollected?.Invoke(new(_myIdentity, dataEvent.ItemIdentity, 1));
        }

        public bool TryInteract(ItemPickUpEvent dataEvent)
        {
            Interact(dataEvent);
            return _lastInteractionAccepted;
        }

        public void SetInteractionResult(bool accepted)
        {
            _lastInteractionAccepted = accepted;
        }

        private void Awake()
        {
            _myIdentity = GetComponent<EntityIdentity>();
            _itemPickUpConditionData ??= new ItemPickUpCondition();
        }

        public void ConfigureRuntime(ItemPickUpConditionBinder binder, AudioSFXTarget sfxTarget)
        {
            if (binder != null)
            {
                _itemPickUpConditionBinder = binder;
            }
            if (sfxTarget != null)
            {
                _mainSFXTarget = sfxTarget;
            }
            _itemPickUpConditionData ??= new ItemPickUpCondition();
        }

        public AudioSFXTarget MainSFXTarget => _mainSFXTarget;
        public ItemPickUpCondition GetItemPickUpConditionData() => _itemPickUpConditionData ??= new ItemPickUpCondition();
        public ItemPickUpConditionBinder GetItemPickUpConditionBinder() => _itemPickUpConditionBinder;
    }
}
