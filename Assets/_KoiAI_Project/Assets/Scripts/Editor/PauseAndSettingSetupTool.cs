using System;
using System.IO;
using System.Xml.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using Slider = UnityEngine.UI.Slider;
using Toggle = UnityEngine.UI.Toggle;

namespace KoiAI.Editor
{
    using KoiAI.Core;
    using KoiAI.UI;
    using KoiAI.Utilities;

    [InitializeOnLoad]
    public static class PauseAndSettingSetupTool
    {
        private const string SessionKey = "KoiAI_PauseAndSettingSetupTool_V1_Ran";
        private const string KoreanFontGuid = "09f1f3a1ef52e934e98a1ed6a4dc8702";
        private const string AudioMixerPath = "Assets/_KoiAI_Project/Assets/AudioSource/AMC_InGame.mixer";
        private const string SettingUxmlPath = "Assets/_KoiAI_Project/Assets/UXML/Setting.uxml";
        private const string ControlsUxmlPath = "Assets/_KoiAI_Project/Assets/UXML/ControlsGuide.uxml";
        private const string LobbyUxmlPath = "Assets/_KoiAI_Project/Assets/UXML/Lobby.uxml";
        private const string LobbyViewInfoAssetPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/UI/ViewInfo/LobbyViewInfo.asset";
        private const string LobbyScenePath = "Assets/_KoiAI_Project/Scenes/LobbyScene.unity";
        private const string LoadingScenePath = "Assets/_KoiAI_Project/Scenes/LoadingScreenScene.unity";
        private const string InGameScenePath = "Assets/_KoiAI_Project/Scenes/InGameScene.unity";

        private static readonly Color PanelBackgroundColor = new(0.84f, 0.84f, 0.84f, 0.96f);
        private static readonly Color InnerPanelColor = new(0.92f, 0.92f, 0.92f, 0.92f);
        private static readonly Color DimColor = new(0f, 0f, 0f, 0.45f);
        private static readonly Color ButtonDefaultColor = Color.white;
        private static readonly Color AccentColor = new(0f, 168f / 255f, 1f, 1f);
        private static readonly Color DarkTextColor = new(0.1f, 0.1f, 0.1f, 1f);

        static PauseAndSettingSetupTool()
        {
            EditorApplication.delayCall += RunOnceIfNeeded;
        }

        private static void RunOnceIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(SessionKey, false))
            {
                return;
            }

            SessionState.SetBool(SessionKey, true);

