using System.Collections.Generic;
using System.Linq;
using KoiAI.Core;
using KoiAI.Pool;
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
        private readonly HashSet<long> _acceptedQuestIDs = new();
        private readonly HashSet<long> _clearedQuestIDs = new();

        public static QuestSystem Instance { get; private set; }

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
            if (_questDataList != null && _questDataList.Count > 0)
            {
                //첫 퀘스트 받기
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
            Debug.Log($"Clear: {questData.QuestTitle}");
            if (_questView != null)
            {
                _questView.ClearView(questData);
            }
            QuestEvents.OnQuestCleared?.Invoke(questData);
        }

        public bool IsQuestCleared(long questID) => _clearedQuestIDs.Contains(questID);

        public bool IsQuestInProgress(long questID) => _inProgressObjectives.Any(controller => controller.QuestID == questID);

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

        public void FailOuestObjective()
        {
            Debug.Log("Fail");
            //나중에 선택사항 추가해서 삭제 안되게 하기
            foreach (QuestObjectiveController controller in _inProgressObjectives)
            {
                _questObjectivePool.Return(controller.ObjectiveView);
            }
            _inProgressObjectives.Clear();
            _completedObjectives.Clear();
            _questView.FailView(_questDataList[_curQuestIndex]);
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
