#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using KoiAI.AI;
using KoiAI.AnimatorSystem;
using KoiAI.Core;
using KoiAI.Enemy;
using KoiAI.Health;
using KoiAI.Nav;
using KoiAI.Utilities;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static KoiAI.AI.AIFeature;
using EnemyHealth = KoiAI.Health.Health;

namespace KoiAI.Editor
{
    public static class EnemyHuman01Setup
    {
        private const string ScenePath =
            "Assets/_KoiAI_Project/Scenes/InGameScene.unity";
        private const string ControllerPath =
            "Assets/ImportedPacks/Human_01/Enemy_Human_01.controller";
        private const string AnimationFolder =
            "Assets/ImportedPacks/Human_01/";
        private const string AvatarPath =
            "Assets/ImportedPacks/Human_01/Ch11_nonPBR.fbx";
        private const string ParamDataPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/Enemy/EnemyAnimatorData/Enemy_Human_01_AnimatorParamData.asset";
        private const string StateProfilePath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/Enemy_Human_01_AIStateProfile.asset";
        private const string BrainDataPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/AI/Enemy_Human_01_AIBrainData.asset";
        private const string StatDataPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/Enemy/EnemyData/Enemy_Human_01_StatData.asset";
        private const string HealthDataPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/HealthBar/Enemy_Human_01_HealthData.asset";
        private const string BodyguardStatPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/Enemy/EnemyData/Enemy_Bodyguard_StatData.asset";
        private const string BodyguardHealthPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/HealthBar/Enemy_Bodyguard_HealthData.asset";
        private const string NavigationDataPath =
            "Assets/_KoiAI_Project/Assets/ScriptableObject/Navigation/Large_NavigationData_Rigid.asset";

        [MenuItem("KoiAI/Enemy/Setup Human 01 Patrol Enemy")]
        public static void Execute()
        {
            AnimatorController controller = RebuildController();
            Avatar avatar = LoadRequired<Avatar>(AvatarPath);
            AnimatorParamData paramData = ConfigureParamData(controller);
            AIStateProfile stateProfile = ConfigureStateProfile();
            AIBrainData brainData = ConfigureBrainData(stateProfile);
            EnemyStatData statData = ConfigureStatData(avatar, paramData);
            HealthData healthData = ConfigureHealthData();

            ConfigureScene(controller, avatar, brainData, statData, healthData);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Enemy_Human_01 patrol enemy setup completed.");
        }

        private static AnimatorController RebuildController()
        {
            AnimatorController controller =
                AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (!controller)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }

            AnimatorStateMachine rootStateMachine = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState childState in rootStateMachine.states)
            {
                rootStateMachine.RemoveState(childState.state);
            }

            foreach (AnimatorTransitionBase transition in rootStateMachine.anyStateTransitions)
            {
                rootStateMachine.RemoveAnyStateTransition(
                    transition as AnimatorStateTransition);
            }

            foreach (UnityEngine.Object asset in
                     AssetDatabase.LoadAllAssetRepresentationsAtPath(ControllerPath))
            {
                if (asset is not BlendTree blendTree)
                {
                    continue;
                }

                AssetDatabase.RemoveObjectFromAsset(blendTree);
                UnityEngine.Object.DestroyImmediate(blendTree);
            }

            controller.parameters = new[]
            {
                CreateParameter("Idle_Anim", AnimatorControllerParameterType.Bool, true),
                CreateParameter("CurrentXMove", AnimatorControllerParameterType.Float),
                CreateParameter("CurrentZMove", AnimatorControllerParameterType.Float),
                CreateParameter("Run_Anim", AnimatorControllerParameterType.Bool)
            };

            AnimatorState idleState = rootStateMachine.AddState(
                "Idle", new Vector3(220f, 80f));
            idleState.motion = LoadAnimation("A_Human01_Idle.anim");

            BlendTree patrolTree = CreateBlendTree(
                controller,
                "Patrol Locomotion",
                new Dictionary<Vector2, string>
                {
                    { new Vector2(0f, 0f), "A_Human01_Idle.anim" },
                    { new Vector2(0f, 1f), "A_Human01_Walk.anim" },
                    { new Vector2(0f, -1f), "A_Human01_Walk_Backward.anim" },
                    { new Vector2(-1f, 0f), "A_Human01_Strafe_Left.anim" },
                    { new Vector2(1f, 0f), "A_Human01_Strafe_Right.anim" }
                });
            AnimatorState patrolState = rootStateMachine.AddState(
                "Patrol", new Vector3(520f, 80f));
            patrolState.motion = patrolTree;

