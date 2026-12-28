using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace KoiAI.Player
{
    using Cysharp.Threading.Tasks;
    using KoiAI.AI;
    using KoiAI.Core;
    using KoiAI.CustomPhysics;
    using KoiAI.Input;
    using KoiAI.Interact;
    using KoiAI.KoiCamera;
    using KoiAI.Nav;

    public class CharacterSwitchController : MonoBehaviour
    {
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        private static readonly int RoiDyingHash = Animator.StringToHash("Base Layer.Dying");
        private Transform _roiDeathVisual;
        private Vector3 _roiDeathVisualPosition;
        private int _roiDeathPresentation;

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
            private Collider _collider;
            private Animator _animator;

            public readonly bool IsValid => _root != null;
            public readonly Transform Transform => _root ? _root.transform : null;
            public readonly Health.Health Health => _health;
            public readonly bool IsDead => _health != null && _health.IsDead;
            public readonly bool IsGrounded => !_gravityControl || _gravityControl.IsGrounded;
            public readonly bool IsPlayerControlEnabled => _playerController != null && _playerController.enabled;
            public readonly bool IsAIControlEnabled => _aiBrain != null && _aiBrain.enabled;
            public readonly PlayerController PlayerController => _playerController;
            public readonly KoiAI.Item.WeaponControllerBase AIWeapon => _aiWeaponAim ? _aiWeaponAim.Weapon : null;
            public readonly Animator Animator => _animator;
            public readonly LayerMask GroundLayerMask => _gravityControl ? _gravityControl.GroundLayerMask : default;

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
                if (!_audioListener)
                {
                    _audioListener = _root.AddComponent<AudioListener>();
                }
                _root.TryGetComponent(out _aiBrain);
                _root.TryGetComponent(out _navMeshAgent);
                _root.TryGetComponent(out _navigationController);
                _root.TryGetComponent(out _aiWeaponAim);
                _root.TryGetComponent(out _health);
                _root.TryGetComponent(out _collider);
                if (!_root.TryGetComponent(out _animator))
                {
                    _animator = _root.GetComponentInChildren<Animator>();
                }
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

            public readonly Transform AIWeaponAttachPoint => _aiWeaponAim && _aiWeaponAim.Weapon ? _aiWeaponAim.Weapon.transform.parent : null;

            public readonly void RefreshWeaponInfo()
            {
                if (_playerEquipment)
                {
                    _playerEquipment.RefreshSelectedEquippedWeaponInfo();
                }
            }

            public readonly bool RegisterCompanionWeapon(PlayerController companion, KoiAI.Item.WeaponControllerBase weapon, Transform attachPoint = null)
            {
                if (!_playerEquipment)
                {
                    Debug.LogError("캐릭터 전환에 필요한 PlayerEquipment가 없습니다.", _root);
                    return false;
                }
                return _playerEquipment.RegisterCompanionWeapon(companion, weapon, attachPoint);
            }

            public readonly void SetActiveCharacter(PlayerController activePlayer)
            {
                if (_playerEquipment)
                    _playerEquipment.SetActiveCharacter(activePlayer);
            }

            public readonly void CancelCurrentWeaponAim()
            {
                if (_playerEquipment)
                {
                    _playerEquipment.CancelCurrentWeaponAim();
                }
            }

            public readonly void RefreshCompanionWeaponTexts()
            {
                if (_playerEquipment)
                {
                    _playerEquipment.RefreshCompanionWeaponTexts();
                }
            }

            public readonly void ApplyDeadState(bool isRoi, bool keepAudioListener)
            {
                if (_playerController && _playerController.CurrentWeaponController is KoiAI.Item.SwordController activeSword)
                {
                    activeSword.CancelActiveAttack(exitAnimatorState: true);
                }
                ResetCameraState();
                SetAIControlEnabled(false);
                SetPlayerControlEnabled(false);
                if (!keepAudioListener)
                {
                    SetAudioListenerEnabled(false);
                }

                if (_collider)
                {
                    _collider.enabled = false;
                }

                if (!isRoi && _playerController && _playerController.CurrentPlayerSkin)
                {
                    _playerController.CurrentPlayerSkin.PlayDeathSeparation(_animator, GroundLayerMask);
                }
                else if (_animator && HasBoolParameter(_animator, IsDeadHash))
                {
                    _animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                    _animator.SetBool(IsDeadHash, true);
                    if (_animator.HasState(0, RoiDyingHash))
                        _animator.CrossFadeInFixedTime(RoiDyingHash, 0.12f, 0, 0f);
                }
            }

            public readonly Action CaptureBossItems() => _playerEquipment.CaptureBossItems();
            public readonly void EndBossItemTracking() => _playerEquipment.EndBossItemTracking();

            public readonly int LayerBit => _collider ? 1 << _collider.gameObject.layer : 0;

            public readonly void ResetForBoss(Transform spawn, Vector3 offset, bool retry)
            {
                if (retry)
                {
                    _health.RestoreFullHealth();
                    if (_playerController && _playerController.CurrentPlayerSkin)
                        _playerController.CurrentPlayerSkin.RestoreDeathSeparation();
                    if (_collider)
                        _collider.enabled = true;
                }

                Vector3 position = spawn.TransformPoint(offset);
                if (_collider is CapsuleCollider capsule)
                {
                    float bottom = capsule.height * 0.5f - capsule.center.y;
                    position.y += bottom * Mathf.Abs(capsule.transform.lossyScale.y);
                }
                _root.transform.SetPositionAndRotation(position, spawn.rotation);
                if (_rigidbody)
                {
                    _rigidbody.position = position;
                    _rigidbody.rotation = spawn.rotation;
                }
                if (retry && _animator && HasBoolParameter(_animator, IsDeadHash))
                {
                    _animator.updateMode = AnimatorUpdateMode.Normal;
                    _animator.Rebind();
                    _animator.Update(0f);
                }
            }

            private static bool HasBoolParameter(Animator animator, int parameterHash)
            {
                if (!animator || !animator.runtimeAnimatorController)
                {
                    return false;
                }

                AnimatorControllerParameter[] parameters = animator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == parameterHash &&
                        parameters[i].type == AnimatorControllerParameterType.Bool)
                    {
                        return true;
                    }
                }

                return false;
            }

            public readonly void ConfigureRunningJump()
            {
                if (_playerMovement)
                {
                    _playerMovement.ConfigureRunningJump("UpperBody Layer", "Jump_Upper");
                    _playerMovement.SetImmediateStopOnRelease(true);
                }
            }

            public readonly void MatchCompanionFollowSpeedToPlayer()
            {
                if (_aiBrain && _playerMovement)
                {
                    _aiBrain.SetCompanionFollowMovement(_playerMovement);
                }
            }

            public readonly void SetAIWeaponActive(bool isActive)
            {
                KoiAI.Item.WeaponControllerBase aiWeapon = AIWeapon;
                if (!aiWeapon)
                {
                    return;
                }

                if (!isActive && aiWeapon.IsAiming())
                {
                    aiWeapon.EndAiming();
                }

                if (aiWeapon.gameObject.activeSelf != isActive)
                {
                    aiWeapon.gameObject.SetActive(isActive);
                }
            }

            public readonly void SetLeaderSharedTarget(Transform target)
            {
                if (_aiBrain)
                {
                    _aiBrain.SetLeaderSharedTarget(target);
                }
            }

            public readonly void ClearLeaderSharedTargetIfMatches(Transform target)
            {
                if (_aiBrain)
                {
                    _aiBrain.ClearLeaderSharedTargetIfMatches(target);
                }
            }

            public readonly void SetAudioListenerEnabled(bool isEnabled)
            {
                if (_audioListener)
                {
                    _audioListener.enabled = isEnabled;
                }
            }

            public readonly void SetPlayerControlEnabled(bool isEnabled, bool keepGravity = false)
            {
                if (isEnabled)
                {
                    if (_rigidbody)
                    {
                        _rigidbody.isKinematic = false;
                    }

                    if (_gravityControl)
                    {
                        bool wasEnabled = _gravityControl.enabled;
                        _gravityControl.enabled = true;
                        if (!wasEnabled)
                        {
                            _gravityControl.Init();
                        }
                    }

                    SetPlayerFeatureEnabled(true);
                    return;
                }

                SetPlayerFeatureEnabled(false);

                if (keepGravity)
                {
                    return;
                }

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

            public readonly void EnableGravityForLanding()
            {
                SetPlayerFeatureEnabled(false);
                if (_rigidbody)
                {
                    _rigidbody.isKinematic = false;
                }

                if (_gravityControl)
                {
                    bool wasEnabled = _gravityControl.enabled;
                    _gravityControl.enabled = true;
                    if (!wasEnabled)
                    {
                        _gravityControl.Init();
                    }
                }
            }

            public readonly bool PrepareCompanionNavigation()
            {
                if (!_navMeshAgent || !_navigationController)
                {
                    Debug.LogError("전환 캐릭터에 NavMeshAgent 또는 NavigationController가 없습니다.", _root);
                    return false;
                }

                _navigationController.EnsureInitialized();
                NavMeshQueryFilter filter = new()
                {
                    agentTypeID = _navMeshAgent.agentTypeID,
                    areaMask = _navMeshAgent.areaMask
                };
                if (!NavMesh.SamplePosition(_root.transform.position, out NavMeshHit hit, 5f, filter))
                {
                    Debug.LogError("전환 캐릭터 근처에서 NavMesh를 찾을 수 없습니다.", _root);
                    return false;
                }

                _navMeshAgent.baseOffset = _root.transform.position.y - hit.position.y;
                return true;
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
                        _navigationController.SetCompanionPhysics(true);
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
                    _navigationController.SetCompanionPhysics(false);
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
        [SerializeField]
        private KoiAI.Item.WeaponControllerBase _roiExclusiveWeapon;

        [Header("해금 및 씬 참조")]
        [SerializeField]
        private RoiRescueInteractable _roiRescueInteractable;
        [SerializeField]
        private CinemachineCamera _gameplayCamera;
        [SerializeField]
        private AimCameraPivot _aimCameraPivot;
        [SerializeField]
        private AISystem _aiSystem;
        [SerializeField, Min(0f)]
        private float _cameraSwitchDuration = 0.5f;

        private bool _isInputSubscribed;
        private bool _isDeathSubscribed;
        private bool _isControllingRoi;
        private bool _isRoiAvailable;
        private bool _hasNotifiedAllDead;
        private bool _isGameOverControlStopped;
        private bool _savedKoiPlayerControl;
        private bool _savedKoiAIControl;
        private bool _savedKoiPendingCompanion;
        private bool _savedRoiPlayerControl;
        private bool _savedRoiAIControl;
        private bool _savedRoiPendingCompanion;
        private bool _pendingCompanionIsRoi;
        private Coroutine _pendingCompanionActivation;
        private Coroutine _cameraSwitchCoroutine;
        private Transform _cameraSwitchTarget;
        private uint _latestLeaderAttackSequence;
        private Transform _latestLeaderSharedTarget;
        private uint _latestLeaderIntentSequence;

        public event Action<Transform> OnCharacterSwitched;
        public event Action<Transform, Transform> OnCharacterDied;
        public event Action OnAllPlayersDead;
        public bool IsAllPlayersDead => _hasNotifiedAllDead;
        internal bool IsRoiAvailable => _isRoiAvailable;
        public Transform CurrentPlayerTransform => _isControllingRoi ? _roi.Transform : _koi.Transform;
        public Transform LivingPlayerTransform
        {
            get
            {
                SwitchableCharacterRefs active = _isControllingRoi ? _roi : _koi;
                if (active.IsValid && !active.IsDead && (!_isControllingRoi || _isRoiAvailable))
                {
                    return active.Transform;
                }

                SwitchableCharacterRefs other = _isControllingRoi ? _koi : _roi;
                if (other.IsValid && !other.IsDead && (_isControllingRoi || _isRoiAvailable))
                {
                    return other.Transform;
                }

                return null;
            }
        }
        private bool _bossCheckpointControlsRoi;

        internal bool IsLivingPlayerInControl(Transform player)
        {
            SwitchableCharacterRefs active = _isControllingRoi ? _roi : _koi;
            return !_isGameOverControlStopped && player && active.Transform == player &&
                !active.IsDead && active.IsPlayerControlEnabled;
        }

        internal void SetCompanionBoss(FinalBossCombat boss)
        {
            if (_koi.Transform && _koi.Transform.TryGetComponent(out AIBrain koiBrain))
                koiBrain.SetCompanionBoss(boss);
            if (_roi.Transform && _roi.Transform.TryGetComponent(out AIBrain roiBrain))
                roiBrain.SetCompanionBoss(boss);
        }

        internal int BossTargetLayers => _koi.LayerBit | _roi.LayerBit;

        internal bool TryGetBossTarget(Health.Health health, out bool isRoi)
        {
            isRoi = _isRoiAvailable && health == _roi.Health;
            return isRoi || health == _koi.Health;
        }

        internal Action CaptureBossItems()
        {
            _bossCheckpointControlsRoi = _isControllingRoi;
            return _koi.CaptureBossItems();
        }

        internal void EndBossItemTracking() => _koi.EndBossItemTracking();

        internal void ResetBossParty(Transform spawn, bool retry)
        {
            if (!retry)
            {
                bool placeRoiFirst = _isControllingRoi ? !_roi.IsDead : _koi.IsDead;
                if (!_koi.IsDead)
                    _koi.ResetForBoss(spawn, placeRoiFirst ? Vector3.right * 1.5f : Vector3.zero, false);
                if (!_roi.IsDead)
                    _roi.ResetForBoss(spawn, placeRoiFirst ? Vector3.zero : Vector3.right * 1.5f, false);
                return;
            }

            ResetRoiDeathGrounding();
            _hasNotifiedAllDead = false;
            _isControllingRoi = _bossCheckpointControlsRoi;
            ClearLatestLeaderSharedTarget();
            _koi.ResetForBoss(spawn, _isControllingRoi ? Vector3.right * 1.5f : Vector3.zero, retry);
            _roi.ResetForBoss(spawn, _isControllingRoi ? Vector3.zero : Vector3.right * 1.5f, retry);
            _savedKoiPlayerControl = !_isControllingRoi;
            _savedRoiPlayerControl = _isControllingRoi;
            _savedKoiAIControl = _isControllingRoi;
            _savedRoiAIControl = !_isControllingRoi;
            _savedKoiPendingCompanion = _savedRoiPendingCompanion = false;
            _koi.SetAudioListenerEnabled(!_isControllingRoi);
            _roi.SetAudioListenerEnabled(_isControllingRoi);
            SwitchableCharacterRefs active = _isControllingRoi ? _roi : _koi;
            _koi.SetActiveCharacter(active.PlayerController);
            SyncRoiAIWeaponVisibility();
            UpdateCameraTargets(active);
            OnCharacterSwitched?.Invoke(active.Transform);
        }

        internal void ReviveCompanionAfterBossVictory(Transform partySpawn)
        {
            if (!_isRoiAvailable || !_koi.IsValid || !_roi.IsValid || _koi.IsDead == _roi.IsDead)
                return;

            bool reviveRoi = _roi.IsDead;
            SwitchableCharacterRefs companion = reviveRoi ? _roi : _koi;
            SwitchableCharacterRefs survivor = reviveRoi ? _koi : _roi;
            if (reviveRoi)
                ResetRoiDeathGrounding();

            // Leave room for both capsules when the survivor is standing at the checkpoint.
            Vector3 fromSpawn = Vector3.ProjectOnPlane(survivor.Transform.position - partySpawn.position, Vector3.up);
            Vector3 offset = Vector3.zero;
            if (fromSpawn.sqrMagnitude < 9f)
                offset = Vector3.Dot(fromSpawn, partySpawn.right) > 0f ? Vector3.left * 3f : Vector3.right * 3f;
            companion.ResetForBoss(partySpawn, offset, retry: true);
            companion.SetAudioListenerEnabled(false);
            SyncRoiAIWeaponVisibility();
            ActivateCompanion(companion, survivor.Transform);
            _koi.RefreshCompanionWeaponTexts();
        }

        internal void FrameBossFight(Transform boss)
        {
            if (!_gameplayCamera)
                return;

            Transform player = CurrentPlayerTransform;
            Vector3 forward = Vector3.ProjectOnPlane(boss.position - player.position, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f)
                forward = player.forward;
            Vector3 eye = player.position - forward * 7f + Vector3.up * 3.3f;
            _gameplayCamera.ForceCameraPosition(eye, Quaternion.LookRotation(player.position - eye));
        }

        private void Awake()
        {
            _koi.CacheComponents();
            _roi.CacheComponents();
            _koi.SetAudioListenerEnabled(true);
            _roi.SetAudioListenerEnabled(false);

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
            SubscribeDeathEvents();
        }

        private void OnEnable()
        {
            SubscribeInput();
            KoiAI.Item.WeaponControllerBase.OnAnyAttackIntent += OnAnyAttackIntent;
            KoiAI.Health.Health.OnAnyDamagedWithSequence += OnAnyHealthDamaged;
            KoiAI.Health.Health.OnAnyDied += OnAnyHealthDied;
            if (_roiRescueInteractable)
                _roiRescueInteractable.OnRoiRescued += OnRoiRescued;
        }

        private void OnDisable()
        {
            ResetRoiDeathGrounding();
            UnsubscribeInput();
            KoiAI.Item.WeaponControllerBase.OnAnyAttackIntent -= OnAnyAttackIntent;
            KoiAI.Health.Health.OnAnyDamagedWithSequence -= OnAnyHealthDamaged;
            KoiAI.Health.Health.OnAnyDied -= OnAnyHealthDied;
            if (_roiRescueInteractable)
                _roiRescueInteractable.OnRoiRescued -= OnRoiRescued;
            if (_cameraSwitchCoroutine != null)
            {
                StopCoroutine(_cameraSwitchCoroutine);
                _cameraSwitchCoroutine = null;
                SetGameplayCameraTarget(CurrentPlayerTransform);
            }
        }

        private bool TryResolveActiveCompanionPair(
            EntityIdentity instigator,
            out SwitchableCharacterRefs active,
            out SwitchableCharacterRefs companion,
            bool allowPendingCompanion = false)
        {
            active = default;
            companion = default;

            if (!_isRoiAvailable || _hasNotifiedAllDead || _isGameOverControlStopped || !instigator)
            {
                return false;
            }

            active = _isControllingRoi ? _roi : _koi;
            companion = _isControllingRoi ? _koi : _roi;
            bool companionReady = companion.IsAIControlEnabled ||
                                  (allowPendingCompanion &&
                                   _pendingCompanionActivation != null &&
                                   _pendingCompanionIsRoi == !_isControllingRoi);
            if (!active.IsValid || active.IsDead || !companion.IsValid || companion.IsDead || !companionReady)
            {
                return false;
            }

            bool isActiveInstigator =
                instigator.transform == active.Transform ||
                instigator.transform.IsChildOf(active.Transform) ||
                (active.PlayerController && active.PlayerController.EntityIdentity == instigator);
            return isActiveInstigator;
        }

        private bool IsValidLeaderSharedTarget(Transform target)
        {
            if (!target || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            if ((_koi.IsValid && (target == _koi.Transform || target.IsChildOf(_koi.Transform))) ||
                (_roi.IsValid && (target == _roi.Transform || target.IsChildOf(_roi.Transform))) ||
                target.CompareTag(KoiAI.Utilities.GameTags.Player))
            {
                return false;
            }

            if (!target.TryGetComponent(out KoiAI.Health.Health targetHealth))
            {
                targetHealth = target.GetComponentInParent<KoiAI.Health.Health>();
            }

            return !targetHealth || !targetHealth.IsDead;
        }

        private void ClearLatestLeaderSharedTarget(bool preserveIntentSequence = false)
        {
            _latestLeaderSharedTarget = null;
            if (!preserveIntentSequence)
            {
                _latestLeaderIntentSequence = 0;
            }
        }

        private void OnAnyAttackIntent(
            EntityIdentity instigator,
            Transform intendedTarget,
            uint attackSequence,
            bool clearWhenNull)
        {
            if (!TryResolveActiveCompanionPair(instigator, out _, out SwitchableCharacterRefs companion, allowPendingCompanion: true))
            {
                return;
            }

            if (attackSequence > 0 && attackSequence < _latestLeaderAttackSequence)
            {
                return;
            }

            if (!intendedTarget && !clearWhenNull)
            {
                return;
            }

            if (attackSequence > _latestLeaderAttackSequence)
            {
                _latestLeaderAttackSequence = attackSequence;
            }

            if (IsValidLeaderSharedTarget(intendedTarget))
            {
                _latestLeaderSharedTarget = intendedTarget;
                _latestLeaderIntentSequence = attackSequence;
                if (companion.IsAIControlEnabled)
                {
                    companion.SetLeaderSharedTarget(intendedTarget);
                }
            }
            else if (clearWhenNull)
            {
                ClearLatestLeaderSharedTarget();
                if (companion.IsAIControlEnabled)
                {
                    companion.SetLeaderSharedTarget(null);
                }
            }
        }

        private void OnAnyHealthDamaged(KoiAI.Health.Health targetHealth, EntityIdentity instigator, uint attackSequence)
        {
            if (!targetHealth || targetHealth.IsDead)
            {
                return;
            }

            if (targetHealth == _koi.Health || targetHealth == _roi.Health || targetHealth.CompareTag(KoiAI.Utilities.GameTags.Player))
            {
                return;
            }

            if (!TryResolveActiveCompanionPair(instigator, out _, out SwitchableCharacterRefs companion, allowPendingCompanion: true))
            {
                return;
            }

            if (attackSequence > 0 && attackSequence < _latestLeaderAttackSequence)
            {
                return;
            }

            if (attackSequence > 0 && attackSequence == _latestLeaderIntentSequence)
            {
                return;
            }

            if (attackSequence > _latestLeaderAttackSequence)
            {
                _latestLeaderAttackSequence = attackSequence;
            }

            _latestLeaderSharedTarget = targetHealth.transform;
            _latestLeaderIntentSequence = attackSequence;
            if (companion.IsAIControlEnabled)
            {
                companion.SetLeaderSharedTarget(targetHealth.transform);
            }
        }

        private void OnAnyHealthDied(KoiAI.Health.Health deadHealth, EntityIdentity instigator)
        {
            if (!deadHealth)
            {
                return;
            }

            Transform deadTransform = deadHealth.transform;
            if (_latestLeaderSharedTarget && AIBrain.IsSameTargetEntity(_latestLeaderSharedTarget, deadTransform))
            {
                ClearLatestLeaderSharedTarget(preserveIntentSequence: true);
            }
            _koi.ClearLeaderSharedTargetIfMatches(deadTransform);
            _roi.ClearLeaderSharedTargetIfMatches(deadTransform);
        }

        private void OnDestroy()
        {
            UnsubscribeDeathEvents();
            OnCharacterSwitched = null;
            OnCharacterDied = null;
            OnAllPlayersDead = null;
            if (_cameraSwitchTarget)
            {
                Destroy(_cameraSwitchTarget.gameObject);
            }
        }

        private void SubscribeDeathEvents()
        {
            if (_isDeathSubscribed)
            {
                return;
            }

            if (_koi.Health != null)
            {
                _koi.Health.OnDeath += OnKoiDeath;
            }

            if (_roi.Health != null)
            {
                _roi.Health.OnDeath += OnRoiDeath;
            }

            _isDeathSubscribed = true;
        }

        private void UnsubscribeDeathEvents()
        {
            if (!_isDeathSubscribed)
            {
                return;
            }

            if (_koi.Health != null)
            {
                _koi.Health.OnDeath -= OnKoiDeath;
            }

            if (_roi.Health != null)
            {
                _roi.Health.OnDeath -= OnRoiDeath;
            }

            _isDeathSubscribed = false;
        }

        private UniTask OnKoiDeath(EntityIdentity instigator)
        {
            HandleCharacterDeath(isRoi: false);
            return UniTask.CompletedTask;
        }

        private UniTask OnRoiDeath(EntityIdentity instigator)
        {
            HandleCharacterDeath(isRoi: true);
            return UniTask.CompletedTask;
        }

        private void HandleCharacterDeath(bool isRoi)
        {
            if (_hasNotifiedAllDead)
            {
                return;
            }

            if (isRoi && !_isRoiAvailable)
            {
                return;
            }

            SwitchableCharacterRefs deadCharacter = isRoi ? _roi : _koi;
            SwitchableCharacterRefs otherCharacter = isRoi ? _koi : _roi;

            if (_pendingCompanionActivation != null && _pendingCompanionIsRoi == isRoi)
            {
                StopCoroutine(_pendingCompanionActivation);
                _pendingCompanionActivation = null;
                ClearLatestLeaderSharedTarget();
            }

            bool wasControllingDead = _isControllingRoi == isRoi;
            if (wasControllingDead)
            {
                _koi.CancelCurrentWeaponAim();
            }

            bool hasSurvivor = isRoi
                ? (_koi.IsValid && !_koi.IsDead)
                : (_isRoiAvailable && _roi.IsValid && !_roi.IsDead);

            deadCharacter.ApplyDeadState(isRoi, keepAudioListener: !hasSurvivor);
            if (isRoi)
                GroundRoiDeathPose().Forget();

            Transform deadTransform = deadCharacter.Transform;
            Transform livingReplacement = hasSurvivor ? otherCharacter.Transform : null;
            if (_aiSystem != null && deadTransform != null)
            {
                _aiSystem.NotifyTargetDied(deadTransform, livingReplacement);
            }
            if (deadTransform != null)
            {
                OnCharacterDied?.Invoke(deadTransform, livingReplacement);
            }

            if (hasSurvivor)
            {
                if (_isGameOverControlStopped)
                {
                    if (wasControllingDead)
                    {
                        otherCharacter.SetAudioListenerEnabled(true);
                    }
                    else
                    {
                        _koi.RefreshCompanionWeaponTexts();
                    }
                    return;
                }

                if (wasControllingDead)
                {
                    SwitchToSurvivor(otherCharacter, !isRoi);
                }
                else
                {
                    _koi.RefreshCompanionWeaponTexts();
                }
                return;
            }

            // 전원 사망 시에도 씬에 활성 AudioListener가 정확히 1개 유지되도록 보장
            otherCharacter.SetAudioListenerEnabled(false);
            deadCharacter.SetAudioListenerEnabled(true);

            _hasNotifiedAllDead = true;
            _koi.CancelCurrentWeaponAim();
            OnAllPlayersDead?.Invoke();
        }

        private async UniTask GroundRoiDeathPose()
        {
            Animator animator = _roi.Animator;
            Transform visual = animator ? animator.transform.Find("Skin_Roi") : null;
            LayerMask groundMask = _roi.GroundLayerMask;
            if (!visual || groundMask.value == 0 || !animator.HasState(0, RoiDyingHash))
                return;

            // Correct the cosmetic model after animation evaluation and leave the actor root in place.
            Transform skeleton = visual.Find("WhitehairPreview");
            var renderers = visual.GetComponentsInChildren<SkinnedMeshRenderer>();
            var vertices = new List<Vector3>();
            var mesh = new Mesh { name = "Roi death ground contact" };
            _roiDeathVisual = visual;
            _roiDeathVisualPosition = visual.localPosition;
            int presentation = ++_roiDeathPresentation;
            const float floorProbeHeight = 3f;
            AnimatorCullingMode cullingMode = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            bool entered = false;
            try
            {
                while (!await UniTask.Yield(PlayerLoopTiming.LastPreLateUpdate, destroyCancellationToken)
                    .SuppressCancellationThrow())
                {
                    if (_roiDeathPresentation != presentation || !_roi.IsDead ||
                        !animator || !animator.isActiveAndEnabled || !visual)
                        return;
                    AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
                    bool dying = current.fullPathHash == RoiDyingHash;
                    bool entering = animator.IsInTransition(0) &&
                        animator.GetNextAnimatorStateInfo(0).fullPathHash == RoiDyingHash;
                    if (!dying && !entering && entered)
                        return;
                    entered |= dying || entering;
                    if (!entered)
                        continue;

                    visual.localPosition = _roiDeathVisualPosition;
                    Vector3 lowest = new(0f, float.PositiveInfinity, 0f);
                    foreach (SkinnedMeshRenderer renderer in renderers)
                    {
                        // Equipment attached inside the skeleton does not define body contact.
                        if (!renderer || !renderer.enabled || (skeleton && renderer.transform.IsChildOf(skeleton)))
                            continue;
                        renderer.BakeMesh(mesh);
                        mesh.GetVertices(vertices);
                        Matrix4x4 localToWorld = renderer.localToWorldMatrix;
                        foreach (Vector3 vertex in vertices)
                        {
                            Vector3 point = localToWorld.MultiplyPoint3x4(vertex);
                            if (point.y < lowest.y)
                                lowest = point;
                        }
                    }

                    if (!float.IsPositiveInfinity(lowest.y))
                    {
                        Vector3 probe = lowest;
                        probe.y = Mathf.Max(lowest.y, _roi.Transform.position.y) + floorProbeHeight;
                        if (UnityEngine.Physics.Raycast(probe, Vector3.down, out RaycastHit floor,
                                floorProbeHeight * 2f, groundMask, QueryTriggerInteraction.Ignore))
                        {
                            float clearance = floor.point.y + 0.015f - lowest.y;
                            float settle = dying ? Mathf.SmoothStep(0f, 1f,
                                Mathf.InverseLerp(0.8f, 0.95f, current.normalizedTime)) : 0f;
                            visual.position += Vector3.up * (clearance >= 0f ? clearance : clearance * settle);
                        }
                    }
                    if (dying && current.normalizedTime >= 1f)
                        return;
                }
            }
            finally
            {
                if (animator)
                    animator.cullingMode = cullingMode;
                Destroy(mesh);
            }
        }

        private void ResetRoiDeathGrounding()
        {
            ++_roiDeathPresentation;
            if (_roiDeathVisual)
                _roiDeathVisual.localPosition = _roiDeathVisualPosition;
            _roiDeathVisual = null;
        }

        public void StopControlForGameOver()
        {
            if (_isGameOverControlStopped)
            {
                return;
            }

            bool hadPendingCompanion = _pendingCompanionActivation != null;
            bool pendingWasRoi = _pendingCompanionIsRoi;
            if (_pendingCompanionActivation != null)
            {
                StopCoroutine(_pendingCompanionActivation);
                _pendingCompanionActivation = null;
            }

            ClearLatestLeaderSharedTarget();

            _isGameOverControlStopped = true;
            _savedKoiPlayerControl = _koi.IsValid && !_koi.IsDead && _koi.IsPlayerControlEnabled;
            _savedKoiAIControl = _koi.IsValid && !_koi.IsDead && _koi.IsAIControlEnabled;
            _savedKoiPendingCompanion = _koi.IsValid && !_koi.IsDead && hadPendingCompanion && !pendingWasRoi;
            _savedRoiPlayerControl = _roi.IsValid && !_roi.IsDead && _roi.IsPlayerControlEnabled;
            _savedRoiAIControl = _roi.IsValid && !_roi.IsDead && _roi.IsAIControlEnabled;
            _savedRoiPendingCompanion = _roi.IsValid && !_roi.IsDead && hadPendingCompanion && pendingWasRoi;

            _koi.CancelCurrentWeaponAim();
            if (_roi.IsValid && _roi.PlayerController && _roi.PlayerController.CurrentWeaponController is KoiAI.Item.SwordController roiSword)
            {
                roiSword.CancelActiveAttack(exitAnimatorState: true);
            }

            if (_koi.IsValid && !_koi.IsDead)
            {
                _koi.ResetCameraState();
                _koi.SetAIControlEnabled(false);
                _koi.SetPlayerControlEnabled(false);
            }

            if (_roi.IsValid && !_roi.IsDead)
            {
                _roi.ResetCameraState();
                _roi.SetAIControlEnabled(false);
                _roi.SetPlayerControlEnabled(false);
            }
        }

        public void RestoreControlAfterGameOver()
        {
            if (!_isGameOverControlStopped)
            {
                return;
            }

            _isGameOverControlStopped = false;

            if (_hasNotifiedAllDead)
            {
                return;
            }

            SwitchableCharacterRefs activeCharacter = _isControllingRoi ? _roi : _koi;
            SwitchableCharacterRefs companionCharacter = _isControllingRoi ? _koi : _roi;
            bool activeIsRoi = _isControllingRoi;

            bool activeAlive = activeCharacter.IsValid && !activeCharacter.IsDead;
            bool companionAlive = activeIsRoi
                ? (_koi.IsValid && !_koi.IsDead)
                : (_isRoiAvailable && _roi.IsValid && !_roi.IsDead);

            if (!activeAlive)
            {
                if (companionAlive)
                {
                    SwitchToSurvivor(companionCharacter, !activeIsRoi);
                }
                return;
            }

            bool restoreActivePlayer = activeIsRoi ? _savedRoiPlayerControl : _savedKoiPlayerControl;
            if (restoreActivePlayer)
            {
                activeCharacter.SetAIControlEnabled(false);
                activeCharacter.SetAudioListenerEnabled(true);
                activeCharacter.SetPlayerControlEnabled(true);
            }

            bool restoreCompanionAI = activeIsRoi ? _savedKoiAIControl : _savedRoiAIControl;
            bool restoreCompanionPending = activeIsRoi ? _savedKoiPendingCompanion : _savedRoiPendingCompanion;
            if (companionAlive && (restoreCompanionAI || restoreCompanionPending))
            {
                if (restoreCompanionPending && !companionCharacter.IsGrounded)
                {
                    companionCharacter.SetAIControlEnabled(false);
                    companionCharacter.EnableGravityForLanding();
                    _pendingCompanionIsRoi = !activeIsRoi;
                    _pendingCompanionActivation = StartCoroutine(ActivateCompanionAfterLanding(companionCharacter, activeCharacter.Transform));
                }
                else
                {
                    ActivateCompanion(companionCharacter, activeCharacter.Transform);
                }
            }

            _koi.RefreshCompanionWeaponTexts();
        }

        private void SwitchToSurvivor(SwitchableCharacterRefs survivor, bool nextIsRoi)
        {
            if (!_koi.IsValid || !survivor.IsValid || survivor.IsDead)
            {
                return;
            }

            _koi.RegisterCompanionWeapon(_roi.PlayerController, _roiExclusiveWeapon, _roi.AIWeaponAttachPoint);

            if (_pendingCompanionActivation != null)
            {
                StopCoroutine(_pendingCompanionActivation);
                _pendingCompanionActivation = null;
            }

            ClearLatestLeaderSharedTarget();

            survivor.SetAIControlEnabled(false);
            survivor.SetAudioListenerEnabled(true);
            survivor.SetPlayerControlEnabled(true);

            _isControllingRoi = nextIsRoi;
            _koi.SetActiveCharacter(survivor.PlayerController);
            SyncRoiAIWeaponVisibility();
            KoiAI.Health.HealthBarManager.Instance?.RebindPlayerHealthBar(survivor.Health);
            UpdateCameraTargets(survivor, true);
            OnCharacterSwitched?.Invoke(survivor.Transform);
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
            _isRoiAvailable = false;
            _hasNotifiedAllDead = false;
            _isGameOverControlStopped = false;
            _koi.EnsureInitialized();
            _roi.EnsureInitialized();
            _koi.MatchCompanionFollowSpeedToPlayer();
            _roi.ConfigureRunningJump();
            _koi.SetAIControlEnabled(false);
            _koi.SetPlayerControlEnabled(true);
            _roi.SetPlayerControlEnabled(false);
            _koi.RefreshWeaponInfo();
            if (!_roiRescueInteractable || _roiRescueInteractable.IsRescued)
                OnRoiRescued();
            UpdateCameraTargets(_koi);
        }

        private void OnRoiRescued()
        {
            _isRoiAvailable = true;
            if (_koi.RegisterCompanionWeapon(_roi.PlayerController, _roiExclusiveWeapon, _roi.AIWeaponAttachPoint) && _isControllingRoi)
                _koi.SetActiveCharacter(_roi.PlayerController);
            SyncRoiAIWeaponVisibility();
        }

        public bool TrySwitchCharacter()
        {
            if (_hasNotifiedAllDead || _isGameOverControlStopped || !_isRoiAvailable ||
                KoiAI.UI.GameOverWindow.IsGameOverFlowActive)
            {
                return false;
            }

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

            if (!_koi.RegisterCompanionWeapon(_roi.PlayerController, _roiExclusiveWeapon, _roi.AIWeaponAttachPoint))
                return false;

            if (_pendingCompanionActivation != null)
            {
                StopCoroutine(_pendingCompanionActivation);
                _pendingCompanionActivation = null;
            }

            nextCompanion.ResetCameraState();
            _latestLeaderAttackSequence = KoiAI.Item.WeaponControllerBase.NextAttackSequence();
            ClearLatestLeaderSharedTarget();
            _koi.SetLeaderSharedTarget(null);
            _roi.SetLeaderSharedTarget(null);
            bool waitForLanding = !nextCompanion.IsGrounded;
            nextCompanion.SetPlayerControlEnabled(false, waitForLanding);
            nextPlayer.SetAIControlEnabled(false);

            nextPlayer.SetAudioListenerEnabled(true);
            nextCompanion.SetAudioListenerEnabled(false);
            nextPlayer.SetPlayerControlEnabled(true);

            _isControllingRoi = nextIsRoi;
            _koi.SetActiveCharacter(nextPlayer.PlayerController);
            SyncRoiAIWeaponVisibility();
            if (waitForLanding)
            {
                _pendingCompanionIsRoi = !nextIsRoi;
                _pendingCompanionActivation = StartCoroutine(ActivateCompanionAfterLanding(nextCompanion, nextPlayer.Transform));
            }
            else
            {
                ActivateCompanion(nextCompanion, nextPlayer.Transform);
            }

            KoiAI.Health.HealthBarManager.Instance?.RebindPlayerHealthBar(nextPlayer.Health);
            UpdateCameraTargets(nextPlayer, true);
            OnCharacterSwitched?.Invoke(nextPlayer.Transform);
            return true;
        }

        private IEnumerator ActivateCompanionAfterLanding(SwitchableCharacterRefs companion, Transform followTarget)
        {
            while (companion.IsValid && !companion.IsDead && !companion.IsGrounded)
            {
                yield return new WaitForFixedUpdate();
            }

            _pendingCompanionActivation = null;
            if (companion.IsValid && !companion.IsDead)
            {
                ActivateCompanion(companion, followTarget);
            }
        }

        private void ActivateCompanion(SwitchableCharacterRefs companion, Transform followTarget)
        {
            if (!companion.IsValid || companion.IsDead)
            {
                return;
            }

            if (!companion.PrepareCompanionNavigation())
            {
                return;
            }

            companion.SetPlayerControlEnabled(false);
            companion.SetAIControlEnabled(true, followTarget, _aiSystem);
            if (IsValidLeaderSharedTarget(_latestLeaderSharedTarget))
            {
                companion.SetLeaderSharedTarget(_latestLeaderSharedTarget);
            }
            else
            {
                ClearLatestLeaderSharedTarget(preserveIntentSequence: true);
            }
        }

        private void SyncRoiAIWeaponVisibility()
        {
            if (!_roi.IsValid)
            {
                return;
            }

            if (_isRoiAvailable && !_isControllingRoi && !_roi.IsDead && _roi.PlayerController)
            {
                if (_roiExclusiveWeapon &&
                    (_roi.PlayerController.CurrentWeaponController == null ||
                     _roi.PlayerController.CurrentWeaponController == _roiExclusiveWeapon))
                {
                    if (!_roiExclusiveWeapon.gameObject.activeSelf)
                    {
                        _roiExclusiveWeapon.gameObject.SetActive(true);
                    }
                    if (_roi.PlayerController.CurrentWeaponController != _roiExclusiveWeapon)
                    {
                        _roi.PlayerController.RegisterWeaponController(_roiExclusiveWeapon);
                    }
                }

                bool shouldShowFallbackAIWeapon = _roi.PlayerController.CurrentWeaponController == null;
                _roi.SetAIWeaponActive(shouldShowFallbackAIWeapon);
                return;
            }

            _roi.SetAIWeaponActive(false);
        }

        #endregion

        #region Camera

        private void UpdateCameraTargets(SwitchableCharacterRefs nextPlayer, bool smoothTransition = false)
        {
            Transform target = nextPlayer.Transform;
            if (!target)
            {
                return;
            }

            nextPlayer.ApplyCameraSettings();

            if (_gameplayCamera)
            {
                if (_cameraSwitchCoroutine != null)
                {
                    StopCoroutine(_cameraSwitchCoroutine);
                    _cameraSwitchCoroutine = null;
                }

                Transform previousTarget = _gameplayCamera.Follow;
                if (smoothTransition && previousTarget && _cameraSwitchDuration > 0f)
                {
                    if (!_cameraSwitchTarget)
                    {
                        GameObject transitionTarget = new("CharacterSwitchCameraTarget");
                        transitionTarget.hideFlags = HideFlags.DontSave;
                        _cameraSwitchTarget = transitionTarget.transform;
                    }

                    _cameraSwitchTarget.SetPositionAndRotation(previousTarget.position, previousTarget.rotation);
                    SetGameplayCameraTarget(_cameraSwitchTarget);
                    _cameraSwitchCoroutine = StartCoroutine(BlendCameraTarget(target));
                }
                else
                {
                    SetGameplayCameraTarget(target);
                }
            }

            if (_aimCameraPivot)
            {
                _aimCameraPivot.SetPlayerTarget(target);
            }
        }

        private void SetGameplayCameraTarget(Transform target)
        {
            if (!_gameplayCamera || !target)
            {
                return;
            }

            CameraTarget camTarget = _gameplayCamera.Target;
            camTarget.TrackingTarget = target;
            _gameplayCamera.Target = camTarget;
            _gameplayCamera.Follow = target;
            _gameplayCamera.LookAt = target;
        }

        private IEnumerator BlendCameraTarget(Transform target)
        {
            Vector3 startPosition = _cameraSwitchTarget.position;
            Quaternion startRotation = _cameraSwitchTarget.rotation;
            float elapsed = 0f;
            while (target && elapsed < _cameraSwitchDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / _cameraSwitchDuration));
                _cameraSwitchTarget.SetPositionAndRotation(
                    Vector3.Lerp(startPosition, target.position, t),
                    Quaternion.Slerp(startRotation, target.rotation, t));
                yield return null;
            }

            _cameraSwitchCoroutine = null;
            if (target)
            {
                SetGameplayCameraTarget(target);
            }
            else
            {
                Debug.LogError("카메라 전환 중 대상 캐릭터가 사라졌습니다.", this);
            }
        }

        #endregion
    }
}
