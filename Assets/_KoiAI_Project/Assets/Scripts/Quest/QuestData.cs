using System;
using System.Collections.Generic;
using KoiAI.Core;
using UnityEngine;

namespace KoiAI.Quest
{
    [CreateAssetMenu(fileName = "new QuestData", menuName = "KoiAI/QuestData")]
    public class QuestData : ScriptableObject
    {
        [SerializeField]
        private long _questID;
        [SerializeField]
        private string _questTitle;

        [SerializeField]
        private List<QuestObjectiveData> _questObjectiveData;

        private int _questIndex;

        public void SetQuestIndex(int questIndex)
        {
           _questIndex = questIndex;
        }
        
        public int QuestIndex => _questIndex;
        public long QuestID => _questID;
        public string QuestTitle => _questTitle;
        public List<QuestObjectiveData> QuestObjectiveData => _questObjectiveData;
    }

    [Serializable]
    public enum QuestObjectiveType
    {
        KILL,
        COLLECTION,
        AREA_ENTER, 
        INTERACTION,
    }

    [Serializable]
    public class QuestObjectiveData
    {
        [SerializeField]
        private QuestObjectiveType _objectiveType;
        [SerializeField]
        private string _description;
        [SerializeField]
        private EntityData _targetEntityData;
        [SerializeField]
        private List<EntityData> _additionalTargetEntityData = new();
        [SerializeField]
        private int _requirementCount;
        [SerializeField]
        private float _timeLimit;

        public QuestObjectiveType ObjectiveType => _objectiveType;
        public float TimeLimit => _timeLimit;
        public Guid TargetID => _targetEntityData != null ? _targetEntityData.GetEntityID() : Guid.Empty;
        public string Description => _description;
        public int RequirementCount => _requirementCount;

        public bool IsMatchingTargetID(Guid targetID)
        {
            if (targetID == Guid.Empty)
            {
                return false;
            }

            if (_targetEntityData != null && _targetEntityData.GetEntityID() == targetID)
            {
                return true;
            }

            if (_additionalTargetEntityData != null)
            {
                for (int i = 0; i < _additionalTargetEntityData.Count; i++)
                {
                    EntityData extraTarget = _additionalTargetEntityData[i];
                    if (extraTarget != null && extraTarget.GetEntityID() == targetID)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