            BlendTree chaseTree = CreateBlendTree(
                controller,
                "Chase Locomotion",
                new Dictionary<Vector2, string>
                {
                    { new Vector2(0f, 0f), "A_Human01_Idle.anim" },
                    { new Vector2(0f, 1f), "A_Human01_Run.anim" },
                    { new Vector2(0f, -1f), "A_Human01_Walk_Backward.anim" },
                    { new Vector2(-1f, 0f), "A_Human01_Strafe_Left.anim" },
                    { new Vector2(1f, 0f), "A_Human01_Strafe_Right.anim" }
                });
            AnimatorState chaseState = rootStateMachine.AddState(
                "Chase", new Vector3(520f, 240f));
            chaseState.motion = chaseTree;

            AddTransition(
                idleState,
                patrolState,
                "Idle_Anim",
                false,
                "Run_Anim",
                false);
            AddTransition(idleState, chaseState, "Idle_Anim", false, "Run_Anim", true);
            AddTransition(patrolState, idleState, "Idle_Anim", true);
            AddTransition(patrolState, chaseState, "Run_Anim", true);
            AddTransition(chaseState, idleState, "Idle_Anim", true);
            AddTransition(chaseState, patrolState, "Run_Anim", false);

            rootStateMachine.defaultState = idleState;
            rootStateMachine.entryPosition = new Vector3(40f, 80f);
            rootStateMachine.anyStatePosition = new Vector3(40f, 0f);
            rootStateMachine.exitPosition = new Vector3(760f, 80f);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorControllerParameter CreateParameter(
            string name,
            AnimatorControllerParameterType type,
            bool defaultBool = false)
        {
            return new AnimatorControllerParameter
            {
                name = name,
                type = type,
                defaultBool = defaultBool
            };
        }

        private static BlendTree CreateBlendTree(
            AnimatorController controller,
            string name,
            Dictionary<Vector2, string> children)
        {
            BlendTree blendTree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "CurrentXMove",
                blendParameterY = "CurrentZMove"
            };
            AssetDatabase.AddObjectToAsset(blendTree, controller);

            foreach (KeyValuePair<Vector2, string> child in children)
            {
                blendTree.AddChild(LoadAnimation(child.Value), child.Key);
            }

