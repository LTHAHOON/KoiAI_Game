using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using DG.Tweening;
    using KoiAI.Core;
    using KoiAI.Player;
    using KoiAI.Utilities;
    using UnityEngine.Video;

    public class MonitorHackingRewardWindow : PopUpWindow_Canvas
    {
        [SerializeField]
        private VideoPlayer _guideVideoPlayer;
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private CanvasGroup _howToUseRewardCanvasGroup;
        [SerializeField]
        private CanvasGroupFadeSettings _canvasGroupFadeSettings;
        [SerializeField]
        private Button _getRewardButton;
        [SerializeField]
        private Button _howToUseRewardButton;
        [SerializeField]
        private Button _howToUseRewardCloseButton;
        [SerializeField]
        private EntityIdentity _rewardEntityIdentity;

        private ChipController _chipController;
        private MonitorScreenWindow _parentMonitorScreenWindow;
        private bool _hasSentQuestEvent;

        public override void InitializePopUp(PopUpWindow_Canvas parentWindow = null)
        {
            if (parentWindow is not MonitorScreenWindow monitorScreenView)
            {
                return;
            }
            _parentMonitorScreenWindow = monitorScreenView;
            _chipController = FindAnyObjectByType<ChipController>();
            if (_rewardEntityIdentity == null)
            {
                _rewardEntityIdentity = GetComponent<EntityIdentity>();
            }
            _getRewardButton.onClick.AddListener(OnGetRewardClicked);
            _howToUseRewardButton.onClick.AddListener(OnHowToUseRewardClicked);
            _howToUseRewardCloseButton.onClick.AddListener(OnCloseHowToUseReaward);
            ResetHowToUseRewardUI();
            _canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
        }

        private void ResetHowToUseRewardUI()
        {
            if (_howToUseRewardCanvasGroup != null)
            {
                _howToUseRewardCanvasGroup.DOKill();
                _howToUseRewardCanvasGroup.alpha = 0f;
                _howToUseRewardCanvasGroup.interactable = false;
                _howToUseRewardCanvasGroup.blocksRaycasts = false;
            }
            if (_guideVideoPlayer != null && _guideVideoPlayer.isPlaying)
            {
                _guideVideoPlayer.Stop();
            }
        }
    
        private void OnHowToUseRewardClicked()
        {
            _howToUseRewardCanvasGroup.DOKill();
            _howToUseRewardCanvasGroup.DOFade(1f, 0.3f).SetEase(Ease.Linear).SetLink(gameObject, LinkBehaviour.KillOnDestroy);
            _howToUseRewardCanvasGroup.interactable = true;
            _howToUseRewardCanvasGroup.blocksRaycasts = true;
            _guideVideoPlayer.Play();
        }

        private void OnCloseHowToUseReaward()
        {
            _howToUseRewardCanvasGroup.DOKill();
            _howToUseRewardCanvasGroup.DOFade(0f, 0.3f).SetEase(Ease.Linear).SetLink(gameObject, LinkBehaviour.KillOnDestroy);
            _howToUseRewardCanvasGroup.interactable = false;
            _howToUseRewardCanvasGroup.blocksRaycasts = false;
            _guideVideoPlayer.Stop();
        }

        private void OnGetRewardClicked()
        {
            _parentMonitorScreenWindow.SetVisibleUI(true);
            _chipController.UnlockChip();

            if (!_hasSentQuestEvent && _rewardEntityIdentity != null && _rewardEntityIdentity.EntityData != null)
            {
                _hasSentQuestEvent = true;
                EntityIdentity playerIdentity = _chipController != null
                    ? _chipController.GetComponentInParent<EntityIdentity>()
                    : null;
                GameplayEvents.OnInteracted?.Invoke(new ObjectiveProgressEventData(playerIdentity, _rewardEntityIdentity));
            }

            _getRewardButton.onClick.RemoveAllListeners();
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            canvasGroup = _canvasGroup;
            settings = _canvasGroupFadeSettings;
            return true;
        }

        public override void OnBeginOpen()
        {
            ResetHowToUseRewardUI();
        }

        public override void OnCompleteOpen()
        {
            _parentMonitorScreenWindow.SetVisibleUI(false);
        }

        private void OnDestroy()
        {
            if (_getRewardButton != null)
            {
                _getRewardButton.onClick.RemoveListener(OnGetRewardClicked);
            }
            if (_howToUseRewardButton != null)
            {
                _howToUseRewardButton.onClick.RemoveListener(OnHowToUseRewardClicked);
            }
            if (_howToUseRewardCloseButton != null)
            {
                _howToUseRewardCloseButton.onClick.RemoveListener(OnCloseHowToUseReaward);
            }
        }
    }
}
