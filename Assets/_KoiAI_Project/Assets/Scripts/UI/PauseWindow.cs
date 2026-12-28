using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Utilities;

    public class PauseWindow : PopUpWindow_Canvas
    {
        [Header("기본 팝업 설정")]
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private CanvasGroupFadeSettings _fadeSettings = new(0.2f, DG.Tweening.Ease.Linear, true);
        [SerializeField]
        private List<CanvasGroup> _hidingCanvasGroups = new();

        [Header("버튼 및 연결 창")]
        [SerializeField]
        private Button _controlsButton;
        [SerializeField]
        private Button _settingButton;
        [SerializeField]
        private Button _returnMenuButton;
        [SerializeField]
        private Button _closeButton;
        [SerializeField]
        private InGameControlsWindow _controlsWindow;
        [SerializeField]
        private InGameSettingWindow _settingWindow;

        [Header("메뉴 복귀 씬 참조")]
        [SerializeField]
        private SceneReference _loadingSceneReference;
        [SerializeField]
        private SceneReference _lobbySceneReference;

        private bool _initialized;
        private bool _isInputBound;
        private bool _isButtonsBound;
        private bool _isReturningToMenu;
        private bool _reopenOnEnable;
        private float _previousTimeScale = 1f;

        private void Awake()
        {
            CheckOrInitialize();
        }

        private void Start()
        {
            SettingService.EnsureInstance();
            BindPauseInput();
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

        private void BindPauseInput()
        {
            if (_isInputBound || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Global.Pause.performed += OnPauseInputPerformed;
            _isInputBound = true;
        }

        private void UnbindPauseInput()
        {
            if (!_isInputBound || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Global.Pause.performed -= OnPauseInputPerformed;
            _isInputBound = false;
        }

        private void OnPauseInputPerformed(InputAction.CallbackContext context)
        {
            if (_isReturningToMenu || GameOverWindow.IsGameOverFlowActive || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.IsCutScenePlaying)
            {
                return;
            }

            PopUpManager popUpManager = PopUpManager.Instance;
            if (popUpManager == null)
            {
                return;
            }

            PopUpWindow topWindow = popUpManager.TopPopUpWindow;
            if (topWindow == null)
            {
                popUpManager.ChangePopUpState(PopUpState.Open, this);
                return;
            }

            if (topWindow == this)
            {
                popUpManager.ChangePopUpState(PopUpState.Close, this);
                return;
            }

            if (_settingWindow != null && topWindow == _settingWindow)
            {
                popUpManager.ChangePopUpState(PopUpState.Close, _settingWindow);
                return;
            }

            if (_controlsWindow != null && topWindow == _controlsWindow)
            {
                popUpManager.ChangePopUpState(PopUpState.Close, _controlsWindow);
            }
        }

        public override void OnBeginOpen()
        {
            if (GameOverWindow.IsGameOverFlowActive || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            CheckOrInitialize();
            _previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;

            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
            InputService.SetEnableActionMap(InputActionMapContext.Global);

            foreach (CanvasGroup hudGroup in _hidingCanvasGroups)
            {
                if (hudGroup != null)
                {
                    PopUpManager.Instance.ChangeCanvasGroupState(PopUpState.Close, hudGroup, _fadeSettings);
                }
            }

            BindButtons();
        }

        public override void OnBeginClose()
        {
            if (_settingWindow != null &&
                _settingWindow.GetIPopUpWindowContainer().CurrentPopUpState == PopUpState.Open)
            {
                PopUpManager.Instance.ChangePopUpState(PopUpState.Close, _settingWindow);
            }

            if (_controlsWindow != null &&
                _controlsWindow.GetIPopUpWindowContainer().CurrentPopUpState == PopUpState.Open)
            {
                PopUpManager.Instance.ChangePopUpState(PopUpState.Close, _controlsWindow);
            }

            UnbindButtons();

            if (!_isReturningToMenu)
            {
                foreach (CanvasGroup hudGroup in _hidingCanvasGroups)
                {
                    if (hudGroup != null)
                    {
                        PopUpManager.Instance.ChangeCanvasGroupState(PopUpState.Open, hudGroup, _fadeSettings);
                    }
                }
            }
        }

        public override void OnCompleteClose()
        {
            if (_isReturningToMenu || !PopUpManager.CanRestoreGameplayInput)
            {
                return;
            }

            Time.timeScale = _previousTimeScale > 0f ? _previousTimeScale : 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            InputService.SetEnableActionMap(InputActionMapContext.Player);
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            CheckOrInitialize();
            canvasGroup = _canvasGroup;
            settings = _fadeSettings;
            return _canvasGroup != null;
        }

        private void BindButtons()
        {
            if (_isButtonsBound)
            {
                return;
            }

            if (_controlsButton != null)
            {
                _controlsButton.onClick.AddListener(OnClickControlsButton);
            }

            if (_settingButton != null)
            {
                _settingButton.onClick.AddListener(OnClickSettingButton);
            }

            if (_returnMenuButton != null)
            {
                _returnMenuButton.onClick.AddListener(OnClickReturnMenuButton);
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.AddListener(OnClickCloseButton);
            }

            _isButtonsBound = true;
        }

        private void UnbindButtons()
        {
            if (!_isButtonsBound)
            {
                return;
            }

            if (_controlsButton != null)
            {
                _controlsButton.onClick.RemoveListener(OnClickControlsButton);
            }

            if (_settingButton != null)
            {
                _settingButton.onClick.RemoveListener(OnClickSettingButton);
            }

            if (_returnMenuButton != null)
            {
                _returnMenuButton.onClick.RemoveListener(OnClickReturnMenuButton);
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(OnClickCloseButton);
            }

            _isButtonsBound = false;
        }

        private void OnClickControlsButton()
        {
            if (_isReturningToMenu || GameOverWindow.IsGameOverFlowActive || _controlsWindow == null)
            {
                return;
            }

            PopUpManager.Instance.ChangePopUpState(PopUpState.Open, _controlsWindow);
        }

        private void OnClickSettingButton()
        {
            if (_isReturningToMenu || GameOverWindow.IsGameOverFlowActive || _settingWindow == null)
            {
                return;
            }

            PopUpManager.Instance.ChangePopUpState(PopUpState.Open, _settingWindow);
        }

        private void OnClickReturnMenuButton()
        {
            if (!isActiveAndEnabled || _isReturningToMenu || GameOverWindow.IsGameOverFlowActive || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            if (_loadingSceneReference == null || string.IsNullOrEmpty(_loadingSceneReference.ScenePath) ||
                _lobbySceneReference == null || string.IsNullOrEmpty(_lobbySceneReference.ScenePath))
            {
                Debug.LogError("[PauseWindow] LoadingScene 또는 LobbyScene 참조가 설정되지 않았습니다.");
                return;
            }

            if (SceneUtility.GetBuildIndexByScenePath(_loadingSceneReference.ScenePath) < 0 ||
                SceneUtility.GetBuildIndexByScenePath(_lobbySceneReference.ScenePath) < 0)
            {
                Debug.LogError("[PauseWindow] LoadingScene 또는 LobbyScene이 Build Settings에 등록되지 않았습니다.", this);
                return;
            }

            _isReturningToMenu = true;
            SetButtonsInteractable(false);

            if (_settingWindow != null &&
                _settingWindow.GetIPopUpWindowContainer().CurrentPopUpState == PopUpState.Open)
            {
                PopUpManager.Instance.ChangePopUpState(PopUpState.Close, _settingWindow);
            }

            if (_controlsWindow != null &&
                _controlsWindow.GetIPopUpWindowContainer().CurrentPopUpState == PopUpState.Open)
            {
                PopUpManager.Instance.ChangePopUpState(PopUpState.Close, _controlsWindow);
            }

            PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            InputService.SetEnableActionMap(InputActionMapContext.Global);

            LoadingScreenNavigation.SetNextScene(_lobbySceneReference);

            ReturnToMenuAsync(gameObject.scene).Forget();
        }

        private async UniTaskVoid ReturnToMenuAsync(Scene source)
        {
            try
            {
                if (await AsyncSceneChanger.CreateAsyncSceneLoadHandler()
                    .SetLoadSceneMode(LoadSceneMode.Additive)
                    .StartChangeSceneAsync(this, _loadingSceneReference, true))
                {
                    return;
                }
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }

            if (!Application.isPlaying || AsyncSceneChanger.IsTransitionInProgress || SceneManager.GetActiveScene() != source)
            {
                return;
            }

            LoadingScreenNavigation.Clear();
            // 전환 중 전멸 알림이 이미 소비되었을 수 있으므로 일시정지 복구보다 먼저 확인한다.
            bool deathHandled = GameOverWindow.RecheckAllPlayersDead(source);
            if (!this)
            {
                if (PopUpManager.CanRestoreGameplayInput)
                {
                    InputService.SetEnableActionMap(InputActionMapContext.Player);
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                return;
            }

            _isReturningToMenu = false;
            SetButtonsInteractable(true);
            if (!deathHandled && !GameOverWindow.IsGameOverFlowActive)
            {
                InputService.SetEnableActionMap(InputActionMapContext.Global);
                _reopenOnEnable = true;
                TryReopenPause();
            }
        }

        private void OnEnable()
        {
            TryReopenPause();
        }

        private void TryReopenPause()
        {
            if (!_reopenOnEnable || !isActiveAndEnabled)
            {
                return;
            }

            _reopenOnEnable = false;
            if (PopUpManager.CanRestoreGameplayInput && PopUpManager.Instance != null)
            {
                PopUpManager.Instance.ChangePopUpState(PopUpState.Open, this);
            }
        }

        private void OnClickCloseButton()
        {
            if (_isReturningToMenu || GameOverWindow.IsGameOverFlowActive)
            {
                return;
            }

            PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);
        }

        private void SetButtonsInteractable(bool interactable)
        {
            if (_controlsButton != null) _controlsButton.interactable = interactable;
            if (_settingButton != null) _settingButton.interactable = interactable;
            if (_returnMenuButton != null) _returnMenuButton.interactable = interactable;
            if (_closeButton != null) _closeButton.interactable = interactable;
        }

        private void OnDisable()
        {
            AsyncSceneChanger.NotifyRunnerInvalidated(this);
        }

        private void OnDestroy()
        {
            AsyncSceneChanger.NotifyRunnerInvalidated(this);
            UnbindPauseInput();
            UnbindButtons();
            if (Time.timeScale == 0f && !_isReturningToMenu && !GameOverWindow.IsGameOverFlowActive)
            {
                Time.timeScale = 1f;
            }
        }
    }
}
