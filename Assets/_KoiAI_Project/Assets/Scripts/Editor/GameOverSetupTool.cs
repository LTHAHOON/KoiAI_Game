using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace KoiAI.Editor
{
    using KoiAI.Player;
    using KoiAI.UI;

    public static class GameOverSetupTool
    {
        private const string KoreanFontGuid = "09f1f3a1ef52e934e98a1ed6a4dc8702";
        private const string CleanFontMaterialPath = "Assets/_KoiAI_Project/Assets/Font/TerrarumSansBitmap_Clean.mat";
        private const string LoadingScenePath = "Assets/_KoiAI_Project/Scenes/LoadingScreenScene.unity";
        private const string InGameScenePath = "Assets/_KoiAI_Project/Scenes/InGameScene.unity";
        private const string LobbyScenePath = "Assets/_KoiAI_Project/Scenes/LobbyScene.unity";

        private static readonly Color PanelBackgroundColor = new(0.84f, 0.84f, 0.84f, 0.96f);
        private static readonly Color DimColor = new(0f, 0f, 0f, 0.45f);
        private static readonly Color ButtonDefaultColor = Color.white;
        private static readonly Color AccentColor = new(0f, 168f / 255f, 1f, 1f);
        private static readonly Color DarkTextColor = new(0.1f, 0.1f, 0.1f, 1f);

        private static Material _cleanFontMaterial;

        [MenuItem("KoiAI/Setup GameOver Popup (InGameScene)")]
        public static void SetupInGameSceneGameOverPopup()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.name != "InGameScene")
            {
                Debug.LogWarning($"[GameOverSetupTool] InGameScene을 연 상태에서 실행하세요. 현재 씬: '{activeScene.name}'");
                return;
            }

            Canvas baseCanvas = FindBaseCanvas();
            if (baseCanvas == null)
            {
                Debug.LogError("[GameOverSetupTool] InGameScene에서 Canvas_Base를 찾을 수 없습니다.");
                return;
            }

            TMP_FontAsset font = LoadKoreanFont();

            GameOverWindow existing = UnityEngine.Object.FindAnyObjectByType<GameOverWindow>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing.gameObject);
            }

            GameOverWindow gameOverWindow = CreateGameOverWindow(baseCanvas.transform, font);
            gameOverWindow.transform.SetAsLastSibling();

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log("[GameOverSetupTool] InGameScene에 GameOverWindow 구성을 완료했습니다.");
        }

        private static Canvas FindBaseCanvas()
        {
            GameObject baseCanvasObj = GameObject.Find("Canvas_Base");
            if (baseCanvasObj != null && baseCanvasObj.TryGetComponent(out Canvas canvas))
            {
                return canvas;
            }

            return UnityEngine.Object.FindAnyObjectByType<Canvas>(FindObjectsInactive.Include);
        }

        private static TMP_FontAsset LoadKoreanFont()
        {
            string path = AssetDatabase.GUIDToAssetPath(KoreanFontGuid);
            TMP_FontAsset font = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            EnsureCleanFontMaterial(font);
            return font;
        }

        private static void EnsureCleanFontMaterial(TMP_FontAsset font)
        {
            if (font == null || font.material == null)
            {
                _cleanFontMaterial = null;
                return;
            }

            _cleanFontMaterial = AssetDatabase.LoadAssetAtPath<Material>(CleanFontMaterialPath);
            if (_cleanFontMaterial == null)
            {
                _cleanFontMaterial = new Material(font.material);
                _cleanFontMaterial.DisableKeyword("GLOW_ON");
                _cleanFontMaterial.DisableKeyword("UNDERLAY_ON");
                _cleanFontMaterial.DisableKeyword("OUTLINE_ON");
                if (_cleanFontMaterial.HasProperty("_GlowPower"))
                {
                    _cleanFontMaterial.SetFloat("_GlowPower", 0f);
                }
                if (_cleanFontMaterial.HasProperty("_OutlineWidth"))
                {
                    _cleanFontMaterial.SetFloat("_OutlineWidth", 0f);
                }
                AssetDatabase.CreateAsset(_cleanFontMaterial, CleanFontMaterialPath);
                AssetDatabase.SaveAssets();
            }
        }

        private static GameOverWindow CreateGameOverWindow(Transform canvasTransform, TMP_FontAsset font)
        {
            GameObject rootObj = new("GameOverWindow", typeof(RectTransform), typeof(GameOverWindow));
            rootObj.transform.SetParent(canvasTransform, false);
            StretchFull(rootObj.GetComponent<RectTransform>());

            GameObject contentObj = new("Content", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            contentObj.transform.SetParent(rootObj.transform, false);
            StretchFull(contentObj.GetComponent<RectTransform>());
            contentObj.GetComponent<Image>().color = DimColor;

            GameObject panelObj = new("Panel", typeof(RectTransform), typeof(Image));
            panelObj.transform.SetParent(contentObj.transform, false);
            RectTransform panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(440f, 360f);
            panelObj.GetComponent<Image>().color = PanelBackgroundColor;

            TMP_Text title = CreateText("TitleText", panelObj.transform, "퀘스트 실패", 36, font, DarkTextColor);
            RectTransform titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -32f);
            titleRect.sizeDelta = new Vector2(0f, 52f);

            TMP_Text subtitle = CreateText("SubtitleText", panelObj.transform, "모든 캐릭터가 쓰러졌습니다", 18, font, DarkTextColor);
            subtitle.fontStyle = FontStyles.Normal;
            RectTransform subtitleRect = subtitle.rectTransform;
            subtitleRect.anchorMin = new Vector2(0f, 1f);
            subtitleRect.anchorMax = new Vector2(1f, 1f);
            subtitleRect.pivot = new Vector2(0.5f, 1f);
            subtitleRect.anchoredPosition = new Vector2(0f, -92f);
            subtitleRect.sizeDelta = new Vector2(-32f, 32f);

            Button retryBtn = CreateButton("RetryButton", panelObj.transform, "다시 시작", font, new Vector2(320f, 64f), new Vector2(0f, -14f));
            Button returnMenuBtn = CreateButton("ReturnMenuButton", panelObj.transform, "게임 메뉴로 돌아가기", font, new Vector2(320f, 64f), new Vector2(0f, -98f));

            CharacterSwitchController switchController =
                UnityEngine.Object.FindAnyObjectByType<CharacterSwitchController>(FindObjectsInactive.Include);
            if (switchController == null)
            {
                Debug.LogWarning("[GameOverSetupTool] CharacterSwitchController를 찾지 못했습니다. Inspector에서 수동 연결이 필요합니다.");
            }

            GameOverWindow gameOverWindow = rootObj.GetComponent<GameOverWindow>();
            SerializedObject so = new(gameOverWindow);
            SerializedProperty containerProp = so.FindProperty("_popUpWindowContainer");
            containerProp.FindPropertyRelative("_parent").objectReferenceValue = rootObj.transform;
            containerProp.FindPropertyRelative("_window").objectReferenceValue = contentObj;
            containerProp.FindPropertyRelative("_renderType").enumValueIndex = (int)PopUpRenderType.Canvas;

            so.FindProperty("_canvasGroup").objectReferenceValue = contentObj.GetComponent<CanvasGroup>();
            so.FindProperty("_titleText").objectReferenceValue = title;
            so.FindProperty("_subtitleText").objectReferenceValue = subtitle;
            so.FindProperty("_retryButton").objectReferenceValue = retryBtn;
            so.FindProperty("_returnMenuButton").objectReferenceValue = returnMenuBtn;
            so.FindProperty("_characterSwitchController").objectReferenceValue = switchController;
            so.FindProperty("_loadingSceneReference").FindPropertyRelative("_scenePathRecord").stringValue = LoadingScenePath;
            so.FindProperty("_inGameSceneReference").FindPropertyRelative("_scenePathRecord").stringValue = InGameScenePath;
            so.FindProperty("_lobbySceneReference").FindPropertyRelative("_scenePathRecord").stringValue = LobbyScenePath;
            so.ApplyModifiedPropertiesWithoutUndo();

            contentObj.SetActive(false);
            EditorUtility.SetDirty(gameOverWindow);
            return gameOverWindow;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static TMP_Text CreateText(string name, Transform parent, string text, int fontSize, TMP_FontAsset font, Color color)
        {
            GameObject obj = new(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            if (font != null)
            {
                tmp.font = font;
                if (_cleanFontMaterial != null)
                {
                    tmp.fontSharedMaterial = _cleanFontMaterial;
                }
            }
            return tmp;
        }

        private static Button CreateButton(string name, Transform parent, string label, TMP_FontAsset font, Vector2 size, Vector2 anchoredPos)
        {
            GameObject btnObj = new(name, typeof(RectTransform), typeof(Image), typeof(Button));
            btnObj.transform.SetParent(parent, false);
            RectTransform rect = btnObj.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPos;

            Image img = btnObj.GetComponent<Image>();
            img.color = ButtonDefaultColor;

            Button btn = btnObj.GetComponent<Button>();
            ColorBlock colors = btn.colors;
            colors.highlightedColor = AccentColor;
            colors.pressedColor = new Color(0.51f, 0.85f, 0.97f, 1f);
            btn.colors = colors;

            TMP_Text tmp = CreateText("Text", btnObj.transform, label, 22, font, DarkTextColor);
            StretchFull(tmp.rectTransform);
            return btn;
        }
    }
}
