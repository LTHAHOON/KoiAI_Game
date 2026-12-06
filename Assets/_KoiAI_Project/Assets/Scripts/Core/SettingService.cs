using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KoiAI.Core
{
    public enum SettingCategory
    {
        Graphic,
        Sound,
        Info,
    }

    public enum GraphicQualityPreset
    {
        Low = 0,
        Medium = 1,
        High = 2,
    }

    public enum AntiAliasingOption
    {
        Off = 1,
        MSAA2x = 2,
        MSAA4x = 4,
        MSAA8x = 8,
    }

    [Serializable]
    public class GameSettingData
    {
        public GraphicQualityPreset QualityPreset = GraphicQualityPreset.High;
        public AntiAliasingOption AntiAliasing = AntiAliasingOption.MSAA4x;
        public bool FullScreen = true;
        public bool VSync = true;
        public float MasterVolume = 1f;
        public float MusicVolume = 1f;
        public float SfxVolume = 1f;
    }

    public class SettingService : MonoBehaviour
    {
        public const string MasterVolumeParam = "MasterVolume";
        public const string MusicVolumeParam = "MusicVolume";
        public const string SfxVolumeParam = "SfxVolume";
        public const string DefaultGithubUrl = "https://github.com/LTHAHOON/KoiAI_Game";

        [Header("오디오 믹서")]
        [SerializeField]
        private AudioMixer _audioMixer;

        [Header("게임 정보")]
        [SerializeField]
        private string _githubUrl = DefaultGithubUrl;

        private GameSettingData _data = new();
        private bool _isLoaded;

        public static SettingService Instance { get; private set; }

        public event Action OnSettingsChanged;

        public GameSettingData Data => _data;
        public string GameName => Application.productName;
        public string GameVersion => Application.version;
        public string GithubUrl => string.IsNullOrWhiteSpace(_githubUrl) ? DefaultGithubUrl : _githubUrl;

        public static SettingService EnsureInstance()
        {
            if (Instance != null)
            {
                return Instance;
            }

            SettingService existing = FindAnyObjectByType<SettingService>(FindObjectsInactive.Include);
            if (existing != null)
            {
                existing.InitializeSingleton();
                return existing;
            }

            GameObject serviceObj = new("SettingService");
            SettingService created = serviceObj.AddComponent<SettingService>();
            created.InitializeSingleton();
            return created;
        }

        private void Awake()
        {
            InitializeSingleton();
        }

        private void Start()
        {
            ApplyAudioSettings();
        }

        private void InitializeSingleton()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (!_isLoaded)
            {
                LoadSettings();
                ApplyAllSettings();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void SetAudioMixer(AudioMixer audioMixer)
        {
            _audioMixer = audioMixer;
            ApplyAudioSettings();
        }

        public void SetQualityPreset(GraphicQualityPreset preset)
        {
            if (_data.QualityPreset == preset)
            {
                return;
            }

            _data.QualityPreset = preset;
            ApplyGraphicSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetAntiAliasing(AntiAliasingOption option)
        {
            if (_data.AntiAliasing == option)
            {
                return;
            }

            _data.AntiAliasing = option;
            ApplyGraphicSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetFullScreen(bool isFullScreen)
        {
            if (_data.FullScreen == isFullScreen)
            {
                return;
            }

            _data.FullScreen = isFullScreen;
            ApplyGraphicSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetVSync(bool isVSync)
        {
            if (_data.VSync == isVSync)
            {
                return;
            }

            _data.VSync = isVSync;
            ApplyGraphicSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetMasterVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(_data.MasterVolume, clamped))
            {
                return;
            }

            _data.MasterVolume = clamped;
            ApplyAudioSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetMusicVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(_data.MusicVolume, clamped))
            {
                return;
            }

            _data.MusicVolume = clamped;
            ApplyAudioSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetSfxVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(_data.SfxVolume, clamped))
            {
                return;
            }

            _data.SfxVolume = clamped;
            ApplyAudioSettings();
            SaveSettings();
            OnSettingsChanged?.Invoke();
        }

        public void OpenGithubPage()
        {
            Application.OpenURL(GithubUrl);
        }

        public void ApplyAllSettings()
        {
            ApplyGraphicSettings();
            ApplyAudioSettings();
        }

        private void ApplyGraphicSettings()
        {
            int qualityIndex = ResolveQualityIndex(_data.QualityPreset);
            if (qualityIndex >= 0 && QualitySettings.GetQualityLevel() != qualityIndex)
            {
                QualitySettings.SetQualityLevel(qualityIndex, true);
            }

            Screen.fullScreen = _data.FullScreen;
            QualitySettings.vSyncCount = _data.VSync ? 1 : 0;

            int msaaCount = (int)_data.AntiAliasing;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset currentUrp)
            {
                currentUrp.msaaSampleCount = msaaCount;
            }
            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset qualityUrp && qualityUrp != GraphicsSettings.currentRenderPipeline)
            {
                qualityUrp.msaaSampleCount = msaaCount;
            }
        }

        private void ApplyAudioSettings()
        {
            AudioListener.volume = _data.MasterVolume;

            if (_audioMixer == null)
            {
                return;
            }

            _audioMixer.SetFloat(MasterVolumeParam, LinearToDecibel(_data.MasterVolume));
            _audioMixer.SetFloat(MusicVolumeParam, LinearToDecibel(_data.MusicVolume));
            _audioMixer.SetFloat(SfxVolumeParam, LinearToDecibel(_data.SfxVolume));
        }

        private static int ResolveQualityIndex(GraphicQualityPreset preset)
        {
            string targetName = preset switch
            {
                GraphicQualityPreset.Low => "Low",
                GraphicQualityPreset.Medium => "Medium",
                GraphicQualityPreset.High => "High",
                _ => "High"
            };

            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return Mathf.Clamp((int)preset, 0, Mathf.Max(0, names.Length - 1));
        }

        private static float LinearToDecibel(float linear)
        {
            if (linear <= 0.0001f)
            {
                return -80f;
            }

            return Mathf.Log10(linear) * 20f;
        }

        public void SaveSettings()
        {
            try
            {
                string path = SavePaths.GameSettingPath;
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonConvert.SerializeObject(_data, Formatting.Indented);
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SettingService] 설정 저장 실패: {ex.Message}");
            }
        }

        public void LoadSettings()
        {
            _isLoaded = true;
            try
            {
                string path = SavePaths.GameSettingPath;
                if (!File.Exists(path))
                {
                    _data = new GameSettingData();
                    return;
                }

                string json = File.ReadAllText(path);
                GameSettingData loaded = JsonConvert.DeserializeObject<GameSettingData>(json);
                _data = loaded ?? new GameSettingData();
                _data.MasterVolume = Mathf.Clamp01(_data.MasterVolume);
                _data.MusicVolume = Mathf.Clamp01(_data.MusicVolume);
                _data.SfxVolume = Mathf.Clamp01(_data.SfxVolume);
                if (!Enum.IsDefined(typeof(AntiAliasingOption), _data.AntiAliasing))
                {
                    _data.AntiAliasing = AntiAliasingOption.MSAA4x;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SettingService] 설정 불러오기 실패, 기본값을 사용합니다: {ex.Message}");
                _data = new GameSettingData();
            }
        }
    }
}
