using System;
using System.Text;
using DG.Tweening;
using KoiAI.Core;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    /// <summary>
    /// 최종 보스전 체력바 HUD를 표시하고 보스 체력/페이즈 상태를 이벤트 기반으로 동기화합니다.
    /// </summary>
    public sealed class FinalBossHealthView : MonoBehaviour
    {
        [Header("필수 참조")]
        [SerializeField] private FinalBossEncounter _encounter;
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private Image _fill;

        [Header("선택 UI 참조 (미연결 시 런타임 자동 구성)")]
        [SerializeField] private Image _trailFill;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _hpText;
        [SerializeField] private Image _phaseMarker;

        [Header("표시 및 연출 설정")]
        [SerializeField] private string _bossTitle = "FINAL BOSS";
        [SerializeField, Range(0.05f, 0.95f)] private float _phaseTwoThreshold = 0.5f;
        [SerializeField, Min(0f)] private float _showFadeDuration = 0.28f;
        [SerializeField, Min(0f)] private float _hideFadeDuration = 0.22f;
        [SerializeField, Min(0f)] private float _trailDelay = 0.14f;
        [SerializeField, Min(0.05f)] private float _trailDuration = 0.42f;
        [SerializeField, Min(0.02f)] private float _hitFlashDuration = 0.16f;

        [Header("색상 설정")]
        [SerializeField] private Color _phaseOneColor = new(0.89f, 0.18f, 0.20f, 1f);
        [SerializeField] private Color _phaseTwoColor = new(0.95f, 0.22f, 0.52f, 1f);
        [SerializeField] private Color _trailColor = new(1f, 0.76f, 0.36f, 0.92f);
        [SerializeField] private Color _damageFlashColor = new(1f, 0.62f, 0.62f, 1f);
        [SerializeField] private Color _phaseMarkerColor = new(1f, 1f, 1f, 0.72f);
        [SerializeField] private Color _trackBorderColor = new(0.24f, 0.30f, 0.38f, 0.95f);
        [SerializeField] private Color _trackCoreColor = new(0.04f, 0.055f, 0.07f, 0.96f);

        private readonly StringBuilder _hpBuilder = new(24);
        private Health.Health _boundHealth;
        private IDisposable _subscription;
        private Tween _fadeTween;
        private Tween _trailTween;
        private Tween _flashTween;
        private Tween _phasePunchTween;
        private Sprite _pillSprite;
        private Texture2D _pillTexture;
        private Sprite _solidSprite;
        private Texture2D _solidTexture;
        private Vector3 _defaultScale = Vector3.one;
        private bool _hasDefaultScale;
        private bool _visualsInitialized;
        private bool _isPhaseTwo;
        private float _lastRatio;

        private void Awake()
        {
            CacheDefaults();
            EnsureVisualHierarchy();
            SetGroupInteractable(false);
        }

        private void OnEnable()
        {
            CacheDefaults();
            EnsureVisualHierarchy();
            SetGroupInteractable(false);

            if (_encounter != null)
            {
                _encounter.BossHealthShown -= OnBossHealthShown;
                _encounter.BossHealthShown += OnBossHealthShown;
                Bind(_encounter.BossHealth, immediate: true);
            }
            else
            {
                Bind(null, immediate: true);
            }
        }

        private void OnDisable()
        {
            if (_encounter != null)
            {
                _encounter.BossHealthShown -= OnBossHealthShown;
            }

            UnbindHealth();
            KillTweens();
            ResetTransformScale();

            if (_group != null)
            {
                _group.alpha = 0f;
            }
        }

        private void OnDestroy()
        {
            if (_encounter != null)
            {
                _encounter.BossHealthShown -= OnBossHealthShown;
            }

            UnbindHealth();
            KillTweens();
            DestroyGeneratedAssets();
        }

        private void OnBossHealthShown(Health.Health health)
        {
            Bind(health, immediate: false);
        }

        private void Bind(Health.Health health, bool immediate)
        {
            if (health == _boundHealth)
            {
                FadeGroup(health != null ? 1f : 0f, immediate);
                return;
            }

            Health.Health previousHealth = _boundHealth;
            KillAnimationTweens();
            ResetTransformScale();

            if (health == null)
            {
                if (previousHealth != null)
                {
                    float finalRatio = GetHealthRatio(previousHealth);
                    bool finalPhaseTwo = finalRatio <= _phaseTwoThreshold;
                    ApplyFillImmediate(finalRatio);
                    ApplyPhaseVisuals(finalPhaseTwo, punch: false);
                    UpdateHealthText(previousHealth.CurrentHealth, previousHealth.MaxHealth, finalPhaseTwo);
                }

                UnbindHealth();
                _lastRatio = 0f;
                _isPhaseTwo = false;
                FadeGroup(0f, immediate);
                return;
            }

            UnbindHealth();
            _boundHealth = health;
            float ratio = GetHealthRatio(health);
            _lastRatio = ratio;
            _isPhaseTwo = ratio <= _phaseTwoThreshold;

            ApplyFillImmediate(ratio);
            ApplyPhaseVisuals(_isPhaseTwo, punch: false);
            UpdateHealthText(health.CurrentHealth, health.MaxHealth, _isPhaseTwo);

            _subscription = _boundHealth.CurrentHealthReactive
                .Skip(1)
                .Subscribe(OnHealthChanged);

            FadeGroup(1f, immediate);
        }

        private void UnbindHealth()
        {
            if (_subscription != null)
            {
                _subscription.Dispose();
                _subscription = null;
            }

            _boundHealth = null;
        }

        private void OnHealthChanged(float currentHealth)
        {
            if (_boundHealth == null)
            {
                return;
            }

            float maxHealth = _boundHealth.MaxHealth;
            float nextRatio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
            bool damaged = nextRatio < _lastRatio - 0.0001f;
            bool enteredPhaseTwo = !_isPhaseTwo && nextRatio <= _phaseTwoThreshold && nextRatio > 0f;

            _isPhaseTwo = nextRatio <= _phaseTwoThreshold;
            _lastRatio = nextRatio;

            if (_fill != null)
            {
                _fill.fillAmount = nextRatio;
            }

            UpdateTrail(nextRatio, damaged);
            ApplyPhaseVisuals(_isPhaseTwo, punch: enteredPhaseTwo);

            if (damaged)
            {
                PlayDamageFlash();
            }

            UpdateHealthText(currentHealth, maxHealth, _isPhaseTwo);
        }

        private void ApplyFillImmediate(float ratio)
        {
            if (_fill != null)
            {
                _fill.fillAmount = ratio;
            }

            if (_trailFill != null)
            {
                _trailFill.fillAmount = ratio;
                _trailFill.color = _trailColor;
            }
        }

        private void UpdateTrail(float targetRatio, bool damaged)
        {
            if (_trailFill == null)
            {
                return;
            }

            _trailTween?.Kill();
            if (!damaged || _trailFill.fillAmount <= targetRatio)
            {
                _trailFill.fillAmount = targetRatio;
                return;
            }

            _trailTween = DOTween.To(
                    () => _trailFill.fillAmount,
                    value => _trailFill.fillAmount = value,
                    targetRatio,
                    _trailDuration)
                .SetDelay(_trailDelay)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        private void ApplyPhaseVisuals(bool isPhaseTwo, bool punch)
        {
            Color targetColor = isPhaseTwo ? _phaseTwoColor : _phaseOneColor;
            if (_fill != null && (_flashTween == null || !_flashTween.IsActive()))
            {
                _fill.color = targetColor;
            }

            if (punch && _group != null)
            {
                _phasePunchTween?.Kill();
                ResetTransformScale();
                _phasePunchTween = _group.transform
                    .DOPunchScale(Vector3.one * 0.045f, 0.25f, 4, 0.5f)
                    .SetUpdate(true)
                    .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
            }
        }

        private void PlayDamageFlash()
        {
            if (_fill == null)
            {
                return;
            }

            _flashTween?.Kill();
            Color baseColor = _isPhaseTwo ? _phaseTwoColor : _phaseOneColor;
            _fill.color = _damageFlashColor;
            _flashTween = _fill.DOColor(baseColor, _hitFlashDuration)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        private void UpdateHealthText(float currentHealth, float maxHealth, bool isPhaseTwo)
        {
            if (_hpText == null)
            {
                return;
            }

            int currentDisplay = Mathf.Max(0, Mathf.CeilToInt(currentHealth));
            int maxDisplay = Mathf.Max(1, Mathf.CeilToInt(maxHealth));

            _hpBuilder.Clear();
            if (isPhaseTwo)
            {
                _hpBuilder.Append("PHASE II  ");
            }

            _hpBuilder.Append(currentDisplay);
            _hpBuilder.Append(" / ");
            _hpBuilder.Append(maxDisplay);
            _hpText.SetText(_hpBuilder);
        }

        private void FadeGroup(float targetAlpha, bool immediate)
        {
            if (_group == null)
            {
                return;
            }

            _fadeTween?.Kill();
            _fadeTween = null;

            if (immediate)
            {
                _group.alpha = targetAlpha;
                return;
            }

            float duration = targetAlpha > _group.alpha ? _showFadeDuration : _hideFadeDuration;
            if (duration <= 0f)
            {
                _group.alpha = targetAlpha;
                return;
            }

            _fadeTween = _group.DOFade(targetAlpha, duration)
                .SetEase(targetAlpha > 0f ? Ease.OutQuad : Ease.InQuad)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        }

        private void CacheDefaults()
        {
            if (!_hasDefaultScale && _group != null)
            {
                _defaultScale = _group.transform.localScale;
                _hasDefaultScale = true;
            }
        }

        private void ResetTransformScale()
        {
            if (_hasDefaultScale && _group != null)
            {
                _group.transform.localScale = _defaultScale;
            }
        }

        private void SetGroupInteractable(bool interactable)
        {
            if (_group == null)
            {
                return;
            }

            _group.interactable = interactable;
            _group.blocksRaycasts = interactable;
        }

        private void EnsureVisualHierarchy()
        {
            if (_visualsInitialized)
            {
                return;
            }

            _visualsInitialized = true;

            if (_titleText == null)
            {
                Transform labelTransform = transform.Find("Label");
                if (labelTransform != null)
                {
                    _titleText = labelTransform.GetComponent<TMP_Text>();
                }
            }

            if (_titleText != null)
            {
                _titleText.text = _bossTitle;
                _titleText.alignment = TextAlignmentOptions.MidlineLeft;
                _titleText.fontStyle = FontStyles.Bold;
                _titleText.raycastTarget = false;
            }

            if (_hpText == null && _titleText != null)
            {
                _hpText = CreateHealthReadout(_titleText);
            }

            if (_fill != null)
            {
                EnsureGeneratedSprites();

                _fill.raycastTarget = false;
                RectTransform fillRect = _fill.rectTransform;
                Transform trackTransform = fillRect.parent;
                Transform fillContainer = trackTransform;

                if (trackTransform != null && trackTransform.GetComponent<Mask>() == null)
                {
                    ConfigureRoundedTrack(trackTransform);
                    fillContainer = CreateRoundedFillMask(fillRect, trackTransform);
                    ReparentFillToMask(fillRect, fillContainer);
                }

                ConfigureSolidFillImage(_fill);

                if (fillContainer != null)
                {
                    if (_trailFill == null)
                    {
                        _trailFill = CreateTrailFill(_fill.rectTransform, fillContainer);
                    }
                    else
                    {
                        RectTransform trailRect = _trailFill.rectTransform;
                        if (trailRect.parent != fillContainer)
                        {
                            ReparentFillToMask(trailRect, fillContainer);
                        }

                        int fillIndex = _fill.rectTransform.GetSiblingIndex();
                        if (trailRect.GetSiblingIndex() > fillIndex)
                        {
                            trailRect.SetSiblingIndex(fillIndex);
                        }

                        ConfigureSolidFillImage(_trailFill);
                        _trailFill.fillAmount = _fill.fillAmount;
                        _trailFill.color = _trailColor;
                    }
                }

                if (_phaseMarker == null && fillContainer != null)
                {
                    _phaseMarker = CreatePhaseMarker(fillContainer);
                }
            }
        }

        private void EnsureGeneratedSprites()
        {
            if (_pillSprite == null)
            {
                const int size = 32;
                const float border = 15f;
                const float center = (size - 1) * 0.5f;
                const float radius = 15f;

                _pillTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "BossHealthPillTex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                Color32[] pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    float dy = y - center;
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - center;
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        float alpha = Mathf.Clamp01(radius + 0.5f - dist);
                        byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                _pillTexture.SetPixels32(pixels);
                _pillTexture.Apply(false, true);

                _pillSprite = Sprite.Create(
                    _pillTexture,
                    new Rect(0f, 0f, size, size),
                    new Vector2(0.5f, 0.5f),
                    100f,
                    0,
                    SpriteMeshType.FullRect,
                    new Vector4(border, border, border, border));
                _pillSprite.name = "BossHealthPillSprite";
            }

            if (_solidSprite == null)
            {
                const int size = 4;
                _solidTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "BossHealthSolidTex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                Color32[] pixels = new Color32[size * size];
                Color32 white = new(255, 255, 255, 255);
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = white;
                }

                _solidTexture.SetPixels32(pixels);
                _solidTexture.Apply(false, true);

                _solidSprite = Sprite.Create(
                    _solidTexture,
                    new Rect(0f, 0f, size, size),
                    new Vector2(0.5f, 0.5f),
                    100f);
                _solidSprite.name = "BossHealthSolidSprite";
            }
        }

        private void ConfigureRoundedTrack(Transform trackTransform)
        {
            if (trackTransform.TryGetComponent(out Image trackImage))
            {
                trackImage.sprite = _pillSprite;
                trackImage.type = Image.Type.Sliced;
                trackImage.color = _trackBorderColor;
                trackImage.raycastTarget = false;
            }

            GameObject coreObject = new("Track Core", typeof(RectTransform));
            RectTransform coreRect = coreObject.GetComponent<RectTransform>();
            coreRect.SetParent(trackTransform, false);
            coreRect.anchorMin = Vector2.zero;
            coreRect.anchorMax = Vector2.one;
            coreRect.anchoredPosition = Vector2.zero;
            coreRect.sizeDelta = new Vector2(-2f, -2f);
            coreRect.pivot = new Vector2(0.5f, 0.5f);
            coreRect.SetAsFirstSibling();

            Image coreImage = coreObject.AddComponent<Image>();
            coreImage.sprite = _pillSprite;
            coreImage.type = Image.Type.Sliced;
            coreImage.color = _trackCoreColor;
            coreImage.raycastTarget = false;
        }

        private Transform CreateRoundedFillMask(RectTransform fillRect, Transform trackTransform)
        {
            GameObject maskObject = new("Fill Mask", typeof(RectTransform));
            RectTransform maskRect = maskObject.GetComponent<RectTransform>();
            maskRect.SetParent(trackTransform, false);
            maskRect.anchorMin = fillRect.anchorMin;
            maskRect.anchorMax = fillRect.anchorMax;
            maskRect.anchoredPosition = fillRect.anchoredPosition;
            maskRect.sizeDelta = fillRect.sizeDelta;
            maskRect.pivot = fillRect.pivot;
            maskRect.SetSiblingIndex(fillRect.GetSiblingIndex());

            Image maskImage = maskObject.AddComponent<Image>();
            maskImage.sprite = _pillSprite;
            maskImage.type = Image.Type.Sliced;
            maskImage.color = Color.white;
            maskImage.raycastTarget = false;

            Mask mask = maskObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            return maskRect;
        }

        private static void ReparentFillToMask(RectTransform fillRect, Transform fillContainer)
        {
            fillRect.SetParent(fillContainer, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.anchoredPosition = Vector2.zero;
            fillRect.sizeDelta = Vector2.zero;
            fillRect.pivot = new Vector2(0.5f, 0.5f);
        }

        private void ConfigureSolidFillImage(Image image)
        {
            if (image == null)
            {
                return;
            }

            image.sprite = _solidSprite;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            image.preserveAspect = false;
            image.maskable = true;
            image.raycastTarget = false;
        }

        private TMP_Text CreateHealthReadout(TMP_Text template)
        {
            GameObject readoutObject = new("Health Readout", typeof(RectTransform));
            RectTransform readoutRect = readoutObject.GetComponent<RectTransform>();
            RectTransform templateRect = template.rectTransform;
            readoutRect.SetParent(templateRect.parent, false);
            readoutRect.anchorMin = templateRect.anchorMin;
            readoutRect.anchorMax = templateRect.anchorMax;
            readoutRect.anchoredPosition = templateRect.anchoredPosition;
            readoutRect.sizeDelta = templateRect.sizeDelta;
            readoutRect.pivot = templateRect.pivot;
            readoutRect.SetSiblingIndex(templateRect.GetSiblingIndex() + 1);

            TextMeshProUGUI readout = readoutObject.AddComponent<TextMeshProUGUI>();
            readout.font = template.font;
            readout.fontSharedMaterial = template.fontSharedMaterial;
            readout.fontSize = Mathf.Max(16f, template.fontSize - 5f);
            readout.color = new Color(0.92f, 0.94f, 0.98f, 0.95f);
            readout.alignment = TextAlignmentOptions.MidlineRight;
            readout.raycastTarget = false;
            readout.textWrappingMode = TextWrappingModes.NoWrap;
            return readout;
        }

        private Image CreateTrailFill(RectTransform fillRect, Transform trackTransform)
        {
            GameObject trailObject = new("Damage Trail", typeof(RectTransform));
            RectTransform trailRect = trailObject.GetComponent<RectTransform>();
            trailRect.SetParent(trackTransform, false);
            trailRect.anchorMin = fillRect.anchorMin;
            trailRect.anchorMax = fillRect.anchorMax;
            trailRect.anchoredPosition = fillRect.anchoredPosition;
            trailRect.sizeDelta = fillRect.sizeDelta;
            trailRect.pivot = fillRect.pivot;
            trailRect.SetSiblingIndex(fillRect.GetSiblingIndex());

            Image trailImage = trailObject.AddComponent<Image>();
            ConfigureSolidFillImage(trailImage);
            trailImage.fillAmount = _fill.fillAmount;
            trailImage.color = _trailColor;
            return trailImage;
        }

        private Image CreatePhaseMarker(Transform trackTransform)
        {
            GameObject markerObject = new("Phase Marker", typeof(RectTransform));
            RectTransform markerRect = markerObject.GetComponent<RectTransform>();
            markerRect.SetParent(trackTransform, false);
            markerRect.anchorMin = new Vector2(_phaseTwoThreshold, 0f);
            markerRect.anchorMax = new Vector2(_phaseTwoThreshold, 1f);
            markerRect.anchoredPosition = Vector2.zero;
            markerRect.sizeDelta = new Vector2(2f, 0f);
            markerRect.pivot = new Vector2(0.5f, 0.5f);
            markerRect.SetAsLastSibling();

            Image markerImage = markerObject.AddComponent<Image>();
            markerImage.sprite = _solidSprite;
            markerImage.color = _phaseMarkerColor;
            markerImage.raycastTarget = false;
            return markerImage;
        }

        private void DestroyGeneratedAssets()
        {
            if (_pillSprite != null)
            {
                Destroy(_pillSprite);
                _pillSprite = null;
            }

            if (_pillTexture != null)
            {
                Destroy(_pillTexture);
                _pillTexture = null;
            }

            if (_solidSprite != null)
            {
                Destroy(_solidSprite);
                _solidSprite = null;
            }

            if (_solidTexture != null)
            {
                Destroy(_solidTexture);
                _solidTexture = null;
            }
        }

        private void KillTweens()
        {
            _fadeTween?.Kill();
            _fadeTween = null;
            KillAnimationTweens();
        }

        private void KillAnimationTweens()
        {
            _trailTween?.Kill();
            _trailTween = null;
            _flashTween?.Kill();
            _flashTween = null;
            _phasePunchTween?.Kill();
            _phasePunchTween = null;
        }

        private static float GetHealthRatio(Health.Health health)
        {
            if (health == null || health.MaxHealth <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(health.CurrentHealth / health.MaxHealth);
        }
    }
}
