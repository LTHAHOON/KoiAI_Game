using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Interact;
    using KoiAI.Utilities;
    using KoiAI.Utilities.FadeInOutColor;

    public class OxygenGeneratorWindow : PopUpWindow_Canvas
    {
        [Header("기본 팝업 설정")]
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private CanvasGroupFadeSettings _fadeSettings = new(0.3f, DG.Tweening.Ease.Linear, true);
        [SerializeField]
        private List<CanvasGroup> _hidingCanvasGroups = new();

        [Header("산소 발생기 제어 UI")]
        [SerializeField]
        private GameObject _controlPanel;
        [SerializeField]
        private Button _turnOffButton;
        [SerializeField]
        private Button _closeButton;
        [SerializeField]
        private TMP_Text _statusText;
        [SerializeField]
        private string _powerOnStatusText = "산소 발생기 가동 중";
        [SerializeField]
        private string _powerOffStatusText = "산소 발생기 전원 차단됨";

        [Header("패스워드 입력 UI")]
        [SerializeField]
        private GameObject _pinPanel;
        [SerializeField]
        private PinCodeInputField _hiddenInputField_Code;
        [SerializeField]
        private TMP_Text[] _pinCodes;
        [SerializeField]
        private RectTransform _pinCodeBar;
        [SerializeField]
        private float _pinCodeOffset = 150f;
        [SerializeField]
        private TMP_Text _pinNotificationText;
        [SerializeField]
        private string _pinInputNotification = "암호를 입력해주세요.";
        [SerializeField]
        private string _pinFailedNotification = "암호가 올바르지 않습니다. 다시 시도하세요.";

        private bool _initialized;
        private bool _isPowerOff;
        private bool _isButtonsBound;
        private bool _isPinInputActive;
        private FadeInOutImageColor _pinCodeBarFade;
        private Vector2 _pinCodeBarInitialPosition;
        private CancellationTokenSource _hiddenInputFieldToken;

        public event Action<MonitorInteractContext> OnInteractToCheckPin;
        public event Action OnCloseRequested;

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
            if (_pinCodeBar != null)
            {
                _pinCodeBarInitialPosition = _pinCodeBar.anchoredPosition;
                _pinCodeBarFade = _pinCodeBar.GetComponent<FadeInOutImageColor>();
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.gameObject.SetActive(false);
            }

            if (_pinPanel != null)
            {
                _pinPanel.SetActive(false);
            }
        }

        public void Show()
        {
            CheckOrInitialize();
            PopUpManager.Instance.ChangePopUpState(PopUpState.Open, this);
        }

        public void Hide()
        {
            PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);
        }

        public void SetPowerOffState(bool isPowerOff)
        {
            _isPowerOff = isPowerOff;
            RefreshView();
        }

        public void SetPinResult(bool isSuccess)
        {
            if (!isSuccess && _pinNotificationText != null)
            {
                _pinNotificationText.SetText(_pinFailedNotification);
            }
        }

        public override void OnBeginOpen()
        {
            CheckOrInitialize();
            foreach (CanvasGroup hudGroup in _hidingCanvasGroups)
            {
                if (hudGroup != null)
                {
                    PopUpManager.Instance.ChangeCanvasGroupState(PopUpState.Close, hudGroup, _fadeSettings);
                }
            }

            BindButtons();
            ShowControlPanel();
            RefreshView();
        }

        public override void OnBeginClose()
        {
            DeactivatePinInput();
            UnbindButtons();

            foreach (CanvasGroup hudGroup in _hidingCanvasGroups)
            {
                if (hudGroup != null)
                {
                    PopUpManager.Instance.ChangeCanvasGroupState(PopUpState.Open, hudGroup, _fadeSettings);
                }
            }
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            CheckOrInitialize();
            canvasGroup = _canvasGroup;
            settings = _fadeSettings;
            return _canvasGroup != null;
        }

        private void ShowControlPanel()
        {
            DeactivatePinInput();
            if (_pinPanel != null)
            {
                _pinPanel.SetActive(false);
            }

            if (_controlPanel != null)
            {
                _controlPanel.SetActive(true);
            }
            else
            {
                if (_turnOffButton != null) _turnOffButton.gameObject.SetActive(true);
                if (_statusText != null) _statusText.gameObject.SetActive(true);
            }
        }

        private void ShowPinPanel()
        {
            if (_controlPanel != null)
            {
                _controlPanel.SetActive(false);
            }
            else
            {
                if (_turnOffButton != null) _turnOffButton.gameObject.SetActive(false);
                if (_statusText != null) _statusText.gameObject.SetActive(false);
            }

            if (_pinPanel != null)
            {
                _pinPanel.SetActive(true);
            }

            ActivatePinInput();
        }

        private void ActivatePinInput()
        {
            if (_isPinInputActive || _hiddenInputField_Code == null)
            {
                return;
            }

            _isPinInputActive = true;
            ResetPin();
            if (_pinNotificationText != null)
            {
                _pinNotificationText.SetText(_pinInputNotification);
            }

            _hiddenInputField_Code.onValueChanged.AddListener(OnValueChangedPinCode);
            _hiddenInputField_Code.onDeselect.AddListener(OnDeselect);
            _pinCodeBarFade?.PlayFadeInOut();

            _hiddenInputFieldToken?.Cancel();
            _hiddenInputFieldToken?.Dispose();
            _hiddenInputFieldToken = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            KeepFocusHiddenInputFieldAsync(_hiddenInputFieldToken.Token).Forget();
        }

        private void DeactivatePinInput()
        {
            if (!_isPinInputActive)
            {
                return;
            }

            _isPinInputActive = false;
            if (_hiddenInputField_Code != null)
            {
                _hiddenInputField_Code.onValueChanged.RemoveListener(OnValueChangedPinCode);
                _hiddenInputField_Code.onDeselect.RemoveListener(OnDeselect);
                _hiddenInputField_Code.DeactivateInputField();
            }

            _pinCodeBarFade?.StopFadeInOut();
            _hiddenInputFieldToken?.Cancel();
            _hiddenInputFieldToken?.Dispose();
            _hiddenInputFieldToken = null;
        }

        private void OnDeselect(string value)
        {
            if (_hiddenInputFieldToken != null)
            {
                KeepFocusHiddenInputFieldAsync(_hiddenInputFieldToken.Token).Forget();
            }
        }

        private async UniTaskVoid KeepFocusHiddenInputFieldAsync(CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                await UniTask.NextFrame(cancellationToken: token);
                if (!isActiveAndEnabled || !_isPinInputActive || _hiddenInputField_Code == null)
                {
                    return;
                }

                if (!_hiddenInputField_Code.isFocused)
                {
                    EventSystem.current?.SetSelectedGameObject(_hiddenInputField_Code.gameObject);
                    _hiddenInputField_Code.ActivateInputField();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void OnValueChangedPinCode(string input)
        {
            if (_pinCodes == null || _pinCodes.Length == 0 || input.Length > _pinCodes.Length)
            {
                return;
            }

            for (int i = 0; i < _pinCodes.Length; i++)
            {
                if (i < input.Length)
                {
                    _pinCodes[i].SetTextFormat("{0}", input[i]);
                }
                else
                {
                    if (i == _pinCodes.Length - 1 && _pinNotificationText != null)
                    {
                        _pinNotificationText.SetText(_pinInputNotification);
                    }
                    _pinCodes[i].text = string.Empty;
                }
            }

            if (_pinCodeBar != null && input.Length != _pinCodes.Length)
            {
                _pinCodeBar.anchoredPosition = _pinCodeBarInitialPosition + Vector2.right * (input.Length * _pinCodeOffset);
            }

            if (input.Length == _pinCodes.Length)
            {
                _pinCodeBarFade?.StopFadeInOut();
                if (int.TryParse(input, out int pinCode))
                {
                    OnInteractToCheckPin?.Invoke(new MonitorInteractContext(pinCode));
                }
            }
            else if (_pinCodeBarFade != null && !_pinCodeBarFade.IsPlaying)
            {
                _pinCodeBarFade.PlayFadeInOut();
            }
        }

        private void ResetPin()
        {
            if (_hiddenInputField_Code != null)
            {
                _hiddenInputField_Code.SetTextWithoutNotify(string.Empty);
            }

            if (_pinCodes != null)
            {
                foreach (TMP_Text pinCode in _pinCodes)
                {
                    if (pinCode != null)
                    {
                        pinCode.text = string.Empty;
                    }
                }
            }

            if (_pinCodeBar != null)
            {
                _pinCodeBar.anchoredPosition = _pinCodeBarInitialPosition;
            }

            _pinCodeBarFade?.StopFadeInOut();
        }

        private void BindButtons()
        {
            if (_isButtonsBound)
            {
                return;
            }

            if (_turnOffButton != null)
            {
                _turnOffButton.onClick.AddListener(OnClickTurnOffButton);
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

            if (_turnOffButton != null)
            {
                _turnOffButton.onClick.RemoveListener(OnClickTurnOffButton);
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(OnClickCloseButton);
            }

            _isButtonsBound = false;
        }

        private void OnClickTurnOffButton()
        {
            if (_isPowerOff)
            {
                return;
            }

            ShowPinPanel();
        }

        private void OnClickCloseButton()
        {
            OnCloseRequested?.Invoke();
        }

        private void RefreshView()
        {
            if (_turnOffButton != null)
            {
                _turnOffButton.interactable = !_isPowerOff;
            }

            if (_statusText != null)
            {
                _statusText.SetText(_isPowerOff ? _powerOffStatusText : _powerOnStatusText);
            }
        }

        private void OnDestroy()
        {
            DeactivatePinInput();
            UnbindButtons();
        }
    }
}
