using System;
using UnityEngine;

namespace KoiAI.Quest
{
    public static class QuestEvents
    {
        public static Action<QuestData> OnQuestAccpeted;
        public static Action<QuestData> OnQuestCleared;
        public static Action<QuestData> OnQuestFailed;
        public static Action<int> OnStageCleared;
        public static Action<long, QuestObjectiveController> OnQuestObjectiveCleared;
        public static Action OnQuestObjectiveFailed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            OnQuestAccpeted = null;
            OnQuestCleared = null;
            OnQuestFailed = null;
            OnStageCleared = null;
            OnQuestObjectiveCleared = null;
            OnQuestObjectiveFailed = null;
        }
    }
}
