using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace KoiAI.Editor
{
    using KoiAI.Interact;
    using KoiAI.Player;
    using KoiAI.Rendering;
    using KoiAI.UI;
    using KoiAI.Utilities;

    [InitializeOnLoad]
    public static class Stage2SetupTool
    {
        private const string KoreanFontGuid = "09f1f3a1ef52e934e98a1ed6a4dc8702";
        private const string SessionKey = "KoiAI_Stage2SetupTool_V2_Ran";

        static Stage2SetupTool()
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

            OxygenGeneratorWindow oxyWindow = Object.FindAnyObjectByType<OxygenGeneratorWindow>(FindObjectsInactive.Include);
            bool needsPinSetup = oxyWindow != null && new SerializedObject(oxyWindow).FindProperty("_pinCodes").arraySize == 0;
            bool needsHandwheel = Object.FindAnyObjectByType<OxygenHandwheelInteractable>(FindObjectsInactive.Include) == null;

            if (!needsPinSetup && !needsHandwheel)
            {
                SessionState.SetBool(SessionKey, true);
                return;
            }

            SessionState.SetBool(SessionKey, true);
            SetupStage2InActiveScene();
        }

        [MenuItem("KoiAI/Setup Stage 2 Oxygen & Handwheel")]
        public static void SetupStage2InActiveScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogError("[Stage2SetupTool] 유효한 활성 씬이 없습니다.");
                return;
            }

            bool changed = false;

            // 1. MonitorScreenWindow._childPopUpWindows에서 OxygenGeneratorWindow 제거(독립 팝업으로 동작) + OxygenGeneratorWindow 내부 PIN UI 구성
            MonitorScreenWindow monitorScreenWindow = Object.FindAnyObjectByType<MonitorScreenWindow>(FindObjectsInactive.Include);
            OxygenGeneratorWindow oxygenGeneratorWindow = Object.FindAnyObjectByType<OxygenGeneratorWindow>(FindObjectsInactive.Include);
            if (monitorScreenWindow != null && oxygenGeneratorWindow != null)
            {
                SerializedObject so = new SerializedObject(monitorScreenWindow);
                SerializedProperty childListProp = so.FindProperty("_childPopUpWindows");
                for (int i = childListProp.arraySize - 1; i >= 0; i--)
                {
                    if (childListProp.GetArrayElementAtIndex(i).objectReferenceValue == oxygenGeneratorWindow)
                    {
                        childListProp.DeleteArrayElementAtIndex(i);
                        changed = true;
                    }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(monitorScreenWindow);
            }

            if (oxygenGeneratorWindow != null && SetupOxygenGeneratorWindowPinUI(oxygenGeneratorWindow, monitorScreenWindow))
            {
                changed = true;
            }

            // 2. Wall_Console_01_Large (OxygenGeneratorInteractable) 확인
            OxygenGeneratorInteractable oxygenGenerator = Object.FindAnyObjectByType<OxygenGeneratorInteractable>(FindObjectsInactive.Include);

            // 3. OxygenHandwheel 설정 + Gauge UI 생성
            GameObject handwheelObj = GameObject.Find("OxygenHandwheel");
            if (handwheelObj != null)
            {
                if (!handwheelObj.CompareTag("PlayerInteractable"))
                {
                    Undo.RecordObject(handwheelObj, "Set OxygenHandwheel Tag");
                    handwheelObj.tag = "PlayerInteractable";
                    changed = true;
                }

                Collider col = handwheelObj.GetComponent<Collider>();
                if (col == null)
                {
                    BoxCollider box = Undo.AddComponent<BoxCollider>(handwheelObj);
                    box.isTrigger = true;
                    box.size = new Vector3(1.2f, 1.2f, 1.2f);
                    changed = true;
                }

                OxygenHandwheelGaugeUI gaugeUI = Object.FindAnyObjectByType<OxygenHandwheelGaugeUI>(FindObjectsInactive.Include);
                if (gaugeUI == null)
                {
                    gaugeUI = CreateHandwheelGaugeUI();
                    if (gaugeUI != null)
                    {
                        changed = true;
                    }
                }

                OxygenHandwheelInteractable handwheelInteractable = handwheelObj.GetComponent<OxygenHandwheelInteractable>();
                if (handwheelInteractable == null)
                {
                    handwheelInteractable = Undo.AddComponent<OxygenHandwheelInteractable>(handwheelObj);
                    changed = true;
                }

                Transform wheelChild = handwheelObj.transform.Find("Wheel");
                SerializedObject hwSo = new SerializedObject(handwheelInteractable);
                hwSo.FindProperty("_oxygenGenerator").objectReferenceValue = oxygenGenerator;
                hwSo.FindProperty("_wheelTransform").objectReferenceValue = wheelChild != null ? wheelChild : handwheelObj.transform;
                hwSo.FindProperty("_uiAnchorTarget").objectReferenceValue = handwheelObj;
                hwSo.FindProperty("_gaugeUI").objectReferenceValue = gaugeUI;
                hwSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(handwheelInteractable);
                changed = true;
                Debug.Log("[Stage2SetupTool] OxygenHandwheel 및 OxygenHandwheelGaugeUI 연결 완료.");
            }
            else
            {
                Debug.LogWarning("[Stage2SetupTool] 씬에서 'OxygenHandwheel' 오브젝트를 찾지 못했습니다.");
            }

            // 4. StageZoneTrigger 배치 (1스테이지: 플레이어 시작 위치, 2~3스테이지: 계단 위치)
            if (Object.FindAnyObjectByType<StageZoneTrigger>(FindObjectsInactive.Include) == null)
            {
                CreateStageZoneTriggers();
                changed = true;
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);
                Debug.Log("[Stage2SetupTool] InGameScene 저장 완료.");
            }
        }

        private static bool SetupOxygenGeneratorWindowPinUI(OxygenGeneratorWindow oxyWindow, MonitorScreenWindow monitorScreenWindow)
        {
            SerializedObject oxySo = new SerializedObject(oxyWindow);
            bool modified = false;

            // Close 버튼 자동 연결
            SerializedProperty closeBtnProp = oxySo.FindProperty("_closeButton");
            if (closeBtnProp.objectReferenceValue == null)
            {
                Transform closeTf = oxyWindow.transform.Find("MonitorClose_Button");
                if (closeTf != null && closeTf.TryGetComponent(out Button closeBtn))
                {
                    closeBtnProp.objectReferenceValue = closeBtn;
                    modified = true;
                }
            }

            // HUD 숨김 CanvasGroup 복사
            SerializedProperty hidingProp = oxySo.FindProperty("_hidingCanvasGroups");
            if (hidingProp.arraySize == 0 && monitorScreenWindow != null)
            {
                SerializedObject monSo = new SerializedObject(monitorScreenWindow);
                SerializedProperty monHiding = monSo.FindProperty("_hidingCanvasGroups");
                for (int i = 0; i < monHiding.arraySize; i++)
                {
                    hidingProp.InsertArrayElementAtIndex(i);
                    hidingProp.GetArrayElementAtIndex(i).objectReferenceValue = monHiding.GetArrayElementAtIndex(i).objectReferenceValue;
                }
                if (monHiding.arraySize > 0)
                {
                    modified = true;
                }
            }

            // 기존 LoginMonitorWindow UI를 OxygenGeneratorWindow 내부 자식으로 복제하여 PIN 입력 패널 구성
            SerializedProperty pinCodesProp = oxySo.FindProperty("_pinCodes");
            if (pinCodesProp.arraySize == 0)
            {
                LoginMonitorWindow loginTemplate = Object.FindAnyObjectByType<LoginMonitorWindow>(FindObjectsInactive.Include);
                if (loginTemplate != null)
                {
                    GameObject pinClone = Object.Instantiate(loginTemplate.gameObject, oxyWindow.transform);
                    pinClone.name = "OxygenPinLogin_Panel";
                    Undo.RegisterCreatedObjectUndo(pinClone, "Create OxygenPinLogin_Panel");

                    // 복제 전 LoginMonitorWindow에서 필드 참조 읽기
                    SerializedObject loginSo = new SerializedObject(loginTemplate);
                    LoginMonitorWindow clonedLogin = pinClone.GetComponent<LoginMonitorWindow>();
                    SerializedObject clonedLoginSo = new SerializedObject(clonedLogin);

                    oxySo.FindProperty("_pinPanel").objectReferenceValue = pinClone;
                    oxySo.FindProperty("_hiddenInputField_Code").objectReferenceValue = clonedLoginSo.FindProperty("_hiddenInputField_Code").objectReferenceValue;
                    oxySo.FindProperty("_pinCodeBar").objectReferenceValue = clonedLoginSo.FindProperty("_pinCodeBar").objectReferenceValue;
                    oxySo.FindProperty("_pinCodeOffset").floatValue = clonedLoginSo.FindProperty("_pinCodeOffset").floatValue;
                    oxySo.FindProperty("_pinNotificationText").objectReferenceValue = clonedLoginSo.FindProperty("_pinNotificationText").objectReferenceValue;

                    SerializedProperty srcPins = clonedLoginSo.FindProperty("_pinCodes");
                    pinCodesProp.ClearArray();
                    for (int i = 0; i < srcPins.arraySize; i++)
                    {
                        pinCodesProp.InsertArrayElementAtIndex(i);
                        pinCodesProp.GetArrayElementAtIndex(i).objectReferenceValue = srcPins.GetArrayElementAtIndex(i).objectReferenceValue;
                    }

                    // 복제본에서 LoginMonitorWindow 컴포넌트 제거하고 CanvasGroup alpha=1, 초기 비활성화
                    Object.DestroyImmediate(clonedLogin);
                    if (pinClone.TryGetComponent(out CanvasGroup pinCg))
                    {
                        pinCg.alpha = 1f;
                        pinCg.interactable = true;
                        pinCg.blocksRaycasts = true;
                    }
                    pinClone.SetActive(false);

                    // Close 버튼을 최상단으로 올려서 PIN 화면에서도 닫기 버튼이 보이도록 배치
                    Transform closeTf = oxyWindow.transform.Find("MonitorClose_Button");
                    if (closeTf != null)
                    {
                        closeTf.SetAsLastSibling();
                    }

                    modified = true;
                    Debug.Log("[Stage2SetupTool] OxygenGeneratorWindow 내부에 OxygenPinLogin_Panel 구성 완료.");
                }
            }

            if (modified)
            {
                oxySo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(oxyWindow);
            }

            return modified;
        }

        private static OxygenHandwheelGaugeUI CreateHandwheelGaugeUI()
        {
            UIManager uiManager = Object.FindAnyObjectByType<UIManager>(FindObjectsInactive.Include);
            if (uiManager == null)
            {
                Debug.LogWarning("[Stage2SetupTool] UIManager를 찾지 못해 OxygenHandwheelGaugeUI를 생성할 수 없습니다.");
                return null;
            }

            SerializedObject uiManagerSo = new SerializedObject(uiManager);
            Canvas baseCanvas = uiManagerSo.FindProperty("_baseCanvas").objectReferenceValue as Canvas;
            if (baseCanvas == null)
            {
                Debug.LogWarning("[Stage2SetupTool] UIManager._baseCanvas가 비어 있습니다.");
                return null;
            }

            TMP_FontAsset fontAsset = null;
            string fontPath = AssetDatabase.GUIDToAssetPath(KoreanFontGuid);
            if (!string.IsNullOrEmpty(fontPath))
            {
                fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
            }

            GameObject root = new GameObject("OxygenHandwheel_Gauge_UI", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(UIFollowToObject), typeof(OxygenHandwheelGaugeUI));
            Undo.RegisterCreatedObjectUndo(root, "Create OxygenHandwheel_Gauge_UI");
            root.transform.SetParent(baseCanvas.transform, false);
            root.layer = baseCanvas.gameObject.layer;

            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.zero;
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(260f, 110f);

            Image bgImage = root.GetComponent<Image>();
            bgImage.color = new Color(0.06f, 0.09f, 0.14f, 0.88f);
            bgImage.raycastTarget = false;

            // 진행도 텍스트 (상단)
            GameObject progressTextObj = CreateChildUI("ProgressText", root.transform, typeof(TextMeshProUGUI));
            RectTransform progressTextRect = progressTextObj.GetComponent<RectTransform>();
            progressTextRect.anchorMin = new Vector2(0f, 1f);
            progressTextRect.anchorMax = new Vector2(1f, 1f);
            progressTextRect.pivot = new Vector2(0.5f, 1f);
            progressTextRect.anchoredPosition = new Vector2(0f, -8f);
            progressTextRect.sizeDelta = new Vector2(-20f, 24f);
            TextMeshProUGUI progressTmp = progressTextObj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null) progressTmp.font = fontAsset;
            progressTmp.fontSize = 18f;
            progressTmp.alignment = TextAlignmentOptions.Center;
            progressTmp.color = Color.white;
            progressTmp.text = "0%";
            progressTmp.raycastTarget = false;

            // 총 차단 진행도 바
            Image totalFill = CreateBar(root.transform, "TotalProgressBar", new Vector2(0f, -36f), new Vector2(230f, 12f), new Color(0.25f, 0.9f, 0.55f, 1f));

            // Space 홀드 충전 게이지 바
            Image chargeFill = CreateBar(root.transform, "ChargeGaugeBar", new Vector2(0f, -56f), new Vector2(230f, 16f), new Color(0.2f, 0.85f, 1f, 1f));

            // 안내 문구 (하단)
            GameObject hintTextObj = CreateChildUI("HintText", root.transform, typeof(TextMeshProUGUI));
            RectTransform hintTextRect = hintTextObj.GetComponent<RectTransform>();
            hintTextRect.anchorMin = new Vector2(0f, 0f);
            hintTextRect.anchorMax = new Vector2(1f, 0f);
            hintTextRect.pivot = new Vector2(0.5f, 0f);
            hintTextRect.anchoredPosition = new Vector2(0f, 8f);
            hintTextRect.sizeDelta = new Vector2(-16f, 26f);
            TextMeshProUGUI hintTmp = hintTextObj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null) hintTmp.font = fontAsset;
            hintTmp.fontSize = 13f;
            hintTmp.alignment = TextAlignmentOptions.Center;
            hintTmp.color = new Color(0.85f, 0.92f, 1f, 1f);
            hintTmp.text = "SPACE 꾹 눌러 충전 후 떼서 돌리기";
            hintTmp.raycastTarget = false;

            // UIFollowToObject 설정 (배관 옆 안 가려지는 위치)
            UIFollowToObject follow = root.GetComponent<UIFollowToObject>();
            SerializedObject followSo = new SerializedObject(follow);
            followSo.FindProperty("_parentCanvasType").enumValueIndex = (int)CanvasType.BaseCanvas;
            followSo.FindProperty("_worldOffset").vector3Value = new Vector3(0.95f, 0.3f, 0f);
            followSo.FindProperty("_viewPortOffset").vector3Value = Vector3.zero;
            followSo.FindProperty("_scaleOffset").vector3Value = Vector3.zero;
            followSo.FindProperty("_maxDistance").floatValue = 100f;
            followSo.FindProperty("_scaleMax").floatValue = 1f;
            followSo.FindProperty("_scaleMin").floatValue = 0.65f;
            followSo.ApplyModifiedPropertiesWithoutUndo();

            // OxygenHandwheelGaugeUI 참조 연결
            OxygenHandwheelGaugeUI gaugeUI = root.GetComponent<OxygenHandwheelGaugeUI>();
            SerializedObject gaugeSo = new SerializedObject(gaugeUI);
            gaugeSo.FindProperty("_canvasGroup").objectReferenceValue = root.GetComponent<CanvasGroup>();
            gaugeSo.FindProperty("_followToObject").objectReferenceValue = follow;
            gaugeSo.FindProperty("_chargeFillImage").objectReferenceValue = chargeFill;
            gaugeSo.FindProperty("_totalProgressFillImage").objectReferenceValue = totalFill;
            gaugeSo.FindProperty("_progressText").objectReferenceValue = progressTmp;
            gaugeSo.FindProperty("_hintText").objectReferenceValue = hintTmp;
            gaugeSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(root);
            return gaugeUI;
        }

        private static GameObject CreateChildUI(string name, Transform parent, params System.Type[] components)
        {
            GameObject go = new GameObject(name, new[] { typeof(RectTransform) }.Concat(components).ToArray());
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            return go;
        }

        private static Image CreateBar(Transform parent, string name, Vector2 anchoredPosTop, Vector2 size, Color fillColor)
        {
            GameObject bgObj = CreateChildUI(name, parent, typeof(Image));
            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(0.5f, 1f);
            bgRect.anchorMax = new Vector2(0.5f, 1f);
            bgRect.pivot = new Vector2(0.5f, 1f);
            bgRect.anchoredPosition = anchoredPosTop;
            bgRect.sizeDelta = size;
            Image bgImg = bgObj.GetComponent<Image>();
            bgImg.color = new Color(0.16f, 0.2f, 0.26f, 0.95f);
            bgImg.raycastTarget = false;

            GameObject fillObj = CreateChildUI("Fill", bgObj.transform, typeof(Image));
            RectTransform fillRect = fillObj.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            Image fillImg = fillObj.GetComponent<Image>();
            fillImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = 0;
            fillImg.fillAmount = 0f;
            fillImg.color = fillColor;
            fillImg.raycastTarget = false;

            return fillImg;
        }

        private static void CreateStageZoneTriggers()
        {
            GameObject parent = new GameObject("--StageZones");
            Undo.RegisterCreatedObjectUndo(parent, "Create --StageZones");

            // 1스테이지: 플레이어 시작 위치
            PlayerController player = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            Vector3 stage1Pos = player != null ? player.transform.position : Vector3.zero;
            CreateZoneTrigger(parent.transform, "StageZoneTrigger_Stage1", stage1Pos, new Vector3(6f, 4f, 6f), 0, true);

            // 2~3스테이지: 계단(StairsController) 위치 기반 배치
            StairsController[] stairs = Object.FindObjectsByType<StairsController>(FindObjectsInactive.Include)
                .OrderBy(s => s.transform.position.y)
                .ToArray();

            for (int i = 0; i < 2; i++)
            {
                int targetStageIndex = i + 1;
                Vector3 pos = i < stairs.Length
                    ? stairs[i].transform.position + new Vector3(0f, 1.5f, 0f)
                    : stage1Pos + new Vector3(0f, 5f * targetStageIndex, 0f);
                CreateZoneTrigger(parent.transform, $"StageZoneTrigger_Stage{targetStageIndex + 1}", pos, new Vector3(5f, 4f, 5f), targetStageIndex, false);
            }

            Debug.Log($"[Stage2SetupTool] StageZoneTrigger 3개 생성 완료 (탐지된 계단 수: {stairs.Length}).");
        }

        private static void CreateZoneTrigger(Transform parent, string name, Vector3 worldPos, Vector3 size, int stageIndex, bool setOnStart)
        {
            GameObject zone = new GameObject(name, typeof(BoxCollider), typeof(StageZoneTrigger));
            Undo.RegisterCreatedObjectUndo(zone, $"Create {name}");
            zone.transform.SetParent(parent, true);
            zone.transform.position = worldPos;

            BoxCollider box = zone.GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;

            StageZoneTrigger trigger = zone.GetComponent<StageZoneTrigger>();
            SerializedObject so = new SerializedObject(trigger);
            so.FindProperty("_stageIndex").intValue = stageIndex;
            so.FindProperty("_setOnStart").boolValue = setOnStart;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(trigger);
        }
    }
}
