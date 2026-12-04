using KoiAI.Item;
using KoiAI.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace KoiAI.KoiCamera
{
    public enum PlayerCameraState
    {
        Gameplay,
        Aim
    }

    /// <summary>
    /// Selects the player camera by changing Cinemachine priority. Blend timing is configured on CinemachineBrain.
    /// </summary>
    public sealed class PlayerCameraStateController : MonoBehaviour
    {
        [SerializeField] 
        private PlayerController _playerController;
        [SerializeField] 
        private CinemachineCamera _gameplayCamera;
        [SerializeField] 
        private CinemachineCamera _aimCamera;
        [SerializeField] 
        private AimCameraPivot _aimCameraPivot;
        [SerializeField] 
        private int _gameplayPriority = 10;
        [SerializeField] 
        private int _aimPriority;

        private WeaponControllerBase _weaponController;
        private CinemachineOrbitalFollow _gameplayOrbitalFollow;
        private PlayerCameraState _currentState = PlayerCameraState.Gameplay;

        public PlayerCameraState CurrentState => _currentState;

        private void Awake()
        {
            if (_gameplayCamera)
            {
                _gameplayOrbitalFollow = _gameplayCamera.GetComponent<CinemachineOrbitalFollow>();
            }
        }

        private void OnEnable()
        {
            if (_playerController)
            {
                _playerController.WeaponControllerChanged += OnWeaponControllerChanged;
                OnWeaponControllerChanged(_playerController.CurrentWeaponController);
            }

            ResetState();
        }

        private void OnDisable()
        {
            UnsubscribeWeaponController();
            if (_playerController)
            {
                _playerController.WeaponControllerChanged -= OnWeaponControllerChanged;
            }
        }

        public void ChangeState(PlayerCameraState state)
        {
            if (_currentState == state)
            {
                return;
            }

            _currentState = state;
            ApplyState(state);
        }

        public void ResetState()
        {
            _aimCameraPivot?.ResetPitchLimits();
            _currentState = PlayerCameraState.Gameplay;
            ApplyState(_currentState);
        }

        private void ApplyState(PlayerCameraState state)
        {
            if (_gameplayCamera)
            {
                _gameplayCamera.Priority = state == PlayerCameraState.Gameplay
                    ? _gameplayPriority
                    : _aimPriority;
            }

            if (_aimCamera)
            {
                _aimCamera.Priority = state == PlayerCameraState.Aim
                    ? _gameplayPriority
                    : _aimPriority;
            }
        }

        private void OnWeaponControllerChanged(WeaponControllerBase weaponController)
        {
            UnsubscribeWeaponController();
            _weaponController = weaponController;
            if (!_weaponController)
            {
                ResetState();
                return;
            }

            _weaponController.AimStateChanged += OnAimStateChanged;
            OnAimStateChanged(_weaponController.IsAiming());
        }

        private void UnsubscribeWeaponController()
        {
            if (_weaponController)
            {
                _weaponController.AimStateChanged -= OnAimStateChanged;
                _weaponController = null;
            }
        }

        private void OnAimStateChanged(bool isAiming)
        {
            if (isAiming)
            {
                WeaponData weaponData = _weaponController.GetWeaponData();
                if (_aimCameraPivot)
                {
                    if (weaponData && weaponData.OverrideAimCameraPitch)
                    {
                        _aimCameraPivot.SetPitchLimits(weaponData.AimCameraMinPitch, weaponData.AimCameraMaxPitch);
                    }
                    else
                    {
                        _aimCameraPivot.ResetPitchLimits();
                    }
                }
                _aimCameraPivot?.AlignToCameraForward(UnityEngine.Camera.main ? UnityEngine.Camera.main.transform : null);
                _aimCameraPivot?.SetLookSensitivity(_weaponController is CannonController
                    ? GetCannonAimSensitivity()
                    : GetGunAimSensitivity());
            }
            else
            {
                _aimCameraPivot?.ResetPitchLimits();
                if (_gameplayOrbitalFollow && UnityEngine.Camera.main)
                {
                    Transform activeCameraTransform = UnityEngine.Camera.main.transform;
                    _gameplayOrbitalFollow.ForceCameraPosition(activeCameraTransform.position, activeCameraTransform.rotation);
                }
            }

            ChangeState(isAiming ? PlayerCameraState.Aim : PlayerCameraState.Gameplay);
        }

        private float GetGunAimSensitivity()
        {
            return _weaponController is GunController gunController ? gunController.AimSensitivity : 15f;
        }

        private float GetCannonAimSensitivity()
        {
            return _weaponController is CannonController cannonController ? cannonController.AimSensitivity : 15f;
        }
    }
}
