using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    using KoiAI.Core;
    using KoiAI.Utilities;

    public class InGameControlsWindow : PopUpWindow_Canvas
    {
        private static readonly Color CategoryTextColor = new(0f, 128f / 255f, 214f / 255f, 1f);
        private static readonly Color RowBackgroundColor = new(1f, 1f, 1f, 0.95f);
        private static readonly Color KeyBadgeColor = new(0f, 168f / 255f, 1f, 1f);
        private static readonly Color DarkTextColor = new(0.1f, 0.1f, 0.1f, 1f);
        private static readonly Color DividerColor = new(0f, 0f, 0f, 0.15f);

        [Header("기본 팝업 설정")]
        [SerializeField]
        private CanvasGroup _canvasGroup;
        [SerializeField]
        private CanvasGroupFadeSettings _fadeSettings = new(0.2f, DG.Tweening.Ease.Linear, true);
        [SerializeField]
        private Button _closeButton;

        [Header("목록 스크롤 설정")]
        [SerializeField]
        private ScrollRect _scrollRect;
        [SerializeField]
        private RectTransform _contentRoot;
        [SerializeField]
        private TMP_FontAsset _fontAsset;
        [SerializeField]
        private Material _fontMaterial;

        private bool _initialized;
        private bool _isBound;
        private bool _isListBuilt;
        private Material _whiteFontMaterial;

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
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.gameObject.SetActive(false);
            }
        }

        public override void OnBeginOpen()
        {
            CheckOrInitialize();
            EnsureControlListBuilt();
            BindEvents();

            if (_scrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                _scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        public override void OnBeginClose()
        {
            UnbindEvents();
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            CheckOrInitialize();
            canvasGroup = _canvasGroup;
            settings = _fadeSettings;
            return _canvasGroup != null;
        }

        private void EnsureControlListBuilt()
        {
            if (_isListBuilt || _contentRoot == null)
            {
                return;
            }

            _isListBuilt = true;

            for (int i = _contentRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(_contentRoot.GetChild(i).gameObject);
            }

            IReadOnlyList<ControlCategory> categories = ControlsGuideData.Categories;
            for (int i = 0; i < categories.Count; i++)
            {
                ControlCategory category = categories[i];
                CreateCategoryHeader(category.Title, i > 0);

                for (int j = 0; j < category.Entries.Count; j++)
                {
                    CreateControlRow(category.Entries[j]);
                }
            }
        }

        private void CreateCategoryHeader(string title, bool addTopSpacing)
        {
            GameObject headerObj = new($"Category_{title}", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            headerObj.transform.SetParent(_contentRoot, false);

            VerticalLayoutGroup layout = headerObj.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, addTopSpacing ? 14 : 2, 4);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TMP_Text label = CreateText("Title", headerObj.transform, title, 23, CategoryTextColor, TextAlignmentOptions.Left, true);
            LayoutElement labelLayout = label.gameObject.AddComponent<LayoutElement>();
            labelLayout.minHeight = 30f;

            GameObject dividerObj = new("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            dividerObj.transform.SetParent(headerObj.transform, false);
            dividerObj.GetComponent<Image>().color = DividerColor;
            LayoutElement dividerLayout = dividerObj.GetComponent<LayoutElement>();
            dividerLayout.minHeight = 2f;
            dividerLayout.preferredHeight = 2f;
        }

        private void CreateControlRow(ControlEntry entry)
        {
            GameObject rowObj = new("ControlRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowObj.transform.SetParent(_contentRoot, false);
            rowObj.GetComponent<Image>().color = RowBackgroundColor;

            HorizontalLayoutGroup rowLayout = rowObj.GetComponent<HorizontalLayoutGroup>();
            rowLayout.padding = new RectOffset(14, 14, 10, 10);
            rowLayout.spacing = 16f;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;

            LayoutElement rowElement = rowObj.GetComponent<LayoutElement>();
            rowElement.minHeight = 52f;

            GameObject badgeObj = new("KeyBadge", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            badgeObj.transform.SetParent(rowObj.transform, false);
            badgeObj.GetComponent<Image>().color = KeyBadgeColor;

            HorizontalLayoutGroup badgeLayout = badgeObj.GetComponent<HorizontalLayoutGroup>();
            badgeLayout.padding = new RectOffset(10, 10, 6, 6);
            badgeLayout.childAlignment = TextAnchor.MiddleCenter;
            badgeLayout.childControlWidth = true;
            badgeLayout.childControlHeight = true;

            LayoutElement badgeElement = badgeObj.GetComponent<LayoutElement>();
            badgeElement.minWidth = 250f;
            badgeElement.preferredWidth = 250f;
            badgeElement.flexibleWidth = 0f;
            badgeElement.minHeight = 36f;

            CreateText("KeyText", badgeObj.transform, entry.KeyLabel, 18, Color.white, TextAlignmentOptions.Center, true);

            TMP_Text descText = CreateText("DescriptionText", rowObj.transform, entry.Description, 20, DarkTextColor, TextAlignmentOptions.Left);
            descText.textWrappingMode = TextWrappingModes.Normal;
            LayoutElement descElement = descText.gameObject.AddComponent<LayoutElement>();
            descElement.minWidth = 100f;
            descElement.preferredWidth = 480f;
            descElement.flexibleWidth = 1f;
            descElement.minHeight = 32f;
        }

        private TMP_Text CreateText(string name, Transform parent, string text, int fontSize, Color color, TextAlignmentOptions alignment, bool useWhiteFaceMaterial = false)
        {
            GameObject obj = new(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = alignment;
            if (_fontAsset != null)
            {
                tmp.font = _fontAsset;
                if (useWhiteFaceMaterial && _fontMaterial != null)
                {
                    if (_whiteFontMaterial == null)
                    {
                        _whiteFontMaterial = new Material(_fontMaterial);
                        _whiteFontMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                    }
                    tmp.fontSharedMaterial = _whiteFontMaterial;
                }
                else if (_fontMaterial != null)
                {
                    tmp.fontSharedMaterial = _fontMaterial;
                }
            }
            return tmp;
        }

        private void BindEvents()
        {
            if (_isBound)
            {
                return;
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.AddListener(OnClickClose);
            }

            _isBound = true;
        }

        private void UnbindEvents()
        {
            if (!_isBound)
            {
                return;
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.RemoveListener(OnClickClose);
            }

            _isBound = false;
        }

        private void OnClickClose()
        {
            PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);
        }

        private void OnDestroy()
        {
            UnbindEvents();
            if (_whiteFontMaterial != null)
            {
                Destroy(_whiteFontMaterial);
                _whiteFontMaterial = null;
            }
        }
    }
}
