using UnityEngine;

namespace KoiAI.KoiCamera
{
    using KoiAI.Health;

    public class PlayerDamageImpulse : MonoBehaviour
    {
        [SerializeField]
        private Health _health;
        [SerializeField]
        private CameraImpulseData _damageImpulseData;
        [SerializeField, Min(0f)]
        private float _minDamageThreshold = 0f;
        [SerializeField]
        private bool _scaleWithDamage;
        [SerializeField, Min(0.01f)]
        private float _referenceDamage = 10f;

        private void Reset()
        {
            _health = GetComponent<Health>();
        }

        private void Awake()
        {
            if (!_health)
            {
                _health = GetComponent<Health>();
            }
            if (!_health)
            {
                Debug.LogError($"{nameof(PlayerDamageImpulse)} requires a {nameof(Health)} reference.", this);
            }
        }

        private void OnEnable()
        {
            if (_health)
            {
                _health.OnDamaged += OnPlayerDamaged;
            }
        }

        private void OnDisable()
        {
            if (_health)
            {
                _health.OnDamaged -= OnPlayerDamaged;
            }
        }

        private void OnPlayerDamaged(float damage, CameraImpulseData overrideImpulseData)
        {
            CameraImpulseData impulseData = overrideImpulseData ? overrideImpulseData : _damageImpulseData;
            if (!impulseData || damage <= _minDamageThreshold)
            {
                return;
            }

            if (_scaleWithDamage)
            {
                float scale = Mathf.Clamp(damage / _referenceDamage, 0.25f, 3f);
                impulseData.PlayImpulse(transform.position, Vector3.down * scale);
                return;
            }

            impulseData.PlayImpulse(transform.position);
        }
    }
}
