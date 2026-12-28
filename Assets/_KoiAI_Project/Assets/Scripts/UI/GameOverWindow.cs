using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Input;
    using KoiAI.Player;
    using KoiAI.Quest;
    using KoiAI.Utilities;

    public class GameOverWindow : PopUpWindow_Canvas
    {
        [Header("기본 팝업 설정")]
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private CanvasGroupFadeSettings _fadeSettings = new(0.2f, DG.Tweening.Ease.Linear, true);
        [SerializeField, Min(0f)]
        private float _openDelaySeconds = 0.8f;

        [Header("UI 참조")]
        [SerializeField]
        private TMP_Text _titleText;
        [SerializeField]
        private TMP_Text _subtitleText;
        [SerializeField]
        private Button _retryButton;
        [SerializeField]
        private Button _returnMenuButton;

        [Header("실패 사유 문구")]
        [SerializeField]
        private string _allPlayersDeadSubtitle = "모든 캐릭터가 쓰러졌습니다";
        [SerializeField]
        private string _questFailedSubtitle = "퀘스트 목표 달성에 실패했습니다";

        [Header("연동 대상")]
        [SerializeField]
        private CharacterSwitchController _characterSwitchController;

        [Header("씬 전환 참조")]
        [SerializeField]
        private SceneReference _loadingSceneReference;
        [SerializeField]
        private SceneReference _inGameSceneReference;
        [SerializeField]
        private SceneReference _lobbySceneReference;

        private enum GameOverReason
        {
            AllPlayersDead,
            QuestFailed,
        }

        private static GameOverWindow _activeInstance;

        private bool _initialized;
        private bool _isButtonsBound;
        private bool _isGameOverTriggered;
        private bool _isDeathPending;
        private bool _isTransitioningScene;
        private bool _isCancelHandlerRegistered;
        private bool _needsReopenOnEnable;
        private bool _hasStoppedCharacterControl;
        private Func<bool> _customDeathHandler;
        private Func<bool> _customRetryHandler;

        internal static event Action<Scene> GameOverStarted;

        public static bool IsGameOverFlowActive =>
            _activeInstance != null &&
            (_activeInstance._isGameOverTriggered || _activeInstance._isTransitioningScene);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _activeInstance = null;
            GameOverStarted = null;
        }

        private void Awake()
        {
            CheckOrInitialize();
        }

        private void Start()
        {
            _activeInstance = this;
            QuestEvents.OnQuestFailed += OnQuestFailed;

            if (_characterSwitchController == null)
            {
                Debug.LogError("[GameOverWindow] CharacterSwitchController 참조가 연결되지 않았습니다.", this);
            }
            else
            {
                _characterSwitchController.OnAllPlayersDead += OnAllPlayersDead;
            }

            RecheckAllPlayersDead(gameObject.scene);
        }

        internal static void NotifyCustomDeathFlowStarted(Scene source)
        {
            GameOverStarted?.Invoke(source);
        }

        internal static bool RecheckAllPlayersDead(Scene source)
        {
            GameOverWindow window = _activeInstance;
            if (window == null || window.gameObject.scene != source)
            {
                return false;
            }

            if (window._characterSwitchController != null && window._characterSwitchController.IsAllPlayersDead)
            {
                return window.TriggerGameOver(GameOverReason.AllPlayersDead);
            }

            if (QuestSystem.Instance != null &&
                QuestSystem.Instance.gameObject.scene == source &&
                QuestSystem.Instance.IsCurrentQuestFailed)
            {
                return window.TriggerGameOver(GameOverReason.QuestFailed);
            }

            return false;
        }

        private void OnEnable()
        {
            if (_needsReopenOnEnable &&
                _isGameOverTriggered &&
                !_isTransitioningScene &&
                !AsyncSceneChanger.IsTransitionInProgress)
            {
                RecoverFromFailedTransition();
            }
        }

        private void OnDisable()
        {
            AsyncSceneChanger.NotifyRunnerInvalidated(this);
        }

        private void OnDestroy()
        {
            AsyncSceneChanger.NotifyRunnerInvalidated(this);

            if (_characterSwitchController != null)
            {
                _characterSwitchController.OnAllPlayersDead -= OnAllPlayersDead;
            }

            QuestEvents.OnQuestFailed -= OnQuestFailed;

            UnbindButtons();
            ClearCancelHandler();
            PopUpManager.Instance?.RemovePopUpFromStack(this);

            if (_activeInstance == this)
            {
                _activeInstance = null;
            }

            InputService.ReleaseInputLock(this);

            if (_isGameOverTriggered && !_isTransitioningScene)
            {
                CharacterSwitchController switchController = _hasStoppedCharacterControl ? _characterSwitchController : null;
                _hasStoppedCharacterControl = false;
                RestoreInputWithoutWindow(gameObject.scene, switchController);

                // 씬 종료 시 입력 복구를 건너뛰어도 게임 오버로 멈춘 시간은 해제한다.
                if (Time.timeScale == 0f)
                {
                    Time.timeScale = 1f;
                }
            }
        }

        /// <summary>
        /// 최종 보스전 등 특수 사망 재시작 흐름을 우선 처리할 수 있는 선택적 훅.
        /// 핸들러가 true를 반환하면 기본 게임오버 팝업 흐름을 생략한다.
        /// </summary>
        public void SetCustomDeathHandler(Func<bool> customDeathHandler)
        {
            _customDeathHandler = customDeathHandler;
        }

        public void ClearCustomDeathHandler(Func<bool> customDeathHandler)
        {
            if (_customDeathHandler == customDeathHandler)
            {
                _customDeathHandler = null;
            }
        }

        /// <summary>
        /// 게임오버 팝업에서 '다시 시작'을 선택했을 때 씬 재로드 대신 특수 재시작(예: 최종 보스전 재도전)을 수행하는 훅.
        /// </summary>
        public void SetCustomRetryHandler(Func<bool> customRetryHandler)
        {
            _customRetryHandler = customRetryHandler;
        }

        public void ClearCustomRetryHandler(Func<bool> customRetryHandler)
        {
            if (_customRetryHandler == customRetryHandler)
            {
                _customRetryHandler = null;
            }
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

        private void OnAllPlayersDead()
        {
            TriggerGameOver(GameOverReason.AllPlayersDead);
        }

        private void OnQuestFailed(QuestData _)
        {
            TriggerGameOver(GameOverReason.QuestFailed);
        }

        private bool TriggerGameOver(GameOverReason reason)
        {
            if (_isGameOverTriggered || _isTransitioningScene)
            {
                return true;
            }

            if (AsyncSceneChanger.IsTransitionInProgress)
            {
                if (!_isDeathPending)
                {
                    _isDeathPending = true;
                    RecheckAfterTransitionAsync(destroyCancellationToken).Forget();
                }
                return false;
            }

            // Pause 롤백에서 먼저 재확인한 경우 대기 중인 알림도 함께 소비한다.
            _isDeathPending = false;
            if (reason == GameOverReason.AllPlayersDead &&
                _customDeathHandler != null &&
                _customDeathHandler())
            {
                return true;
            }

            _isGameOverTriggered = true;
            ApplySubtitleForReason(reason);
            InputService.AcquireInputLock(this, InputLockMode.DisableAll);
            GameOverStarted?.Invoke(gameObject.scene);
            PopUpManager.Instance?.CloseAllPopUps();
            RegisterCancelHandler();

            if (reason == GameOverReason.AllPlayersDead && _customRetryHandler == null)
            {
                QuestSystem.Instance?.FailCurrentQuest();
            }

            if (_characterSwitchController != null)
            {
                _characterSwitchController.StopControlForGameOver();
                _hasStoppedCharacterControl = true;
            }

            OpenAfterDelayAsync(destroyCancellationToken).Forget();
            return true;
        }

        private void ApplySubtitleForReason(GameOverReason reason)
        {
            if (_subtitleText == null)
            {
                return;
            }

            string subtitle = reason == GameOverReason.QuestFailed
                ? _questFailedSubtitle
                : _allPlayersDeadSubtitle;
            if (!string.IsNullOrEmpty(subtitle))
            {
                _subtitleText.text = subtitle;
            }
        }

        private async UniTask RecheckAfterTransitionAsync(CancellationToken cancellationToken)
        {
            bool canceled = await UniTask.WaitWhile(() => AsyncSceneChanger.IsTransitionInProgress,
                cancellationToken: cancellationToken).SuppressCancellationThrow();
            if (canceled || !_isDeathPending)
            {
                return;
            }

            _isDeathPending = false;
            if (Application.isPlaying && _activeInstance == this && SceneManager.GetActiveScene() == gameObject.scene)
            {
                RecheckAllPlayersDead(gameObject.scene);
            }
        }

        private async UniTaskVoid OpenAfterDelayAsync(CancellationToken cancellationToken)
        {
            try
            {
                if (_openDelaySeconds > 0f)
                {
                    await UniTask.Delay(
                        TimeSpan.FromSeconds(_openDelaySeconds),
                        DelayType.UnscaledDeltaTime,
                        cancellationToken: cancellationToken);
                }

                if (AsyncSceneChanger.IsTransitionInProgress)
                {
                    await UniTask.WaitWhile(() => AsyncSceneChanger.IsTransitionInProgress,
                        cancellationToken: cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (cancellationToken.IsCancellationRequested || _isTransitioningScene)
            {
                return;
            }

            PopUpManager popUpManager = PopUpManager.Instance;
            if (popUpManager == null)
            {
                Debug.LogError("[GameOverWindow] PopUpManager 인스턴스를 찾을 수 없습니다.", this);
                return;
            }

            popUpManager.CloseAllPopUps();
            popUpManager.ChangePopUpState(PopUpState.Open, this);
        }

        public override void OnBeginOpen()
        {
            if (_isTransitioningScene || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            CheckOrInitialize();
            RestoreGameOverInteractiveState();
        }

        private void RestoreGameOverInteractiveState()
        {
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
            InputService.AcquireInputLock(this, InputLockMode.DisableAll);
            RegisterCancelHandler();

            SetButtonsInteractable(true);
            BindButtons();
        }

        public override void OnBeginClose()
        {
            UnbindButtons();
            ClearCancelHandler();
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            CheckOrInitialize();
            canvasGroup = _canvasGroup;
            settings = new CanvasGroupFadeSettings(_fadeSettings.Duration, _fadeSettings.Ease, true);
            return _canvasGroup != null;
        }

        private bool BlockCancelInput()
        {
            return true;
        }

        private void RegisterCancelHandler()
        {
            if (_isCancelHandlerRegistered || PopUpManager.Instance == null)
            {
                return;
            }

            PopUpManager.Instance.SetCancelInputHandler(BlockCancelInput);
            _isCancelHandlerRegistered = true;
        }

        private void ClearCancelHandler()
        {
            if (!_isCancelHandlerRegistered)
            {
                return;
            }

            if (PopUpManager.Instance != null)
            {
                PopUpManager.Instance.ClearCancelInputHandler(BlockCancelInput);
            }

            _isCancelHandlerRegistered = false;
        }

        private void BindButtons()
        {
            if (_isButtonsBound)
            {
                return;
            }

            if (_retryButton != null)
            {
                _retryButton.onClick.AddListener(OnClickRetryButton);
            }

            if (_returnMenuButton != null)
            {
                _returnMenuButton.onClick.AddListener(OnClickReturnMenuButton);
            }

            _isButtonsBound = true;
        }

        private void UnbindButtons()
        {
            if (!_isButtonsBound)
            {
                return;
            }

            if (_retryButton != null)
            {
                _retryButton.onClick.RemoveListener(OnClickRetryButton);
            }

            if (_returnMenuButton != null)
            {
                _returnMenuButton.onClick.RemoveListener(OnClickReturnMenuButton);
            }

            _isButtonsBound = false;
        }

        private void SetButtonsInteractable(bool interactable)
        {
            if (_retryButton != null)
            {
                _retryButton.interactable = interactable;
            }

            if (_returnMenuButton != null)
            {
                _returnMenuButton.interactable = interactable;
            }
        }

        private void OnClickRetryButton()
        {
            if (_isTransitioningScene || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            if (_customRetryHandler != null)
            {
                UnbindButtons();
                SetButtonsInteractable(false);
                ClearCancelHandler();
                if (PopUpManager.Instance != null)
                {
                    PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);
                }

                _isGameOverTriggered = false;
                _isDeathPending = false;
                _needsReopenOnEnable = false;
                _hasStoppedCharacterControl = false;
                Time.timeScale = 1f;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                InputService.ReleaseInputLock(this);

                if (_customRetryHandler())
                {
                    return;
                }
            }

            if (_loadingSceneReference == null || string.IsNullOrEmpty(_loadingSceneReference.ScenePath) ||
                _inGameSceneReference == null || string.IsNullOrEmpty(_inGameSceneReference.ScenePath))
            {
                Debug.LogError("[GameOverWindow] LoadingScene 또는 InGameScene 참조가 설정되지 않았습니다.", this);
                return;
            }

            if (SceneUtility.GetBuildIndexByScenePath(_loadingSceneReference.ScenePath) < 0 ||
                SceneUtility.GetBuildIndexByScenePath(_inGameSceneReference.ScenePath) < 0)
            {
                Debug.LogError("[GameOverWindow] LoadingScene 또는 InGameScene이 Build Settings에 등록되지 않았습니다.", this);
                return;
            }

            BeginSceneTransitionAsync(
                _inGameSceneReference,
                skipStartCutScene: true,
                CursorLockMode.Locked,
                transitionCursorVisible: false).Forget();
        }

        private void OnClickReturnMenuButton()
        {
            if (_isTransitioningScene || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            if (_loadingSceneReference == null || string.IsNullOrEmpty(_loadingSceneReference.ScenePath) ||
                _lobbySceneReference == null || string.IsNullOrEmpty(_lobbySceneReference.ScenePath))
            {
                Debug.LogError("[GameOverWindow] LoadingScene 또는 LobbyScene 참조가 설정되지 않았습니다.", this);
                return;
            }

            if (SceneUtility.GetBuildIndexByScenePath(_loadingSceneReference.ScenePath) < 0 ||
                SceneUtility.GetBuildIndexByScenePath(_lobbySceneReference.ScenePath) < 0)
            {
                Debug.LogError("[GameOverWindow] LoadingScene 또는 LobbyScene이 Build Settings에 등록되지 않았습니다.", this);
                return;
            }

            BeginSceneTransitionAsync(
                _lobbySceneReference,
                skipStartCutScene: false,
                CursorLockMode.None,
                transitionCursorVisible: true).Forget();
        }

        private async UniTaskVoid BeginSceneTransitionAsync(
            SceneReference nextScene,
            bool skipStartCutScene,
            CursorLockMode transitionCursorLockMode,
            bool transitionCursorVisible)
        {
            Scene source = gameObject.scene;
            CharacterSwitchController switchController = _hasStoppedCharacterControl ? _characterSwitchController : null;
            _isTransitioningScene = true;
            _needsReopenOnEnable = false;
            UnbindButtons();
            SetButtonsInteractable(false);
            ClearCancelHandler();

            if (PopUpManager.Instance != null)
            {
                PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);
            }

            Time.timeScale = 1f;
            Cursor.lockState = transitionCursorLockMode;
            Cursor.visible = transitionCursorVisible;
            InputService.SetEnableActionMap(InputActionMapContext.Global);

            LoadingScreenNavigation.SetNextScene(nextScene, skipStartCutScene);

            bool succeeded = false;
            try
            {
                IAsyncSceneChangeHandler sceneChangeHandler = AsyncSceneChanger.CreateAsyncSceneLoadHandler();
                succeeded = await sceneChangeHandler
                    .SetLoadSceneMode(LoadSceneMode.Additive)
                    .StartChangeSceneAsync(this, _loadingSceneReference, true);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                succeeded = false;
            }

            if (!succeeded)
            {
                if (!this)
                {
                    if (!AsyncSceneChanger.IsTransitionInProgress)
                    {
                        LoadingScreenNavigation.Clear();
                    }
                    RestoreInputWithoutWindow(source, switchController);
                    return;
                }

                RecoverFromFailedTransition();
            }
        }

        private static void RestoreInputWithoutWindow(Scene source, CharacterSwitchController switchController = null)
        {
            if (!Application.isPlaying || !source.isLoaded || SceneManager.GetActiveScene() != source ||
                !PopUpManager.CanRestoreGameplayInput)
            {
                return;
            }

            if (switchController != null && switchController.gameObject.scene == source)
            {
                switchController.RestoreControlAfterGameOver();
            }

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            InputService.SetEnableActionMap(InputActionMapContext.Player);
        }

        private void RecoverFromFailedTransition()
        {
            _isTransitioningScene = false;
            if (!AsyncSceneChanger.IsTransitionInProgress)
            {
                LoadingScreenNavigation.Clear();
            }

            if (!this || !Application.isPlaying || !_isGameOverTriggered)
            {
                return;
            }

            if (!isActiveAndEnabled)
            {
                _needsReopenOnEnable = true;
                RestoreGameOverInteractiveState();
                return;
            }

            _needsReopenOnEnable = false;
            CheckOrInitialize();

            PopUpManager popUpManager = PopUpManager.Instance;
            if (popUpManager != null)
            {
                popUpManager.ChangePopUpState(PopUpState.Open, this);
            }
            else if (_canvasGroup != null)
            {
                _canvasGroup.gameObject.SetActive(true);
                _canvasGroup.alpha = 1f;
                _canvasGroup.interactable = true;
                _canvasGroup.blocksRaycasts = true;
            }

            RestoreGameOverInteractiveState();
        }
    }
}
