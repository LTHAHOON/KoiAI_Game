using NaughtyAttributes;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using static KoiAI.Player.PlayerFeature;
using static KoiAI.Player.PlayerSFXAudioFeature;

namespace KoiAI.Player
{
    using KoiAI.Item;
    using KoiAI.AnimatorSystem;
    using KoiAI.Audio;
    using KoiAI.KoiCamera;
    using KoiAI.Core;
    using KoiAI.Utilities;
    using KoiAI.VFX;

    public abstract class PlayerFeatureExtensionData { }
    
    public abstract class PlayerFeatureValueData { }

    [RequireComponent(typeof(PlayerController))]
    public abstract class PlayerFeature : MonoBehaviour 
    {
        //아이템에서 접근을 가능하게 해주는 Key역할을 합니다.
        public enum PlayerFeatureProperty
        {
            None,
            Movement,
            Rotation,
            Equipment,
            WayPoint,
        }
        
        public abstract PlayerFeatureProperty FeatureProperty { get; }
        public PlayerController Owner { get; set; }
        
        public virtual void InitAutoInEnditor() { }
        
        public virtual void Init(PlayerFeatureValueData playerFeatureValueData = null, 
                                    PlayerFeatureExtensionData playerFeatureExtensionData = null) { }
        public abstract void UpdateFeature();
    }

    [Serializable]
    public struct PlayerSFXAudioFeature
    {
        public enum PlayerSFXAuidoProperty
        {
            Main,
            Move,
            Attack,
        }
        [SerializeField]
        private PlayerSFXAuidoProperty _playerAudioProperty;
        [SerializeField]
        private AudioSFXTarget _auidoTarget;

        public PlayerSFXAuidoProperty PlayerAudioProperty => _playerAudioProperty;
        public AudioSFXTarget AudioTarget => _auidoTarget;
    }

    [RequireComponent(typeof(PlayerAutoFeatureGenerator), typeof(Animator), typeof(EntityIdentity))]
    public class PlayerController : MonoBehaviour
    {
        [Tooltip("Cinemachine Data Mediator")]
        [SerializeField]
        private CinemachineDataMediator _playerCmDataMediator;
        [Header("플레이어 데이터")]
        [SerializeField]
        private PlayerData _playerData;
        [SerializeField]
        private bool _useExistingSkinAndAnimator;
        [SerializeField] 
        private PlayableDirector _timeline;
        [SerializeField]
        private PlayerFeature[] _playerFeatures;
        [SerializeField]
        private PlayerSFXAudioFeature[] _sfxFeatures;
        [SerializeField]
        private LayerMask _targetLayerMask;
        [SerializeField]
        private GunTracerSystem _gunTracerSystem;
        [SerializeField]
        private UnityEngine.Camera _weaponAimCamera;
        [SerializeField]
        private AimCameraPivot _aimCameraPivot;
        [Header("현재 스킨")]
        [ReadOnly]
        [SerializeField]
        private PlayerSkin _curPlayerSkin;
    
        private PlayerAutoFeatureGenerator _playerAutoFeatureGenerator;
        private readonly Dictionary<int, PlayerFeature> _dicPlayerFeatures = new();
        private Animator _playerAnimator;
        private EntityIdentity _playerIdentity;
        private WeaponControllerBase _weaponController;
        private bool _isFeaturesInitialized;

        public event Action<WeaponControllerBase> WeaponControllerChanged;
        private void Awake()
        {
            _playerAutoFeatureGenerator = GetComponent<PlayerAutoFeatureGenerator>();
            _playerIdentity = GetComponent<EntityIdentity>();

            Init();
        }

        private void Start()
        {
            EnsureFeaturesInitialized();
        }

        public void EnsureFeaturesInitialized()
        {
            if (_isFeaturesInitialized)
            {
                return;
            }

            _isFeaturesInitialized = true;
            for (int i = 0; i < _playerFeatures.Length; i++)
            {
                PlayerFeatureProperty featureProperty = _playerFeatures[i].FeatureProperty;
                if (featureProperty != PlayerFeatureProperty.None)
                {
                    _dicPlayerFeatures.Add((int)featureProperty, _playerFeatures[i]);
                }
                _playerFeatures[i].Owner = this;
                PlayerFeatureValueData valueData = _playerData.GetPlayerFeatureValueData(featureProperty);
                PlayerFeatureExtensionData extensionData = _playerData.GetPlayerFeatureExtensionData(featureProperty);
                _playerFeatures[i].Init(valueData, extensionData);
            }
        }

        public bool IsCutScenePlaying => _timeline != null && _timeline.state == PlayState.Playing;

        private void Update()
        {
            if (IsCutScenePlaying)
            {
                return;
            }
            for (int i = 0; i < _playerFeatures.Length; i++)
            {
                _playerFeatures[i].UpdateFeature();
            }
        }

