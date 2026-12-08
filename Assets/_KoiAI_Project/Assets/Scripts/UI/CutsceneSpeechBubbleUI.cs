using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Utilities;

    [DefaultExecutionOrder(350)]
    [RequireComponent(typeof(CanvasGroup), typeof(RectTransform))]
    public class CutsceneSpeechBubbleUI : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private Image _backgroundImage;
        [SerializeField]
        private TMP_Text _dialogueText;
        [SerializeField]
        private UIFollowToObject _followToObject;

        [Header("Fade Settings")]
        [SerializeField]
        private CanvasGroupFadeSettings _fadeInSettings = new(0.25f, Ease.OutQuad, false);
        [SerializeField]
        private CanvasGroupFadeSettings _fadeOutSettings = new(0.2f, Ease.InQuad, false);

        [Header("Flip Settings")]
        [SerializeField]
        private Vector2 _normalPivot = new(0f, 0f);
        [SerializeField]
        private Vector2 _flippedPivot = new(1f, 0f);

        private Tween _fadeTween;
        private bool _isFlippedX;
        private RectTransform _rectTransform;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();

            if (!_canvasGroup)
            {
                _canvasGroup = GetComponent<CanvasGroup>();
            }

            if (!_followToObject)
            {
                _followToObject = GetComponent<UIFollowToObject>();
            }

            HideImmediate();
        }

        private void LateUpdate()
        {
            ApplyFlipX();
        }

        private void OnDestroy()
        {
            KillFadeTween();
        }

        public void HideImmediate()
        {
            KillFadeTween();
            _isFlippedX = false;
            ApplyFlipX();

            if (_canvasGroup)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
            }

            if (_followToObject)
            {
                _followToObject.SetTargetObject(null);
            }

            gameObject.SetActive(false);
        }

        public async UniTask ShowAsync(Transform speakerAnchor, string text, CancellationToken cancellationToken, bool flipHorizontal = false)
        {
            if (!_canvasGroup || !_dialogueText)
            {
                Debug.LogError("[CutsceneSpeechBubbleUI] CanvasGroup 또는 DialogueText가 연결되지 않았습니다.", this);
                return;
            }

            KillFadeTween();

            _isFlippedX = flipHorizontal;
            _dialogueText.text = text;
            if (_followToObject)
            {
                _followToObject.SetTargetObject(speakerAnchor ? speakerAnchor.gameObject : null);
            }

            gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
            ApplyFlipX();
            _canvasGroup.alpha = 0f;
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;

            float duration = Mathf.Max(0f, _fadeInSettings.Duration);
            if (duration <= 0f)
            {
                _canvasGroup.alpha = 1f;
                return;
            }

            _fadeTween = _canvasGroup
                .DOFade(1f, duration)
                .SetEase(_fadeInSettings.Ease)
                .SetUpdate(_fadeInSettings.UseUnscaledTime)
                .SetLink(gameObject);

            await _fadeTween.AsyncWaitForCompletion().AsUniTask().AttachExternalCancellation(cancellationToken);
        }

        public async UniTask HideAsync(CancellationToken cancellationToken)
        {
            if (!_canvasGroup || !gameObject.activeSelf)
            {
                return;
            }

            KillFadeTween();

            float duration = Mathf.Max(0f, _fadeOutSettings.Duration);
            if (duration <= 0f)
            {
                HideImmediate();
                return;
            }

            _fadeTween = _canvasGroup
                .DOFade(0f, duration)
                .SetEase(_fadeOutSettings.Ease)
                .SetUpdate(_fadeOutSettings.UseUnscaledTime)
                .SetLink(gameObject);

            await _fadeTween.AsyncWaitForCompletion().AsUniTask().AttachExternalCancellation(cancellationToken);

            if (!cancellationToken.IsCancellationRequested)
            {
                HideImmediate();
            }
        }

        private void ApplyFlipX()
        {
            float sign = _isFlippedX ? -1f : 1f;

            if (_rectTransform)
            {
                _rectTransform.pivot = _isFlippedX ? _flippedPivot : _normalPivot;
            }

            if (_backgroundImage && _backgroundImage.transform != transform)
            {
                Vector3 bgScale = _backgroundImage.rectTransform.localScale;
                bgScale.x = Mathf.Abs(bgScale.x) * sign;
                _backgroundImage.rectTransform.localScale = bgScale;

                if (_dialogueText)
                {
                    Vector3 textScale = _dialogueText.rectTransform.localScale;
                    textScale.x = Mathf.Abs(textScale.x);
                    _dialogueText.rectTransform.localScale = textScale;
                }
                return;
            }

            Vector3 rootScale = transform.localScale;
            rootScale.x = Mathf.Abs(rootScale.x) * sign;
            transform.localScale = rootScale;

            if (_dialogueText)
            {
                Vector3 textScale = _dialogueText.rectTransform.localScale;
                textScale.x = Mathf.Abs(textScale.x) * sign;
                _dialogueText.rectTransform.localScale = textScale;
            }
        }

        private void KillFadeTween()
        {
            if (_fadeTween != null && _fadeTween.IsActive())
            {
                _fadeTween.Kill();
            }
            _fadeTween = null;
        }
    }
}
