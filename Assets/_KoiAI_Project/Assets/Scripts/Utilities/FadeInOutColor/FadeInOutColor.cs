using KoiAI.Core;
using UnityEngine;

namespace KoiAI.Utilities.FadeInOutColor
{
    /// <summary>
    /// 상속 시 하위 클래스 위에 Requirement(typeof()) 사용 권장
    /// </summary>
    public abstract class FadeInOutColor<T> : MonoBehaviour where T : Component
    {
        /// <summary>
        /// Fade 조건 데이터
        /// </summary>
        [SerializeField]
        private FadeCondition _fadeCondition;

        [SerializeField]
        private Color _baseColor = Color.white;
        [SerializeField]
        private float _fadeInSpeed;
        [SerializeField]
        private float _fadeOutSpeed;
        [SerializeField]
        private bool _canPlayOnAwake;
        [SerializeField]
        private bool _canPlayOnEnable;
        [SerializeField]
        private bool _isLoop = false;

        private T _uiComponent;
        private bool _isEndInit = false;
        private bool _isPlaying = false;
        private GameManager _subscribedGameManager;
        private float _fadeInOutCurTime = 0f;

        private bool IsStartCutSceneFadeIn =>
            _canPlayOnAwake && !_isLoop && _fadeInSpeed > 0f && _fadeOutSpeed <= 0f;

        private void Awake()
        {
            EnsureInitialized();
            if (_canPlayOnAwake)
            {
                if (ShouldCompleteImmediateForSkippedCutScene())
                {
                    CompleteFadeInImmediate();
                    return;
                }

                PlayFadeInOut();
                SetCurrentColor(_baseColor);
            }
        }

        private void Start()
        {
            if (!IsStartCutSceneFadeIn)
            {
                return;
            }

            if (ShouldCompleteImmediateForSkippedCutScene())
            {
                CompleteFadeInImmediate();
                return;
            }

            GameManager gameManager = GameManager.Instance;
            if (gameManager != null && gameManager.IsCutScenePlaying && _subscribedGameManager == null)
            {
                gameManager.OnCutSceneEnded += OnCutSceneEnded;
                _subscribedGameManager = gameManager;
            }
        }

        private void Update()
        {
            if (_isPlaying)
            {
                UpdateFadeInOut();
            }
            else if (_fadeOutSpeed > 0f && GetCurrentColor() != _baseColor)
            {
                SetBaseColor(_fadeOutSpeed);
            }
        }

        private void OnEnable()
        {
            if (_canPlayOnEnable)
            {
                PlayFadeInOut();
                SetCurrentColor(_baseColor);
            }
        }

        private void OnDisable()
        {
            StopFadeInOut();
            _fadeInOutCurTime = 0f;
            //SetCurrentColor(_baseColor);
        }

        private void OnDestroy()
        {
            UnsubscribeCutSceneEnd();
        }

        public void PlayFadeInOut()
        {
            _isPlaying = true;
        }

        public void StopFadeInOut()
        {
            _isPlaying = false;
        }

        public void CompleteFadeInImmediate()
        {
            EnsureInitialized();
            UnsubscribeCutSceneEnd();
            _isPlaying = false;
            _fadeInOutCurTime = 0f;

            Color visibleColor = _baseColor;
            visibleColor.a = 1f;
            SetCurrentColor(visibleColor);
        }

        private void EnsureInitialized()
        {
            if (_isEndInit)
            {
                return;
            }

            _uiComponent = GetComponent<T>();
            Init();
            _isEndInit = true;
        }

        private bool ShouldCompleteImmediateForSkippedCutScene()
        {
            return IsStartCutSceneFadeIn &&
                   GameManager.Instance != null &&
                   GameManager.Instance.IsStartCutSceneSkipped;
        }

        private void OnCutSceneEnded()
        {
            CompleteFadeInImmediate();
        }

        private void UnsubscribeCutSceneEnd()
        {
            if (_subscribedGameManager == null)
            {
                return;
            }

            _subscribedGameManager.OnCutSceneEnded -= OnCutSceneEnded;
            _subscribedGameManager = null;
        }

        private void UpdateFadeInOut()
        {
            if (!_isEndInit)
            {
                return;
            }

            if (_fadeCondition == null)
            {
                _isPlaying = false;
                return;
            }

            _fadeInOutCurTime += Time.deltaTime;
            if (_fadeCondition.IsPossibleFadeIn(_fadeInOutCurTime) && _fadeInSpeed > 0f)
            {
                SetFadeColor(_fadeInSpeed);
            }
            else if (_fadeCondition.IsPossibleFadeOut(_fadeInOutCurTime) && _fadeOutSpeed > 0f)
            {
                SetFadeColor(-_fadeOutSpeed);
            }
            else if (_fadeCondition.IsComplete(_fadeInOutCurTime))
            {
                _fadeInOutCurTime = 0f;
                if(_isPlaying == false)
                {
                    return;
                }
                _isPlaying = _isLoop;
            }
        }

        private void SetFadeColor(float fadeSpeed)
        {
            Color curColor = GetCurrentColor();
            float alpha = curColor.a + (Time.deltaTime * fadeSpeed);
            curColor.a = Mathf.Clamp01(alpha);

            SetCurrentColor(curColor);
        }

        private void SetBaseColor(float speed)
        {
            Color curColor = GetCurrentColor();
            Color baseColor = GetBaseColor();
            float maxDelta = speed * Time.deltaTime;

            curColor.r = Mathf.MoveTowards(curColor.r, baseColor.r, maxDelta);
            curColor.g = Mathf.MoveTowards(curColor.g, baseColor.g, maxDelta);
            curColor.b = Mathf.MoveTowards(curColor.b, baseColor.b, maxDelta);
            curColor.a = Mathf.MoveTowards(curColor.a, baseColor.a, maxDelta);

            SetCurrentColor(curColor);
        }

        protected abstract void Init();
        protected abstract void SetCurrentColor(Color color);
        protected abstract Color GetCurrentColor();
        protected Color GetBaseColor() => _baseColor;

        protected T GetUIComponent() => _uiComponent;

        public bool IsPlaying => _isPlaying;
    }
}
