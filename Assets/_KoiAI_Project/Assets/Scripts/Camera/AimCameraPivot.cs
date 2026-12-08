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
        private float _activeMinPitch;
        private float _activeMaxPitch;
        private Vector2 _targetRecoil;
        private Vector2 _currentRecoil;
        private float _recoilSnappiness = 18f;
        private float _recoilRecoverySpeed = 8f;
        private float _maxRecoilPitch = 15f;

        private void Awake()
        {
            ResetPitchLimits();
        }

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
            ResetRecoil();
        }

        private void Update()
        {
            if (_targetRecoil.sqrMagnitude > 0.00001f || _currentRecoil.sqrMagnitude > 0.00001f)
            {
                _targetRecoil = Vector2.MoveTowards(_targetRecoil, Vector2.zero, _recoilRecoverySpeed * Time.deltaTime);
                float blend = 1f - Mathf.Exp(-_recoilSnappiness * Time.deltaTime);
                _currentRecoil = Vector2.Lerp(_currentRecoil, _targetRecoil, blend);
            }
            else
            {
                _targetRecoil = Vector2.zero;
                _currentRecoil = Vector2.zero;
            }

            UpdateAimPivot();
        }

        public void SetPlayerTarget(Transform player)
        {
            _player = player;
        }

        private void UpdateAimPivot()
        {
            float finalPitch = Mathf.Clamp(_pitch + _currentRecoil.x, _activeMinPitch, _activeMaxPitch);
            float finalYaw = _yaw + _currentRecoil.y;
            _aimCameraPivot.SetPositionAndRotation(_player.position + Vector3.up * _pivotHeight, Quaternion.Euler(finalPitch, finalYaw, 0f));
        }

        public void AddRecoil(float verticalAngle, float horizontalAngleRange, float snappiness, float recoverySpeed, float maxVerticalRecoil)
        {
            _recoilSnappiness = Mathf.Max(0.01f, snappiness);
            _recoilRecoverySpeed = Mathf.Max(0f, recoverySpeed);
            _maxRecoilPitch = Mathf.Max(0f, maxVerticalRecoil);

            _targetRecoil.x = Mathf.Clamp(_targetRecoil.x - Mathf.Abs(verticalAngle), -_maxRecoilPitch, 0f);
            if (horizontalAngleRange > 0f)
            {
                _targetRecoil.y += Random.Range(-horizontalAngleRange, horizontalAngleRange);
            }
        }

        public void ResetRecoil()
        {
            _targetRecoil = Vector2.zero;
            _currentRecoil = Vector2.zero;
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

            ResetRecoil();
            _yaw = Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg;
            _pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg, _activeMinPitch, _activeMaxPitch);
            UpdateAimPivot();
        }

        public void SetPitchLimits(float minPitch, float maxPitch)
        {
            if (minPitch > maxPitch)
            {
                Debug.LogError("Aim camera minimum pitch cannot exceed maximum pitch.", this);
                ResetPitchLimits();
                return;
            }

            _activeMinPitch = minPitch;
            _activeMaxPitch = maxPitch;
            _pitch = Mathf.Clamp(_pitch, _activeMinPitch, _activeMaxPitch);
            UpdateAimPivot();
        }

        public void ResetPitchLimits()
        {
            _activeMinPitch = _minPitch;
            _activeMaxPitch = _maxPitch;
            _pitch = Mathf.Clamp(_pitch, _activeMinPitch, _activeMaxPitch);
            ResetRecoil();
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
            _pitch = Mathf.Clamp(_pitch - lookInput.y * inputScale, _activeMinPitch, _activeMaxPitch);
            UpdateAimPivot();
        }
    }
}
