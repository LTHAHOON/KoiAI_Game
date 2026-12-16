using System.Collections.Generic;
using System.Linq;
using KoiAI.Core;
using KoiAI.Pool;
using KoiAI.Rendering;
using KoiAI.Utilities;
using UnityEngine;

namespace KoiAI.Quest
{
    public class QuestSystem : MonoBehaviour
    {
        [SerializeField]
        private QuestView _questView;
        [SerializeField]
        private List<QuestData> _questDataList;
        [SerializeField]
        private QuestObjectiveView _questObjectivePrefab;
        [SerializeField]
        private PoolSize _questControlPoolSize;

        private Pool<QuestObjectiveView> _questObjectivePool;
        private List<QuestObjectiveController> _inProgressObjectives = new();
        private List<QuestObjectiveController> _completedObjectives = new();

        private int _curQuestIndex;
        private bool _isCurrentQuestFailed;
        private readonly HashSet<long> _acceptedQuestIDs = new();
        private readonly HashSet<long> _clearedQuestIDs = new();
        private readonly HashSet<int> _clearedStageIndices = new();

        public static QuestSystem Instance { get; private set; }
        public bool IsCurrentQuestFailed => _isCurrentQuestFailed;

        private void Awake()
        {
            Instance = this;
            ulong questControlPrefabID = _questObjectivePrefab.GetEntityULongID();
            PoolManager.Instance.AddPool(questControlPrefabID, _questObjectivePrefab, _questControlPoolSize, PoolName.Quest);
            PoolManager.Instance.TryGetPool(questControlPrefabID, out _questObjectivePool);
            QuestEvents.OnQuestObjectiveCleared += ClearQuestObjective;
            QuestEvents.OnQuestObjectiveFailed += FailOuestObjective;

        }

        private void Start()
        {
            if (GameManager.Instance != null && GameManager.Instance.IsCutScenePlaying)
            {
                GameManager.Instance.OnCutSceneEnded += OnStartCutSceneEnded;
                return;
            }

            StartInitialQuest();
        }

        private void OnDestroy()
        {
            QuestEvents.OnQuestObjectiveCleared -= ClearQuestObjective;
            QuestEvents.OnQuestObjectiveFailed -= FailOuestObjective;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnCutSceneEnded -= OnStartCutSceneEnded;
            }

            foreach (QuestObjectiveController controller in _inProgressObjectives)
            {
                controller?.UnsubscribeEvents();
            }

            foreach (QuestObjectiveController controller in _completedObjectives)
            {
                controller?.UnsubscribeEvents();
            }

            _inProgressObjectives.Clear();
            _completedObjectives.Clear();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnStartCutSceneEnded()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnCutSceneEnded -= OnStartCutSceneEnded;
            }

