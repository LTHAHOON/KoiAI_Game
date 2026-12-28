using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.KoiCamera;

    [CreateAssetMenu(fileName = "new SwordData", menuName = "WeaponData/SwordData")]
    public class SwordData : WeaponData
    {
        [Header("Melee Combat")]
        [SerializeField, Min(0.5f)]
        [Tooltip("검 공격 사거리(월드 단위)입니다.")]
        private float _attackRange = 7.5f;
        [SerializeField, Range(15f, 360f)]
        [Tooltip("전방 공격 판정 각도(도)입니다.")]
        private float _attackArcAngle = 130f;
        [SerializeField, Min(0.5f)]
        [Tooltip("공격자 기준 수직 허용 높이 차입니다.")]
        private float _maxVerticalDistance = 6f;
        [SerializeField, Min(1f)]
        [Tooltip("콤보 2타 데미지 배율입니다.")]
        private float _comboDamageMultiplier = 1.35f;
        [SerializeField]
        [Tooltip("피격 대상 레이어 마스크입니다.")]
        private LayerMask _targetLayerMask = 1 << 7;

        [Header("Hit Windows (Normalized Time)")]
        [SerializeField, Range(0f, 1f)]
        private float _attack1HitStart = 0.45f;
        [SerializeField, Range(0f, 1f)]
        private float _attack1HitEnd = 0.68f;
        [SerializeField, Range(0f, 1f)]
        private float _attack2HitStart = 0.55f;
        [SerializeField, Range(0f, 1f)]
        private float _attack2HitEnd = 0.82f;

        [Header("Guard / Defense")]
        [SerializeField, Range(0f, 1f)]
        [Tooltip("방어(우클릭 홀드) 중 들어오는 피해 경감 비율입니다. (0.6 = 피해 60% 경감, 40% 피해 적용)")]
        private float _guardDamageReduction = 0.6f;

        [Header("Fallback Durations")]
        [SerializeField, Min(0.1f)]
        private float _attack1Duration = 1.267f;
        [SerializeField, Min(0.1f)]
        private float _attack2Duration = 1.867f;

        [Header("Hit Feedback")]
        [SerializeField]
        private CameraImpulseData _hitImpulseData;
        [SerializeField]
        private GameObject _hitVfxPrefab;
        [SerializeField, Min(0.1f)]
        private float _hitVfxScale = 1.6f;
        [SerializeField, Min(0.1f)]
        private float _hitVfxLifetime = 1.5f;

        public float AttackRange => _attackRange;
        public float AttackArcAngle => _attackArcAngle;
        public float MaxVerticalDistance => _maxVerticalDistance;
        public float ComboDamageMultiplier => _comboDamageMultiplier;
        public LayerMask TargetLayerMask => _targetLayerMask;
        public float Attack1HitStart => _attack1HitStart;
        public float Attack1HitEnd => _attack1HitEnd;
        public float Attack2HitStart => _attack2HitStart;
        public float Attack2HitEnd => _attack2HitEnd;
        public float Attack1Duration => _attack1Duration;
        public float Attack2Duration => _attack2Duration;
        public float GuardDamageReduction => Mathf.Clamp01(_guardDamageReduction);
        public float GuardDamageMultiplier => 1f - GuardDamageReduction;
        public CameraImpulseData HitImpulseData => _hitImpulseData;
        public GameObject HitVfxPrefab => _hitVfxPrefab;
        public float HitVfxScale => _hitVfxScale;
        public float HitVfxLifetime => _hitVfxLifetime;
    }
}
