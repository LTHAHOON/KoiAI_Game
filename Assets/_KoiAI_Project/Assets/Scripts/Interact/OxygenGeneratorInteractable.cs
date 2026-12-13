using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace KoiAI.Interact
{
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Player;
    using KoiAI.Rendering;
    using KoiAI.UI;
    using UnityEngine.InputSystem;

    public class OxygenGeneratorInteractable : BaseInteractable<MonitorInteractContext>, IPlayerInteractable, IInteractPromptProvider
    {
        [Header("산소 발생기 설정")]
        [SerializeField]
        private MonitorInteractContext _oxygenConsoleInfo;
        [SerializeField]
        private OxygenGeneratorWindow _oxygenGeneratorWindow;
        [SerializeField]
        private EntityIdentity _entityIdentity;
        [SerializeField]
        private float _closeDelayAfterSuccess = 0.4f;

        [Header("상태 시각화")]
        [SerializeField]
        private GameObject[] _powerOnVisuals;
        [SerializeField]
        private GameObject[] _powerOffVisuals;

        private bool _isOn;
        private bool _isPowerOff;
        private bool _hasSentQuestEvent;
        private EntityIdentity _lastInteractorIdentity;
        private CancellationTokenSource _closeCts;

        public bool IsPowerOff => _isPowerOff;
        public event Action<bool> OnPowerStateChanged;

        private void Awake()
        {
            if (_entityIdentity == null)
            {
                _entityIdentity = GetComponent<EntityIdentity>();
            }

            ApplyPowerVisuals();
        }

        public void Interact(PlayerInteractor playerInteractor)
        {
            if (_isOn || _oxygenGeneratorWindow == null)
            {
                return;
            }

            _lastInteractorIdentity = playerInteractor != null
                ? playerInteractor.GetComponentInParent<EntityIdentity>()
                : null;

            DetectMaskRendererFeature.SetInteractOutlineAlpha(0f);
            _isOn = true;
            _oxygenGeneratorWindow.SetPowerOffState(_isPowerOff);
            _oxygenGeneratorWindow.OnInteractToCheckPin += Interact;
            _oxygenGeneratorWindow.OnCloseRequested += CloseOxygenWindow;
            _oxygenGeneratorWindow.Show();
            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
            InputService.SetEnableActionMap(InputActionMapContext.Monitor);
            PopUpManager.Instance.SetCancelInputHandler(HandleMonitorCancelInput);
        }

        public void OnCompletedSetOutlineRenderer()
        {
            if (!_isOn)
            {
                DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
            }
        }

        public bool TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText)
        {
            promptType = ContextPromptUIType.InteractPrompt;
            description = _isPowerOff ? "산소 발생기 (전원 꺼짐)" : "산소 발생기 제어";
            keyText = InputService.PlayerIA != null
                ? InputService.PlayerIA.Player.Interact.GetBindingDisplayString()
                : string.Empty;
            return true;
        }

        public override void Interact(MonitorInteractContext dataEvent)
        {
            bool canTurnOff = dataEvent.PinCode == _oxygenConsoleInfo.PinCode;
            _oxygenGeneratorWindow?.SetPinResult(canTurnOff);
            if (!canTurnOff)
            {
                Debug.Log("산소 발생기 PinCode가 정확하지 않습니다.");
                return;
            }

            if (!_isPowerOff)
            {
                _isPowerOff = true;
                ApplyPowerVisuals();
                _oxygenGeneratorWindow?.SetPowerOffState(true);
                OnPowerStateChanged?.Invoke(true);
                base.Interact(dataEvent);

                if (!_hasSentQuestEvent && _entityIdentity != null && _entityIdentity.EntityData != null)
                {
                    _hasSentQuestEvent = true;
                    GameplayEvents.OnInteracted?.Invoke(new ObjectiveProgressEventData(_lastInteractorIdentity, _entityIdentity));
                }
            }

            CloseMonitorAfterDelayAsync().Forget();
        }

        private async UniTaskVoid CloseMonitorAfterDelayAsync()
        {
            _closeCts?.Cancel();
            _closeCts?.Dispose();
            _closeCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);

            try
            {
                if (_closeDelayAfterSuccess > 0f)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(_closeDelayAfterSuccess), ignoreTimeScale: true, cancellationToken: _closeCts.Token);
                }

                CloseOxygenWindow();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private bool HandleMonitorCancelInput()
        {
            if (!_isOn)
            {
                return false;
            }

            CloseOxygenWindow();
            return true;
        }

        private void CloseOxygenWindow()
        {
            if (!_isOn)
            {
                return;
            }

            _closeCts?.Cancel();
            _closeCts?.Dispose();
            _closeCts = null;

            DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
            _isOn = false;
            PopUpManager.Instance?.ClearCancelInputHandler(HandleMonitorCancelInput);
            if (_oxygenGeneratorWindow != null)
            {
                _oxygenGeneratorWindow.OnInteractToCheckPin -= Interact;
                _oxygenGeneratorWindow.OnCloseRequested -= CloseOxygenWindow;
                _oxygenGeneratorWindow.Hide();
            }

            if (PopUpManager.CanRestoreGameplayInput)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                InputService.SetEnableActionMap(InputActionMapContext.Player);
            }
        }

        private void ApplyPowerVisuals()
        {
            if (_powerOnVisuals != null)
            {
                foreach (GameObject target in _powerOnVisuals)
                {
                    if (target != null)
                    {
                        target.SetActive(!_isPowerOff);
                    }
                }
            }

            if (_powerOffVisuals != null)
            {
                foreach (GameObject target in _powerOffVisuals)
                {
                    if (target != null)
                    {
                        target.SetActive(_isPowerOff);
                    }
                }
            }
        }

        private void OnDestroy()
        {
            _closeCts?.Cancel();
            _closeCts?.Dispose();
            _closeCts = null;

            if (_oxygenGeneratorWindow != null)
            {
                _oxygenGeneratorWindow.OnInteractToCheckPin -= Interact;
                _oxygenGeneratorWindow.OnCloseRequested -= CloseOxygenWindow;
            }

            if (PopUpManager.Instance != null)
            {
                PopUpManager.Instance.ClearCancelInputHandler(HandleMonitorCancelInput);
            }
        }
    }
}
