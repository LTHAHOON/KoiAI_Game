using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace KoiAI.Editor
{
    using KoiAI.AI;
    using KoiAI.AnimatorSystem;
    using KoiAI.Core;
    using KoiAI.Enemy;
    using KoiAI.Health;
    using KoiAI.Interact;
    using KoiAI.Item;
    using KoiAI.Nav;
    using KoiAI.Quest;
    using KoiAI.Rendering;
    using KoiAI.Utilities;

    [InitializeOnLoad]
    public static class Stage3RescueSetupTool
    {
        private const string SessionKey = "KoiAI_Stage3RescueSetupTool_V4_Ran";

        private const string Human01StatPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/Enemy/EnemyData/Enemy_Human_01_StatData.asset";
        private const string Human02StatPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/Enemy/EnemyData/Enemy_Human_02_StatData.asset";
        private const string Human03StatPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/Enemy/EnemyData/Enemy_Human_03_StatData.asset";

        private const string RoiStatPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/Roi_Companion_StatData.asset";
        private const string RoiStateProfilePath = "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/Roi_Companion_AIStateProfile.asset";
        private const string RoiBrainDataPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/Roi_Companion_AIBrainData.asset";
        private const string Human01BrainDataPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/Enemy_Human_01_AIBrainData.asset";
        private const string StateProfile01Path = "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/AIStateProfile_01.asset";
        private const string RescueQuestPath = "Assets/_KoiAI_Project/Assets/Scripts/Quest/QuestData_Stage3_RescueRoi.asset";

        private const string RoiAvatarPath = "Assets/ImportedPacks/cyber-girl/Roi_T-PoseAvatar.asset";
        private const string RoiAnimParamPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/Player/PlayerAnimatorData/Roi_AnimatorParamData.asset";
        private const string RoiNavDataPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/Navigation/Medium_NavigationData_Agent.asset";
        private const string PlayerHealthDataPath = "Assets/_KoiAI_Project/Assets/ScriptableObject/HealthBar/PlayerHealthData.asset";

        static Stage3RescueSetupTool()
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

            RoiRescueInteractable existing = Object.FindAnyObjectByType<RoiRescueInteractable>(FindObjectsInactive.Include);
            GameObject bedObj = GameObject.Find("Operation_Bed");
            Transform bedInteractable = bedObj != null ? bedObj.transform.Find("Interactable") : null;
            if (existing != null && bedInteractable != null && existing.transform == bedInteractable)
            {
                SerializedObject existingSo = new(existing);
                if (existingSo.FindProperty("_roiBrain").objectReferenceValue != null
                    && existingSo.FindProperty("_stage3Trigger").objectReferenceValue != null)
                {
                    SessionState.SetBool(SessionKey, true);
                    return;
                }
            }

            SessionState.SetBool(SessionKey, true);
            SetupStage3RescueInActiveScene();
        }

        [MenuItem("KoiAI/Setup Stage 3 Roi Rescue & Companion AI")]
        public static void SetupStage3RescueInActiveScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogError("[Stage3RescueSetupTool] 유효한 활성 씬이 없습니다.");
                return;
            }

            EnemyStatData human02Stat = EnsureClonedEnemyStat(Human02StatPath, "Human02");
            EnemyStatData human03Stat = EnsureClonedEnemyStat(Human03StatPath, "Human03");

            AssignEntityStatToSceneObject("Enemy_Human_02", human02Stat);
            AssignEntityStatToSceneObject("Enemy_Human_03", human03Stat);

            QuestData rescueQuest = EnsureRescueQuestAsset(human02Stat, human03Stat);
            AIStateProfile roiProfile = EnsureRoiStateProfile();
            AIBrainData roiBrainData = EnsureRoiBrainData(roiProfile);
            EnemyStatData roiStat = EnsureRoiCompanionStat();

            SetupRoiInScene(rescueQuest, roiStat, roiBrainData);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log("[Stage3RescueSetupTool] 3단계 Roi 구출 퀘스트·상호작용·동료 AI 세팅을 완료했습니다.");
        }

        private static EnemyStatData EnsureClonedEnemyStat(string targetPath, string baseName)
        {
            EnemyStatData existing = AssetDatabase.LoadAssetAtPath<EnemyStatData>(targetPath);
            if (existing != null)
            {
                return existing;
            }

            AssetDatabase.CopyAsset(Human01StatPath, targetPath);
            AssetDatabase.ImportAsset(targetPath);
            EnemyStatData cloned = AssetDatabase.LoadAssetAtPath<EnemyStatData>(targetPath);
            if (cloned != null)
            {
                cloned.ResetGuid();
                SerializedObject so = new(cloned);
                so.FindProperty("_aiBaseName").stringValue = baseName;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(cloned);
            }
            return cloned;
        }

        private static void AssignEntityStatToSceneObject(string objName, EntityData statData)
        {
            GameObject go = GameObject.Find(objName);
            if (go == null || statData == null)
            {
                return;
            }

            if (go.TryGetComponent(out EntityIdentity identity))
            {
                SerializedObject so = new(identity);
                so.FindProperty("_entityData").objectReferenceValue = statData;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(identity);
            }
        }

        private static QuestData EnsureRescueQuestAsset(EnemyStatData human02Stat, EnemyStatData human03Stat)
        {
            QuestData quest = AssetDatabase.LoadAssetAtPath<QuestData>(RescueQuestPath);
            if (quest == null)
            {
                quest = ScriptableObject.CreateInstance<QuestData>();
                AssetDatabase.CreateAsset(quest, RescueQuestPath);
            }

            SerializedObject so = new(quest);
            so.FindProperty("_questID").longValue = 90003;
            so.FindProperty("_questTitle").stringValue = "3스테이지 - Roi구출";

            SerializedProperty listProp = so.FindProperty("_questObjectiveData");
            listProp.ClearArray();
            AddKillObjective(listProp, "Roi 근처 적 모두 죽이기 (Human 02)", human02Stat, 1);
            AddKillObjective(listProp, "Roi 근처 적 모두 죽이기 (Human 03)", human03Stat, 1);

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(quest);
            return quest;
        }

        private static void AddKillObjective(SerializedProperty listProp, string description, EntityData targetData, int count)
        {
            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            SerializedProperty item = listProp.GetArrayElementAtIndex(idx);
            item.FindPropertyRelative("_objectiveType").enumValueIndex = (int)QuestObjectiveType.KILL;
            item.FindPropertyRelative("_description").stringValue = description;
            item.FindPropertyRelative("_targetEntityData").objectReferenceValue = targetData;
            item.FindPropertyRelative("_requirementCount").intValue = count;
            item.FindPropertyRelative("_timeLimit").floatValue = 0f;
        }

        private static AIStateProfile EnsureRoiStateProfile()
        {
            AIStateProfile profile = AssetDatabase.LoadAssetAtPath<AIStateProfile>(RoiStateProfilePath);
            if (profile == null)
            {
                AssetDatabase.CopyAsset(StateProfile01Path, RoiStateProfilePath);
                AssetDatabase.ImportAsset(RoiStateProfilePath);
                profile = AssetDatabase.LoadAssetAtPath<AIStateProfile>(RoiStateProfilePath);
            }

            if (profile != null)
            {
                SerializedObject so = new(profile);
                so.FindProperty("_returnStartDistance").floatValue = 3.5f;
                so.FindProperty("_returnArrivalDistance").floatValue = 2.0f;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(profile);
            }

            return profile;
        }

        private static AIBrainData EnsureRoiBrainData(AIStateProfile roiProfile)
        {
            AIBrainData brainData = AssetDatabase.LoadAssetAtPath<AIBrainData>(RoiBrainDataPath);
            if (brainData == null)
            {
                AssetDatabase.CopyAsset(Human01BrainDataPath, RoiBrainDataPath);
                AssetDatabase.ImportAsset(RoiBrainDataPath);
                brainData = AssetDatabase.LoadAssetAtPath<AIBrainData>(RoiBrainDataPath);
            }

            if (brainData != null && roiProfile != null)
            {
                SerializedObject so = new(brainData);
                so.FindProperty("_aiStateProfile").objectReferenceValue = roiProfile;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(brainData);
            }

            return brainData;
        }

        private static EnemyStatData EnsureRoiCompanionStat()
        {
            EnemyStatData stat = AssetDatabase.LoadAssetAtPath<EnemyStatData>(RoiStatPath);
            if (stat == null)
            {
                AssetDatabase.CopyAsset(Human01StatPath, RoiStatPath);
                AssetDatabase.ImportAsset(RoiStatPath);
                stat = AssetDatabase.LoadAssetAtPath<EnemyStatData>(RoiStatPath);
                if (stat != null)
                {
                    stat.ResetGuid();
                }
            }

            if (stat != null)
            {
                Avatar roiAvatar = AssetDatabase.LoadAssetAtPath<Avatar>(RoiAvatarPath);
                AnimatorParamData roiAnimParam = AssetDatabase.LoadAssetAtPath<AnimatorParamData>(RoiAnimParamPath);

                SerializedObject so = new(stat);
                so.FindProperty("_entityType").enumValueIndex = (int)EntityType.PlayerCharacter;
                so.FindProperty("_aiBaseName").stringValue = "Roi";
                SerializedProperty animData = so.FindProperty("_animatorData");
                if (roiAvatar != null)
                {
                    animData.FindPropertyRelative("_animatorAvatar").objectReferenceValue = roiAvatar;
                }
                if (roiAnimParam != null)
                {
                    animData.FindPropertyRelative("_animatorParamData").objectReferenceValue = roiAnimParam;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(stat);
            }

            return stat;
        }

        private static void SetupRoiInScene(QuestData rescueQuest, EnemyStatData roiStat, AIBrainData roiBrainData)
        {
            GameObject roiObj = GameObject.Find("Roi");
            if (roiObj == null)
            {
                Debug.LogError("[Stage3RescueSetupTool] 씬에서 Roi 오브젝트를 찾을 수 없습니다.");
                return;
            }

            if (roiObj.CompareTag("PlayerInteractable"))
            {
                roiObj.tag = "Untagged";
            }

            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0)
            {
                roiObj.layer = playerLayer;
            }

            RoiRescueInteractable oldRoiRescue = roiObj.GetComponent<RoiRescueInteractable>();
            if (oldRoiRescue != null)
            {
                Undo.DestroyObjectImmediate(oldRoiRescue);
            }

            CapsuleCollider oldTriggerCol = roiObj.GetComponent<CapsuleCollider>();
            if (oldTriggerCol != null && oldTriggerCol.isTrigger)
            {
                Undo.DestroyObjectImmediate(oldTriggerCol);
            }

            EntityIdentity identity = roiObj.GetComponent<EntityIdentity>() ?? Undo.AddComponent<EntityIdentity>(roiObj);
            if (roiStat != null)
            {
                SerializedObject idSo = new(identity);
                idSo.FindProperty("_entityData").objectReferenceValue = roiStat;
                idSo.ApplyModifiedPropertiesWithoutUndo();
            }

            Health health = roiObj.GetComponent<Health>() ?? Undo.AddComponent<Health>(roiObj);
            HealthData playerHealthData = AssetDatabase.LoadAssetAtPath<HealthData>(PlayerHealthDataPath);
            if (playerHealthData != null)
            {
                SerializedObject healthSo = new(health);
                healthSo.FindProperty("_healthData").objectReferenceValue = playerHealthData;
                healthSo.FindProperty("_hasHealthBar").boolValue = false;
                healthSo.ApplyModifiedPropertiesWithoutUndo();
            }

            NavMeshAgent navAgent = roiObj.GetComponent<NavMeshAgent>() ?? Undo.AddComponent<NavMeshAgent>(roiObj);
            NavigationController navCtrl = roiObj.GetComponent<NavigationController>() ?? Undo.AddComponent<NavigationController>(roiObj);
            NavigationData navData = AssetDatabase.LoadAssetAtPath<NavigationData>(RoiNavDataPath);
            if (navData != null)
            {
                SerializedObject navSo = new(navCtrl);
                navSo.FindProperty("_navMeshAgent").objectReferenceValue = navAgent;
                navSo.FindProperty("_navigationData").objectReferenceValue = navData;
                navSo.ApplyModifiedPropertiesWithoutUndo();
            }

            GameObject weaponObj = EnsureRoiWeaponObject(roiObj);
            WeaponControllerBase weaponCtrl = weaponObj != null ? weaponObj.GetComponent<WeaponControllerBase>() : null;
            Transform firePoint = weaponObj != null ? FindChildRecursive(weaponObj.transform, "FirePoint") : null;

            WeaponActivateGroup weaponGroup = roiObj.GetComponent<WeaponActivateGroup>() ?? Undo.AddComponent<WeaponActivateGroup>(roiObj);
            if (weaponCtrl != null)
            {
                SerializedObject wgSo = new(weaponGroup);
                SerializedProperty targetsProp = wgSo.FindProperty("_activateTargets");
                if (targetsProp != null)
                {
                    targetsProp.ClearArray();
                    targetsProp.InsertArrayElementAtIndex(0);
                    SerializedProperty elem = targetsProp.GetArrayElementAtIndex(0);
                    elem.FindPropertyRelative("_activateTarget").objectReferenceValue = weaponCtrl;
                    elem.FindPropertyRelative("_chanceValue").floatValue = 100f;
                }
                wgSo.ApplyModifiedPropertiesWithoutUndo();
            }

            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            AIBrain brain = roiObj.GetComponent<AIBrain>() ?? Undo.AddComponent<AIBrain>(roiObj);
            SerializedObject brainSo = new(brain);
            brainSo.FindProperty("_isCompanion").boolValue = true;
            if (playerObj != null)
            {
                brainSo.FindProperty("_followTarget").objectReferenceValue = playerObj.transform;
            }
            brainSo.FindProperty("_agentController").objectReferenceValue = navCtrl;
            brainSo.FindProperty("_aiBrainData").objectReferenceValue = roiBrainData;

            int enemyLayer = LayerMask.NameToLayer("Enemy");
            int envLayer = LayerMask.NameToLayer("Environment");
            SerializedProperty sightProp = brainSo.FindProperty("_sightConditionData");
            sightProp.FindPropertyRelative("_eyeTransform").objectReferenceValue = roiObj.transform;
            sightProp.FindPropertyRelative("_detectionDistance").floatValue = 18f;
            sightProp.FindPropertyRelative("_loseDistance").floatValue = 22f;
            sightProp.FindPropertyRelative("_sightAngle").floatValue = 360f;
            if (enemyLayer >= 0)
            {
                sightProp.FindPropertyRelative("_targetLayerMask").intValue = 1 << enemyLayer;
            }
            if (envLayer >= 0)
            {
                sightProp.FindPropertyRelative("_obstacleLayerMask").intValue = 1 << envLayer;
            }
            brainSo.ApplyModifiedPropertiesWithoutUndo();

            AIWeaponAim weaponAim = roiObj.GetComponent<AIWeaponAim>() ?? Undo.AddComponent<AIWeaponAim>(roiObj);
            SerializedObject aimSo = new(weaponAim);
            aimSo.FindProperty("_weapon").objectReferenceValue = weaponCtrl;
            aimSo.FindProperty("_weaponPivot").objectReferenceValue = weaponObj != null ? weaponObj.transform : null;
            aimSo.FindProperty("_firePoint").objectReferenceValue = firePoint;
            aimSo.FindProperty("_hipsBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "pelvis");
            aimSo.FindProperty("_chestBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "spine_02");
            aimSo.FindProperty("_leftUpperArmBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "upperarm_l");
            aimSo.FindProperty("_leftLowerArmBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "lowerarm_l");
            aimSo.FindProperty("_leftHandBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "hand_l");
            aimSo.FindProperty("_rightUpperArmBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "upperarm_r");
            aimSo.FindProperty("_rightLowerArmBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "lowerarm_r");
            aimSo.FindProperty("_rightHandBone").objectReferenceValue = FindChildRecursive(roiObj.transform, "hand_r");
            aimSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject bedObj = GameObject.Find("Operation_Bed");
            if (bedObj == null)
            {
                Debug.LogError("[Stage3RescueSetupTool] 씬에서 Operation_Bed 오브젝트를 찾을 수 없습니다.");
                return;
            }

            int detectableLayer = LayerMask.NameToLayer("Detectable");
            if (detectableLayer >= 0)
            {
                foreach (Renderer renderer in bedObj.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.gameObject.layer = detectableLayer;
                    EditorUtility.SetDirty(renderer.gameObject);
                }
            }

            Transform interactableTransform = bedObj.transform.Find("Interactable");
            if (interactableTransform == null)
            {
                GameObject created = new("Interactable");
                Undo.RegisterCreatedObjectUndo(created, "Create Operation_Bed Interactable");
                created.transform.SetParent(bedObj.transform, false);
                interactableTransform = created.transform;
            }

            GameObject interactableObj = interactableTransform.gameObject;
            if (!interactableObj.CompareTag("PlayerInteractable"))
            {
                interactableObj.tag = "PlayerInteractable";
            }

            BoxCollider interactCol = interactableObj.GetComponent<BoxCollider>();
            if (interactCol == null)
            {
                interactCol = Undo.AddComponent<BoxCollider>(interactableObj);
                interactCol.center = new Vector3(0f, 0.7f, 0f);
                interactCol.size = new Vector3(2.2f, 1.4f, 2.8f);
                interactCol.isTrigger = true;
            }

            RoiRescueInteractable rescueInteractable = interactableObj.GetComponent<RoiRescueInteractable>() ?? Undo.AddComponent<RoiRescueInteractable>(interactableObj);
            GameObject stage3TriggerObj = GameObject.Find("StageZoneTrigger_Stage3");
            StageZoneTrigger stage3Trigger = stage3TriggerObj != null ? stage3TriggerObj.GetComponent<StageZoneTrigger>() : null;

            SerializedObject rescueSo = new(rescueInteractable);
            rescueSo.FindProperty("_rescueKillQuest").objectReferenceValue = rescueQuest;
            rescueSo.FindProperty("_stage3Trigger").objectReferenceValue = stage3Trigger;
            rescueSo.FindProperty("_roiAnimator").objectReferenceValue = roiObj.GetComponent<Animator>();
            rescueSo.FindProperty("_roiBrain").objectReferenceValue = brain;
            rescueSo.FindProperty("_roiWeaponAim").objectReferenceValue = weaponAim;
            rescueSo.FindProperty("_roiNavAgent").objectReferenceValue = navAgent;
            rescueSo.FindProperty("_roiWeaponObject").objectReferenceValue = weaponObj;
            rescueSo.FindProperty("_followTarget").objectReferenceValue = playerObj != null ? playerObj.transform : null;
            rescueSo.FindProperty("_interactCollider").objectReferenceValue = interactCol;
            rescueSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(interactableObj);

            AISystem aiSystem = Object.FindAnyObjectByType<AISystem>(FindObjectsInactive.Include);
            if (aiSystem != null)
            {
                aiSystem.BakeAIBrains();
                EditorUtility.SetDirty(aiSystem);
            }

            EditorUtility.SetDirty(roiObj);
        }

        private static GameObject EnsureRoiWeaponObject(GameObject roiObj)
        {
            Transform existingWeapon = FindChildRecursive(roiObj.transform, "Skin_GunPistol");
            if (existingWeapon != null)
            {
                return existingWeapon.gameObject;
            }

            Transform rightHand = FindChildRecursive(roiObj.transform, "hand_r");
            if (rightHand == null)
            {
                return null;
            }

            GameObject templateEnemy = GameObject.Find("Enemy_Human_03") ?? GameObject.Find("Enemy_Human_02");
            Transform templateWeapon = templateEnemy != null ? FindChildRecursive(templateEnemy.transform, "Skin_GunPistol") : null;
            if (templateWeapon == null)
            {
                Debug.LogWarning("[Stage3RescueSetupTool] 템플릿 Skin_GunPistol을 찾지 못했습니다.");
                return null;
            }

            GameObject clonedWeapon = Object.Instantiate(templateWeapon.gameObject, rightHand);
            clonedWeapon.name = "Skin_GunPistol";
            clonedWeapon.transform.localPosition = Vector3.zero;
            clonedWeapon.transform.localRotation = Quaternion.identity;
            clonedWeapon.SetActive(false);
            Undo.RegisterCreatedObjectUndo(clonedWeapon, "Create Roi Skin_GunPistol");
            return clonedWeapon;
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
    }
}
