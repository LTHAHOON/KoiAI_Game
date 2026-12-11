using DG.Tweening;
using KoiAI.Item;
using KoiAI.Player;
using KoiAI.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    [RequireComponent(typeof(CanvasGroup))]
    public class GunCrosshairView : MonoBehaviour
    {
        [SerializeField]
        private PlayerController _playerController;
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private Image _crosshairImage;
        [SerializeField]
        private CanvasGroupFadeSettings _fadeInSettings = new(0.12f, Ease.OutQuad, true);
        [SerializeField]
        private CanvasGroupFadeSettings _fadeOutSettings = new(0.12f, Ease.InQuad, true);

        [Header("Hit Marker")]
        [SerializeField]
        private CanvasGroup _hitMarkerCanvasGroup;
        [SerializeField]
        private Image _hitMarkerImage;
        [SerializeField]
        private CanvasGroupFadeSettings _hitMarkerFadeInSettings = new(0.04f, Ease.OutQuad, true);
        [SerializeField, Min(0f)]
        private float _hitMarkerHoldDuration = 0.05f;
        [SerializeField]
        private CanvasGroupFadeSettings _hitMarkerFadeOutSettings = new(0.18f, Ease.InQuad, true);

        private WeaponControllerBase _weaponController;
        private GunController _gunController;
        private Tween _fadeTween;
        private Sequence _hitMarkerSequence;
        private bool _isVisible;

        private void Reset()
        {
            _canvasGroup = GetComponent<CanvasGroup>();
            _crosshairImage = GetComponentInChildren<Image>(true);
        }

        private void Awake()
        {
            if (!_canvasGroup)
            {
                _canvasGroup = GetComponent<CanvasGroup>();
            }

            if (!_playerController)
            {
                Debug.LogError("GunCrosshairView requires a PlayerController reference.", this);
            }

            if (!_crosshairImage)
            {
                Debug.LogError("GunCrosshairView requires a crosshair Image reference.", this);
            }
            else
            {
                _crosshairImage.raycastTarget = false;
            }

            if (_canvasGroup)
            {
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.alpha = 0f;
            }

            if (_hitMarkerImage)
            {
                _hitMarkerImage.raycastTarget = false;
            }

            if (_hitMarkerCanvasGroup)
            {
                _hitMarkerCanvasGroup.interactable = false;
                _hitMarkerCanvasGroup.blocksRaycasts = false;
                _hitMarkerCanvasGroup.alpha = 0f;
            }

            _isVisible = false;
        }

        private void OnEnable()
        {
            if (_playerController)
            {
                _playerController.WeaponControllerChanged += OnWeaponControllerChanged;
                OnWeaponControllerChanged(_playerController.CurrentWeaponController);
            }
            else
            {
                SetVisible(false, immediate: true);
            }
        }

        private void OnDisable()
        {
            UnsubscribeWeaponController();
            if (_playerController)
            {
                _playerController.WeaponControllerChanged -= OnWeaponControllerChanged;
            }

            KillFadeTween();
            HideHitMarkerImmediate();
            if (_canvasGroup)
            {
                _canvasGroup.alpha = 0f;
            }
            _isVisible = false;
        }

        private void OnDestroy()
        {
            KillFadeTween();
            KillHitMarkerSequence();
        }

        private void OnWeaponControllerChanged(WeaponControllerBase weaponController)
        {
            UnsubscribeWeaponController();
            _weaponController = weaponController;

            if (_weaponController is GunController gunController)
            {
                _gunController = gunController;
                _weaponController.AimStateChanged += OnAimStateChanged;
                _gunController.TargetHit += OnTargetHit;
                SetVisible(_weaponController.IsAiming(), immediate: true);
                return;
            }

            HideHitMarkerImmediate();
            SetVisible(false);
        }

        private void UnsubscribeWeaponController()
        {
            if (_gunController)
            {
                _gunController.TargetHit -= OnTargetHit;
                _gunController = null;
            }

            if (_weaponController)
            {
                _weaponController.AimStateChanged -= OnAimStateChanged;
                _weaponController = null;
            }
        }

        private void OnAimStateChanged(bool isAiming)
        {
            bool visible = isAiming && _weaponController is GunController;
            if (!visible)
            {
                HideHitMarkerImmediate();
            }

            SetVisible(visible);
        }

        private void OnTargetHit()
        {
            PlayHitMarkerFade();
        }

        public void PlayHitMarkerFade()
        {
            if (!_hitMarkerCanvasGroup)
            {
                return;
            }

            KillHitMarkerSequence();

            _hitMarkerCanvasGroup.alpha = 0f;

            bool useUnscaledTime = _hitMarkerFadeInSettings.UseUnscaledTime || _hitMarkerFadeOutSettings.UseUnscaledTime;
            Sequence sequence = DOTween.Sequence();

            if (_hitMarkerFadeInSettings.Duration > 0f)
            {
                sequence.Append(_hitMarkerCanvasGroup
                    .DOFade(1f, _hitMarkerFadeInSettings.Duration)
                    .SetEase(_hitMarkerFadeInSettings.Ease));
            }
            else
            {
                _hitMarkerCanvasGroup.alpha = 1f;
            }

            if (_hitMarkerHoldDuration > 0f)
            {
                sequence.AppendInterval(_hitMarkerHoldDuration);
            }

            if (_hitMarkerFadeOutSettings.Duration > 0f)
            {
                sequence.Append(_hitMarkerCanvasGroup
                    .DOFade(0f, _hitMarkerFadeOutSettings.Duration)
                    .SetEase(_hitMarkerFadeOutSettings.Ease));
            }
            else
            {
                sequence.AppendCallback(() =>
                {
                    if (_hitMarkerCanvasGroup)
                    {
                        _hitMarkerCanvasGroup.alpha = 0f;
                    }
                });
            }

            _hitMarkerSequence = sequence
                .SetUpdate(useUnscaledTime)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        private void HideHitMarkerImmediate()
        {
            KillHitMarkerSequence();
            if (_hitMarkerCanvasGroup)
            {
                _hitMarkerCanvasGroup.alpha = 0f;
            }
        }

        private void KillHitMarkerSequence()
        {
            if (_hitMarkerSequence != null)
            {
                _hitMarkerSequence.Kill();
                _hitMarkerSequence = null;
            }
        }

        private void SetVisible(bool visible, bool immediate = false)
        {
            if (!_canvasGroup)
            {
                return;
            }

            if (_isVisible == visible && !immediate)
            {
                return;
            }

            _isVisible = visible;
            KillFadeTween();

            float targetAlpha = visible ? 1f : 0f;
            if (immediate)
            {
                _canvasGroup.alpha = targetAlpha;
                return;
            }

            CanvasGroupFadeSettings settings = visible ? _fadeInSettings : _fadeOutSettings;
            if (settings.Duration <= 0f)
            {
                _canvasGroup.alpha = targetAlpha;
                return;
            }

            _fadeTween = _canvasGroup.DOFade(targetAlpha, settings.Duration)
                .SetEase(settings.Ease)
                .SetUpdate(settings.UseUnscaledTime)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        private void KillFadeTween()
        {
            if (_fadeTween != null)
            {
                _fadeTween.Kill();
                _fadeTween = null;
            }
        }
    }
}
