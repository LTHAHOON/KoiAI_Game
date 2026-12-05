using Cysharp.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Utilities;

    public class OxygenHandwheelGaugeUI : MonoBehaviour
    {
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private UIFollowToObject _followToObject;
        [SerializeField]
        private Image _chargeFillImage;
        [SerializeField]
        private Image _totalProgressFillImage;
        [SerializeField]
        private TMP_Text _progressText;
        [SerializeField]
        private TMP_Text _hintText;
        [SerializeField]
        private Color _normalChargeColor = new(0.2f, 0.85f, 1f, 1f);
        [SerializeField]
        private Color _dangerChargeColor = new(1f, 0.25f, 0.25f, 1f);
        [SerializeField]
        private string _defaultHintText = "SPACE 꾹 눌러 충전 후 떼서 돌리기";
        [SerializeField]
        private string _penaltyHintText = "과충전! 배관이 역회전했습니다!";
        [SerializeField]
        private string _completedHintText = "공기 차단 완료";
        [SerializeField]
        private float _fadeDuration = 0.2f;

        private Tween _fadeTween;
        private Tween _chargeColorTween;

        private void Awake()
        {
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.gameObject.SetActive(false);
            }
        }

        public void Show(GameObject targetObject, float currentProgress)
        {
            if (_followToObject != null)
            {
                _followToObject.SetTargetObject(targetObject);
            }

            SetCharge(0f);
            SetProgress(currentProgress);
            SetHint(_defaultHintText);

            if (_canvasGroup == null)
            {
                gameObject.SetActive(true);
                return;
            }

            _fadeTween?.Kill();
            _canvasGroup.gameObject.SetActive(true);
            _fadeTween = _canvasGroup.DOFade(1f, _fadeDuration)
                .SetEase(Ease.Linear)
                .SetLink(_canvasGroup.gameObject, LinkBehaviour.KillOnDestroy);
        }

        public void Hide()
        {
            if (_canvasGroup == null)
            {
                gameObject.SetActive(false);
                return;
            }

            _fadeTween?.Kill();
            _fadeTween = _canvasGroup.DOFade(0f, _fadeDuration)
                .SetEase(Ease.Linear)
                .SetLink(_canvasGroup.gameObject, LinkBehaviour.KillOnDestroy)
                .OnComplete(() =>
                {
                    if (_canvasGroup != null)
                    {
                        _canvasGroup.gameObject.SetActive(false);
                    }
                });
        }

        public void SetCharge(float charge01)
        {
            float clamped = Mathf.Clamp01(charge01);
            if (_chargeFillImage != null)
            {
                _chargeFillImage.fillAmount = clamped;
                _chargeFillImage.color = Color.Lerp(_normalChargeColor, _dangerChargeColor, Mathf.InverseLerp(0.65f, 1f, clamped));
            }
        }

        public void SetProgress(float progress01)
        {
            float clamped = Mathf.Clamp01(progress01);
            if (_totalProgressFillImage != null)
            {
                _totalProgressFillImage.fillAmount = clamped;
            }

            if (_progressText != null)
            {
                _progressText.SetTextFormat("{0}%", Mathf.RoundToInt(clamped * 100f));
            }
        }

        public void ShowPenalty(float newProgress01)
        {
            SetCharge(0f);
            SetProgress(newProgress01);
            SetHint(_penaltyHintText);

            if (_chargeFillImage != null)
            {
                _chargeColorTween?.Kill();
                _chargeFillImage.color = _dangerChargeColor;
            }
        }

        public void ShowDefaultHint()
        {
            SetHint(_defaultHintText);
        }

        public void ShowCompleted()
        {
            SetCharge(0f);
            SetProgress(1f);
            SetHint(_completedHintText);
        }

        private void SetHint(string message)
        {
            if (_hintText != null)
            {
                _hintText.SetText(message);
            }
        }

        private void OnDestroy()
        {
            _fadeTween?.Kill();
            _chargeColorTween?.Kill();
        }
    }
}
