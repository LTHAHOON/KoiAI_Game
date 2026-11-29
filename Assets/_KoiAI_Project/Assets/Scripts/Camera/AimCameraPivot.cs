using KoiAI.Input;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.KoiCamera
{
    public class AimCameraPivot : MonoBehaviour
    {
        [SerializeField] 
        private Transform _player;
        [SerializeField] 
        private Transform _aimCameraPivot;

        [SerializeField] 
        private float _pivotHeight = 2f;

        [SerializeField]
        private float _lookSensitivityRatio;

        private float _lookSensitivity;

        [SerializeField]
        private float _minPitch = -35f;

        [SerializeField]
        private float _maxPitch = 60f;

        private float _yaw;
        private float _pitch;

        private void Start()
        {
            if (InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Look.performed += OnLook;
            UpdateAimPivot();
        }

        private void OnDisable()
        {
            if (InputService.PlayerIA != null)
            {
                InputService.PlayerIA.Player.Look.performed -= OnLook;
            }
        }

        private void Update()
        {
            UpdateAimPivot();
        }

        private void UpdateAimPivot()
        {
            _aimCameraPivot.SetPositionAndRotation(_player.position + Vector3.up * _pivotHeight, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        public void AlignToCameraForward(Transform cameraTransform)
        {
            if (!cameraTransform)
            {
                return;
            }

            Vector3 forward = cameraTransform.forward;
            Vector3 flatForward = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flatForward.sqrMagnitude <= Mathf.Epsilon)
            {
                return;
            }

            _yaw = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
            _pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg, _minPitch, _maxPitch);
            UpdateAimPivot();
        }

        public void SetLookSensitivity(float sensitivity)
        {
            _lookSensitivity = Mathf.Max(0f, sensitivity * _lookSensitivityRatio);
        }

        private void OnLook(InputAction.CallbackContext context)
        {
            Vector2 lookInput = context.ReadValue<Vector2>();
            bool isPointerInput = context.control != null && context.control.device is Pointer;
            float inputScale = isPointerInput ? _lookSensitivity : _lookSensitivity * Time.deltaTime;

            _yaw += lookInput.x * inputScale;
            _pitch = Mathf.Clamp(_pitch - lookInput.y * inputScale, _minPitch, _maxPitch);
            UpdateAimPivot();
        }
    }
}
