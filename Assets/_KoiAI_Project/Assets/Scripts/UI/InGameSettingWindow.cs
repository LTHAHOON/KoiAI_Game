using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Core;
    using KoiAI.Utilities;

    public class InGameSettingWindow : PopUpWindow_Canvas
    {
        private static readonly Color SelectedButtonColor = new(0f, 168f / 255f, 1f, 1f);
        private static readonly Color DefaultButtonColor = Color.white;
        private static readonly Color SelectedTextColor = Color.white;
        private static readonly Color DefaultTextColor = new(0.12f, 0.12f, 0.12f, 1f);

        [Header("기본 팝업 설정")]
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private CanvasGroupFadeSettings _fadeSettings = new(0.2f, DG.Tweening.Ease.Linear, true);
        [SerializeField]
        private Button _closeButton;

        [Header("왼쪽 카테고리 버튼")]
        [SerializeField]
        private Button _graphicTabButton;
        [SerializeField]
        private Button _soundTabButton;
        [SerializeField]
        private Button _infoTabButton;

        [Header("오른쪽 카테고리 패널")]
        [SerializeField]
        private GameObject _graphicPanel;
        [SerializeField]
        private GameObject _soundPanel;
        [SerializeField]
        private GameObject _infoPanel;

        [Header("Graphic 설정")]
        [SerializeField]
        private Button _qualityLowButton;
        [SerializeField]
        private Button _qualityMediumButton;
        [SerializeField]
        private Button _qualityHighButton;
        [SerializeField]
        private Button _aaOffButton;
        [SerializeField]
        private Button _aa2xButton;
        [SerializeField]
        private Button _aa4xButton;
        [SerializeField]
        private Button _aa8xButton;
        [SerializeField]
        private Toggle _fullScreenToggle;
        [SerializeField]
        private Toggle _vSyncToggle;

        [Header("Sound 설정")]
        [SerializeField]
        private Slider _masterVolumeSlider;
        [SerializeField]
        private TMP_Text _masterVolumeText;
        [SerializeField]
        private Slider _musicVolumeSlider;
        [SerializeField]
        private TMP_Text _musicVolumeText;
        [SerializeField]
        private Slider _sfxVolumeSlider;
        [SerializeField]
        private TMP_Text _sfxVolumeText;

        [Header("Info 설정")]
        [SerializeField]
        private TMP_Text _gameNameText;
        [SerializeField]
        private TMP_Text _versionText;
        [SerializeField]
        private Button _githubButton;

        private bool _initialized;
        private bool _isBound;
        private SettingCategory _currentCategory = SettingCategory.Graphic;

        private void Awake()
        {
            CheckOrInitialize();
        }

        private void CheckOrInitialize()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.gameObject.SetActive(false);
            }
        }

        public override void OnBeginOpen()
        {
            CheckOrInitialize();
            SettingService.EnsureInstance();
            BindEvents();
            SelectCategory(_currentCategory);
            RefreshView();
        }

        public override void OnBeginClose()
        {
            UnbindEvents();
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            CheckOrInitialize();
            canvasGroup = _canvasGroup;
            settings = _fadeSettings;
            return _canvasGroup != null;
        }

        private void SelectCategory(SettingCategory category)
        {
            _currentCategory = category;

            if (_graphicPanel != null) _graphicPanel.SetActive(category == SettingCategory.Graphic);
            if (_soundPanel != null) _soundPanel.SetActive(category == SettingCategory.Sound);
            if (_infoPanel != null) _infoPanel.SetActive(category == SettingCategory.Info);

            UpdateButtonSelectionVisual(_graphicTabButton, category == SettingCategory.Graphic);
            UpdateButtonSelectionVisual(_soundTabButton, category == SettingCategory.Sound);
            UpdateButtonSelectionVisual(_infoTabButton, category == SettingCategory.Info);
        }

        private void RefreshView()
        {
            SettingService service = SettingService.EnsureInstance();
            GameSettingData data = service.Data;

            UpdateButtonSelectionVisual(_qualityLowButton, data.QualityPreset == GraphicQualityPreset.Low);
            UpdateButtonSelectionVisual(_qualityMediumButton, data.QualityPreset == GraphicQualityPreset.Medium);
            UpdateButtonSelectionVisual(_qualityHighButton, data.QualityPreset == GraphicQualityPreset.High);

            UpdateButtonSelectionVisual(_aaOffButton, data.AntiAliasing == AntiAliasingOption.Off);
            UpdateButtonSelectionVisual(_aa2xButton, data.AntiAliasing == AntiAliasingOption.MSAA2x);
            UpdateButtonSelectionVisual(_aa4xButton, data.AntiAliasing == AntiAliasingOption.MSAA4x);
            UpdateButtonSelectionVisual(_aa8xButton, data.AntiAliasing == AntiAliasingOption.MSAA8x);

            if (_fullScreenToggle != null) _fullScreenToggle.SetIsOnWithoutNotify(data.FullScreen);
            if (_vSyncToggle != null) _vSyncToggle.SetIsOnWithoutNotify(data.VSync);

            if (_masterVolumeSlider != null) _masterVolumeSlider.SetValueWithoutNotify(data.MasterVolume);
            if (_musicVolumeSlider != null) _musicVolumeSlider.SetValueWithoutNotify(data.MusicVolume);
            if (_sfxVolumeSlider != null) _sfxVolumeSlider.SetValueWithoutNotify(data.SfxVolume);

            UpdateVolumeTexts(data);

            if (_gameNameText != null) _gameNameText.SetText(service.GameName);
            if (_versionText != null) _versionText.SetText($"v{service.GameVersion}");
        }

        private void UpdateVolumeTexts(GameSettingData data)
        {
            if (_masterVolumeText != null) _masterVolumeText.SetText($"{Mathf.RoundToInt(data.MasterVolume * 100f)}%");
            if (_musicVolumeText != null) _musicVolumeText.SetText($"{Mathf.RoundToInt(data.MusicVolume * 100f)}%");
            if (_sfxVolumeText != null) _sfxVolumeText.SetText($"{Mathf.RoundToInt(data.SfxVolume * 100f)}%");
        }

        private static void UpdateButtonSelectionVisual(Button button, bool isSelected)
        {
            if (button == null)
            {
                return;
            }

            if (button.targetGraphic is Image img)
            {
                img.color = isSelected ? SelectedButtonColor : DefaultButtonColor;
            }

            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.color = isSelected ? SelectedTextColor : DefaultTextColor;
            }
        }

        private void BindEvents()
        {
            if (_isBound)
            {
                return;
            }

            SettingService service = SettingService.EnsureInstance();
            service.OnSettingsChanged += OnSettingsChanged;

            if (_closeButton != null) _closeButton.onClick.AddListener(OnClickClose);

            if (_graphicTabButton != null) _graphicTabButton.onClick.AddListener(OnClickGraphicTab);
            if (_soundTabButton != null) _soundTabButton.onClick.AddListener(OnClickSoundTab);
            if (_infoTabButton != null) _infoTabButton.onClick.AddListener(OnClickInfoTab);

            if (_qualityLowButton != null) _qualityLowButton.onClick.AddListener(OnClickQualityLow);
            if (_qualityMediumButton != null) _qualityMediumButton.onClick.AddListener(OnClickQualityMedium);
            if (_qualityHighButton != null) _qualityHighButton.onClick.AddListener(OnClickQualityHigh);

            if (_aaOffButton != null) _aaOffButton.onClick.AddListener(OnClickAAOff);
            if (_aa2xButton != null) _aa2xButton.onClick.AddListener(OnClickAA2x);
            if (_aa4xButton != null) _aa4xButton.onClick.AddListener(OnClickAA4x);
            if (_aa8xButton != null) _aa8xButton.onClick.AddListener(OnClickAA8x);

            if (_fullScreenToggle != null) _fullScreenToggle.onValueChanged.AddListener(OnFullScreenChanged);
            if (_vSyncToggle != null) _vSyncToggle.onValueChanged.AddListener(OnVSyncChanged);

            if (_masterVolumeSlider != null) _masterVolumeSlider.onValueChanged.AddListener(OnMasterVolumeChanged);
            if (_musicVolumeSlider != null) _musicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
            if (_sfxVolumeSlider != null) _sfxVolumeSlider.onValueChanged.AddListener(OnSfxVolumeChanged);

            if (_githubButton != null) _githubButton.onClick.AddListener(OnClickGithub);

            _isBound = true;
        }

        private void UnbindEvents()
        {
            if (!_isBound)
            {
                return;
            }

            if (SettingService.Instance != null)
            {
                SettingService.Instance.OnSettingsChanged -= OnSettingsChanged;
            }

            if (_closeButton != null) _closeButton.onClick.RemoveListener(OnClickClose);

            if (_graphicTabButton != null) _graphicTabButton.onClick.RemoveListener(OnClickGraphicTab);
            if (_soundTabButton != null) _soundTabButton.onClick.RemoveListener(OnClickSoundTab);
            if (_infoTabButton != null) _infoTabButton.onClick.RemoveListener(OnClickInfoTab);

            if (_qualityLowButton != null) _qualityLowButton.onClick.RemoveListener(OnClickQualityLow);
            if (_qualityMediumButton != null) _qualityMediumButton.onClick.RemoveListener(OnClickQualityMedium);
            if (_qualityHighButton != null) _qualityHighButton.onClick.RemoveListener(OnClickQualityHigh);

            if (_aaOffButton != null) _aaOffButton.onClick.RemoveListener(OnClickAAOff);
            if (_aa2xButton != null) _aa2xButton.onClick.RemoveListener(OnClickAA2x);
            if (_aa4xButton != null) _aa4xButton.onClick.RemoveListener(OnClickAA4x);
            if (_aa8xButton != null) _aa8xButton.onClick.RemoveListener(OnClickAA8x);

            if (_fullScreenToggle != null) _fullScreenToggle.onValueChanged.RemoveListener(OnFullScreenChanged);
            if (_vSyncToggle != null) _vSyncToggle.onValueChanged.RemoveListener(OnVSyncChanged);

            if (_masterVolumeSlider != null) _masterVolumeSlider.onValueChanged.RemoveListener(OnMasterVolumeChanged);
            if (_musicVolumeSlider != null) _musicVolumeSlider.onValueChanged.RemoveListener(OnMusicVolumeChanged);
            if (_sfxVolumeSlider != null) _sfxVolumeSlider.onValueChanged.RemoveListener(OnSfxVolumeChanged);

            if (_githubButton != null) _githubButton.onClick.RemoveListener(OnClickGithub);

            _isBound = false;
        }

        private void OnSettingsChanged() => RefreshView();
        private void OnClickClose() => PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);

        private void OnClickGraphicTab() => SelectCategory(SettingCategory.Graphic);
        private void OnClickSoundTab() => SelectCategory(SettingCategory.Sound);
        private void OnClickInfoTab() => SelectCategory(SettingCategory.Info);

        private void OnClickQualityLow() => SettingService.EnsureInstance().SetQualityPreset(GraphicQualityPreset.Low);
        private void OnClickQualityMedium() => SettingService.EnsureInstance().SetQualityPreset(GraphicQualityPreset.Medium);
        private void OnClickQualityHigh() => SettingService.EnsureInstance().SetQualityPreset(GraphicQualityPreset.High);

        private void OnClickAAOff() => SettingService.EnsureInstance().SetAntiAliasing(AntiAliasingOption.Off);
        private void OnClickAA2x() => SettingService.EnsureInstance().SetAntiAliasing(AntiAliasingOption.MSAA2x);
        private void OnClickAA4x() => SettingService.EnsureInstance().SetAntiAliasing(AntiAliasingOption.MSAA4x);
        private void OnClickAA8x() => SettingService.EnsureInstance().SetAntiAliasing(AntiAliasingOption.MSAA8x);

        private void OnFullScreenChanged(bool isOn) => SettingService.EnsureInstance().SetFullScreen(isOn);
        private void OnVSyncChanged(bool isOn) => SettingService.EnsureInstance().SetVSync(isOn);

        private void OnMasterVolumeChanged(float val) => SettingService.EnsureInstance().SetMasterVolume(val);
        private void OnMusicVolumeChanged(float val) => SettingService.EnsureInstance().SetMusicVolume(val);
        private void OnSfxVolumeChanged(float val) => SettingService.EnsureInstance().SetSfxVolume(val);

        private void OnClickGithub() => SettingService.EnsureInstance().OpenGithubPage();

        private void OnDestroy()
        {
            UnbindEvents();
        }
    }
}
