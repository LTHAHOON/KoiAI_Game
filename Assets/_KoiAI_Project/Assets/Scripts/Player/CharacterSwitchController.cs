using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace KoiAI.Player
{
    using KoiAI.AI;
    using KoiAI.CustomPhysics;
    using KoiAI.Input;
    using KoiAI.Interact;
    using KoiAI.KoiCamera;
    using KoiAI.Nav;

    public class CharacterSwitchController : MonoBehaviour
    {
        [Serializable]
        private struct SwitchableCharacterRefs
        {
            [FormerlySerializedAs("Root")]
            [SerializeField]
            private GameObject _root;

            private PlayerController _playerController;
            private PlayerMovement _playerMovement;
            private PlayerRotation _playerRotation;
            private PlayerInteractor _playerInteractor;
            private PlayerEquipment _playerEquipment;
            private PlayerCameraStateController _cameraStateController;
            private ChipController _chipController;
            private GravityControl _gravityControl;
            private Rigidbody _rigidbody;
            private NavMeshObstacle _navMeshObstacle;
            private AudioListener _audioListener;
            private AIBrain _aiBrain;
            private NavMeshAgent _navMeshAgent;
            private NavigationController _navigationController;
            private AIWeaponAim _aiWeaponAim;
            private Health.Health _health;

            public readonly bool IsValid => _root != null;
            public readonly Transform Transform => _root ? _root.transform : null;
            public readonly bool IsDead => _health != null && _health.IsDead;

            public void CacheComponents()
            {
                if (!_root)
                {
                    return;
                }

                _root.TryGetComponent(out _playerController);
                _root.TryGetComponent(out _playerMovement);
                _root.TryGetComponent(out _playerRotation);
                _root.TryGetComponent(out _playerInteractor);
                _root.TryGetComponent(out _playerEquipment);
                _root.TryGetComponent(out _cameraStateController);
                _root.TryGetComponent(out _chipController);
                _root.TryGetComponent(out _gravityControl);
                _root.TryGetComponent(out _rigidbody);
                _root.TryGetComponent(out _navMeshObstacle);
                _root.TryGetComponent(out _audioListener);
                _root.TryGetComponent(out _aiBrain);
                _root.TryGetComponent(out _navMeshAgent);
                _root.TryGetComponent(out _navigationController);
                _root.TryGetComponent(out _aiWeaponAim);
                _root.TryGetComponent(out _health);
            }

            public readonly void ResetCameraState()
            {
                if (_cameraStateController)
                {
                    _cameraStateController.ResetState();
                }
            }

            public readonly void ApplyCameraSettings()
            {
                if (_playerController)
                {
                    _playerController.ApplyCinemachineSettings();
                }
            }

            public readonly void EnsureInitialized()
            {
                if (_playerController)
                {
                    _playerController.EnsureFeaturesInitialized();
                }
            }

            public readonly void RefreshWeaponInfo()
            {
                if (_playerEquipment)
                {
                    _playerEquipment.RefreshSelectedEquippedWeaponInfo();
                }
            }

            public readonly void SetPlayerControlEnabled(bool isEnabled)
            {
                if (isEnabled)
                {
                    if (_rigidbody)
                    {
                        _rigidbody.isKinematic = false;
                    }

                    if (_gravityControl)
                    {
                        _gravityControl.enabled = true;
                        _gravityControl.Init();
                    }

                    SetPlayerFeatureEnabled(true);
                    return;
                }

                SetPlayerFeatureEnabled(false);

                if (_gravityControl)
                {
                    _gravityControl.enabled = false;
                }

                if (_rigidbody)
                {
                    if (!_rigidbody.isKinematic)
                    {
                        _rigidbody.linearVelocity = Vector3.zero;
                    }
                    _rigidbody.isKinematic = true;
                }
            }

            public readonly void SetAIControlEnabled(bool isEnabled, Transform followTarget = null, AISystem aiSystem = null)
            {
                if (isEnabled)
                {
                    bool isRigidPhysics = _navigationController != null && _navigationController.IsRigidPhysics;
                    if (_rigidbody)
                    {
                        if (!_rigidbody.isKinematic)
                        {
                            _rigidbody.linearVelocity = Vector3.zero;
                        }
                        _rigidbody.isKinematic = !isRigidPhysics;
                    }

                    if (_navMeshAgent)
                    {
                        _navMeshAgent.enabled = true;
                    }

                    if (_navigationController)
                    {
                        _navigationController.EnsureOnNavMesh();
                        _navigationController.enabled = true;
                    }

                    if (_aiWeaponAim)
                    {
                        _aiWeaponAim.enabled = true;
                    }

                    if (_aiBrain)
                    {
                        _aiBrain.SetCompanionMode(true, followTarget);
                        _aiBrain.enabled = true;
                        aiSystem?.RegisterBrain(_aiBrain);
                    }
                    return;
                }

                if (_aiBrain)
                {
                    _aiBrain.enabled = false;
                }

                if (_aiWeaponAim)
                {
                    _aiWeaponAim.enabled = false;
                }

                if (_navigationController)
                {
                    _navigationController.StopMovement_Force();
                    _navigationController.enabled = false;
                }

                if (_navMeshAgent)
                {
                    _navMeshAgent.enabled = false;
                }
            }

            private readonly void SetPlayerFeatureEnabled(bool isEnabled)
            {
                if (_navMeshObstacle)
                {
                    _navMeshObstacle.enabled = isEnabled;
                }

                if (_audioListener)
                {
                    _audioListener.enabled = isEnabled;
                }

                if (_playerController)
                {
                    _playerController.enabled = isEnabled;
                }

                if (_playerMovement)
                {
                    _playerMovement.enabled = isEnabled;
                }

                if (_playerRotation)
                {
                    _playerRotation.enabled = isEnabled;
                }

                if (_playerInteractor)
                {
                    _playerInteractor.enabled = isEnabled;
                }

                if (_cameraStateController)
                {
                    _cameraStateController.enabled = isEnabled;
                }

                if (_chipController)
                {
                    _chipController.enabled = isEnabled;
                }
            }
        }

        [Header("전환 캐릭터 설정")]
        [SerializeField]
        private SwitchableCharacterRefs _koi;
        [SerializeField]
        private SwitchableCharacterRefs _roi;

        [Header("해금 및 씬 참조")]
        [SerializeField]
        private RoiRescueInteractable _roiRescueInteractable;
        [SerializeField]
        private CinemachineCamera _gameplayCamera;
        [SerializeField]
        private AimCameraPivot _aimCameraPivot;
        [SerializeField]
        private AISystem _aiSystem;

        private bool _isInputSubscribed;
        private bool _isControllingRoi;

        public event Action<Transform> OnCharacterSwitched;
        public Transform CurrentPlayerTransform => _isControllingRoi ? _roi.Transform : _koi.Transform;

        private void Awake()
        {
            _koi.CacheComponents();
            _roi.CacheComponents();

            if (!_koi.IsValid || !_roi.IsValid)
            {
                Debug.LogError("CharacterSwitchController에는 Koi와 Roi의 루트 오브젝트가 필요합니다.", this);
            }

            if (!_aiSystem)
            {
                Debug.LogError("CharacterSwitchController에 AISystem 참조가 연결되지 않았습니다.", this);
            }
        }

        private void Start()
        {
            // InputService가 OnEnable 시점보다 늦게 초기화될 수 있어 한 번 더 구독을 시도합니다.
            SubscribeInput();
            ApplyInitialState();
        }

        private void OnEnable()
        {
            SubscribeInput();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
        }

        #region Input

        private void SubscribeInput()
        {
            if (_isInputSubscribed || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.SwitchCharacter.performed += OnSwitchCharacterPerformed;
            _isInputSubscribed = true;
        }

        private void UnsubscribeInput()
        {
            if (!_isInputSubscribed || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.SwitchCharacter.performed -= OnSwitchCharacterPerformed;
            _isInputSubscribed = false;
        }

        private void OnSwitchCharacterPerformed(InputAction.CallbackContext context)
        {
            TrySwitchCharacter();
        }

        #endregion

        #region Character Switch

        private void ApplyInitialState()
        {
            _isControllingRoi = false;
            _koi.EnsureInitialized();
            _roi.EnsureInitialized();
            _koi.SetAIControlEnabled(false);
            _koi.SetPlayerControlEnabled(true);
            _roi.SetPlayerControlEnabled(false);
            _koi.RefreshWeaponInfo();
            _roi.RefreshWeaponInfo();
            UpdateCameraTargets(_koi);
        }

        public bool TrySwitchCharacter()
        {
            if (_roiRescueInteractable != null && !_roiRescueInteractable.IsRescued)
            {
                return false;
            }

            if (!_koi.IsValid || !_roi.IsValid)
            {
                return false;
            }

            bool nextIsRoi = !_isControllingRoi;
            SwitchableCharacterRefs nextPlayer = nextIsRoi ? _roi : _koi;
            SwitchableCharacterRefs nextCompanion = nextIsRoi ? _koi : _roi;

            if (nextPlayer.IsDead)
            {
                return false;
            }

            nextCompanion.ResetCameraState();
            nextCompanion.SetPlayerControlEnabled(false);
            nextPlayer.SetAIControlEnabled(false);

            nextPlayer.SetPlayerControlEnabled(true);
            nextCompanion.SetAIControlEnabled(true, nextPlayer.Transform, _aiSystem);

            _isControllingRoi = nextIsRoi;
            _koi.RefreshWeaponInfo();
            _roi.RefreshWeaponInfo();
            UpdateCameraTargets(nextPlayer);
            OnCharacterSwitched?.Invoke(nextPlayer.Transform);
            return true;
        }

        #endregion

        #region Camera

        private void UpdateCameraTargets(SwitchableCharacterRefs nextPlayer)
        {
            Transform target = nextPlayer.Transform;
            if (!target)
            {
                return;
            }

            nextPlayer.ApplyCameraSettings();

            if (_gameplayCamera)
            {
                CameraTarget camTarget = _gameplayCamera.Target;
                camTarget.TrackingTarget = target;
                _gameplayCamera.Target = camTarget;
                _gameplayCamera.Follow = target;
                _gameplayCamera.LookAt = target;
                _gameplayCamera.PreviousStateIsValid = false;
            }

            if (_aimCameraPivot)
            {
                _aimCameraPivot.SetPlayerTarget(target);
            }
        }

        #endregion
    }
}
