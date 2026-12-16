using System;
using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.Interact
{
    using KoiAI.Audio;
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Item;
    using KoiAI.Player;
    using KoiAI.Rendering;
    using KoiAI.UI;
    using UnityEngine.InputSystem;

    [Serializable]
    public enum CrateKeyType
    {
        None,
        CrateKey_01
    }


    public struct CrateInteractContext
    {
        public CrateKeyType KeyType { get; set; }
    }

    public class CrateInteractable : BaseInteractable<CrateInteractContext>, IPlayerInteractable, IInteractPromptProvider
    {
        [SerializeField]
        private bool _onlyOpen = true;
        [SerializeField]
        private string _isOpenedParam;
        [SerializeField]
        private Animator _crateAnimator;
        [SerializeField]
        private CrateKeyType _keyType;
        [SerializeField]
        private List<ItemData> _dropItems = new();
        [SerializeField]
        private AudioSFXTarget _audioSFXTarget;
        [SerializeField]
        private AudioData _openAudioData;
        [SerializeField]
        private AudioData _closeAudioData;
        [SerializeField]
        private float _throttleFirstTime = 2f;
        [SerializeField]
        private float _showDistanceToPlayer = 5f;

        private bool _isOpened = false;
        private int _isOpenedParamHash;

        private bool _hasMatchingKey;
        private float _nextInteractTime;
        private bool _isOpenAnimationFinished = false;
        private bool _isVisible = false;
        private DropTableSelector _dropTableSelector;
        //싱글플레이임으로 리스트가 아닌 단일로 캐싱합니다.
        private PlayerInteractor _playerInteractor;

        public void Interact(PlayerInteractor playerInteractor)
        {
            _playerInteractor = playerInteractor;
            if ((_keyType != CrateKeyType.None && !_hasMatchingKey) ||
                (_onlyOpen && _isOpened) || Time.time < _nextInteractTime)
            {
                //  return;
            }

            bool isThrottled = Time.time < _nextInteractTime;
            if ((_onlyOpen && _isOpened) || isThrottled)
            {
                return;
            }

            OpenOrClose();
            _nextInteractTime = Time.time + Mathf.Max(0f, _throttleFirstTime);
            _playerInteractor?.RefreshCurrentPrompt();
        }

        public void OnCompletedSetOutlineRenderer()
        {
            if(!_isOpenAnimationFinished)
            {
                DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
            }
        }

        public bool TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText)
        {
            if (_onlyOpen && _isOpened)
            {
                promptType = ContextPromptUIType.InteractPrompt;
                description = string.Empty;
                keyText = string.Empty;
                return false;
            }

            promptType = ContextPromptUIType.InteractPrompt;
            description = _isOpened ? "상자 닫기" : "상자 열기";
            keyText = InputService.PlayerIA != null
                ? InputService.PlayerIA.Player.Interact.GetBindingDisplayString()
                : string.Empty;
            return true;
        }

        public override void Interact(CrateInteractContext context)
        {
            TryInteract(context);
        }

        public bool TryInteract(CrateInteractContext context)
        {
            if (_keyType == CrateKeyType.None || context.KeyType != _keyType)
            {
                return false;
            }

            _hasMatchingKey = true;
            base.Interact(context);
            return true;
        }

        private void Awake()
        {
            _isOpenedParamHash = Animator.StringToHash(_isOpenedParam);
            _dropTableSelector = FindAnyObjectByType<DropTableSelector>(FindObjectsInactive.Include);
            _playerInteractor ??= FindAnyObjectByType<PlayerInteractor>();
            
        }
        
        
        private void Update()
        {
            if (!_isOpenAnimationFinished)
            {
                if(_isVisible)
                {
                    DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
                    _dropTableSelector.HideItems();
                    _isVisible = !_isVisible;
                }
                return;
            }
            if (CheckInteractable())
            {
                if(!_isVisible)
                {
                    DetectMaskRendererFeature.SetInteractOutlineAlpha(0f);
                    _dropTableSelector.ShowItems(_dropItems, RemoveDropItem);
                    _isVisible = true;
                }
            }
            else
            {
                if(_isVisible)
                {
                    _dropTableSelector.HideItems();
                    _isVisible = false;
                }
            }
        }

        private void OnDisable()
        {
            if (_isOpened && _dropTableSelector != null)
            {
                _dropTableSelector.HideItems();
                _isVisible = false;
            }
        }

        private bool CheckInteractable()
        {
            if (!_playerInteractor || EndingSequenceController.IsGameplayInteractionSuppressed)
            {
                return false;
            }
            float distanceToPlayer = Vector3.Distance(transform.position, _playerInteractor.transform.position);
            bool hasDropItems = _dropItems != null && _dropItems.Count > 0;
            if (distanceToPlayer <= _showDistanceToPlayer && hasDropItems)
            {
                return true;
            }
            return false;
        }

        private void OpenOrClose()
        {
            _isOpened = !_isOpened;
            if (_crateAnimator != null)
            {
                if (_isOpened)
                {
                    _crateAnimator.SetBool(_isOpenedParamHash, true);
                }
                else
                {
                    _crateAnimator.SetBool(_isOpenedParamHash, false);
                }
            }
            AudioData audioData = _isOpened ? _openAudioData : _closeAudioData;
            AudioManager.Instance.PlaySFX(_audioSFXTarget, audioData, transform.position);
            if (_dropTableSelector == null)
            {
                return;
            }
        }

        public void OnOpenAnimationFinished()
        {
            _isOpenAnimationFinished = true;
        }

        public void OnCloseAnimationFinished()
        {
            _isOpenAnimationFinished = false;
        }

        public void RemoveDropItem(ItemData itemData)
        {
            if (itemData == null || _dropItems == null)
            {
                return;
            }

            _dropItems.Remove(itemData);
        }

    }
}
