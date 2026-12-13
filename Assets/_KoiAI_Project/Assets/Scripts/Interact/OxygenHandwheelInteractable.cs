using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Interact
{
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Player;
    using KoiAI.Rendering;
    using KoiAI.UI;

    public readonly struct OxygenHandwheelContext
    {
        public float Progress { get; }
        public bool IsAirBlocked { get; }

        public OxygenHandwheelContext(float progress, bool isAirBlocked)
        {
            Progress = progress;
            IsAirBlocked = isAirBlocked;
        }
    }

    public class OxygenHandwheelInteractable : BaseInteractable<OxygenHandwheelContext>, IPlayerInteractable, IInteractPromptProvider
    {
        [Header("연결 참조")]
        [SerializeField]
        private OxygenGeneratorInteractable _oxygenGenerator;
        [SerializeField]
        private Transform _wheelTransform;
        [SerializeField]
        private GameObject _uiAnchorTarget;
        [SerializeField]
        private OxygenHandwheelGaugeUI _gaugeUI;
        [SerializeField]
        private EntityIdentity _entityIdentity;

        [Header("휠 회전 및 게이지 설정")]
        [SerializeField]
        private Vector3 _wheelRotationAxis = Vector3.forward;
        [SerializeField]
        private float _totalTargetRotationAngle = 720f;
        [SerializeField, Min(0.05f)]
        private float _chargeSpeed = 0.8f;
        [SerializeField, Range(0.05f, 1f)]
        private float _maxProgressPerTurn = 0.35f;
        [SerializeField, Range(0.05f, 1f)]
        private float _penaltyProgressAmount = 0.2f;
        [SerializeField, Min(0.05f)]
        private float _wheelTurnDuration = 0.35f;
        [SerializeField]
        private Ease _wheelTurnEase = Ease.OutCubic;
        [SerializeField, Min(0f)]
        private float _penaltyCooldown = 0.5f;

        private Vector3 _initialWheelLocalEuler;
        private Tween _wheelRotateTween;
        private bool _isControlling;
        private bool _isHoldingSpace;
        private bool _isAirBlocked;
        private bool _hasSentQuestEvent;
        private float _currentCharge;
        private float _currentProgress;
        private float _penaltyEndTime;
        private EntityIdentity _lastInteractorIdentity;

        public bool IsUnlocked => _oxygenGenerator == null || _oxygenGenerator.IsPowerOff;
        public bool IsAirBlocked => _isAirBlocked;
        public float CurrentProgress => _currentProgress;
        public event Action OnAirBlockedCompleted;

        private void Awake()
        {
            if (_entityIdentity == null)
            {
                _entityIdentity = GetComponent<EntityIdentity>();
            }

            if (_wheelTransform == null)
            {
                _wheelTransform = transform;
            }

            _initialWheelLocalEuler = _wheelTransform.localEulerAngles;
        }

        private void Update()
        {
            if (!_isControlling || _isAirBlocked)
            {
                return;
            }

            if (!_isHoldingSpace || Time.time < _penaltyEndTime)
            {
                return;
            }

            _currentCharge += _chargeSpeed * Time.deltaTime;
            _gaugeUI?.SetCharge(_currentCharge);

            if (_currentCharge >= 1f)
            {
                TriggerOverchargePenalty();
            }
        }

        public void Interact(PlayerInteractor playerInteractor)
        {
            if (!IsUnlocked || _isAirBlocked || _isControlling)
            {
                return;
            }

            _lastInteractorIdentity = playerInteractor != null
                ? playerInteractor.GetComponentInParent<EntityIdentity>()
                : null;

            EnterControlMode();
        }

        public void OnCompletedSetOutlineRenderer()
        {
            if (_isAirBlocked || _isControlling)
            {
                DetectMaskRendererFeature.SetInteractOutlineAlpha(0f);
                return;
            }

            DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
        }

        public bool TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText)
        {
            if (_isAirBlocked || _isControlling)
            {
                promptType = ContextPromptUIType.InteractPrompt;
                description = string.Empty;
                keyText = string.Empty;
                return false;
            }

            keyText = InputService.PlayerIA != null
                ? InputService.PlayerIA.Player.Interact.GetBindingDisplayString()
                : string.Empty;

            if (!IsUnlocked)
            {
                promptType = ContextPromptUIType.LockedInteractPrompt;
                description = "산소 발생기를 먼저 꺼야 합니다";
                return true;
            }

            promptType = ContextPromptUIType.InteractPrompt;
            description = "배관 휠 돌리기";
            return true;
        }

        private void EnterControlMode()
        {
            _isControlling = true;
            _isHoldingSpace = false;
            _currentCharge = 0f;

            DetectMaskRendererFeature.SetInteractOutlineAlpha(0f);
            ContextUI.Hide(ContextPromptUIType.InteractPrompt);
            ContextUI.Hide(ContextPromptUIType.LockedInteractPrompt);

            if (InputService.PlayerIA != null)
            {
                InputService.SetEnableActionMap(InputActionMapContext.Handwheel);
                InputService.PlayerIA.Handwheel.Turn.started += OnTurnStarted;
                InputService.PlayerIA.Handwheel.Turn.canceled += OnTurnCanceled;
            }

            PopUpManager.Instance?.SetCancelInputHandler(HandleCancelInput);
            GameObject anchor = _uiAnchorTarget != null ? _uiAnchorTarget : gameObject;
            _gaugeUI?.Show(anchor, _currentProgress);
        }

        private void ExitControlMode()
        {
            if (!_isControlling)
            {
                return;
            }

            _isControlling = false;
            _isHoldingSpace = false;
            _currentCharge = 0f;

            if (InputService.PlayerIA != null)
            {
                InputService.PlayerIA.Handwheel.Turn.started -= OnTurnStarted;
                InputService.PlayerIA.Handwheel.Turn.canceled -= OnTurnCanceled;
                if (PopUpManager.CanRestoreGameplayInput)
                {
                    InputService.SetEnableActionMap(InputActionMapContext.Player);
                }
            }

            PopUpManager.Instance?.ClearCancelInputHandler(HandleCancelInput);
            _gaugeUI?.Hide();

            if (!_isAirBlocked)
            {
                DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
            }
        }

        private bool HandleCancelInput()
        {
            if (!_isControlling)
            {
                return false;
            }

            ExitControlMode();
            return true;
        }

        private void OnTurnStarted(InputAction.CallbackContext context)
        {
            if (!_isControlling || _isAirBlocked || Time.time < _penaltyEndTime)
            {
                return;
            }

            _isHoldingSpace = true;
            _currentCharge = 0f;
            _gaugeUI?.ShowDefaultHint();
            _gaugeUI?.SetCharge(0f);
        }

        private void OnTurnCanceled(InputAction.CallbackContext context)
        {
            if (!_isControlling || !_isHoldingSpace || _isAirBlocked)
            {
                return;
            }

            _isHoldingSpace = false;
            float gainedProgress = Mathf.Clamp01(_currentCharge) * _maxProgressPerTurn;
            _currentCharge = 0f;
            _gaugeUI?.SetCharge(0f);

            if (gainedProgress <= 0f)
            {
                return;
            }

            _currentProgress = Mathf.Clamp01(_currentProgress + gainedProgress);
            _gaugeUI?.SetProgress(_currentProgress);
            RotateWheelToProgress(_currentProgress);

            if (_currentProgress >= 1f)
            {
                CompleteAirBlock();
            }
        }

        private void TriggerOverchargePenalty()
        {
            _isHoldingSpace = false;
            _currentCharge = 0f;
            _penaltyEndTime = Time.time + _penaltyCooldown;
            _currentProgress = Mathf.Max(0f, _currentProgress - _penaltyProgressAmount);

            RotateWheelToProgress(_currentProgress);
            _gaugeUI?.ShowPenalty(_currentProgress);
        }

        private void RotateWheelToProgress(float progress01)
        {
            if (_wheelTransform == null)
            {
                return;
            }

            Vector3 axis = _wheelRotationAxis.sqrMagnitude > 0f
                ? _wheelRotationAxis.normalized
                : Vector3.forward;
            Vector3 targetEuler = _initialWheelLocalEuler + axis * (_totalTargetRotationAngle * Mathf.Clamp01(progress01));

            _wheelRotateTween?.Kill();
            _wheelRotateTween = _wheelTransform.DOLocalRotate(targetEuler, _wheelTurnDuration, RotateMode.FastBeyond360)
                .SetEase(_wheelTurnEase)
                .SetLink(_wheelTransform.gameObject, LinkBehaviour.KillOnDestroy);
        }

        private void CompleteAirBlock()
        {
            _isAirBlocked = true;
            _gaugeUI?.ShowCompleted();
            base.Interact(new OxygenHandwheelContext(_currentProgress, true));
            OnAirBlockedCompleted?.Invoke();

            if (!_hasSentQuestEvent && _entityIdentity != null && _entityIdentity.EntityData != null)
            {
                _hasSentQuestEvent = true;
                GameplayEvents.OnInteracted?.Invoke(new ObjectiveProgressEventData(_lastInteractorIdentity, _entityIdentity));
            }

            ExitControlMode();
        }

        private void OnDisable()
        {
            ExitControlMode();
        }

        private void OnDestroy()
        {
            _wheelRotateTween?.Kill();
            ExitControlMode();
        }
    }
}