            StartInitialQuest();
        }

        private void StartInitialQuest()
        {
            StageZoneTrigger[] stageTriggers = FindObjectsByType<StageZoneTrigger>(FindObjectsInactive.Exclude);
            if (stageTriggers != null && stageTriggers.Length > 0)
            {
                StageZoneTrigger initialTrigger = null;
                for (int i = 0; i < stageTriggers.Length; i++)
                {
                    if (stageTriggers[i].StageIndex == 0)
                    {
                        initialTrigger = stageTriggers[i];
                        break;
                    }
                }

                if (initialTrigger != null)
                {
                    initialTrigger.TriggerStageQuestIfReady();
                    return;
                }
            }

            if (_questDataList != null && _questDataList.Count > 0)
            {
                //첫 퀘스트 받기 (StageZoneTrigger가 없는 씬용 폴백)
                AcceptQuest(questIndex: 0);
            }
        }

        private void Update()
        {
            for (int i = _inProgressObjectives.Count - 1; i >= 0; --i)
            {
                if (i < _inProgressObjectives.Count)
                {
                    _inProgressObjectives[i].Tick(Time.deltaTime);
                }
            }
        }

        public void AcceptQuest(int questIndex)
        {
            if(questIndex >= _questDataList.Count)
            {
                return;
            }
            _curQuestIndex = questIndex;
            AcceptQuest(_questDataList[_curQuestIndex].QuestID);
        }

        public void AcceptQuest(long questID)
        {
            QuestData questData = GetQuestData(questID);
            if (questData == null)
            {
                return;
            }

            int foundIndex = _questDataList.IndexOf(questData);
            if (foundIndex >= 0)
            {
                _curQuestIndex = foundIndex;
            }

            _isCurrentQuestFailed = false;
            _acceptedQuestIDs.Add(questID);
            questData.SetQuestIndex(_curQuestIndex);
            foreach(QuestObjectiveData objectiveData in questData.QuestObjectiveData)
            {
                QuestObjectiveView objectiveView = _questObjectivePool.Pop();
                QuestObjectiveController objectiveController = CreateQuestObjectiveControl(questID, objectiveData, objectiveView);
                objectiveController.AcppetObjective();
                _inProgressObjectives.Add(objectiveController);
            }
            if (_questView != null)
            {
                _questView.SetView(questData);
            }
            QuestEvents.OnQuestAccpeted?.Invoke(questData);
        }

        public void ClearQuestObjective(long questID, QuestObjectiveController objectiveController)
        {
            _inProgressObjectives.Remove(objectiveController);
            _completedObjectives.Add(objectiveController);

            int questInProgressCount =_inProgressObjectives.Count(controller => controller.QuestID == questID);
            if(questInProgressCount > 0)
            {
                return;
            }

            QuestData questData = GetQuestData(questID);
            for (int i = _completedObjectives.Count - 1; i >= 0; --i)
            {
                if (_completedObjectives[i].QuestID == questID)
                {
                    _questObjectivePool.Return(_completedObjectives[i].ObjectiveView);
                    _completedObjectives.RemoveAt(i);
                }
            }
            _clearedQuestIDs.Add(questID);
            if (questData != null)
            {
                _clearedStageIndices.Add(questData.QuestIndex);
                Debug.Log($"Clear: {questData.QuestTitle}");
                if (_questView != null)
                {
                    _questView.ClearView(questData);
                }
                if (questData.QuestIndex is 0 or 1)
                    ShowStageGuidance("계단을 이용해 다음 스테이지로 이동하십시오");
                QuestEvents.OnQuestCleared?.Invoke(questData);
                QuestEvents.OnStageCleared?.Invoke(questData.QuestIndex);
            }
        }

        public void ShowStageGuidance(string objective) => _questView?.ShowStageGuidance(objective);

        public bool IsQuestCleared(long questID) => _clearedQuestIDs.Contains(questID);

        public bool IsStageCleared(int stageIndex) => _clearedStageIndices.Contains(stageIndex);

        public bool IsQuestInProgress(long questID) => _inProgressObjectives.Any(controller => controller.QuestID == questID);

        public void CompleteStageWithoutQuest(int stageIndex)
        {
            if (!_clearedStageIndices.Add(stageIndex))
            {
                return;
            }

            QuestData mappedQuestData = null;
            if (_questDataList != null && stageIndex >= 0 && stageIndex < _questDataList.Count)
            {
                mappedQuestData = _questDataList[stageIndex];
            }

            if (mappedQuestData != null)
            {
                mappedQuestData.SetQuestIndex(stageIndex);
                _clearedQuestIDs.Add(mappedQuestData.QuestID);
                QuestEvents.OnQuestCleared?.Invoke(mappedQuestData);
            }

            if (stageIndex is 0 or 1)
                ShowStageGuidance("계단을 이용해 다음 스테이지로 이동하십시오");
            QuestEvents.OnStageCleared?.Invoke(stageIndex);
        }

        public void EnsureQuestAccepted(QuestData questData)
        {
            if (questData == null ||
                _acceptedQuestIDs.Contains(questData.QuestID) ||
                IsQuestCleared(questData.QuestID) ||
                IsQuestInProgress(questData.QuestID))
            {
                return;
            }

            if (!_questDataList.Contains(questData))
            {
                _questDataList.Add(questData);
            }

            AcceptQuest(questData.QuestID);
        }

        public void FailCurrentQuest()
        {
            FailOuestObjective();
        }

        public void FailOuestObjective()
        {
            if (_isCurrentQuestFailed)
            {
                return;
            }

            _isCurrentQuestFailed = true;

            foreach (QuestObjectiveController controller in _inProgressObjectives)
            {
                if (controller == null)
                {
                    continue;
                }

                controller.UnsubscribeEvents();
                if (controller.ObjectiveView != null && _questObjectivePool != null)
                {
                    _questObjectivePool.Return(controller.ObjectiveView);
                }
            }

            foreach (QuestObjectiveController controller in _completedObjectives)
            {
                if (controller == null)
                {
                    continue;
                }

                controller.UnsubscribeEvents();
                if (controller.ObjectiveView != null && _questObjectivePool != null)
                {
                    _questObjectivePool.Return(controller.ObjectiveView);
                }
            }

            _inProgressObjectives.Clear();
            _completedObjectives.Clear();

            QuestData failedQuestData =
                _questDataList != null && _curQuestIndex >= 0 && _curQuestIndex < _questDataList.Count
                    ? _questDataList[_curQuestIndex]
                    : null;

            if (_questView != null)
            {
                if (failedQuestData != null)
                {
                    _questView.FailView(failedQuestData);
                }
                else
                {
                    _questView.FailView();
                }
            }

            QuestEvents.OnQuestFailed?.Invoke(failedQuestData);
        }

        private QuestObjectiveController CreateQuestObjectiveControl(long questID, QuestObjectiveData objectiveData, QuestObjectiveView objectiveView)
        {
            return objectiveData.ObjectiveType switch
            {
                QuestObjectiveType.KILL => new QuestObjectiveController_Kill(questID, objectiveData, objectiveView),
                QuestObjectiveType.COLLECTION => new QuestObjectiveController_Collection(questID, objectiveData, objectiveView),
                QuestObjectiveType.INTERACTION => new QuestObjectiveController_Interaction(questID, objectiveData, objectiveView),
                _ => null
            };
        }

        private QuestData GetQuestData(long questID)
        {
            for(int i = 0; i < _questDataList.Count; ++i)
            {
                if(_questDataList[i].QuestID == questID)
                {
                    return _questDataList[i];
                }
            }
            return null;
        }
    }
}
