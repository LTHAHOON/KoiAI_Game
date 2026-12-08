using System;
using UnityEngine;

namespace KoiAI.Core
{
    public readonly struct ObjectiveProgressEventData
    {
        public EntityIdentity TargetIdentity { get; }
        public Guid TargetEntityID { get; }
        public EntityIdentity InstigatorIdentity { get; }
        public int CountDelta { get; }

        public ObjectiveProgressEventData(EntityIdentity instigatorIdentity, EntityIdentity targetIdentity, int countDelta = 1)
        {
            InstigatorIdentity = instigatorIdentity;
            TargetIdentity = targetIdentity;
            TargetEntityID = targetIdentity != null ? targetIdentity.EntityID : Guid.Empty;
            CountDelta = countDelta;
        }

        public ObjectiveProgressEventData(EntityIdentity instigatorIdentity, EntityData targetEntityData, int countDelta = 1)
        {
            InstigatorIdentity = instigatorIdentity;
            TargetIdentity = null;
            TargetEntityID = targetEntityData != null ? targetEntityData.GetEntityID() : Guid.Empty;
            CountDelta = countDelta;
        }
    }

    /// <summary>
    /// 게임플레이 이벤트(킬, 수집 등등)
    /// </summary>
    public static class GameplayEvents
    {
        public static Action<ObjectiveProgressEventData> OnKilled;
        public static Action<ObjectiveProgressEventData> OnAreaEntered;
        public static Action<ObjectiveProgressEventData> OnCollected;
        public static Action<ObjectiveProgressEventData> OnInteracted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            OnKilled = null;
            OnAreaEntered = null;
            OnCollected = null;
            OnInteracted = null;
        }
    }
}
