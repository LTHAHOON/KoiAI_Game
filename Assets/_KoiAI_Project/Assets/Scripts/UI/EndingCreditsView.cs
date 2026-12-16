using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

namespace KoiAI.UI
{
    /// <summary>
    /// 투명 배경 중앙 정렬 엔딩 크레딧. 에필로그와 개발자/프로젝트/GitHub 크레딧이 자동 스크롤되고,
    /// 마지막 줄이 화면 중앙에 도달하면 아무 입력이나 기다린다.
    /// </summary>
    public sealed class EndingCreditsView : MonoBehaviour
    {
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private RectTransform _viewport;
        [SerializeField]
        private RectTransform _content;
        [SerializeField]
        private TMP_Text _creditsText;
        [SerializeField]
        private TMP_Text _promptText;
        [SerializeField, Min(1f)]
        private float _scrollSpeed = 70f;
        [SerializeField, Min(0f)]
        private float _fadeInDuration = 1.5f;
        [SerializeField, Min(0f)]
        private float _inputDelayAfterEnd = 0.6f;
        [SerializeField]
        private string _promptMessage = "아무 키나 눌러 로비로 돌아가기";
        [SerializeField, TextArea(10, 40)]
        private string _creditsBody =
            "<size=72><b>KOI AI</b></size>\n\n\n" +
            "<size=44><b>EPILOGUE</b></size>\n\n" +
            "스테이션의 경보가 잦아들고,\n비로소 항로가 열렸다.\n\n" +
            "Koi는 구조한 Roi와 함께\n창밖의 별빛을 바라보았다.\n\n" +
            "자원 행성 코르비스.\n모든 것이 시작된 그곳으로\n두 로봇은 조용히 항해를 시작한다.\n\n\n\n" +
            "<size=44><b>DEVELOPER</b></size>\n\n" +
            "LTHAHOON\n\n\n" +
            "<size=44><b>PROJECT</b></size>\n\n" +
            "Koi AI\nUnity 6 / URP / Cinemachine / Input System\n\n\n" +
            "<size=44><b>GITHUB</b></size>\n\n" +
            "github.com/LTHAHOON/KoiAI_Game\n\n\n" +
            "<size=36>플레이해 주셔서 감사합니다.</size>";

        private bool _isReadyForInput;

        public bool IsPlaying { get; private set; }
        public bool IsWaitingForInput => _isReadyForInput;

        private void Awake()
        {
            Hide();
        }

        internal void Hide()
        {
            SetVisible(0f);
            if (_promptText)
            {
                _promptText.gameObject.SetActive(false);
            }
        }

        public async UniTask PlayAsync(CancellationToken token)
        {
            if (!_canvasGroup || !_viewport || !_content || !_creditsText)
            {
                Debug.LogError("[EndingCreditsView] 크레딧 UI 참조가 누락되었습니다.", this);
                return;
            }

            IsPlaying = true;
            _isReadyForInput = false;
            try
            {
                gameObject.SetActive(true);
                _creditsText.text = _creditsBody;
                if (_promptText)
                {
                    _promptText.text = _promptMessage;
                    _promptText.gameObject.SetActive(false);
                }

                _creditsText.ForceMeshUpdate();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);

                float viewportHeight = _viewport.rect.height;
                float contentHeight = _content.rect.height;
                // 시작: 콘텐츠 상단이 뷰포트 하단에 닿은 상태, 종료: 콘텐츠 하단(마지막 줄)이 뷰포트 중앙에 닿은 상태.
                float startY = -viewportHeight;
                float endY = contentHeight - viewportHeight * 0.5f;
                _content.anchoredPosition = new Vector2(0f, startY);

                float fade = 0f;
                float y = startY;
                while (y < endY)
                {
                    float delta = Time.unscaledDeltaTime;
                    y = Mathf.Min(endY, y + _scrollSpeed * delta);
                    _content.anchoredPosition = new Vector2(0f, y);

                    if (_fadeInDuration <= 0f)
                    {
                        fade = 1f;
                    }
                    else if (fade < 1f)
                    {
                        fade = Mathf.Min(1f, fade + delta / _fadeInDuration);
                    }
                    SetVisible(fade);

                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                }

                SetVisible(1f);
                await UniTask.Delay(TimeSpan.FromSeconds(_inputDelayAfterEnd), ignoreTimeScale: true, cancellationToken: token);

                if (_promptText)
                {
                    _promptText.gameObject.SetActive(true);
                }

                _isReadyForInput = true;
                await WaitForAnyInputAsync(token);
            }
            finally
            {
                _isReadyForInput = false;
                IsPlaying = false;
            }
        }

        private void SetVisible(float alpha)
        {
            if (!_canvasGroup)
            {
                return;
            }

            _canvasGroup.alpha = alpha;
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
        }

        private static async UniTask WaitForAnyInputAsync(CancellationToken token)
        {
            UniTaskCompletionSource source = new();
            using IDisposable subscription = InputSystem.onAnyButtonPress.Call(_ => source.TrySetResult());
            using CancellationTokenRegistration registration = token.Register(() => source.TrySetCanceled(token));
            await source.Task;
        }
    }
}
