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

        private WeaponControllerBase _weaponController;
        private Tween _fadeTween;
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
            if (_canvasGroup)
            {
                _canvasGroup.alpha = 0f;
            }
            _isVisible = false;
        }

        private void OnDestroy()
        {
            KillFadeTween();
        }

        private void OnWeaponControllerChanged(WeaponControllerBase weaponController)
        {
            UnsubscribeWeaponController();
            _weaponController = weaponController;

            if (_weaponController is GunController)
            {
                _weaponController.AimStateChanged += OnAimStateChanged;
                SetVisible(_weaponController.IsAiming(), immediate: true);
                return;
            }

            SetVisible(false);
        }

        private void UnsubscribeWeaponController()
        {
            if (_weaponController)
            {
                _weaponController.AimStateChanged -= OnAimStateChanged;
                _weaponController = null;
            }
        }

        private void OnAimStateChanged(bool isAiming)
        {
            SetVisible(isAiming && _weaponController is GunController);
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
