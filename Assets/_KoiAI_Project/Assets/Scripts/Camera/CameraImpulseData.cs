using Unity.Cinemachine;
using UnityEngine;

namespace KoiAI.KoiCamera
{
    [CreateAssetMenu(fileName = "new CameraImpulseData", menuName = "KoiAI/Camera/CameraImpulseData")]
    public class CameraImpulseData : ScriptableObject
    {
        [SerializeField]
        private CinemachineImpulseDefinition _impulseDefinition = new()
        {
            ImpulseChannel = 1,
            ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Recoil,
            ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Dissipating,
            ImpulseDuration = 0.2f,
            DissipationDistance = 40f,
            DissipationRate = 0.25f,
            AmplitudeGain = 1f,
            FrequencyGain = 1f
        };

        [SerializeField]
        private Vector3 _defaultVelocity = new(0f, -1f, 0f);
        [SerializeField, Min(0f)]
        private float _force = 1f;
        [SerializeField]
        private bool _useCallerDirection = true;

        private void OnValidate()
        {
            _impulseDefinition?.OnValidate();
        }

        public void PlayImpulse(Vector3 position)
        {
            PlayImpulse(position, _defaultVelocity);
        }

        public void PlayImpulse(Vector3 position, Vector3 direction)
        {
            if (_impulseDefinition == null || _force <= 0f)
            {
                return;
            }

            Vector3 velocityDir = _useCallerDirection && direction.sqrMagnitude > 0.0001f
                ? direction.normalized
                : (_defaultVelocity.sqrMagnitude > 0.0001f ? _defaultVelocity.normalized : Vector3.down);

            _impulseDefinition.CreateEvent(position, velocityDir * _force);
        }
    }
}