            EnsureAudioMixerExposedParameters();
            EnsureLobbyUxmlHasSettingTemplate();
            EnsureLobbyUxmlHasControlsElements();

            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.name == "InGameScene")
            {
                PauseWindow existingPause = UnityEngine.Object.FindAnyObjectByType<PauseWindow>(FindObjectsInactive.Include);
                InGameSettingWindow existingSetting = UnityEngine.Object.FindAnyObjectByType<InGameSettingWindow>(FindObjectsInactive.Include);
                InGameControlsWindow existingControls = UnityEngine.Object.FindAnyObjectByType<InGameControlsWindow>(FindObjectsInactive.Include);
                if (existingPause == null || existingSetting == null || existingControls == null)
                {
                    SetupInGameScene(activeScene);
                }
            }
            else if (activeScene.IsValid() && activeScene.name == "LobbyScene")
            {
                LobbySettingWindow existingLobbySetting = UnityEngine.Object.FindAnyObjectByType<LobbySettingWindow>(FindObjectsInactive.Include);
                LobbyControlsWindow existingLobbyControls = UnityEngine.Object.FindAnyObjectByType<LobbyControlsWindow>(FindObjectsInactive.Include);
                if (existingLobbySetting == null || existingLobbyControls == null)
                {
                    SetupLobbyScene(activeScene);
                }
            }
        }

        [MenuItem("KoiAI/Setup Pause & Settings (All Scenes)")]
        public static void SetupAllScenes()
        {
            EnsureAudioMixerExposedParameters();
            EnsureLobbyUxmlHasSettingTemplate();
            EnsureLobbyUxmlHasControlsElements();

            Scene originalScene = SceneManager.GetActiveScene();
            string originalPath = originalScene.path;

            Scene inGameScene = EditorSceneManager.OpenScene(InGameScenePath, OpenSceneMode.Single);
            SetupInGameScene(inGameScene);
            EditorSceneManager.SaveScene(inGameScene);

            Scene lobbyScene = EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Single);
            SetupLobbyScene(lobbyScene);
            EditorSceneManager.SaveScene(lobbyScene);

            if (!string.IsNullOrEmpty(originalPath) && originalPath != lobbyScene.path)
            {
                EditorSceneManager.OpenScene(originalPath, OpenSceneMode.Single);
            }

            Debug.Log("[PauseAndSettingSetupTool] 모든 씬(InGameScene, LobbyScene) 일시정지, 설정 및 조작방법 구성 완료.");
        }

        [MenuItem("KoiAI/Setup Pause & Settings (Current Scene)")]
        public static void SetupCurrentScene()
        {
            EnsureAudioMixerExposedParameters();
            EnsureLobbyUxmlHasSettingTemplate();
            EnsureLobbyUxmlHasControlsElements();

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                return;
            }

            if (activeScene.name == "InGameScene")
            {
                SetupInGameScene(activeScene);
            }
            else if (activeScene.name == "LobbyScene")
            {
                SetupLobbyScene(activeScene);
            }
            else
            {
                Debug.LogWarning($"[PauseAndSettingSetupTool] 현재 씬 '{activeScene.name}'은 지원 대상이 아닙니다.");
            }
        }

        private static void EnsureAudioMixerExposedParameters()
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerPath);
            if (mixer == null)
            {
                Debug.LogWarning($"[PauseAndSettingSetupTool] AudioMixer를 찾을 수 없습니다: {AudioMixerPath}");
                return;
            }

            SerializedObject mixerSo = new(mixer);
            SerializedProperty exposedProp = mixerSo.FindProperty("m_ExposedParameters");
            SerializedProperty masterGroupProp = mixerSo.FindProperty("m_MasterGroup");
            if (exposedProp == null || masterGroupProp == null)
            {
                return;
            }

            bool changed = false;
            UnityEngine.Object masterGroup = masterGroupProp.objectReferenceValue;
            if (masterGroup != null)
            {
                changed |= TryExposeGroupVolume(exposedProp, masterGroup, SettingService.MasterVolumeParam);

                SerializedObject masterGroupSo = new(masterGroup);
                SerializedProperty childrenProp = masterGroupSo.FindProperty("m_Children");
                if (childrenProp != null)
                {
                    for (int i = 0; i < childrenProp.arraySize; i++)
                    {
                        UnityEngine.Object childGroup = childrenProp.GetArrayElementAtIndex(i).objectReferenceValue;
                        if (childGroup == null)
                        {
                            continue;
                        }

                        if (childGroup.name == "Music")
                        {
                            changed |= TryExposeGroupVolume(exposedProp, childGroup, SettingService.MusicVolumeParam);
                        }
                        else if (childGroup.name == "SFX")
                        {
                            changed |= TryExposeGroupVolume(exposedProp, childGroup, SettingService.SfxVolumeParam);
                        }
                    }
                }
            }

            if (changed)
            {
                mixerSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(mixer);
                AssetDatabase.SaveAssets();
                Debug.Log("[PauseAndSettingSetupTool] AMC_InGame.mixer 파라미터(MasterVolume, MusicVolume, SfxVolume) 노출 완료.");
            }
        }

        private static bool TryExposeGroupVolume(SerializedProperty exposedProp, UnityEngine.Object groupObj, string paramName)
        {
            SerializedObject groupSo = new(groupObj);
            SerializedProperty volumeGuidProp = groupSo.FindProperty("m_Volume");
            if (volumeGuidProp == null)
            {
                return false;
            }

            for (int i = 0; i < exposedProp.arraySize; i++)
            {
                SerializedProperty entry = exposedProp.GetArrayElementAtIndex(i);
                SerializedProperty nameProp = entry.FindPropertyRelative("name");
                if (nameProp != null && nameProp.stringValue == paramName)
                {
                    SerializedProperty existingGuidProp = entry.FindPropertyRelative("guid");
                    if (existingGuidProp != null && !Equals(existingGuidProp.boxedValue, volumeGuidProp.boxedValue))
                    {
                        existingGuidProp.boxedValue = volumeGuidProp.boxedValue;
                        return true;
                    }
                    return false;
                }
            }

            int newIndex = exposedProp.arraySize;
            exposedProp.InsertArrayElementAtIndex(newIndex);
            SerializedProperty newEntry = exposedProp.GetArrayElementAtIndex(newIndex);
            SerializedProperty newNameProp = newEntry.FindPropertyRelative("name");
            if (newNameProp != null)
            {
                newNameProp.stringValue = paramName;
            }

            SerializedProperty newGuidProp = newEntry.FindPropertyRelative("guid");
            if (newGuidProp != null)
            {
                newGuidProp.boxedValue = volumeGuidProp.boxedValue;
            }

            return true;
        }

        private static void EnsureLobbyUxmlHasSettingTemplate()
        {
            string fullLobbyPath = Path.GetFullPath(LobbyUxmlPath);
            if (!File.Exists(fullLobbyPath))
            {
                return;
            }

            string settingGuid = AssetDatabase.AssetPathToGUID(SettingUxmlPath);
            if (string.IsNullOrEmpty(settingGuid))
            {
                AssetDatabase.ImportAsset(SettingUxmlPath);
                settingGuid = AssetDatabase.AssetPathToGUID(SettingUxmlPath);
            }

            if (string.IsNullOrEmpty(settingGuid))
            {
                Debug.LogWarning("[PauseAndSettingSetupTool] Setting.uxml GUID를 찾을 수 없습니다.");
                return;
            }

            XDocument doc = XDocument.Load(fullLobbyPath);
            XElement root = doc.Root;
            if (root == null)
            {
                return;
            }

            XNamespace uiNs = "UnityEngine.UIElements";
            bool changed = false;

            bool hasTemplate = false;
            foreach (XElement el in root.Elements(uiNs + "Template"))
            {
                if ((string)el.Attribute("name") == "Setting")
                {
                    hasTemplate = true;
                    break;
                }
            }

            if (!hasTemplate)
            {
                XElement templateEl = new(
                    uiNs + "Template",
                    new XAttribute("name", "Setting"),
                    new XAttribute("src", $"project://database/{SettingUxmlPath}?fileID=9197481963319205126&guid={settingGuid}&type=3#Setting")
                );
                root.AddFirst(templateEl);
                changed = true;
            }

            XElement popUpContainer = null;
            foreach (XElement el in root.Descendants(uiNs + "VisualElement"))
            {
                if ((string)el.Attribute("name") == "pop-up")
                {
                    popUpContainer = el;
                    break;
                }
            }

            if (popUpContainer != null)
            {
                bool hasInstance = false;
                foreach (XElement inst in popUpContainer.Elements(uiNs + "Instance"))
                {
                    if ((string)inst.Attribute("name") == "setting-window")
                    {
                        hasInstance = true;
                        break;
                    }
                }

                if (!hasInstance)
                {
                    XElement settingInstance = new(
                        uiNs + "Instance",
                        new XAttribute("template", "Setting"),
                        new XAttribute("name", "setting-window"),
                        new XAttribute("enabled", "true"),
                        new XAttribute("style", "position: absolute; left: 0; top: 0; right: 0; bottom: 0; visibility: hidden;")
                    );
                    popUpContainer.Add(settingInstance);
                    changed = true;
                }
            }

            if (changed)
            {
                doc.Save(fullLobbyPath);
                AssetDatabase.ImportAsset(LobbyUxmlPath);
                Debug.Log("[PauseAndSettingSetupTool] Lobby.uxml에 Setting 템플릿 인스턴스를 추가했습니다.");
            }
        }

        private static void EnsureLobbyUxmlHasControlsElements()
        {
            string fullLobbyPath = Path.GetFullPath(LobbyUxmlPath);
            if (!File.Exists(fullLobbyPath))
            {
                return;
            }

            string controlsGuid = AssetDatabase.AssetPathToGUID(ControlsUxmlPath);
            if (string.IsNullOrEmpty(controlsGuid))
            {
                AssetDatabase.ImportAsset(ControlsUxmlPath);
                controlsGuid = AssetDatabase.AssetPathToGUID(ControlsUxmlPath);
            }

            if (string.IsNullOrEmpty(controlsGuid))
            {
                Debug.LogWarning("[PauseAndSettingSetupTool] ControlsGuide.uxml GUID를 찾을 수 없습니다.");
                return;
            }

            XDocument doc = XDocument.Load(fullLobbyPath);
            XElement root = doc.Root;
            if (root == null)
            {
                return;
            }

            XNamespace uiNs = "UnityEngine.UIElements";
            bool changed = false;

            bool hasTemplate = false;
            foreach (XElement el in root.Elements(uiNs + "Template"))
            {
                if ((string)el.Attribute("name") == "ControlsGuide")
                {
                    hasTemplate = true;
                    break;
                }
            }

            if (!hasTemplate)
            {
                XElement templateEl = new(
                    uiNs + "Template",
                    new XAttribute("name", "ControlsGuide"),
                    new XAttribute("src", $"project://database/{ControlsUxmlPath}?fileID=9197481963319205126&guid={controlsGuid}&type=3#ControlsGuide")
                );
                root.AddFirst(templateEl);
                changed = true;
            }

            XElement mainMenuList = null;
            foreach (XElement el in root.Descendants(uiNs + "VisualElement"))
            {
                if ((string)el.Attribute("name") == "mainMenuList")
                {
                    mainMenuList = el;
                    break;
                }
            }

            if (mainMenuList != null)
            {
                bool hasControlsButton = false;
                XElement charSettingButton = null;
                foreach (XElement btn in mainMenuList.Elements(uiNs + "Button"))
                {
                    string btnName = (string)btn.Attribute("name");
                    if (btnName == "controlsOpenBtn")
                    {
                        hasControlsButton = true;
                    }
                    else if (btnName == "charSettingOpenBtn")
                    {
                        charSettingButton = btn;
                    }
                }

                if (!hasControlsButton && charSettingButton != null)
                {
                    XElement controlsBtn = new(
                        uiNs + "Button",
                        new XAttribute("text", "조작방법"),
                        new XAttribute("name", "controlsOpenBtn"),
                        new XAttribute("class", "menu-button terrarum-text"),
                        new XAttribute("style", "width: 325px; height: 80px; font-size: 50px; padding-top: 0; padding-right: 0; padding-bottom: 0; padding-left: 0; margin-top: 25px; margin-right: 0; margin-bottom: 25px; margin-left: 0;")
                    );
                    charSettingButton.AddAfterSelf(controlsBtn);
                    changed = true;
                }
            }

            XElement popUpContainer = null;
            foreach (XElement el in root.Descendants(uiNs + "VisualElement"))
            {
                if ((string)el.Attribute("name") == "pop-up")
                {
                    popUpContainer = el;
                    break;
                }
            }

            if (popUpContainer != null)
            {
                bool hasInstance = false;
                foreach (XElement inst in popUpContainer.Elements(uiNs + "Instance"))
                {
                    if ((string)inst.Attribute("name") == "controls-window")
                    {
                        hasInstance = true;
                        break;
                    }
                }

                if (!hasInstance)
                {
                    XElement controlsInstance = new(
                        uiNs + "Instance",
                        new XAttribute("template", "ControlsGuide"),
                        new XAttribute("name", "controls-window"),
                        new XAttribute("enabled", "true"),
                        new XAttribute("style", "position: absolute; left: 0; top: 0; right: 0; bottom: 0; visibility: hidden;")
                    );
                    popUpContainer.Add(controlsInstance);
                    changed = true;
                }
            }

            if (changed)
            {
                doc.Save(fullLobbyPath);
                AssetDatabase.ImportAsset(LobbyUxmlPath);
                Debug.Log("[PauseAndSettingSetupTool] Lobby.uxml에 조작방법 버튼 및 ControlsGuide 템플릿을 추가했습니다.");
            }
        }

        private static void SetupLobbyScene(Scene scene)
        {
            EnsureSettingServiceInScene();

            UIDocument uiDoc = UnityEngine.Object.FindAnyObjectByType<UIDocument>(FindObjectsInactive.Include);
            LobbyPresenter lobbyPresenter = UnityEngine.Object.FindAnyObjectByType<LobbyPresenter>(FindObjectsInactive.Include);
            LobbySettingWindow settingWindow = UnityEngine.Object.FindAnyObjectByType<LobbySettingWindow>(FindObjectsInactive.Include);
            LobbyControlsWindow controlsWindow = UnityEngine.Object.FindAnyObjectByType<LobbyControlsWindow>(FindObjectsInactive.Include);

            if (settingWindow == null)
            {
                GameObject settingObj = new("LobbySettingWindow");
                settingWindow = Undo.AddComponent<LobbySettingWindow>(settingObj);
            }

            if (controlsWindow == null)
            {
                GameObject controlsObj = new("LobbyControlsWindow");
                controlsWindow = Undo.AddComponent<LobbyControlsWindow>(controlsObj);
            }

            if (uiDoc != null)
            {
                WireUidPopUpContainer(settingWindow, uiDoc, "setting-window");
                WireUidPopUpContainer(controlsWindow, uiDoc, "controls-window");
            }

            if (lobbyPresenter != null)
            {
                EnsurePopUpWindowRegistered(lobbyPresenter, settingWindow);
                EnsurePopUpWindowRegistered(lobbyPresenter, controlsWindow);
            }

            LobbyViewInfo lobbyViewInfo = AssetDatabase.LoadAssetAtPath<LobbyViewInfo>(LobbyViewInfoAssetPath);
            if (lobbyViewInfo != null)
            {
                SerializedObject viewInfoSo = new(lobbyViewInfo);
                SerializedProperty controlsBtnProp = viewInfoSo.FindProperty("_controlsOpenBtnName");
                if (controlsBtnProp != null && controlsBtnProp.stringValue != "controlsOpenBtn")
                {
                    controlsBtnProp.stringValue = "controlsOpenBtn";
                    viewInfoSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(lobbyViewInfo);
                    AssetDatabase.SaveAssets();
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static void WireUidPopUpContainer(PopUpWindow_UID popUpWindow, UIDocument uiDoc, string windowName)
        {
            SerializedObject so = new(popUpWindow);
            SerializedProperty containerProp = so.FindProperty("_popUpWindowContainer");
            if (containerProp != null)
            {
                containerProp.FindPropertyRelative("_parent").objectReferenceValue = uiDoc;
                containerProp.FindPropertyRelative("_window").stringValue = windowName;
                containerProp.FindPropertyRelative("_renderType").enumValueIndex = (int)PopUpRenderType.UIDocument;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(popUpWindow);
        }

        private static void EnsurePopUpWindowRegistered(LobbyPresenter lobbyPresenter, PopUpWindow window)
        {
            if (window == null)
            {
                return;
            }

            SerializedObject presenterSo = new(lobbyPresenter);
            SerializedProperty popUpArray = presenterSo.FindProperty("_popUpWindows");
            for (int i = 0; i < popUpArray.arraySize; i++)
            {
                if (popUpArray.GetArrayElementAtIndex(i).objectReferenceValue == window)
                {
                    return;
                }
            }

            int idx = popUpArray.arraySize;
            popUpArray.InsertArrayElementAtIndex(idx);
            popUpArray.GetArrayElementAtIndex(idx).objectReferenceValue = window;
            presenterSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(lobbyPresenter);
        }

        private static void SetupInGameScene(Scene scene)
        {
            EnsureSettingServiceInScene();

            Canvas baseCanvas = FindBaseCanvas();
            if (baseCanvas == null)
            {
                Debug.LogError("[PauseAndSettingSetupTool] InGameScene에서 Canvas_Base를 찾을 수 없습니다.");
                return;
            }

            TMP_FontAsset font = LoadKoreanFont();

            PauseWindow existingPause = UnityEngine.Object.FindAnyObjectByType<PauseWindow>(FindObjectsInactive.Include);
            if (existingPause != null)
            {
                Undo.DestroyObjectImmediate(existingPause.gameObject);
            }

            InGameSettingWindow existingSetting = UnityEngine.Object.FindAnyObjectByType<InGameSettingWindow>(FindObjectsInactive.Include);
            if (existingSetting != null)
            {
                Undo.DestroyObjectImmediate(existingSetting.gameObject);
            }

            InGameControlsWindow existingControls = UnityEngine.Object.FindAnyObjectByType<InGameControlsWindow>(FindObjectsInactive.Include);
            if (existingControls != null)
            {
                Undo.DestroyObjectImmediate(existingControls.gameObject);
            }

            InGameSettingWindow settingWindow = CreateInGameSettingWindow(baseCanvas.transform, font);
            InGameControlsWindow controlsWindow = CreateInGameControlsWindow(baseCanvas.transform, font);
            PauseWindow pauseWindow = CreatePauseWindow(baseCanvas.transform, font, settingWindow, controlsWindow);

            pauseWindow.transform.SetAsLastSibling();
            settingWindow.transform.SetAsLastSibling();
            controlsWindow.transform.SetAsLastSibling();

            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static SettingService EnsureSettingServiceInScene()
        {
            SettingService service = UnityEngine.Object.FindAnyObjectByType<SettingService>(FindObjectsInactive.Include);
            if (service == null)
            {
                GameObject obj = new("SettingService");
                service = Undo.AddComponent<SettingService>(obj);
            }

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerPath);
            if (mixer != null)
            {
                SerializedObject so = new(service);
                so.FindProperty("_audioMixer").objectReferenceValue = mixer;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(service);
            }

            return service;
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

        private static Material _cleanFontMaterial;

        private static void EnsureCleanFontMaterial(TMP_FontAsset font)
        {
            if (font == null || font.material == null)
            {
                return;
            }

            const string cleanMatPath = "Assets/_KoiAI_Project/Assets/Font/TerrarumSansBitmap_Clean.mat";
            _cleanFontMaterial = AssetDatabase.LoadAssetAtPath<Material>(cleanMatPath);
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
                AssetDatabase.CreateAsset(_cleanFontMaterial, cleanMatPath);
                AssetDatabase.SaveAssets();
            }
            else
            {
                _cleanFontMaterial.DisableKeyword("GLOW_ON");
                _cleanFontMaterial.DisableKeyword("UNDERLAY_ON");
                _cleanFontMaterial.DisableKeyword("OUTLINE_ON");
                EditorUtility.SetDirty(_cleanFontMaterial);
                AssetDatabase.SaveAssets();
            }
        }

        private static PauseWindow CreatePauseWindow(Transform canvasTransform, TMP_FontAsset font, InGameSettingWindow settingWindow, InGameControlsWindow controlsWindow)
        {
            GameObject rootObj = new("PauseWindow", typeof(RectTransform), typeof(PauseWindow));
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
            panelRect.sizeDelta = new Vector2(440f, 500f);
            panelObj.GetComponent<Image>().color = PanelBackgroundColor;

            TMP_Text title = CreateText("TitleText", panelObj.transform, "일시정지", 36, font, DarkTextColor);
            RectTransform titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -32f);
            titleRect.sizeDelta = new Vector2(0f, 56f);

            Button controlsBtn = CreateButton("ControlsButton", panelObj.transform, "조작방법", font, new Vector2(320f, 64f), new Vector2(0f, 85f));
            Button settingBtn = CreateButton("SettingButton", panelObj.transform, "설정", font, new Vector2(320f, 64f), new Vector2(0f, 2f));
            Button returnMenuBtn = CreateButton("ReturnMenuButton", panelObj.transform, "게임 메뉴로 돌아가기", font, new Vector2(320f, 64f), new Vector2(0f, -81f));
            Button closeBtn = CreateButton("CloseButton", panelObj.transform, "닫기", font, new Vector2(320f, 64f), new Vector2(0f, -164f));

            PauseWindow pauseWindow = rootObj.GetComponent<PauseWindow>();
            SerializedObject so = new(pauseWindow);
            SerializedProperty containerProp = so.FindProperty("_popUpWindowContainer");
            containerProp.FindPropertyRelative("_parent").objectReferenceValue = rootObj.transform;
            containerProp.FindPropertyRelative("_window").objectReferenceValue = contentObj;
            containerProp.FindPropertyRelative("_renderType").enumValueIndex = (int)PopUpRenderType.Canvas;

            so.FindProperty("_canvasGroup").objectReferenceValue = contentObj.GetComponent<CanvasGroup>();
            so.FindProperty("_controlsButton").objectReferenceValue = controlsBtn;
            so.FindProperty("_settingButton").objectReferenceValue = settingBtn;
            so.FindProperty("_returnMenuButton").objectReferenceValue = returnMenuBtn;
            so.FindProperty("_closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("_controlsWindow").objectReferenceValue = controlsWindow;
            so.FindProperty("_settingWindow").objectReferenceValue = settingWindow;
            so.FindProperty("_loadingSceneReference").FindPropertyRelative("_scenePathRecord").stringValue = LoadingScenePath;
            so.FindProperty("_lobbySceneReference").FindPropertyRelative("_scenePathRecord").stringValue = LobbyScenePath;
            so.ApplyModifiedPropertiesWithoutUndo();

            contentObj.SetActive(false);
            EditorUtility.SetDirty(pauseWindow);
            return pauseWindow;
        }

        private static InGameControlsWindow CreateInGameControlsWindow(Transform canvasTransform, TMP_FontAsset font)
        {
            GameObject rootObj = new("InGameControlsWindow", typeof(RectTransform), typeof(InGameControlsWindow));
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
            panelRect.sizeDelta = new Vector2(860f, 560f);
            panelObj.GetComponent<Image>().color = PanelBackgroundColor;

            TMP_Text headerTitle = CreateText("TitleText", panelObj.transform, "조작방법", 34, font, DarkTextColor);
            headerTitle.alignment = TextAlignmentOptions.Left;
            RectTransform headerRect = headerTitle.rectTransform;
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(0f, 1f);
            headerRect.pivot = new Vector2(0f, 1f);
            headerRect.anchoredPosition = new Vector2(28f, -20f);
            headerRect.sizeDelta = new Vector2(300f, 48f);

            Button closeBtn = CreateButton("CloseButton", panelObj.transform, "닫기", font, new Vector2(110f, 44f), Vector2.zero);
            RectTransform closeRect = closeBtn.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-24f, -22f);

            GameObject scrollViewObj = new("ScrollView", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollViewObj.transform.SetParent(panelObj.transform, false);
            RectTransform scrollViewRect = scrollViewObj.GetComponent<RectTransform>();
            scrollViewRect.anchorMin = new Vector2(0f, 0f);
            scrollViewRect.anchorMax = new Vector2(1f, 1f);
            scrollViewRect.offsetMin = new Vector2(24f, 24f);
            scrollViewRect.offsetMax = new Vector2(-24f, -84f);
            scrollViewObj.GetComponent<Image>().color = InnerPanelColor;

            GameObject viewportObj = new("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            viewportObj.transform.SetParent(scrollViewObj.transform, false);
            RectTransform viewportRect = viewportObj.GetComponent<RectTransform>();
            viewportRect.anchorMin = new Vector2(0f, 0f);
            viewportRect.anchorMax = new Vector2(1f, 1f);
            viewportRect.offsetMin = new Vector2(0f, 0f);
            viewportRect.offsetMax = new Vector2(-18f, 0f);
            viewportObj.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);

            GameObject listContentObj = new("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            listContentObj.transform.SetParent(viewportObj.transform, false);
            RectTransform listContentRect = listContentObj.GetComponent<RectTransform>();
            listContentRect.anchorMin = new Vector2(0f, 1f);
            listContentRect.anchorMax = new Vector2(1f, 1f);
            listContentRect.pivot = new Vector2(0.5f, 1f);
            listContentRect.anchoredPosition = Vector2.zero;
            listContentRect.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vLayout = listContentObj.GetComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(18, 18, 16, 16);
            vLayout.spacing = 8f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = listContentObj.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject scrollbarObj = new("VerticalScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            scrollbarObj.transform.SetParent(scrollViewObj.transform, false);
            RectTransform scrollbarRect = scrollbarObj.GetComponent<RectTransform>();
            scrollbarRect.anchorMin = new Vector2(1f, 0f);
            scrollbarRect.anchorMax = new Vector2(1f, 1f);
            scrollbarRect.pivot = new Vector2(1f, 0.5f);
            scrollbarRect.offsetMin = new Vector2(-14f, 4f);
            scrollbarRect.offsetMax = new Vector2(-4f, -4f);
            scrollbarObj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.12f);

            GameObject slidingArea = new("Sliding Area", typeof(RectTransform));
            slidingArea.transform.SetParent(scrollbarObj.transform, false);
            StretchFull(slidingArea.GetComponent<RectTransform>());

            GameObject handleObj = new("Handle", typeof(RectTransform), typeof(Image));
            handleObj.transform.SetParent(slidingArea.transform, false);
            StretchFull(handleObj.GetComponent<RectTransform>());
            Image handleImg = handleObj.GetComponent<Image>();
            handleImg.color = AccentColor;

            Scrollbar scrollbar = scrollbarObj.GetComponent<Scrollbar>();
            scrollbar.handleRect = handleObj.GetComponent<RectTransform>();
            scrollbar.targetGraphic = handleImg;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            ScrollRect scrollRect = scrollViewObj.GetComponent<ScrollRect>();
            scrollRect.content = listContentRect;
            scrollRect.viewport = viewportRect;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 35f;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

            InGameControlsWindow controlsWindow = rootObj.GetComponent<InGameControlsWindow>();
            SerializedObject so = new(controlsWindow);
            SerializedProperty containerProp = so.FindProperty("_popUpWindowContainer");
            containerProp.FindPropertyRelative("_parent").objectReferenceValue = rootObj.transform;
            containerProp.FindPropertyRelative("_window").objectReferenceValue = contentObj;
            containerProp.FindPropertyRelative("_renderType").enumValueIndex = (int)PopUpRenderType.Canvas;

            so.FindProperty("_canvasGroup").objectReferenceValue = contentObj.GetComponent<CanvasGroup>();
            so.FindProperty("_closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("_scrollRect").objectReferenceValue = scrollRect;
            so.FindProperty("_contentRoot").objectReferenceValue = listContentRect;
            so.FindProperty("_fontAsset").objectReferenceValue = font;
            so.FindProperty("_fontMaterial").objectReferenceValue = _cleanFontMaterial;
            so.ApplyModifiedPropertiesWithoutUndo();

            contentObj.SetActive(false);
            EditorUtility.SetDirty(controlsWindow);
            return controlsWindow;
        }

        private static void WirePauseWindowSceneRefs(PauseWindow pauseWindow, InGameSettingWindow settingWindow)
        {
            SerializedObject so = new(pauseWindow);
            so.FindProperty("_settingWindow").objectReferenceValue = settingWindow;
            so.FindProperty("_loadingSceneReference").FindPropertyRelative("_scenePathRecord").stringValue = LoadingScenePath;
            so.FindProperty("_lobbySceneReference").FindPropertyRelative("_scenePathRecord").stringValue = LobbyScenePath;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pauseWindow);
        }

        private static InGameSettingWindow CreateInGameSettingWindow(Transform canvasTransform, TMP_FontAsset font)
        {
            GameObject rootObj = new("InGameSettingWindow", typeof(RectTransform), typeof(InGameSettingWindow));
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
            panelRect.sizeDelta = new Vector2(860f, 560f);
            panelObj.GetComponent<Image>().color = PanelBackgroundColor;

            // Header
            TMP_Text headerTitle = CreateText("TitleText", panelObj.transform, "설정", 34, font, DarkTextColor);
            headerTitle.alignment = TextAlignmentOptions.Left;
            RectTransform headerRect = headerTitle.rectTransform;
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(0f, 1f);
            headerRect.pivot = new Vector2(0f, 1f);
            headerRect.anchoredPosition = new Vector2(28f, -20f);
            headerRect.sizeDelta = new Vector2(300f, 48f);

            Button closeBtn = CreateButton("CloseButton", panelObj.transform, "닫기", font, new Vector2(110f, 44f), Vector2.zero);
            RectTransform closeRect = closeBtn.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-24f, -22f);

            // Left Category Sidebar
            GameObject sidebarObj = new("CategorySidebar", typeof(RectTransform), typeof(Image));
            sidebarObj.transform.SetParent(panelObj.transform, false);
            RectTransform sidebarRect = sidebarObj.GetComponent<RectTransform>();
            sidebarRect.anchorMin = new Vector2(0f, 0f);
            sidebarRect.anchorMax = new Vector2(0f, 1f);
            sidebarRect.pivot = new Vector2(0f, 0.5f);
            sidebarRect.offsetMin = new Vector2(24f, 24f);
            sidebarRect.offsetMax = new Vector2(214f, -84f);
            sidebarObj.GetComponent<Image>().color = InnerPanelColor;

            Button graphicTabBtn = CreateButton("TabGraphicButton", sidebarObj.transform, "Graphic", font, new Vector2(160f, 54f), new Vector2(0f, 145f));
            Button soundTabBtn = CreateButton("TabSoundButton", sidebarObj.transform, "Sound", font, new Vector2(160f, 54f), new Vector2(0f, 75f));
            Button infoTabBtn = CreateButton("TabInfoButton", sidebarObj.transform, "Info", font, new Vector2(160f, 54f), new Vector2(0f, 5f));

            // Right Content Area
            GameObject contentAreaObj = new("ContentArea", typeof(RectTransform), typeof(Image));
            contentAreaObj.transform.SetParent(panelObj.transform, false);
            RectTransform contentRect = contentAreaObj.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 0f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.offsetMin = new Vector2(230f, 24f);
            contentRect.offsetMax = new Vector2(-24f, -84f);
            contentAreaObj.GetComponent<Image>().color = InnerPanelColor;

            // Graphic Panel
            GameObject graphicPanel = new("GraphicPanel", typeof(RectTransform));
            graphicPanel.transform.SetParent(contentAreaObj.transform, false);
            StretchFull(graphicPanel.GetComponent<RectTransform>());

            TMP_Text qualityLabel = CreateText("QualityLabel", graphicPanel.transform, "그래픽 품질", 22, font, DarkTextColor);
            qualityLabel.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(qualityLabel.rectTransform, 28f, -24f, 300f, 34f);

            Button qLowBtn = CreateButton("QualityLowButton", graphicPanel.transform, "낮음", font, new Vector2(160f, 44f), Vector2.zero);
            SetTopLeftRect(qLowBtn.GetComponent<RectTransform>(), 28f, -66f, 160f, 44f);
            Button qMedBtn = CreateButton("QualityMediumButton", graphicPanel.transform, "중간", font, new Vector2(160f, 44f), Vector2.zero);
            SetTopLeftRect(qMedBtn.GetComponent<RectTransform>(), 204f, -66f, 160f, 44f);
            Button qHighBtn = CreateButton("QualityHighButton", graphicPanel.transform, "높음", font, new Vector2(160f, 44f), Vector2.zero);
            SetTopLeftRect(qHighBtn.GetComponent<RectTransform>(), 380f, -66f, 160f, 44f);

            TMP_Text aaLabel = CreateText("AALabel", graphicPanel.transform, "안티앨리어싱 (MSAA)", 22, font, DarkTextColor);
            aaLabel.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(aaLabel.rectTransform, 28f, -134f, 300f, 34f);

            Button aaOffBtn = CreateButton("AAOffButton", graphicPanel.transform, "Off", font, new Vector2(118f, 44f), Vector2.zero);
            SetTopLeftRect(aaOffBtn.GetComponent<RectTransform>(), 28f, -176f, 118f, 44f);
            Button aa2xBtn = CreateButton("AA2xButton", graphicPanel.transform, "2x", font, new Vector2(118f, 44f), Vector2.zero);
            SetTopLeftRect(aa2xBtn.GetComponent<RectTransform>(), 160f, -176f, 118f, 44f);
            Button aa4xBtn = CreateButton("AA4xButton", graphicPanel.transform, "4x", font, new Vector2(118f, 44f), Vector2.zero);
            SetTopLeftRect(aa4xBtn.GetComponent<RectTransform>(), 292f, -176f, 118f, 44f);
            Button aa8xBtn = CreateButton("AA8xButton", graphicPanel.transform, "8x", font, new Vector2(118f, 44f), Vector2.zero);
            SetTopLeftRect(aa8xBtn.GetComponent<RectTransform>(), 424f, -176f, 118f, 44f);

            Toggle fullScreenToggle = CreateToggle("FullScreenToggle", graphicPanel.transform, "전체 화면", font, new Vector2(28f, -252f));
            Toggle vSyncToggle = CreateToggle("VSyncToggle", graphicPanel.transform, "수직 동기화 (VSync)", font, new Vector2(28f, -310f));

            // Sound Panel
            GameObject soundPanel = new("SoundPanel", typeof(RectTransform));
            soundPanel.transform.SetParent(contentAreaObj.transform, false);
            StretchFull(soundPanel.GetComponent<RectTransform>());
            soundPanel.SetActive(false);

            (Slider masterSlider, TMP_Text masterText) = CreateVolumeRow("MasterVolumeRow", soundPanel.transform, "전체 볼륨 (Master)", font, -30f);
            (Slider musicSlider, TMP_Text musicText) = CreateVolumeRow("MusicVolumeRow", soundPanel.transform, "배경음악 (Music)", font, -130f);
            (Slider sfxSlider, TMP_Text sfxText) = CreateVolumeRow("SfxVolumeRow", soundPanel.transform, "효과음 (SFX)", font, -230f);

            // Info Panel
            GameObject infoPanel = new("InfoPanel", typeof(RectTransform));
            infoPanel.transform.SetParent(contentAreaObj.transform, false);
            StretchFull(infoPanel.GetComponent<RectTransform>());
            infoPanel.SetActive(false);

            TMP_Text infoHeader = CreateText("InfoHeader", infoPanel.transform, "게임 정보", 26, font, DarkTextColor);
            infoHeader.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(infoHeader.rectTransform, 28f, -24f, 300f, 38f);

            TMP_Text gameNameTitle = CreateText("GameNameLabel", infoPanel.transform, "게임 이름", 22, font, DarkTextColor);
            gameNameTitle.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(gameNameTitle.rectTransform, 28f, -84f, 200f, 34f);

            TMP_Text gameNameVal = CreateText("GameNameValue", infoPanel.transform, Application.productName, 22, font, DarkTextColor);
            gameNameVal.alignment = TextAlignmentOptions.Right;
            SetTopLeftRect(gameNameVal.rectTransform, 240f, -84f, 310f, 34f);

            TMP_Text versionTitle = CreateText("VersionLabel", infoPanel.transform, "버전", 22, font, DarkTextColor);
            versionTitle.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(versionTitle.rectTransform, 28f, -136f, 200f, 34f);

            TMP_Text versionVal = CreateText("VersionValue", infoPanel.transform, $"v{Application.version}", 22, font, DarkTextColor);
            versionVal.alignment = TextAlignmentOptions.Right;
            SetTopLeftRect(versionVal.rectTransform, 240f, -136f, 310f, 34f);

            Button githubBtn = CreateButton("GithubButton", infoPanel.transform, "GitHub 저장소 열기", font, new Vector2(520f, 54f), Vector2.zero);
            SetTopLeftRect(githubBtn.GetComponent<RectTransform>(), 28f, -206f, 520f, 54f);

            // Wire InGameSettingWindow
            InGameSettingWindow settingWindow = rootObj.GetComponent<InGameSettingWindow>();
            SerializedObject so = new(settingWindow);
            SerializedProperty containerProp = so.FindProperty("_popUpWindowContainer");
            containerProp.FindPropertyRelative("_parent").objectReferenceValue = rootObj.transform;
            containerProp.FindPropertyRelative("_window").objectReferenceValue = contentObj;
            containerProp.FindPropertyRelative("_renderType").enumValueIndex = (int)PopUpRenderType.Canvas;

            so.FindProperty("_canvasGroup").objectReferenceValue = contentObj.GetComponent<CanvasGroup>();
            so.FindProperty("_closeButton").objectReferenceValue = closeBtn;

            so.FindProperty("_graphicTabButton").objectReferenceValue = graphicTabBtn;
            so.FindProperty("_soundTabButton").objectReferenceValue = soundTabBtn;
            so.FindProperty("_infoTabButton").objectReferenceValue = infoTabBtn;

            so.FindProperty("_graphicPanel").objectReferenceValue = graphicPanel;
            so.FindProperty("_soundPanel").objectReferenceValue = soundPanel;
            so.FindProperty("_infoPanel").objectReferenceValue = infoPanel;

            so.FindProperty("_qualityLowButton").objectReferenceValue = qLowBtn;
            so.FindProperty("_qualityMediumButton").objectReferenceValue = qMedBtn;
            so.FindProperty("_qualityHighButton").objectReferenceValue = qHighBtn;

            so.FindProperty("_aaOffButton").objectReferenceValue = aaOffBtn;
            so.FindProperty("_aa2xButton").objectReferenceValue = aa2xBtn;
            so.FindProperty("_aa4xButton").objectReferenceValue = aa4xBtn;
            so.FindProperty("_aa8xButton").objectReferenceValue = aa8xBtn;

            so.FindProperty("_fullScreenToggle").objectReferenceValue = fullScreenToggle;
            so.FindProperty("_vSyncToggle").objectReferenceValue = vSyncToggle;

            so.FindProperty("_masterVolumeSlider").objectReferenceValue = masterSlider;
            so.FindProperty("_masterVolumeText").objectReferenceValue = masterText;
            so.FindProperty("_musicVolumeSlider").objectReferenceValue = musicSlider;
            so.FindProperty("_musicVolumeText").objectReferenceValue = musicText;
            so.FindProperty("_sfxVolumeSlider").objectReferenceValue = sfxSlider;
            so.FindProperty("_sfxVolumeText").objectReferenceValue = sfxText;

            so.FindProperty("_gameNameText").objectReferenceValue = gameNameVal;
            so.FindProperty("_versionText").objectReferenceValue = versionVal;
            so.FindProperty("_githubButton").objectReferenceValue = githubBtn;

            so.ApplyModifiedPropertiesWithoutUndo();

            contentObj.SetActive(false);
            EditorUtility.SetDirty(settingWindow);
            return settingWindow;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SetTopLeftRect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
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

        private static Toggle CreateToggle(string name, Transform parent, string label, TMP_FontAsset font, Vector2 topLeftPos)
        {
            GameObject toggleObj = new(name, typeof(RectTransform), typeof(Toggle));
            toggleObj.transform.SetParent(parent, false);
            SetTopLeftRect(toggleObj.GetComponent<RectTransform>(), topLeftPos.x, topLeftPos.y, 400f, 38f);

            GameObject bgObj = new("Background", typeof(RectTransform), typeof(Image));
            bgObj.transform.SetParent(toggleObj.transform, false);
            SetTopLeftRect(bgObj.GetComponent<RectTransform>(), 0f, -3f, 32f, 32f);
            bgObj.GetComponent<Image>().color = Color.white;

            GameObject checkObj = new("Checkmark", typeof(RectTransform), typeof(Image));
            checkObj.transform.SetParent(bgObj.transform, false);
            RectTransform checkRect = checkObj.GetComponent<RectTransform>();
            checkRect.anchorMin = new Vector2(0.15f, 0.15f);
            checkRect.anchorMax = new Vector2(0.85f, 0.85f);
            checkRect.offsetMin = Vector2.zero;
            checkRect.offsetMax = Vector2.zero;
            Image checkImg = checkObj.GetComponent<Image>();
            checkImg.color = AccentColor;

            TMP_Text labelText = CreateText("Label", toggleObj.transform, label, 22, font, DarkTextColor);
            labelText.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(labelText.rectTransform, 46f, -2f, 340f, 34f);

            Toggle toggle = toggleObj.GetComponent<Toggle>();
            toggle.targetGraphic = bgObj.GetComponent<Image>();
            toggle.graphic = checkImg;
            toggle.isOn = true;
            return toggle;
        }

        private static (Slider slider, TMP_Text valueText) CreateVolumeRow(string name, Transform parent, string title, TMP_FontAsset font, float topY)
        {
            GameObject rowObj = new(name, typeof(RectTransform));
            rowObj.transform.SetParent(parent, false);
            SetTopLeftRect(rowObj.GetComponent<RectTransform>(), 28f, topY, 520f, 80f);

            TMP_Text label = CreateText("Label", rowObj.transform, title, 22, font, DarkTextColor);
            label.alignment = TextAlignmentOptions.Left;
            SetTopLeftRect(label.rectTransform, 0f, 0f, 360f, 32f);

            TMP_Text valueText = CreateText("ValueText", rowObj.transform, "100%", 22, font, DarkTextColor);
            valueText.alignment = TextAlignmentOptions.Right;
            SetTopLeftRect(valueText.rectTransform, 380f, 0f, 140f, 32f);

            GameObject sliderObj = new("Slider", typeof(RectTransform), typeof(Slider));
            sliderObj.transform.SetParent(rowObj.transform, false);
            SetTopLeftRect(sliderObj.GetComponent<RectTransform>(), 0f, -42f, 520f, 26f);

            GameObject bgObj = new("Background", typeof(RectTransform), typeof(Image));
            bgObj.transform.SetParent(sliderObj.transform, false);
            StretchFull(bgObj.GetComponent<RectTransform>());
            bgObj.GetComponent<Image>().color = new Color(0.18f, 0.18f, 0.18f, 0.85f);

            GameObject fillArea = new("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderObj.transform, false);
            StretchFull(fillArea.GetComponent<RectTransform>());

            GameObject fillObj = new("Fill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(fillArea.transform, false);
            StretchFull(fillObj.GetComponent<RectTransform>());
            fillObj.GetComponent<Image>().color = AccentColor;

            GameObject handleArea = new("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderObj.transform, false);
            StretchFull(handleArea.GetComponent<RectTransform>());

            GameObject handleObj = new("Handle", typeof(RectTransform), typeof(Image));
            handleObj.transform.SetParent(handleArea.transform, false);
            RectTransform handleRect = handleObj.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(20f, 30f);
            handleObj.GetComponent<Image>().color = Color.white;

            Slider slider = sliderObj.GetComponent<Slider>();
            slider.fillRect = fillObj.GetComponent<RectTransform>();
            slider.handleRect = handleRect;
            slider.targetGraphic = handleObj.GetComponent<Image>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 1f;

            return (slider, valueText);
        }
    }
}