            return blendTree;
        }

        private static Motion LoadAnimation(string fileName)
        {
            return LoadRequired<AnimationClip>($"{AnimationFolder}{fileName}");
        }

        private static void AddTransition(
            AnimatorState source,
            AnimatorState destination,
            string firstParameter,
            bool firstValue,
            string secondParameter = null,
            bool secondValue = false)
        {
            AnimatorStateTransition transition = source.AddTransition(destination);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0.15f;
            transition.interruptionSource = TransitionInterruptionSource.Destination;
            transition.AddCondition(
                firstValue ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot,
                0f,
                firstParameter);

            if (!string.IsNullOrEmpty(secondParameter))
            {
                transition.AddCondition(
                    secondValue ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot,
                    0f,
                    secondParameter);
            }
        }

        private static AnimatorParamData ConfigureParamData(
            AnimatorController controller)
        {
            AnimatorParamData paramData =
                GetOrCreateAsset<AnimatorParamData>(ParamDataPath);
            SerializedObject serializedObject = new SerializedObject(paramData);
            serializedObject.FindProperty("_runtimeAnimatorController").objectReferenceValue =
                controller;
            serializedObject.FindProperty("_idleParam").stringValue = "Idle_Anim";
            serializedObject.FindProperty("_movementAnimatorType").enumValueIndex =
                (int)MovementAnimatorType.Direction;
            serializedObject.FindProperty("_movementDampTime").floatValue = 0.15f;
            serializedObject.FindProperty("_moveParam").stringValue = "None";
            serializedObject.FindProperty("_xMoveParam").stringValue = "CurrentXMove";
            serializedObject.FindProperty("_zMoveParam").stringValue = "CurrentZMove";
            serializedObject.FindProperty("_runParam").stringValue = "Run_Anim";
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(paramData);
            return paramData;
        }

        private static AIStateProfile ConfigureStateProfile()
        {
            AIStateProfile stateProfile =
                GetOrCreateAsset<AIStateProfile>(StateProfilePath);
            SerializedObject serializedObject = new SerializedObject(stateProfile);
            serializedObject.FindProperty("_returnStartDistance").floatValue = 1f;
            serializedObject.FindProperty("_returnArrivalDistance").floatValue = 0.5f;

            SerializedProperty stateFeatures =
                serializedObject.FindProperty("_stateFeatures");
            stateFeatures.ClearArray();
            AddStateFeatures(
                stateFeatures,
                AIStateType.Idle,
                AIFeatureProperty.Idle,
                AIFeatureProperty.Rotation);
            AddStateFeatures(
                stateFeatures,
                AIStateType.Patrol,
                AIFeatureProperty.Patrol,
                AIFeatureProperty.Rotation);
            AddStateFeatures(
                stateFeatures,
                AIStateType.Chase,
                AIFeatureProperty.Movement,
                AIFeatureProperty.Rotation);
            AddStateFeatures(
                stateFeatures,
                AIStateType.Return,
                AIFeatureProperty.Return,
                AIFeatureProperty.Rotation);
            AddStateFeatures(stateFeatures, AIStateType.Dead);

            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(stateProfile);
            return stateProfile;
        }

        private static void AddStateFeatures(
            SerializedProperty stateFeatures,
            AIStateType stateType,
            params AIFeatureProperty[] featureProperties)
        {
            int index = stateFeatures.arraySize;
            stateFeatures.InsertArrayElementAtIndex(index);
            SerializedProperty state = stateFeatures.GetArrayElementAtIndex(index);
            state.FindPropertyRelative("_stateType").enumValueIndex = (int)stateType;
            SerializedProperty features =
                state.FindPropertyRelative("_featureProperties");
            features.ClearArray();
            for (int i = 0; i < featureProperties.Length; i++)
            {
                features.InsertArrayElementAtIndex(i);
                features.GetArrayElementAtIndex(i).enumValueIndex =
                    (int)featureProperties[i];
            }
        }

        private static AIBrainData ConfigureBrainData(AIStateProfile stateProfile)
        {
            AIBrainData brainData = GetOrCreateAsset<AIBrainData>(BrainDataPath);
            SerializedObject serializedObject = new SerializedObject(brainData);
            serializedObject.FindProperty("_aiFeatureTransitions").ClearArray();
            serializedObject.FindProperty("_aiStateProfile").objectReferenceValue =
                stateProfile;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(brainData);
            return brainData;
        }

        private static EnemyStatData ConfigureStatData(
            Avatar avatar,
            AnimatorParamData paramData)
        {
            EnemyStatData statData =
                AssetDatabase.LoadAssetAtPath<EnemyStatData>(StatDataPath);
            bool isNew = !statData;
            if (isNew)
            {
                EnemyStatData source =
                    LoadRequired<EnemyStatData>(BodyguardStatPath);
                statData = UnityEngine.Object.Instantiate(source);
                AssetDatabase.CreateAsset(statData, StatDataPath);
                statData.ResetGuid();
            }

            SerializedObject serializedObject = new SerializedObject(statData);
            serializedObject.FindProperty("_entityType").enumValueIndex =
                (int)EntityType.EnemyCharacter;
            serializedObject.FindProperty("_aiBaseName").stringValue = "Human01";
            SerializedProperty animatorData =
                serializedObject.FindProperty("_animatorData");
            animatorData.FindPropertyRelative("_animatorAvatar").objectReferenceValue =
                avatar;
            animatorData.FindPropertyRelative("_animatorParamData").objectReferenceValue =
                paramData;
            serializedObject.FindProperty(
                    "_aiMovementExtensionData._chaseSpeedMultiplier")
                .floatValue = 1.5f;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(statData);
            return statData;
        }

        private static HealthData ConfigureHealthData()
        {
            HealthData healthData =
                AssetDatabase.LoadAssetAtPath<HealthData>(HealthDataPath);
            if (!healthData)
            {
                HealthData source = LoadRequired<HealthData>(BodyguardHealthPath);
                healthData = UnityEngine.Object.Instantiate(source);
                AssetDatabase.CreateAsset(healthData, HealthDataPath);
            }

            EditorUtility.SetDirty(healthData);
            return healthData;
        }

        private static void ConfigureScene(
            AnimatorController controller,
            Avatar avatar,
            AIBrainData brainData,
            EnemyStatData statData,
            HealthData healthData)
        {
            UnityEngine.SceneManagement.Scene scene =
                EditorSceneManager.OpenScene(ScenePath);
            GameObject actor = GameObject.Find("Enemy_Human_01");
            if (!actor)
            {
                throw new InvalidOperationException(
                    "Enemy_Human_01 was not found in InGameScene.");
            }

            actor.layer = 7;
            Animator animator = GetOrAddComponent<Animator>(actor);
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            Rigidbody rigidbody = GetOrAddComponent<Rigidbody>(actor);
            rigidbody.mass = 600f;
            rigidbody.constraints = RigidbodyConstraints.FreezeRotation;

            CapsuleCollider capsule = GetOrAddComponent<CapsuleCollider>(actor);
            capsule.center = new Vector3(0f, 4f, 0f);
            capsule.radius = 1f;
            capsule.height = 8f;
            capsule.direction = 1;

            NavMeshAgent navMeshAgent = GetOrAddComponent<NavMeshAgent>(actor);
            navMeshAgent.radius = 1f;
            navMeshAgent.height = 8f;
            navMeshAgent.baseOffset = 0f;
            navMeshAgent.stoppingDistance = 0.3f;

            EntityIdentity identity = GetOrAddComponent<EntityIdentity>(actor);
            identity.SetEntityData(statData);

            NavigationController navigation =
                GetOrAddComponent<NavigationController>(actor);
            SerializedObject navigationObject = new SerializedObject(navigation);
            navigationObject.FindProperty("_navMeshAgent").objectReferenceValue =
                navMeshAgent;
            navigationObject.FindProperty("_navigationData").objectReferenceValue =
                LoadRequired<NavigationData>(NavigationDataPath);
            navigationObject.ApplyModifiedPropertiesWithoutUndo();

            AIPatrolRoute patrolRoute =
                GetOrAddComponent<AIPatrolRoute>(actor);
            ConfigurePatrolRoute(patrolRoute);

            EnemyHealth health = GetOrAddComponent<EnemyHealth>(actor);
            SerializedObject healthObject = new SerializedObject(health);
            healthObject.FindProperty("_healthData").objectReferenceValue =
                healthData;
            healthObject.FindProperty("_hasHealthBar").boolValue = false;
            healthObject.ApplyModifiedPropertiesWithoutUndo();
            GetOrAddComponent<UIFollowConnector>(actor);

            AIBrain brain = GetOrAddComponent<AIBrain>(actor);
            SerializedObject brainObject = new SerializedObject(brain);
            brainObject.FindProperty("_sightConditionData._eyeTransform")
                .objectReferenceValue = actor.transform;
            brainObject.FindProperty("_sightConditionData._detectionDistance")
                .floatValue = 20f;
            brainObject.FindProperty("_sightConditionData._loseDistance")
                .floatValue = 25f;
            brainObject.FindProperty("_sightConditionData._sightAngle")
                .floatValue = 360f;
            brainObject.FindProperty("_sightConditionData._scanInterval")
                .floatValue = 0.1f;
            brainObject.FindProperty("_sightConditionData._maxDetectionCount")
                .intValue = 16;
            brainObject.FindProperty("_sightConditionData._targetLayerMask")
                .intValue = 1 << 3;
            brainObject.FindProperty("_sightConditionData._obstacleLayerMask")
                .intValue = 0;
            brainObject.FindProperty("_sightConditionData._useGizmos").boolValue = true;
            brainObject.FindProperty("_agentController").objectReferenceValue = navigation;
            brainObject.FindProperty("_aiBrainData").objectReferenceValue = brainData;
            brainObject.FindProperty("_patrolRoute").objectReferenceValue = patrolRoute;
            brainObject.ApplyModifiedPropertiesWithoutUndo();

            AddBrainToSystem(brain);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void ConfigurePatrolRoute(AIPatrolRoute patrolRoute)
        {
            Transform patrolRoot = GameObject
                .Find("Human_01_Patrol_Points")?.transform;
            if (!patrolRoot)
            {
                throw new InvalidOperationException(
                    "Human_01_Patrol_Points was not found in InGameScene.");
            }

            SerializedObject serializedObject = new SerializedObject(patrolRoute);
            SerializedProperty patrolPoints =
                serializedObject.FindProperty("_patrolPoints");
            patrolPoints.ClearArray();
            int pointIndex = 0;
            for (int i = 0; i < patrolRoot.childCount; i++)
            {
                Transform point = patrolRoot.GetChild(i);
                if (!point.name.StartsWith(
                        "PatrolPoint_",
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                patrolPoints.InsertArrayElementAtIndex(pointIndex);
                patrolPoints.GetArrayElementAtIndex(pointIndex).objectReferenceValue =
                    point;
                pointIndex++;
            }

            if (pointIndex == 0)
            {
                throw new InvalidOperationException(
                    "Human_01_Patrol_Points does not contain any PatrolPoint_ child.");
            }

            serializedObject.FindProperty("_routeMode").enumValueIndex =
                (int)AIPatrolRouteMode.Loop;
            serializedObject.FindProperty("_arrivalDistance").floatValue = 0.5f;
            serializedObject.FindProperty("_moveSpeedMultiplier").floatValue = 0.45f;
            serializedObject.FindProperty("_waitRouteChance").floatValue = 0.35f;

            SerializedProperty detourRoutes =
                serializedObject.FindProperty("_detourRoutes");
            detourRoutes.ClearArray();
            detourRoutes.InsertArrayElementAtIndex(0);
            SerializedProperty detour = detourRoutes.GetArrayElementAtIndex(0);
            detour.FindPropertyRelative("_name").stringValue = "Human 01 Wait Route";
            detour.FindPropertyRelative("_selectionWeight").floatValue = 1f;
            SerializedProperty waypoints =
                detour.FindPropertyRelative("_waypoints");
            waypoints.ClearArray();
            AddPatrolWaypoint(
                waypoints,
                FindRequiredChild(patrolRoot, "GotoWaitPoint_01"),
                0f,
                false,
                false);
            AddPatrolWaypoint(
                waypoints,
                FindRequiredChild(patrolRoot, "WaitPoint"),
                5f,
                true,
                true);
            AddPatrolWaypoint(
                waypoints,
                FindRequiredChild(patrolRoot, "ReturnPatrolPoint_01"),
                0f,
                false,
                false);
            AddPatrolWaypoint(
                waypoints,
                FindRequiredChild(patrolRoot, "ReturnPatrolPoint_02"),
                0f,
                false,
                false);

            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddPatrolWaypoint(
            SerializedProperty waypoints,
            Transform point,
            float waitTime,
            bool useIdleAnimation,
            bool facePointForwardWhileWaiting)
        {
            int index = waypoints.arraySize;
            waypoints.InsertArrayElementAtIndex(index);
            SerializedProperty waypoint = waypoints.GetArrayElementAtIndex(index);
            waypoint.FindPropertyRelative("_point").objectReferenceValue = point;
            waypoint.FindPropertyRelative("_waitTime").floatValue = waitTime;
            waypoint.FindPropertyRelative("_useIdleAnimation").boolValue =
                useIdleAnimation;
            waypoint.FindPropertyRelative("_facePointForwardWhileWaiting").boolValue =
                facePointForwardWhileWaiting;
        }

        private static Transform FindRequiredChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (!child)
            {
                throw new InvalidOperationException(
                    $"{name} was not found under {parent.name}.");
            }

            return child;
        }

        private static void AddBrainToSystem(AIBrain brain)
        {
            AISystem aiSystem = UnityEngine.Object.FindAnyObjectByType<AISystem>();
            if (!aiSystem)
            {
                throw new InvalidOperationException(
                    "AISystem was not found in InGameScene.");
            }

            SerializedObject serializedObject = new SerializedObject(aiSystem);
            SerializedProperty brains = serializedObject.FindProperty("_aiBrains");
            for (int i = 0; i < brains.arraySize; i++)
            {
                if (brains.GetArrayElementAtIndex(i).objectReferenceValue == brain)
                {
                    return;
                }
            }

            brains.InsertArrayElementAtIndex(brains.arraySize);
            brains.GetArrayElementAtIndex(brains.arraySize - 1).objectReferenceValue =
                brain;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T GetOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static T GetOrAddComponent<T>(GameObject gameObject)
            where T : Component
        {
            T component = gameObject.GetComponent<T>();
            return component ? component : gameObject.AddComponent<T>();
        }

        private static T LoadRequired<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset)
            {
                throw new InvalidOperationException($"Required asset was not found: {path}");
            }

            return asset;
        }
    }
}
#endif
