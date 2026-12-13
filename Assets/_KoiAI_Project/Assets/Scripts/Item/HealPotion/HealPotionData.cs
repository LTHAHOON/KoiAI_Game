using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Audio;

    /// <summary>
    /// 생명수(체력 회복 소비 아이템) 데이터 저장용 ScriptableObject
    /// </summary>
    [CreateAssetMenu(fileName = "new HealPotionData", menuName = "KoiAI/Item/HealPotionData")]
    public class HealPotionData : ItemData
    {
        [Header("체력 회복 설정")]
        [SerializeField, Min(1f)]
        private float _healAmount = 15f;
        [SerializeField, Min(1)]
        private int _maxStackCount = 30;

        [Header("연출 및 오디오")]
        [SerializeField]
        private GameObject _healEffectPrefab;
        [SerializeField]
        private Vector3 _healEffectOffset = new(0f, 1f, 0f);
        [SerializeField, Min(0.1f)]
        private float _healEffectDuration = 2f;
        [SerializeField]
        private AudioData _useAudioData;

        public float HealAmount => Mathf.Max(1f, _healAmount);
        public int MaxStackCount => Mathf.Max(1, _maxStackCount);
        public GameObject HealEffectPrefab => _healEffectPrefab;
        public Vector3 HealEffectOffset => _healEffectOffset;
        public float HealEffectDuration => Mathf.Max(0.1f, _healEffectDuration);
        public AudioData UseAudioData => _useAudioData;
    }
}
