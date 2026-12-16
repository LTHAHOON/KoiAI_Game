using KoiAI.Input;
using KoiAI.Utilities;
using KoiAI.CustomPhysics;
using NaughtyAttributes;
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Player
{
    [Serializable]
    public class PlayerRotationExtensionData : PlayerFeatureExtensionData
    {
        #region 보정값 및 추가 회전 데이터

        [SerializeField]
        private float _lookSpeedMod;
        [SerializeField]
        private float _surfaceCheckDistanceMod;
        [SerializeField]
        private LayerMask _surfaceLayerMask;

        #endregion
        public float LookSpeedMod => _lookSpeedMod;
        public float SurfaceCheckDistanceMod => _surfaceCheckDistanceMod;
        public LayerMask SurfaceLayerMask => _surfaceLayerMask;
    }
    
    [Serializable]
    public class PlayerRotationValueData : PlayerFeatureValueData
    {
        #region 회전 데이터

        [SerializeField]
        private float _lookSpeed = 10f;
        [SerializeField]
        private float _surfaceCheckDistance = 3f;

        #endregion
        public float LookSpeed => _lookSpeed;
        public float SurfaceCheckDistance => _surfaceCheckDistance;
    }
    
    public class PlayerRotation : PlayerFeature
    {
        [ReadOnly]
        [SerializeField]
        private PlayerRotationValueData _valueData;
        [ReadOnly]
        [SerializeField]
        private PlayerRotationExtensionData _extensionValueData;
    
        public override PlayerFeatureProperty FeatureProperty => PlayerFeatureProperty.Rotation;
        private SurfaceAngleFinder _surfaceAngleFinder;
        private PlayerMovement _playerMovement;
        private GravityControl _gravityControl;
        private UnityEngine.Camera _camera;
        private Vector2 _input = Vector2.zero;
        private Vector3 _targetAngle = Vector3.zero;
        private bool _isDestroyed;
    
        public override void Init(PlayerFeatureValueData playerFeatureValueData = null, 
            PlayerFeatureExtensionData playerFeatureExtensionData = null)
        {
            if (playerFeatureValueData is not PlayerRotationValueData valueData ||
                playerFeatureExtensionData is not PlayerRotationExtensionData extensionValueData)
            {
                return;
            }

            _valueData = valueData;
            _extensionValueData = extensionValueData;
            _camera = UnityEngine.Camera.main;
            _surfaceAngleFinder = new(_valueData.SurfaceCheckDistance + _extensionValueData.SurfaceCheckDistanceMod);
            TryGetComponent(out _playerMovement);
            TryGetComponent(out _gravityControl);
            if (InputService.PlayerIA != null)
            {
                DisConnectPlayerIA();
                InputService.PlayerIA.Player.Move.started += OnRotation;
                InputService.PlayerIA.Player.Move.performed += OnRotation;
                InputService.PlayerIA.Player.Move.canceled += OnRotation;
            }
        }

        private void OnDestroy()
        {
            _isDestroyed = true;
            DisConnectPlayerIA();
        }
    
        private void OnEnable()
        {
            _targetAngle = transform.localEulerAngles;
        }

        private void OnDisable()
        {
            _input = Vector2.zero;
            _targetAngle = transform.localEulerAngles;
        }

        public override void UpdateFeature()
        {
            if (!IsValid() || (_playerMovement != null && _playerMovement.ShouldLockInAir))
            {
                return;
            }

            if (_gravityControl != null && _gravityControl.TryGetGroundNormal(out Vector3 normal, _extensionValueData.SurfaceLayerMask))
            {
                Vector3 localNormal = transform.InverseTransformDirection(normal);
                _targetAngle = Quaternion.FromToRotation(Vector3.up, localNormal).eulerAngles;
            }
            else
            {
                _surfaceAngleFinder.TryGetLocalSurfaceAngle(out _targetAngle, transform, _extensionValueData.SurfaceLayerMask);
            }
            _targetAngle.y = GetAngleWithAtan(_input);
        }

        public void FixedUpdate()
        {
            if (!isActiveAndEnabled || (Owner != null && Owner.IsCutScenePlaying))
            {
                return;
            }
            if (_playerMovement != null && _playerMovement.ShouldLockInAir)
            {
                return;
            }
            if (!IsValid())
            {
                Vector3 currentEuler = transform.localEulerAngles;
                if (Mathf.Abs(Mathf.DeltaAngle(currentEuler.x, 0f)) > 0.01f ||
                    Mathf.Abs(Mathf.DeltaAngle(currentEuler.z, 0f)) > 0.01f)
                {
                    Vector3 flatForward = Vector3.ProjectOnPlane(transform.localRotation * Vector3.forward, Vector3.up);
                    if (flatForward.sqrMagnitude > 0.0001f)
                    {
                        Quaternion upright = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
                        transform.localRotation = Quaternion.Slerp(transform.localRotation, upright, Time.deltaTime * (_valueData.LookSpeed + _extensionValueData.LookSpeedMod));
                    }
                }
                return;
            }
            Quaternion localQuat = Quaternion.Euler(_targetAngle.x, _targetAngle.y, _targetAngle.z);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, localQuat, Time.deltaTime * (_valueData.LookSpeed + _extensionValueData.LookSpeedMod));
        }

        private float GetAngleWithAtan(Vector2 input)
        {
            Vector3 cameraRight = Vector3.ProjectOnPlane(_camera.transform.right, Vector3.up).normalized;
            Vector3 cameraForward = Vector3.ProjectOnPlane(_camera.transform.forward, Vector3.up).normalized;
            Vector3 xDir = cameraRight * input.x;
            Vector3 zDir = cameraForward * input.y;
            Vector3 dir = (xDir + zDir).normalized;
            dir.y = 0f;
            if (transform.parent != null)
            {
                dir = transform.parent.InverseTransformDirection(dir);
            }
            float angle = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            return angle;
        }
        private float GetAngleWithDot(Vector2 input)
        {
            #region 내적을 이용하여 카메라 중심으로 Y 회전값 구하기
            Vector3 xDir = _camera.transform.right * input.x;
            Vector3 zDir = _camera.transform.forward * input.y;
            Vector3 dir = (xDir + zDir).normalized;
            dir.y = 0f;

            float dot = Vector3.Dot(transform.forward, dir);
            float angle = Mathf.Acos(dot) * Mathf.Rad2Deg;
            float crossY = Vector3.Cross(transform.forward, dir).y;
            //0~180도를 -180~180도로 확장
            if(crossY < 0f)
                angle = -angle;
        
            return angle + transform.localEulerAngles.y;
            #endregion
        }

        public void OnRotation(InputAction.CallbackContext context)
        {
            if (_isDestroyed || !this || !isActiveAndEnabled)
            {
                return;
            }
            if (context.started)
                return;
            if (context.performed)
            {
                SetInput(context.ReadValue<Vector2>());
            }
            if(context.canceled)
            {
                SetInput(Vector2.zero);
            }
        }

        public void SetInput(Vector2 input)
        {
            _input = input;
        }

        public void ConnectPlayerIA()
        {
            if (_isDestroyed || !this || InputService.PlayerIA == null)
            {
                return;
            }

            DisConnectPlayerIA();

            // Aim can be canceled while the Player action map is being disabled.
            InputAction move = InputService.PlayerIA.Player.Move;
            SetInput(move.ReadValue<Vector2>());
            move.started += OnRotation;
            move.performed += OnRotation;
            move.canceled += OnRotation;
        }

        public void DisConnectPlayerIA()
        {
            if (InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Move.started -= OnRotation;
            InputService.PlayerIA.Player.Move.performed -= OnRotation;
            InputService.PlayerIA.Player.Move.canceled -= OnRotation;
        }
        private bool IsValid() => _input != Vector2.zero && _camera && _surfaceAngleFinder != null && _valueData != null && _extensionValueData != null;
    }
}
