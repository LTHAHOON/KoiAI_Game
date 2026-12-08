using TMPro;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace KoiAI.Editor
{
    using KoiAI.AI;
    using KoiAI.Core;
    using KoiAI.UI;
    using KoiAI.Utilities;

    [InitializeOnLoad]
    public static class Stage3SetupTool
    {
        private const string KoreanFontGuid = "09f1f3a1ef52e934e98a1ed6a4dc8702";
        private const string SessionKey = "KoiAI_Stage3SetupTool_V4_Ran";

        static Stage3SetupTool()
        {
            EditorApplication.delayCall += RunOnceIfNeeded;
        }

        private static void RunOnceIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(SessionKey, false))
            {
                return;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.name != "InGameScene")
            {
                return;
            }

            Stage3TortureCutsceneController existing = Object.FindAnyObjectByType<Stage3TortureCutsceneController>(FindObjectsInactive.Include);
            CutsceneSpeechBubbleUI existingBubble = Object.FindAnyObjectByType<CutsceneSpeechBubbleUI>(FindObjectsInactive.Include);
            if (existing != null && existingBubble != null
                && existingBubble.GetComponent<VerticalLayoutGroup>() != null
                && existingBubble.GetComponent<ContentSizeFitter>() != null
                && existingBubble.GetComponent<Image>() == null)
            {
                SerializedObject existingSo = new(existing);
                bool alreadyOpening = existingSo.FindProperty("_playOnOpeningCutscene").boolValue
                    && !existingSo.FindProperty("_playOnTriggerEnter").boolValue;
                if (alreadyOpening)
                {
                    SessionState.SetBool(SessionKey, true);
                    return;
                }
            }

            SessionState.SetBool(SessionKey, true);
            SetupStage3CutsceneInActiveScene();
        }

        [MenuItem("KoiAI/Setup Stage 3 Torture Cutscene")]
        public static void SetupStage3CutsceneInActiveScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogError("[Stage3SetupTool] 유효한 활성 씬이 없습니다.");
                return;
            }

            CutsceneSpeechBubbleUI bubbleUI = Object.FindAnyObjectByType<CutsceneSpeechBubbleUI>(FindObjectsInactive.Include);
            if (bubbleUI == null)
            {
                bubbleUI = CreateSpeechBubbleUI();
            }
            else
            {
                EnsureSpeechBubbleAutoSizeComponents(bubbleUI);
            }

            GameObject triggerObj = GameObject.Find("StageZoneTrigger_Stage3");
            if (triggerObj == null)
            {
                Debug.LogError("[Stage3SetupTool] StageZoneTrigger_Stage3 오브젝트를 찾을 수 없습니다.");
                return;
            }

            Stage3TortureCutsceneController controller = triggerObj.GetComponent<Stage3TortureCutsceneController>();
            if (controller == null)
            {
                controller = Undo.AddComponent<Stage3TortureCutsceneController>(triggerObj);
            }

            WireControllerReferences(controller, bubbleUI);

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log("[Stage3SetupTool] Stage 3 고문 연출 및 말풍선 UI 세팅을 완료했습니다.");
        }

        private static CutsceneSpeechBubbleUI CreateSpeechBubbleUI()
        {
            GameObject canvasObj = GameObject.Find("Canvas_Base");
            if (canvasObj == null)
            {
                Debug.LogError("[Stage3SetupTool] Canvas_Base를 찾을 수 없습니다.");
                return null;
            }

            GameObject root = new("CutsceneSpeechBubbleUI", typeof(RectTransform), typeof(CanvasGroup), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(UIFollowToObject), typeof(CutsceneSpeechBubbleUI));
            Undo.RegisterCreatedObjectUndo(root, "Create CutsceneSpeechBubbleUI");
            root.transform.SetParent(canvasObj.transform, false);

            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.zero;
            rootRect.pivot = new Vector2(0.5f, 0f);
            rootRect.sizeDelta = new Vector2(400f, 100f);

            GameObject bgObj = new("Background", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            bgObj.transform.SetParent(root.transform, false);
            bgObj.transform.SetAsFirstSibling();
            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            Image bgImage = bgObj.GetComponent<Image>();
            bgImage.color = new Color(0.08f, 0.09f, 0.12f, 0.88f);
            bgImage.raycastTarget = false;

            LayoutElement bgLayout = bgObj.GetComponent<LayoutElement>();
            bgLayout.ignoreLayout = true;

            VerticalLayoutGroup layoutGroup = root.GetComponent<VerticalLayoutGroup>();
            layoutGroup.padding = new RectOffset(24, 24, 16, 16);
            layoutGroup.childAlignment = TextAnchor.MiddleCenter;
            layoutGroup.childControlWidth = true;
            layoutGroup.childControlHeight = true;
            layoutGroup.childForceExpandWidth = true;
            layoutGroup.childForceExpandHeight = false;

            ContentSizeFitter sizeFitter = root.GetComponent<ContentSizeFitter>();
            sizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            sizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject textObj = new("DialogueText", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObj.transform.SetParent(root.transform, false);
            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 12f);
            textRect.offsetMax = new Vector2(-18f, -12f);

            TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = LoadKoreanFont();
            if (font != null)
            {
                tmp.font = font;
            }
            tmp.fontSize = 22f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;

            UIFollowToObject follow = root.GetComponent<UIFollowToObject>();
            SerializedObject followSo = new(follow);
            followSo.FindProperty("_parentCanvasType").enumValueIndex = (int)CanvasType.BaseCanvas;
            followSo.FindProperty("_worldOffset").vector3Value = new Vector3(0f, 2.05f, 0f);
            followSo.FindProperty("_maxDistance").floatValue = 10f;
            followSo.FindProperty("_scaleMin").floatValue = 1f;
            followSo.FindProperty("_scaleMax").floatValue = 1f;
            followSo.ApplyModifiedPropertiesWithoutUndo();

            CutsceneSpeechBubbleUI bubbleUI = root.GetComponent<CutsceneSpeechBubbleUI>();
            SerializedObject bubbleSo = new(bubbleUI);
            bubbleSo.FindProperty("_canvasGroup").objectReferenceValue = root.GetComponent<CanvasGroup>();
            bubbleSo.FindProperty("_backgroundImage").objectReferenceValue = bgImage;
            bubbleSo.FindProperty("_dialogueText").objectReferenceValue = tmp;
            bubbleSo.FindProperty("_followToObject").objectReferenceValue = follow;
            bubbleSo.ApplyModifiedPropertiesWithoutUndo();

            root.SetActive(false);
            EditorUtility.SetDirty(root);
            return bubbleUI;
        }

        private static void EnsureSpeechBubbleAutoSizeComponents(CutsceneSpeechBubbleUI bubbleUI)
        {
            if (bubbleUI == null)
            {
                return;
            }

            GameObject go = bubbleUI.gameObject;

            Image rootImage = go.GetComponent<Image>();
            if (rootImage != null)
            {
                Transform existingBg = go.transform.Find("Background");
                GameObject bgObj = existingBg != null
                    ? existingBg.gameObject
                    : new GameObject("Background", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                if (existingBg == null)
                {
                    Undo.RegisterCreatedObjectUndo(bgObj, "Create SpeechBubble Background");
                    bgObj.transform.SetParent(go.transform, false);
                }
                bgObj.transform.SetAsFirstSibling();

                RectTransform bgRect = bgObj.GetComponent<RectTransform>();
                bgRect.anchorMin = Vector2.zero;
                bgRect.anchorMax = Vector2.one;
                bgRect.offsetMin = Vector2.zero;
                bgRect.offsetMax = Vector2.zero;

                Image bgImage = bgObj.GetComponent<Image>() ?? Undo.AddComponent<Image>(bgObj);
                bgImage.sprite = rootImage.sprite;
                bgImage.color = rootImage.color;
                bgImage.type = rootImage.type;
                bgImage.pixelsPerUnitMultiplier = rootImage.pixelsPerUnitMultiplier;
                bgImage.material = rootImage.material;
                bgImage.raycastTarget = false;

                LayoutElement bgLayout = bgObj.GetComponent<LayoutElement>() ?? Undo.AddComponent<LayoutElement>(bgObj);
                bgLayout.ignoreLayout = true;

                SerializedObject bubbleSo = new(bubbleUI);
                bubbleSo.FindProperty("_backgroundImage").objectReferenceValue = bgImage;
                bubbleSo.ApplyModifiedPropertiesWithoutUndo();

                Undo.DestroyObjectImmediate(rootImage);
                EditorUtility.SetDirty(go);
                EditorUtility.SetDirty(bgObj);
            }

            VerticalLayoutGroup layoutGroup = go.GetComponent<VerticalLayoutGroup>();
            if (layoutGroup == null)
            {
                layoutGroup = Undo.AddComponent<VerticalLayoutGroup>(go);
                layoutGroup.padding = new RectOffset(24, 24, 16, 16);
                layoutGroup.childAlignment = TextAnchor.MiddleCenter;
                layoutGroup.childControlWidth = true;
                layoutGroup.childControlHeight = true;
                layoutGroup.childForceExpandWidth = true;
                layoutGroup.childForceExpandHeight = false;
                EditorUtility.SetDirty(go);
            }

            ContentSizeFitter sizeFitter = go.GetComponent<ContentSizeFitter>();
            if (sizeFitter == null)
            {
                sizeFitter = Undo.AddComponent<ContentSizeFitter>(go);
                sizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                sizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                EditorUtility.SetDirty(go);
            }
        }

        private static void WireControllerReferences(Stage3TortureCutsceneController controller, CutsceneSpeechBubbleUI bubbleUI)
        {
            SerializedObject so = new(controller);

            so.FindProperty("_playOnOpeningCutscene").boolValue = true;
            so.FindProperty("_playOnTriggerEnter").boolValue = false;

            GameObject dollyCamObj = GameObject.Find("CM_DollySpline_Storyboard");
            if (dollyCamObj != null)
            {
                so.FindProperty("_cutsceneCamera").objectReferenceValue = dollyCamObj.GetComponent<CinemachineCamera>();
                so.FindProperty("_splineDolly").objectReferenceValue = dollyCamObj.GetComponent<CinemachineSplineDolly>();
            }

            GameObject human02Obj = GameObject.Find("Enemy_Human_02");
            WireEnemyUnit(so.FindProperty("_human02"), human02Obj);

            GameObject human03Obj = GameObject.Find("Enemy_Human_03");
            WireEnemyUnit(so.FindProperty("_human03"), human03Obj);

            GameObject roiObj = GameObject.Find("Roi");
            if (roiObj != null)
            {
                so.FindProperty("_roiAnimator").objectReferenceValue = roiObj.GetComponent<Animator>();
                so.FindProperty("_roiSpeakerAnchor").objectReferenceValue = roiObj.transform;
            }

            so.FindProperty("_speechBubbleUI").objectReferenceValue = bubbleUI;

            SerializedProperty linesProp = so.FindProperty("_dialogueLines");
            linesProp.ClearArray();
            AddDialogueLine(linesProp, CutsceneSpeakerType.Human02, "아직도 입을 열지 않겠다 이거지?", 0f, 1.6f, false, false);
            AddDialogueLine(linesProp, CutsceneSpeakerType.Human03, "시간이 없어. 출력 단계를 더 올려.", 0.1f, 1.6f, false, false);
            AddDialogueLine(linesProp, CutsceneSpeakerType.Human02, "크윽... 네가 버틸 수 있을 것 같아?!", 0.1f, 1.2f, true, false);
            AddDialogueLine(linesProp, CutsceneSpeakerType.Roi, "으아악...!! 그만해...!", 0.05f, 2.4f, false, true);
            AddDialogueLine(linesProp, CutsceneSpeakerType.Human03, "곧 복구될 거다. 계속 감시해!", 0.2f, 1.6f, false, false);

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(controller);
        }

        private static void WireEnemyUnit(SerializedProperty unitProp, GameObject enemyObj)
        {
            if (enemyObj == null)
            {
                return;
            }

            unitProp.FindPropertyRelative("_animator").objectReferenceValue = enemyObj.GetComponent<Animator>();
            unitProp.FindPropertyRelative("_aiBrain").objectReferenceValue = enemyObj.GetComponent<AIBrain>();
            unitProp.FindPropertyRelative("_aiWeaponAim").objectReferenceValue = enemyObj.GetComponent<AIWeaponAim>();
            unitProp.FindPropertyRelative("_speakerAnchor").objectReferenceValue = enemyObj.transform;

            Transform weaponTransform = FindChildRecursive(enemyObj.transform, "Skin_GunPistol");
            if (weaponTransform != null)
            {
                unitProp.FindPropertyRelative("_weaponObject").objectReferenceValue = weaponTransform.gameObject;
            }
        }

        private static void AddDialogueLine(
            SerializedProperty listProp,
            CutsceneSpeakerType speaker,
            string text,
            float delay,
            float duration,
            bool triggerReaction,
            bool triggerSeizure)
        {
            int index = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(index);
            SerializedProperty item = listProp.GetArrayElementAtIndex(index);
            item.FindPropertyRelative("_speaker").enumValueIndex = (int)speaker;
            item.FindPropertyRelative("_customAnchor").objectReferenceValue = null;
            item.FindPropertyRelative("_text").stringValue = text;
            item.FindPropertyRelative("_delayBeforeStart").floatValue = delay;
            item.FindPropertyRelative("_displayDuration").floatValue = duration;
            item.FindPropertyRelative("_triggerReaction").boolValue = triggerReaction;
            item.FindPropertyRelative("_triggerSeizure").boolValue = triggerSeizure;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            foreach (Transform child in parent)
            {
                if (child.name == targetName)
                {
                    return child;
                }

                Transform found = FindChildRecursive(child, targetName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static TMP_FontAsset LoadKoreanFont()
        {
            string path = AssetDatabase.GUIDToAssetPath(KoreanFontGuid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        }
    }
}
