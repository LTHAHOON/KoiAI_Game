using System;

namespace KoiAI.Quest
{
    using KoiAI.Core;
    using Unity.Profiling;

    public abstract class QuestObjectiveController
    {
        private long _questID;
        private QuestObjectiveView _objectiveView;
        private QuestObjectiveModel _objectiveModel;
        private ProfilerMarker _profileMarker = new("KoiAI.Quest");
        public QuestObjectiveController(long questID, QuestObjectiveData objectiveData, QuestObjectiveView objectiveView)
        {
            _questID = questID;
            _objectiveView = objectiveView;
            _objectiveModel = new(objectiveData);
            objectiveView.InitView(objectiveData);
        }

        public virtual void Tick(float deltaTime)
        {
            _objectiveModel.AddDeltaTime(deltaTime);
            using(_profileMarker.Auto())
            {
            _objectiveView.RefreshView(_objectiveModel.Data, _objectiveModel.CurrentCount, _objectiveModel.CurrentTime);
            }
            EvaluateObjectiveState();
        }
        public virtual void HandleEvent(ObjectiveProgressEventData eventData)
        {
            Guid targetID = eventData.TargetEntityID;
            if (targetID == Guid.Empty || !IsValidTargetID(targetID))
            {
                return;
            }
            
            ObjectiveModel.AddCount(eventData.CountDelta);
        }
        
        public abstract void AcppetObjective();

        public abstract void ClearObjective();
        public abstract void FailObjective();
        public abstract void UnsubscribeEvents();
       

        public bool IsValidTargetID(Guid targetID)
        {
            return _objectiveModel.Data.IsMatchingTargetID(targetID);
        }

        public void EvaluateObjectiveState()
        {
            if(_objectiveModel.IsCompleted())
            {
                ClearObjective();
                _objectiveView.ClearView();
            }
            else if(_objectiveModel.IsFailed())
            {
                FailObjective();
            }
        }

        public long QuestID => _questID;
        public QuestObjectiveView ObjectiveView => _objectiveView;
        public QuestObjectiveModel ObjectiveModel => _objectiveModel;
        
    }
}
