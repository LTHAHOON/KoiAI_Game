using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Core
{
    using KoiAI.Input;
    using KoiAI.Rendering;
    using KoiAI.UI;

    /// <summary>
    /// 항법 컴퓨터가 공유하는 단일 컨트롤러.
    /// 목적지 선택, 5초 확정 카운트다운(취소 가능), 확정된 Corvis 선택 시 탈출 시퀀스 시작을 담당한다.
    /// </summary>
    public sealed class ShipNavigationController : MonoBehaviour
    {
        [SerializeField]
        private ShipNavigationWindow _window;
        [SerializeField]
        private EndingSequenceController _endingSequence;
        [SerializeField, Min(1f)]
        private float _countdownSeconds = 5f;
        [SerializeField]
        private NavigationDestination _initialDestination = NavigationDestination.Earth;

        private NavigationDestination _currentDestination;
        private NavigationDestination _pendingDestination;
        private NavigationDestination _destinationBeforeEscape;
        private string _terminalName = string.Empty;
        private string _notice = string.Empty;
        private bool _isOpen;
        private bool _isCountingDown;
        private bool _isEscapeStarted;
        private bool _isSubscribed;
        private CancellationTokenSource _countdownCts;
        private InputAction _pauseAction;

        public bool IsOpen => _isOpen;
        public bool IsCountingDown => _isCountingDown;
        public bool IsEscapeStarted => _isEscapeStarted;
        public NavigationDestination CurrentDestination => _currentDestination;

        private void Awake()
        {
            _currentDestination = _initialDestination;
            if (_endingSequence)
            {
                _endingSequence.PresentationAborted += OnEndingPresentationAborted;
            }
        }

        private void OnDestroy()
        {
            if (_endingSequence)
            {
                _endingSequence.PresentationAborted -= OnEndingPresentationAborted;
            }

            ReleaseCountdown();
            Unsubscribe();
            if (_isOpen && PopUpManager.Instance != null)
            {
                PopUpManager.Instance.ClearCancelInputHandler(HandleCancelInput);
            }
        }

        public bool TryOpen(string terminalName)
        {
            if (_isOpen || _isEscapeStarted || !_window || PopUpManager.Instance == null)
            {
                return false;
            }

            if (GameOverWindow.IsGameOverFlowActive)
            {
                return false;
            }

            _terminalName = terminalName ?? string.Empty;
            _notice = string.Empty;
            _isCountingDown = false;

            Subscribe();
            if (!_window.Open(BuildData()))
            {
                Unsubscribe();
                return false;
            }

            _isOpen = true;
            DetectMaskRendererFeature.SetInteractOutlineAlpha(0f);
            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
            InputService.SetEnableActionMap(InputActionMapContext.Monitor);
            PopUpManager.Instance.SetCancelInputHandler(HandleCancelInput);
            return true;
        }

        private void Subscribe()
        {
            if (_isSubscribed)
            {
                return;
            }

            _isSubscribed = true;
            _window.DestinationRequested += OnDestinationRequested;
            _window.Closed += OnWindowClosed;
            if (InputService.PlayerIA != null)
            {
                _pauseAction = InputService.PlayerIA.Global.Pause;
                _pauseAction.performed += OnPauseInput;
            }
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed)
            {
                return;
            }

            _isSubscribed = false;
            if (_pauseAction != null)
            {
                _pauseAction.performed -= OnPauseInput;
                _pauseAction = null;
            }

            if (_window)
            {
                _window.DestinationRequested -= OnDestinationRequested;
                _window.Closed -= OnWindowClosed;
            }
        }

        private void OnPauseInput(InputAction.CallbackContext context)
        {
            if (_isCountingDown && PopUpManager.Instance?.TopPopUpWindow == _window)
            {
                HandleCancelInput();
            }
        }

        private bool HandleCancelInput()
        {
            if (!_isOpen)
            {
                return false;
            }

            if (_isCountingDown)
            {
                CancelCountdown("항로 변경이 취소되었습니다.");
                return true;
            }

            if (!_isEscapeStarted)
            {
                _window.Close();
            }

            return true;
        }

        private void OnDestinationRequested(NavigationDestination destination)
        {
            if (!_isOpen || _isEscapeStarted)
            {
                return;
            }

            if (_isCountingDown)
            {
                // 진행 중인 목적지를 다시 누르면 무시하고, 다른 목적지를 누르면 변경을 취소한다.
                if (destination != _pendingDestination)
                {
                    CancelCountdown("항로 변경이 취소되었습니다.");
                }
                return;
            }

            if (destination == _currentDestination)
            {
                _notice = $"이미 현재 목적지입니다: {GetDestinationName(destination)}";
                Refresh();
                return;
            }

            StartCountdown(destination);
        }

        private void StartCountdown(NavigationDestination destination)
        {
            ReleaseCountdown();
            _pendingDestination = destination;
            _isCountingDown = true;
            _countdownCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunCountdownAsync(destination, _countdownCts.Token).Forget();
        }

        private async UniTaskVoid RunCountdownAsync(NavigationDestination destination, CancellationToken token)
        {
            // 일시정지(timeScale 0) 중에는 카운트다운도 멈추도록 게임 시간을 사용한다.
            float remaining = _countdownSeconds;
            int shownSeconds = -1;
            while (remaining > 0f)
            {
                int seconds = Mathf.CeilToInt(remaining);
                if (seconds != shownSeconds)
                {
                    shownSeconds = seconds;
                    _notice = $"{GetDestinationName(destination)} 항로 확정까지 {seconds}초\n취소: 다른 목적지 선택 / ESC";
                    Refresh();
                }

                if (await UniTask.Yield(PlayerLoopTiming.Update, token).SuppressCancellationThrow())
                {
                    return;
                }

                remaining -= Time.deltaTime;
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            ConfirmDestination(destination);
        }

        private void ConfirmDestination(NavigationDestination destination)
        {
            if (!_isOpen || !_isCountingDown || GameOverWindow.IsGameOverFlowActive ||
                _window.GetPopUpWindowContainer()?.CurrentPopUpState != PopUpState.Open)
            {
                CancelCountdown(string.Empty);
                return;
            }

            ReleaseCountdown();
            _isCountingDown = false;

            if (destination == NavigationDestination.Corvis)
            {
                if (!_endingSequence)
                {
                    Debug.LogError("[ShipNavigationController] EndingSequenceController 참조가 없어 탈출을 시작할 수 없습니다.", this);
                    _notice = "항법 시스템 오류: 탈출 시퀀스를 시작할 수 없습니다.";
                    Refresh();
                    return;
                }

                _isEscapeStarted = true;
                // 창이 완전히 닫힌 뒤(OnWindowClosed) 탈출 시퀀스를 시작한다.
                _window.Close();
                return;
            }

            _currentDestination = destination;
            _notice = $"항로가 {GetDestinationName(destination)}(으)로 변경되었습니다.";
            Refresh();
        }

        private void CancelCountdown(string notice)
        {
            ReleaseCountdown();
            _isCountingDown = false;
            _notice = notice;
            Refresh();
        }

        private void ReleaseCountdown()
        {
            if (_countdownCts == null)
            {
                return;
            }

            _countdownCts.Cancel();
            _countdownCts.Dispose();
            _countdownCts = null;
        }

        private void OnWindowClosed()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            if (_isCountingDown)
            {
                ReleaseCountdown();
                _isCountingDown = false;
            }

            Unsubscribe();
            if (PopUpManager.Instance != null)
            {
                PopUpManager.Instance.ClearCancelInputHandler(HandleCancelInput);
            }
            DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);

            if (_isEscapeStarted)
            {
                _destinationBeforeEscape = _currentDestination;
                _currentDestination = NavigationDestination.Corvis;
                if (_endingSequence && _endingSequence.TryBegin())
                {
                    return;
                }

                OnEndingPresentationAborted();
            }

            if (PopUpManager.CanRestoreGameplayInput)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                InputService.SetEnableActionMap(InputActionMapContext.Player);
            }
        }

        private void OnEndingPresentationAborted()
        {
            if (_isEscapeStarted)
            {
                _isEscapeStarted = false;
                _currentDestination = _destinationBeforeEscape;
            }
        }

        private void Refresh()
        {
            if (_isOpen && _window)
            {
                _window.Bind(BuildData());
            }
        }

        private ShipNavigationData BuildData()
        {
            string status = string.IsNullOrEmpty(_notice)
                ? $"현재 목적지: {GetDestinationName(_currentDestination)}\n목적지를 선택하세요."
                : _notice;
            return new ShipNavigationData(_terminalName, status, true, true);
        }

        private static string GetDestinationName(NavigationDestination destination)
        {
            return destination == NavigationDestination.Corvis ? "코르비스" : "지구";
        }
    }
}