        private void Init()
        {
            _playerFeatures = GetComponents<PlayerFeature>();
            _playerAnimator = GetComponent<Animator>();
            if (_useExistingSkinAndAnimator)
            {
                _playerAnimator = ResolveExistingAnimator(_playerAnimator);
                if (_playerData != null && _playerIdentity.EntityData == null)
                {
                    _playerIdentity.SetEntityData(_playerData);
                }
                _playerAutoFeatureGenerator.GeneratePlayerFeature();
                if (_playerCmDataMediator != null)
                {
                    _playerCmDataMediator.ConnectHandlesInConnector();
                }
                return;
            }

            //스킨 생성
            PlayerSkin playerSkin = _playerData.PlayerSkin;
            _curPlayerSkin = CharacterSettingService.InstantiateCharacter(transform);
            PlayerData playerData = _playerData;
            _playerData = CharacterSettingService.GetCurrentPlayerData();
            if (!_playerData)
            {
                Debug.Log("CharacterSetting PlayerData is null");
                _playerData = playerData;
                _curPlayerSkin = Instantiate(playerSkin, transform);
                // return;
            }
            _playerIdentity.SetEntityData(_playerData);
            _playerAutoFeatureGenerator.GeneratePlayerFeature();
            ApplyCinemachineSettings();
            
            //Animator 초기화
            AnimatorData animatorData = _playerData.AnimatorData;
            if (animatorData.IsValid())
            {
                _playerAnimator.runtimeAnimatorController = animatorData.RuntimeAnimController;
                _playerAnimator.avatar = animatorData.AnimatorAvatar;
            }
        }

        private Animator ResolveExistingAnimator(Animator currentAnimator)
        {
            if (currentAnimator != null && currentAnimator.runtimeAnimatorController != null)
            {
                return currentAnimator;
            }

            foreach (Animator childAnimator in GetComponentsInChildren<Animator>(true))
            {
                if (childAnimator != null && childAnimator.runtimeAnimatorController != null)
                {
                    return childAnimator;
                }
            }

            return currentAnimator;
        }

        public void ApplyCinemachineSettings()
        {
            if (!_playerCmDataMediator || !_playerData)
            {
                return;
            }

            PlayerFeatureData playerFeatureData = _playerData.GetPlayerFeatureData();
            if (playerFeatureData && playerFeatureData.PlayerCinemachineData != null)
            {
                CinemachineData[] cmData = playerFeatureData.PlayerCinemachineData;
                for (int i = 0; i < cmData.Length; i++)
                {
                    if (cmData[i])
                    {
                        _playerCmDataMediator.ChangeDataInHandle(gameObject, cmData[i]);
                    }
                }
            }

            _playerCmDataMediator.ConnectHandlesInConnector();
        }

        public void InitInEditor()
        {
            //시네머신 데이터 핸들에 데이터 할당 
            PlayerFeatureData playerFeatureData = _playerData.GetPlayerFeatureData();
            if (playerFeatureData)
            {
                CinemachineData[] cmData = playerFeatureData.PlayerCinemachineData;
                if (cmData == null)
                {
                    return;
                }

                for (int i = 0; i < cmData.Length; i++)
                {
                    _playerCmDataMediator.ChangeDataInHandle(gameObject, cmData[i]);
                }
            }
;       }
        
        public PlayerFeature GetPlayerFeatureWithProperty(PlayerFeatureProperty featureProperty)
        {
            bool bGet = _dicPlayerFeatures.TryGetValue((int)featureProperty, out PlayerFeature playerFeature);
            if(!bGet)
            {
                Debug.LogError($"Error: _dicPlayerFeatures has not {featureProperty}");
            }
            return playerFeature;
        }

        public AudioSFXTarget GetAudioSFXTarget(PlayerSFXAuidoProperty sfxProperty)
        {
            //Player AudioSFXTarget은 갯수가 적은 편이기 때문에 딕셔너리 대신 For문 사용
            for (int i = 0; i < _sfxFeatures.Length; i++)
            {
                if (_sfxFeatures[i].PlayerAudioProperty == sfxProperty)
                {
                    return _sfxFeatures[i].AudioTarget;
                }
            }
            return null;
        }

        public CinemachineDataMediator PlayerCmDataMediator => _playerCmDataMediator;
        public KoiAI.Item.WeaponControllerBase CurrentWeaponController => _weaponController;

        public void RegisterWeaponController(KoiAI.Item.WeaponControllerBase weaponController)
        {
            if (_weaponController == weaponController)
            {
                return;
            }

            _weaponController = weaponController;
            WeaponControllerChanged?.Invoke(weaponController);
        }

        public void UnregisterWeaponController(KoiAI.Item.WeaponControllerBase weaponController)
        {
            if (_weaponController != weaponController)
            {
                return;
            }

            _weaponController = null;
            WeaponControllerChanged?.Invoke(null);
        }

        public Animator PlayerAnimator => _playerAnimator;
        public AnimatorData PlayerAnimatorData => _playerData.AnimatorData;
        public PlayerData PlayerData => _playerData;
        public PlayerSkin CurrentPlayerSkin => _curPlayerSkin;
        public LayerMask TargetLayerMask => _targetLayerMask;
        public GunTracerSystem GunTracerSystem => _gunTracerSystem;
        public UnityEngine.Camera WeaponAimCamera => _weaponAimCamera;
        public AimCameraPivot AimCameraPivot => _aimCameraPivot;
        public EntityIdentity EntityIdentity => _playerIdentity;

    }
}
