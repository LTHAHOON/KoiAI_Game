using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.TextCore;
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
        [SerializeField, Min(0f)]
        private float _viewportTopInset = 80f;
        [SerializeField, Min(0f)]
        private float _viewportBottomInset = 80f;
        [SerializeField, Min(1f)]
        private float _edgeFadeDistance = 120f;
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
        private bool _isRenderEventsSubscribed;
        private bool _isUpdatingFade;
        private bool _isAtScrollEnd;
        private CancellationTokenSource _playCts;
        private byte[][] _baseVertexAlphas;
        private float _activeViewportHeight;
        private float _activeContentHeight;
        private float _activeTopInset;
        private float _activeBottomInset;
        private float _activeEndY;

        public bool IsPlaying { get; private set; }
        public bool IsWaitingForInput => _isReadyForInput;

        private void Awake()
        {
            Hide();
        }

        private void OnDisable()
        {
            CancelActivePlay();
            UnsubscribeRenderEvents();
            _baseVertexAlphas = null;
            _isAtScrollEnd = false;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (!IsPlaying || _isUpdatingFade)
            {
                return;
            }

            SyncLayoutOnResize(snapToEnd: _isAtScrollEnd);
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
            _isAtScrollEnd = false;
            try
            {
                gameObject.SetActive(true);
                CancelActivePlay();
                _playCts = CancellationTokenSource.CreateLinkedTokenSource(token, destroyCancellationToken);
                CancellationToken playToken = _playCts.Token;

                _creditsText.text = _creditsBody;
                if (_promptText)
                {
                    _promptText.text = _promptMessage;
                    _promptText.gameObject.SetActive(false);
                }

                _isUpdatingFade = true;
                try
                {
                    _creditsText.ForceMeshUpdate();
                    ClampZeroPaddingGlyphQuads();
                    CaptureBaseVertexAlphas();
                }
                finally
                {
                    _isUpdatingFade = false;
                }

                SubscribeRenderEvents();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);

                _activeViewportHeight = _viewport.rect.height;
                _activeContentHeight = _content.rect.height;
                (_activeTopInset, _activeBottomInset) = ApplyViewportMask(_activeViewportHeight);
                // 시작: 콘텐츠 상단이 마스크 하단 경계에 닿은 상태, 종료: 콘텐츠 하단(마지막 줄)이 뷰포트 중앙에 닿은 상태.
                float startY = -(_activeViewportHeight - _activeBottomInset);
                _activeEndY = Mathf.Max(startY, _activeContentHeight - _activeViewportHeight * 0.5f);
                _content.anchoredPosition = new Vector2(0f, startY);
                UpdateLineEdgeFade();

                float fade = 0f;
                float y = startY;
                while (y < _activeEndY)
                {
                    SyncLayoutOnResize(snapToEnd: false);
                    y = _content.anchoredPosition.y;

                    float delta = Time.unscaledDeltaTime;
                    y = Mathf.Min(_activeEndY, y + _scrollSpeed * delta);
                    _content.anchoredPosition = new Vector2(0f, y);
                    UpdateLineEdgeFade();

                    if (_fadeInDuration <= 0f)
                    {
                        fade = 1f;
                    }
                    else if (fade < 1f)
                    {
                        fade = Mathf.Min(1f, fade + delta / _fadeInDuration);
                    }
                    SetVisible(fade);

                    await UniTask.Yield(PlayerLoopTiming.Update, playToken);
                }

                _isAtScrollEnd = true;
                SyncLayoutOnResize(snapToEnd: true);
                UpdateLineEdgeFade();
                SetVisible(1f);

                float delayRemaining = _inputDelayAfterEnd;
                while (delayRemaining > 0f)
                {
                    SyncLayoutOnResize(snapToEnd: true);
                    delayRemaining -= Time.unscaledDeltaTime;
                    await UniTask.Yield(PlayerLoopTiming.Update, playToken);
                }

                if (_promptText)
                {
                    _promptText.gameObject.SetActive(true);
                }

                _isReadyForInput = true;
                await WaitForAnyInputWithLayoutSyncAsync(playToken);
            }
            finally
            {
                CancelActivePlay();
                UnsubscribeRenderEvents();
                _baseVertexAlphas = null;
                _isUpdatingFade = false;
                _isAtScrollEnd = false;
                _isReadyForInput = false;
                IsPlaying = false;
            }
        }

        private void CancelActivePlay()
        {
            if (_playCts == null)
            {
                return;
            }

            CancellationTokenSource cts = _playCts;
            _playCts = null;
            if (!cts.IsCancellationRequested)
            {
                cts.Cancel();
            }
            cts.Dispose();
        }

        private void SubscribeRenderEvents()
        {
            if (_isRenderEventsSubscribed)
            {
                return;
            }

            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            Canvas.willRenderCanvases += OnWillRenderCanvases;
            _isRenderEventsSubscribed = true;
        }

        private void UnsubscribeRenderEvents()
        {
            if (!_isRenderEventsSubscribed)
            {
                return;
            }

            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            Canvas.willRenderCanvases -= OnWillRenderCanvases;
            _isRenderEventsSubscribed = false;
        }

        private void OnWillRenderCanvases()
        {
            if (!IsPlaying || _isUpdatingFade)
            {
                return;
            }

            SyncLayoutOnResize(snapToEnd: _isAtScrollEnd);
            UpdateLineEdgeFade();
        }

        private void OnTextChanged(UnityEngine.Object obj)
        {
            if (!IsPlaying || _isUpdatingFade || !ReferenceEquals(obj, _creditsText))
            {
                return;
            }

            _isUpdatingFade = true;
            try
            {
                ClampZeroPaddingGlyphQuads();
                CaptureBaseVertexAlphas();
                UpdateLineEdgeFade();
            }
            finally
            {
                _isUpdatingFade = false;
            }
        }

        private void SyncLayoutOnResize(bool snapToEnd)
        {
            if (!_viewport || !_content)
            {
                return;
            }

            float currentViewportHeight = _viewport.rect.height;
            float currentContentHeight = _content.rect.height;
            if (Mathf.Approximately(currentViewportHeight, _activeViewportHeight) &&
                Mathf.Approximately(currentContentHeight, _activeContentHeight))
            {
                return;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            _activeViewportHeight = _viewport.rect.height;
            _activeContentHeight = _content.rect.height;
            (_activeTopInset, _activeBottomInset) = ApplyViewportMask(_activeViewportHeight);

            float startY = -(_activeViewportHeight - _activeBottomInset);
            _activeEndY = Mathf.Max(startY, _activeContentHeight - _activeViewportHeight * 0.5f);

            if (snapToEnd)
            {
                _content.anchoredPosition = new Vector2(0f, _activeEndY);
            }
            else
            {
                float clampedY = Mathf.Clamp(_content.anchoredPosition.y, startY, _activeEndY);
                _content.anchoredPosition = new Vector2(0f, clampedY);
            }

            UpdateLineEdgeFade();
        }

        private (float topInset, float bottomInset) ApplyViewportMask(float viewportHeight)
        {
            if (viewportHeight <= 0f)
            {
                return (0f, 0f);
            }

            float maxInset = Mathf.Max(0f, viewportHeight * 0.5f - 1f);
            float topInset = Mathf.Clamp(_viewportTopInset, 0f, maxInset);
            float bottomInset = Mathf.Clamp(_viewportBottomInset, 0f, maxInset);

            if (_viewport && _viewport.TryGetComponent(out RectMask2D rectMask))
            {
                // Screen Space - Camera(planeDistance 0.1) 환경에서는 RectMask2D softness가 0px로 축소되므로
                // RectMask2D는 외곽 안전 클리핑만 담당하고, 실제 경계 페이드는 행 단위 정점 알파 보간으로 처리한다.
                rectMask.padding = new Vector4(0f, bottomInset, 0f, topInset);
                rectMask.softness = Vector2Int.zero;
            }

            return (topInset, bottomInset);
        }

        private void ClampZeroPaddingGlyphQuads()
        {
            TMP_TextInfo textInfo = _creditsText.textInfo;
            bool modified = false;

            for (int i = 0; i < textInfo.characterCount; i++)
            {
                TMP_CharacterInfo charInfo = textInfo.characterInfo[i];
                if (!charInfo.isVisible || charInfo.elementType != TMP_TextElementType.Character)
                {
                    continue;
                }

                TMP_FontAsset fontAsset = charInfo.fontAsset;
                if (fontAsset == null || fontAsset.atlasPadding > 0 || charInfo.textElement == null)
                {
                    continue;
                }

                int materialIndex = charInfo.materialReferenceIndex;
                if (materialIndex < 0 || materialIndex >= textInfo.meshInfo.Length)
                {
                    continue;
                }

                TMP_MeshInfo meshInfo = textInfo.meshInfo[materialIndex];
                Texture atlasTexture = meshInfo.material != null ? meshInfo.material.GetTexture(ShaderUtilities.ID_MainTex) : null;
                if (atlasTexture == null || atlasTexture.width <= 0 || atlasTexture.height <= 0)
                {
                    continue;
                }

                int vIdx = charInfo.vertexIndex;
                if (vIdx < 0 || vIdx + 3 >= meshInfo.vertices.Length || vIdx + 3 >= meshInfo.uvs0.Length)
                {
                    continue;
                }

                GlyphRect rect = charInfo.textElement.glyph.glyphRect;
                if (rect.width <= 0 || rect.height <= 0)
                {
                    continue;
                }

                // padding=0 아틀라스는 쿼드 UV가 글리프 경계 밖으로 확장되면 인접 글리프가 블리딩되므로
                // 텍셀 중심(+0.5/-0.5) 안쪽으로 UV와 정점 좌표를 비례 클램프한다.
                float invW = 1f / atlasTexture.width;
                float invH = 1f / atlasTexture.height;
                float minU = (rect.x + 0.5f) * invW;
                float maxU = (rect.x + rect.width - 0.5f) * invW;
                float minV = (rect.y + 0.5f) * invH;
                float maxV = (rect.y + rect.height - 0.5f) * invH;
                if (minU > maxU || minV > maxV)
                {
                    continue;
                }

                Vector4 uv0 = meshInfo.uvs0[vIdx];
                Vector4 uv2 = meshInfo.uvs0[vIdx + 2];
                float oldMinU = Mathf.Min(uv0.x, uv2.x);
                float oldMaxU = Mathf.Max(uv0.x, uv2.x);
                float oldMinV = Mathf.Min(uv0.y, uv2.y);
                float oldMaxV = Mathf.Max(uv0.y, uv2.y);
                float spanU = oldMaxU - oldMinU;
                float spanV = oldMaxV - oldMinV;
                if (spanU <= Mathf.Epsilon || spanV <= Mathf.Epsilon)
                {
                    continue;
                }

                Vector3 pos0 = meshInfo.vertices[vIdx];
                Vector3 pos2 = meshInfo.vertices[vIdx + 2];
                float oldMinX = Mathf.Min(pos0.x, pos2.x);
                float oldMaxX = Mathf.Max(pos0.x, pos2.x);
                float oldMinY = Mathf.Min(pos0.y, pos2.y);
                float oldMaxY = Mathf.Max(pos0.y, pos2.y);

                for (int k = 0; k < 4; k++)
                {
                    Vector4 uv = meshInfo.uvs0[vIdx + k];
                    float clampedU = Mathf.Clamp(uv.x, minU, maxU);
                    float clampedV = Mathf.Clamp(uv.y, minV, maxV);
                    if (Mathf.Approximately(clampedU, uv.x) && Mathf.Approximately(clampedV, uv.y))
                    {
                        continue;
                    }

                    float tU = (clampedU - oldMinU) / spanU;
                    float tV = (clampedV - oldMinV) / spanV;
                    Vector3 pos = meshInfo.vertices[vIdx + k];
                    pos.x = Mathf.Lerp(oldMinX, oldMaxX, tU);
                    pos.y = Mathf.Lerp(oldMinY, oldMaxY, tV);
                    meshInfo.vertices[vIdx + k] = pos;

                    uv.x = clampedU;
                    uv.y = clampedV;
                    meshInfo.uvs0[vIdx + k] = uv;
                    modified = true;
                }
            }

            if (modified)
            {
                _creditsText.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Uv0);
            }
        }

        private void CaptureBaseVertexAlphas()
        {
            TMP_TextInfo textInfo = _creditsText.textInfo;
            _baseVertexAlphas = new byte[textInfo.meshInfo.Length][];
            for (int m = 0; m < textInfo.meshInfo.Length; m++)
            {
                Color32[] colors = textInfo.meshInfo[m].colors32;
                byte[] alphas = new byte[colors.Length];
                for (int v = 0; v < colors.Length; v++)
                {
                    alphas[v] = colors[v].a;
                }
                _baseVertexAlphas[m] = alphas;
            }
        }

        private void UpdateLineEdgeFade()
        {
            if (_baseVertexAlphas == null || _activeViewportHeight <= 0f)
            {
                return;
            }

            bool prevGuard = _isUpdatingFade;
            _isUpdatingFade = true;
            try
            {
                float safeTop = _activeViewportHeight * 0.5f - _activeTopInset;
                float safeBottom = -_activeViewportHeight * 0.5f + _activeBottomInset;
                float fadeDistance = Mathf.Clamp(_edgeFadeDistance, 1f, Mathf.Max(1f, (safeTop - safeBottom) * 0.5f));
                float textOffsetY = _viewport.InverseTransformPoint(_creditsText.rectTransform.position).y;

                TMP_TextInfo textInfo = _creditsText.textInfo;
                for (int lineIndex = 0; lineIndex < textInfo.lineCount; lineIndex++)
                {
                    TMP_LineInfo line = textInfo.lineInfo[lineIndex];
                    float lineTop = line.ascender + textOffsetY;
                    float lineBottom = line.descender + textOffsetY;

                    float topAlpha = Mathf.Clamp01((safeTop - lineTop) / fadeDistance);
                    float bottomAlpha = Mathf.Clamp01((lineBottom - safeBottom) / fadeDistance);
                    float lineAlpha = Mathf.Min(topAlpha, bottomAlpha);

                    for (int charIndex = line.firstCharacterIndex; charIndex <= line.lastCharacterIndex; charIndex++)
                    {
                        if (charIndex < 0 || charIndex >= textInfo.characterCount)
                        {
                            continue;
                        }

                        TMP_CharacterInfo charInfo = textInfo.characterInfo[charIndex];
                        if (!charInfo.isVisible)
                        {
                            continue;
                        }

                        int materialIndex = charInfo.materialReferenceIndex;
                        if (materialIndex < 0 || materialIndex >= _baseVertexAlphas.Length)
                        {
                            continue;
                        }

                        Color32[] colors = textInfo.meshInfo[materialIndex].colors32;
                        byte[] baseAlphas = _baseVertexAlphas[materialIndex];
                        int vertexIndex = charInfo.vertexIndex;
                        if (vertexIndex < 0 || vertexIndex + 3 >= colors.Length || vertexIndex + 3 >= baseAlphas.Length)
                        {
                            continue;
                        }

                        for (int k = 0; k < 4; k++)
                        {
                            colors[vertexIndex + k].a = (byte)Mathf.RoundToInt(baseAlphas[vertexIndex + k] * lineAlpha);
                        }
                    }
                }

                _creditsText.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
            }
            finally
            {
                _isUpdatingFade = prevGuard;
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

        private async UniTask WaitForAnyInputWithLayoutSyncAsync(CancellationToken token)
        {
            bool inputReceived = false;
            using IDisposable subscription = InputSystem.onAnyButtonPress.Call(_ => inputReceived = true);
            while (!inputReceived)
            {
                token.ThrowIfCancellationRequested();
                SyncLayoutOnResize(snapToEnd: true);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            token.ThrowIfCancellationRequested();
        }
    }
}
