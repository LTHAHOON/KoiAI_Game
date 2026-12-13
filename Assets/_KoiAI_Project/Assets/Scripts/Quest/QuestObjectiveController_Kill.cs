
namespace KoiAI.Quest
{
    using KoiAI.Core;

    public class QuestObjectiveController_Kill : QuestObjectiveController
    {
        public QuestObjectiveController_Kill(long questID, QuestObjectiveData objectiveData, QuestObjectiveView objectiveView) : base(questID, objectiveData, objectiveView){}

        public override void AcppetObjective()
        {
            GameplayEvents.OnKilled += HandleEvent;
        }

        public override void ClearObjective()
        {
            UnsubscribeEvents();
            QuestEvents.OnQuestObjectiveCleared.Invoke(QuestID, this);
        }

        public override void FailObjective()
        {
            UnsubscribeEvents();
            QuestEvents.OnQuestObjectiveFailed?.Invoke();
        }

        public override void UnsubscribeEvents()
        {
            GameplayEvents.OnKilled -= HandleEvent;
        }
    }
}
