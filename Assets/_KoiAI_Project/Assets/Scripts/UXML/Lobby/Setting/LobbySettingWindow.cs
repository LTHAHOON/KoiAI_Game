using UnityEngine;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    using KoiAI.Core;

    public class LobbySettingWindow : PopUpWindow_UID
    {
        private static readonly Color SelectedButtonColor = new(0f, 168f / 255f, 1f, 1f);
        private static readonly Color DefaultButtonColor = Color.white;
        private static readonly Color SelectedTextColor = Color.white;
        private static readonly Color DefaultTextColor = new(25f / 255f, 25f / 255f, 25f / 255f, 1f);

        private VisualElement _settingRoot;
        private Button _closeButton;

        private Button _graphicTabButton;
        private Button _soundTabButton;
        private Button _infoTabButton;

        private VisualElement _graphicPanel;
        private VisualElement _soundPanel;
        private VisualElement _infoPanel;

        private Button _qualityLowButton;
        private Button _qualityMediumButton;
        private Button _qualityHighButton;

        private Button _aaOffButton;
        private Button _aa2xButton;
        private Button _aa4xButton;
        private Button _aa8xButton;

        private Toggle _fullScreenToggle;
        private Toggle _vSyncToggle;

        private Slider _masterVolumeSlider;
        private Label _masterVolumeValue;
        private Slider _musicVolumeSlider;
        private Label _musicVolumeValue;
        private Slider _sfxVolumeSlider;
        private Label _sfxVolumeValue;

        private Label _gameNameLabel;
        private Label _versionLabel;
        private Button _githubButton;

        private bool _isInitialized;
        private SettingCategory _currentCategory = SettingCategory.Graphic;

        private void Start()
        {
            InitializeView();
        }

        public void InitializeView()
        {
            if (_isInitialized)
            {
                return;
            }

            PopUpWindowContainer<UIDocument, string> windowContainer = GetPopUpWindowContainer();
            if (windowContainer == null || windowContainer.Parent == null || windowContainer.Parent.rootVisualElement == null)
            {
                Debug.LogError("[LobbySettingWindow] UIDocument Container가 연결되지 않았습니다.");
                return;
            }

            _settingRoot = windowContainer.Parent.rootVisualElement.Q<VisualElement>(windowContainer.Window);
            if (_settingRoot == null)
            {
                Debug.LogError($"[LobbySettingWindow] UXML 요소 '{windowContainer.Window}'를 찾을 수 없습니다.");
                return;
            }

            _settingRoot.visible = false;

            _closeButton = _settingRoot.Q<Button>("close-button");
            _graphicTabButton = _settingRoot.Q<Button>("tab-graphic-button");
            _soundTabButton = _settingRoot.Q<Button>("tab-sound-button");
            _infoTabButton = _settingRoot.Q<Button>("tab-info-button");

            _graphicPanel = _settingRoot.Q<VisualElement>("graphic-panel");
            _soundPanel = _settingRoot.Q<VisualElement>("sound-panel");
            _infoPanel = _settingRoot.Q<VisualElement>("info-panel");

            _qualityLowButton = _settingRoot.Q<Button>("quality-low-button");
            _qualityMediumButton = _settingRoot.Q<Button>("quality-medium-button");
            _qualityHighButton = _settingRoot.Q<Button>("quality-high-button");

            _aaOffButton = _settingRoot.Q<Button>("aa-off-button");
            _aa2xButton = _settingRoot.Q<Button>("aa-2x-button");
            _aa4xButton = _settingRoot.Q<Button>("aa-4x-button");
            _aa8xButton = _settingRoot.Q<Button>("aa-8x-button");

            _fullScreenToggle = _settingRoot.Q<Toggle>("fullscreen-toggle");
            _vSyncToggle = _settingRoot.Q<Toggle>("vsync-toggle");

            _masterVolumeSlider = _settingRoot.Q<Slider>("master-volume-slider");
            _masterVolumeValue = _settingRoot.Q<Label>("master-volume-value");
            _musicVolumeSlider = _settingRoot.Q<Slider>("music-volume-slider");
            _musicVolumeValue = _settingRoot.Q<Label>("music-volume-value");
            _sfxVolumeSlider = _settingRoot.Q<Slider>("sfx-volume-slider");
            _sfxVolumeValue = _settingRoot.Q<Label>("sfx-volume-value");

            _gameNameLabel = _settingRoot.Q<Label>("info-game-name");
            _versionLabel = _settingRoot.Q<Label>("info-version");
            _githubButton = _settingRoot.Q<Button>("info-github-button");

            BindEvents();
            _isInitialized = true;
            SelectCategory(_currentCategory);
            RefreshView();
        }

        public override void OnBeginOpen()
        {
            InitializeView();
            SettingService.EnsureInstance();
            SelectCategory(_currentCategory);
            RefreshView();
        }

        private void SelectCategory(SettingCategory category)
        {
            _currentCategory = category;

            if (_graphicPanel != null) _graphicPanel.style.display = category == SettingCategory.Graphic ? DisplayStyle.Flex : DisplayStyle.None;
            if (_soundPanel != null) _soundPanel.style.display = category == SettingCategory.Sound ? DisplayStyle.Flex : DisplayStyle.None;
            if (_infoPanel != null) _infoPanel.style.display = category == SettingCategory.Info ? DisplayStyle.Flex : DisplayStyle.None;

            UpdateButtonVisual(_graphicTabButton, category == SettingCategory.Graphic);
            UpdateButtonVisual(_soundTabButton, category == SettingCategory.Sound);
            UpdateButtonVisual(_infoTabButton, category == SettingCategory.Info);
        }

        private void RefreshView()
        {
            SettingService service = SettingService.EnsureInstance();
            GameSettingData data = service.Data;

            UpdateButtonVisual(_qualityLowButton, data.QualityPreset == GraphicQualityPreset.Low);
            UpdateButtonVisual(_qualityMediumButton, data.QualityPreset == GraphicQualityPreset.Medium);
            UpdateButtonVisual(_qualityHighButton, data.QualityPreset == GraphicQualityPreset.High);

            UpdateButtonVisual(_aaOffButton, data.AntiAliasing == AntiAliasingOption.Off);
            UpdateButtonVisual(_aa2xButton, data.AntiAliasing == AntiAliasingOption.MSAA2x);
            UpdateButtonVisual(_aa4xButton, data.AntiAliasing == AntiAliasingOption.MSAA4x);
            UpdateButtonVisual(_aa8xButton, data.AntiAliasing == AntiAliasingOption.MSAA8x);

            _fullScreenToggle?.SetValueWithoutNotify(data.FullScreen);
            _vSyncToggle?.SetValueWithoutNotify(data.VSync);

            _masterVolumeSlider?.SetValueWithoutNotify(data.MasterVolume);
            _musicVolumeSlider?.SetValueWithoutNotify(data.MusicVolume);
            _sfxVolumeSlider?.SetValueWithoutNotify(data.SfxVolume);

            if (_masterVolumeValue != null) _masterVolumeValue.text = $"{Mathf.RoundToInt(data.MasterVolume * 100f)}%";
            if (_musicVolumeValue != null) _musicVolumeValue.text = $"{Mathf.RoundToInt(data.MusicVolume * 100f)}%";
            if (_sfxVolumeValue != null) _sfxVolumeValue.text = $"{Mathf.RoundToInt(data.SfxVolume * 100f)}%";

            if (_gameNameLabel != null) _gameNameLabel.text = service.GameName;
            if (_versionLabel != null) _versionLabel.text = $"v{service.GameVersion}";
        }

        private static void UpdateButtonVisual(Button button, bool isSelected)
        {
            if (button == null)
            {
                return;
            }

            button.style.backgroundColor = isSelected ? SelectedButtonColor : DefaultButtonColor;
            button.style.color = isSelected ? SelectedTextColor : DefaultTextColor;
        }

        private void BindEvents()
        {
            SettingService service = SettingService.EnsureInstance();
            service.OnSettingsChanged += OnSettingsChanged;

            if (_closeButton != null) _closeButton.clicked += OnClickClose;
            if (_graphicTabButton != null) _graphicTabButton.clicked += OnClickGraphicTab;
            if (_soundTabButton != null) _soundTabButton.clicked += OnClickSoundTab;
            if (_infoTabButton != null) _infoTabButton.clicked += OnClickInfoTab;

            if (_qualityLowButton != null) _qualityLowButton.clicked += OnClickQualityLow;
            if (_qualityMediumButton != null) _qualityMediumButton.clicked += OnClickQualityMedium;
            if (_qualityHighButton != null) _qualityHighButton.clicked += OnClickQualityHigh;

            if (_aaOffButton != null) _aaOffButton.clicked += OnClickAAOff;
            if (_aa2xButton != null) _aa2xButton.clicked += OnClickAA2x;
            if (_aa4xButton != null) _aa4xButton.clicked += OnClickAA4x;
            if (_aa8xButton != null) _aa8xButton.clicked += OnClickAA8x;

            _fullScreenToggle?.RegisterValueChangedCallback(OnFullScreenChanged);
            _vSyncToggle?.RegisterValueChangedCallback(OnVSyncChanged);

            _masterVolumeSlider?.RegisterValueChangedCallback(OnMasterVolumeChanged);
            _musicVolumeSlider?.RegisterValueChangedCallback(OnMusicVolumeChanged);
            _sfxVolumeSlider?.RegisterValueChangedCallback(OnSfxVolumeChanged);

            if (_githubButton != null) _githubButton.clicked += OnClickGithub;
        }

        private void UnbindEvents()
        {
            if (SettingService.Instance != null)
            {
                SettingService.Instance.OnSettingsChanged -= OnSettingsChanged;
            }

            if (_closeButton != null) _closeButton.clicked -= OnClickClose;
            if (_graphicTabButton != null) _graphicTabButton.clicked -= OnClickGraphicTab;
            if (_soundTabButton != null) _soundTabButton.clicked -= OnClickSoundTab;
            if (_infoTabButton != null) _infoTabButton.clicked -= OnClickInfoTab;

            if (_qualityLowButton != null) _qualityLowButton.clicked -= OnClickQualityLow;
            if (_qualityMediumButton != null) _qualityMediumButton.clicked -= OnClickQualityMedium;
            if (_qualityHighButton != null) _qualityHighButton.clicked -= OnClickQualityHigh;

            if (_aaOffButton != null) _aaOffButton.clicked -= OnClickAAOff;
            if (_aa2xButton != null) _aa2xButton.clicked -= OnClickAA2x;
            if (_aa4xButton != null) _aa4xButton.clicked -= OnClickAA4x;
            if (_aa8xButton != null) _aa8xButton.clicked -= OnClickAA8x;

            _fullScreenToggle?.UnregisterValueChangedCallback(OnFullScreenChanged);
            _vSyncToggle?.UnregisterValueChangedCallback(OnVSyncChanged);

            _masterVolumeSlider?.UnregisterValueChangedCallback(OnMasterVolumeChanged);
            _musicVolumeSlider?.UnregisterValueChangedCallback(OnMusicVolumeChanged);
            _sfxVolumeSlider?.UnregisterValueChangedCallback(OnSfxVolumeChanged);

            if (_githubButton != null) _githubButton.clicked -= OnClickGithub;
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

        private void OnFullScreenChanged(ChangeEvent<bool> evt) => SettingService.EnsureInstance().SetFullScreen(evt.newValue);
        private void OnVSyncChanged(ChangeEvent<bool> evt) => SettingService.EnsureInstance().SetVSync(evt.newValue);

        private void OnMasterVolumeChanged(ChangeEvent<float> evt) => SettingService.EnsureInstance().SetMasterVolume(evt.newValue);
        private void OnMusicVolumeChanged(ChangeEvent<float> evt) => SettingService.EnsureInstance().SetMusicVolume(evt.newValue);
        private void OnSfxVolumeChanged(ChangeEvent<float> evt) => SettingService.EnsureInstance().SetSfxVolume(evt.newValue);

        private void OnClickGithub() => SettingService.EnsureInstance().OpenGithubPage();

        private void OnDestroy()
        {
            if (_isInitialized)
            {
                UnbindEvents();
            }
        }
    }
}
