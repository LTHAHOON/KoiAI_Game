using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    using KoiAI.Core;

    public class LobbyControlsWindow : PopUpWindow_UID
    {
        private static readonly Color CategoryTitleColor = new(0f, 128f / 255f, 214f / 255f, 1f);
        private static readonly Color DividerColor = new(1f, 1f, 1f, 0.55f);
        private static readonly Color RowBackgroundColor = new(1f, 1f, 1f, 0.92f);
        private static readonly Color KeyBadgeColor = new(0f, 168f / 255f, 1f, 1f);
        private static readonly Color DarkTextColor = new(25f / 255f, 25f / 255f, 25f / 255f, 1f);

        private VisualElement _controlsRoot;
        private Button _closeButton;
        private ScrollView _scrollView;
        private bool _isInitialized;

        private void Start()
        {
            InitializeView();
        }

        public void InitializeView()
        {
            PopUpWindowContainer<UIDocument, string> windowContainer = GetPopUpWindowContainer();
            if (windowContainer == null || windowContainer.Parent == null || windowContainer.Parent.rootVisualElement == null)
            {
                Debug.LogError("[LobbyControlsWindow] UIDocument Container가 연결되지 않았습니다.");
                return;
            }

            VisualElement currentRoot = windowContainer.Parent.rootVisualElement.Q<VisualElement>(windowContainer.Window);
            if (currentRoot == null)
            {
                Debug.LogError($"[LobbyControlsWindow] UXML 요소 '{windowContainer.Window}'를 찾을 수 없습니다.");
                return;
            }

            if (_isInitialized && _controlsRoot == currentRoot)
            {
                if (_scrollView != null && _scrollView.childCount == 0)
                {
                    BuildControlList();
                }
                return;
            }

            if (_isInitialized)
            {
                UnbindEvents();
            }

            _controlsRoot = currentRoot;
            _controlsRoot.visible = false;

            _closeButton = _controlsRoot.Q<Button>("close-button");
            _scrollView = _controlsRoot.Q<ScrollView>("controls-scroll-view");

            BuildControlList();
            BindEvents();
            _isInitialized = true;
        }

        public override void OnBeginOpen()
        {
            InitializeView();
            if (_scrollView != null)
            {
                _scrollView.scrollOffset = Vector2.zero;
            }
        }

        private void BuildControlList()
        {
            if (_scrollView == null)
            {
                return;
            }

            _scrollView.Clear();

            IReadOnlyList<ControlCategory> categories = ControlsGuideData.Categories;
            for (int i = 0; i < categories.Count; i++)
            {
                ControlCategory category = categories[i];
                VisualElement section = new();
                section.style.marginTop = i == 0 ? 4 : 18;
                section.style.marginBottom = 8;

                Label categoryLabel = new(category.Title);
                categoryLabel.AddToClassList("terrarum-text");
                categoryLabel.style.fontSize = 26;
                categoryLabel.style.color = CategoryTitleColor;
                categoryLabel.style.marginBottom = 6;
                section.Add(categoryLabel);

                VisualElement divider = new();
                divider.style.height = 2;
                divider.style.backgroundColor = DividerColor;
                divider.style.marginBottom = 10;
                section.Add(divider);

                for (int j = 0; j < category.Entries.Count; j++)
                {
                    ControlEntry entry = category.Entries[j];
                    VisualElement row = new();
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.alignItems = Align.Center;
                    row.style.backgroundColor = RowBackgroundColor;
                    row.style.paddingTop = 10;
                    row.style.paddingBottom = 10;
                    row.style.paddingLeft = 14;
                    row.style.paddingRight = 14;
                    row.style.marginBottom = 8;

                    VisualElement badge = new();
                    badge.style.width = 250;
                    badge.style.flexShrink = 0;
                    badge.style.minHeight = 36;
                    badge.style.backgroundColor = KeyBadgeColor;
                    badge.style.justifyContent = Justify.Center;
                    badge.style.alignItems = Align.Center;
                    badge.style.paddingTop = 6;
                    badge.style.paddingBottom = 6;
                    badge.style.paddingLeft = 10;
                    badge.style.paddingRight = 10;
                    badge.style.marginRight = 16;

                    Label keyLabel = new(entry.KeyLabel);
                    keyLabel.AddToClassList("terrarum-text");
                    keyLabel.style.fontSize = 19;
                    keyLabel.style.color = Color.white;
                    keyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                    keyLabel.style.whiteSpace = WhiteSpace.Normal;
                    badge.Add(keyLabel);

                    Label descLabel = new(entry.Description);
                    descLabel.AddToClassList("terrarum-text");
                    descLabel.style.fontSize = 21;
                    descLabel.style.color = DarkTextColor;
                    descLabel.style.flexGrow = 1;
                    descLabel.style.flexShrink = 1;
                    descLabel.style.whiteSpace = WhiteSpace.Normal;
                    descLabel.style.unityTextAlign = TextAnchor.MiddleLeft;

                    row.Add(badge);
                    row.Add(descLabel);
                    section.Add(row);
                }

                _scrollView.Add(section);
            }
        }

        private void BindEvents()
        {
            if (_closeButton != null)
            {
                _closeButton.clicked += OnClickClose;
            }
        }

        private void UnbindEvents()
        {
            if (_closeButton != null)
            {
                _closeButton.clicked -= OnClickClose;
            }
        }

        private void OnClickClose()
        {
            PopUpManager.Instance.ChangePopUpState(PopUpState.Close, this);
        }

        private void OnDestroy()
        {
            if (_isInitialized)
            {
                UnbindEvents();
            }
        }
    }
}
