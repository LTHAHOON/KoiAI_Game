using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Item
{
    using KoiAI.Input;
    using KoiAI.Player;
    
    [RequireComponent(typeof(CannonController))]
    public class CannonItem : WeaponBase
    {
        private CannonController _cannonControl;
        private PlayerEquipment _equipmentFeature;
        private PlayerRotation _rotationFeature;
        private CannonData _cannonData;
        private Vector2 _aim;
        private bool _isControllerInitialized;

        private bool IsEquipped => isActiveAndEnabled && GetCurrentSlotType() == ItemSlotType.Equipped;

        public int RemainingAmmoCount => _cannonControl != null ? _cannonControl.TotalBallCount : 0;

        private void Awake()
        {
            _cannonControl = GetComponent<CannonController>();
            _cannonData = _cannonControl.CannonData;
        }

        private void Update()
        {
            if(!_cannonControl || !_cannonData)
            {
                return;
            }
            if(_cannonControl.IsAiming())
            {
                _cannonControl.SetAim(_aim);
            }

            //장전 중일 경우 무기 정보(탄 갯수 Text) 설정
            if (_equipmentFeature && IsEquipped && CanOwnerUseWeapon && _cannonControl.IsFireLoading())
            {
                _equipmentFeature.SetWeaponInfo(_cannonControl.CurBallLoadCount, _cannonControl.RemainingBallLoadCount);
            }
        }

        private void OnEnable()
        {
            if (IsEquipped && _equipmentFeature)
            {
                InitializeWeapon();
            }
        }

        private void OnDisable()
        {
            bool wasAiming = _cannonControl && _cannonControl.IsAiming();
            if (_cannonControl)
            {
                _cannonControl.EndAiming();
            }
            _aim = Vector2.zero;
            DisConnectPlayerIA();
            if (ItemOwner && _cannonControl && ItemOwner.CurrentWeaponController == _cannonControl)
            {
                ItemOwner.UnregisterWeaponController(_cannonControl);
            }
            if (wasAiming && _rotationFeature && _rotationFeature.isActiveAndEnabled)
            {
                _rotationFeature.ConnectPlayerIA();
            }
        }
        private void OnDestroy()
        {
            if (_cannonControl)
            {
                _cannonControl.OnReloadStateChanged -= OnReloadAmmoChanged;
            }
            var curSlotType = GetCurrentSlotType();
            if (curSlotType == ItemSlotType.Equipped)
            {
                DisConnectPlayerIA();
            }
        }

        /// <summary>
        /// 아이템 초기화(본체를 생성하기 전 세팅)
        /// </summary>
        public override void Init(PlayerController itemOwner, Renderer itemUI, ItemSlotType curSlotType)
        {
            base.Init(itemOwner, itemUI, curSlotType);
            if (!_cannonControl)
            {
                _cannonControl = GetComponent<CannonController>();
            }
            _cannonData = _cannonControl.CannonData;
            if (!_equipmentFeature && ItemOwner)
            {
                _equipmentFeature = (PlayerEquipment)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment);
            }
            _cannonControl.OnReloadStateChanged -= OnReloadAmmoChanged;
            _cannonControl.OnReloadStateChanged += OnReloadAmmoChanged;
            if (curSlotType == ItemSlotType.Equipped)
            {
                InitializeWeapon();
            }
        }

        private void InitializeWeapon()
        {
            if (!_isControllerInitialized)
            {
                _cannonControl.Init(this);
                _isControllerInitialized = true;
            }
            else
            {
                _cannonControl.UpdateOwnerIdentity(this);
            }
            _rotationFeature = ItemOwner ? ItemOwner.GetComponent<PlayerRotation>() : null;
            if (IsEquipped && ItemOwner)
            {
                ItemOwner.RegisterWeaponController(_cannonControl);
                ConnectPlayerIA();
                RefreshWeaponInfoUI();
            }
        }

        public override void RefreshWeaponInfoUI()
        {
            if (!_equipmentFeature || !_cannonControl || !IsEquipped)
            {
                return;
            }
            if (!CanOwnerUseWeapon)
            {
                return;
            }
            _equipmentFeature.SetWeaponInfo(_cannonControl.CurBallCount, _cannonControl.RemainingBallCount);
        }

        public override void CancelAimingIfNeeded()
        {
            if (_cannonControl && _cannonControl.IsAiming())
            {
                _cannonControl.EndAiming();
                _aim = Vector2.zero;
                if (_rotationFeature)
                {
                    _rotationFeature.ConnectPlayerIA();
                }
            }
        }

        private void OnReloadAmmoChanged(bool isReloading)
        {
            RefreshWeaponInfoUI();
        }
        public override ItemData GetItemData()
        {
            return _cannonControl.CannonData;
        }

        public CannonData GetCannonData()
        {
            return _cannonControl.CannonData;
        }

        public override bool TryUseItem()
        {
            if (!_equipmentFeature || !_cannonData || !_equipmentFeature.TryPrepareWeaponUse(this, out bool bExistSameItem))
            {
                return false;
            }
            if (bExistSameItem)
            {
                return _equipmentFeature.TryRedeemDuplicateWeapon(this, _cannonData.CannonBallData);
            }

            _rotationFeature = (PlayerRotation)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Rotation);
            ConnectPlayerIA();
            _equipmentFeature.PushItemInSlot(this, ItemSlotType.Equipped);
            _equipmentFeature.EquipItem(this);

            if (!SuppressDefaultAmmoCreationEnabled)
            {
                _equipmentFeature.TryCreateAndPushItemInSlot(ItemSlotType.NotEquipped, _cannonData.CannonBallData);
            }
            InitializeWeapon();
            return true;
        }

        public void OnStartProjectileAiming(InputAction.CallbackContext context)
        {
            if (!IsEquipped || !_isControllerInitialized || !CanOwnerUseWeapon)
            {
                CancelAimingIfNeeded();
                return;
            }
            if(context.performed)
            {
                float pitchAngle = (_cannonData.MinPitchAngle + _cannonData.MaxPitchAngle) / 2;
                float yawAngle = (_cannonData.MinYawAngle + _cannonData.MaxYawAngle) / 2;
                _cannonControl.StartAiming(pitchAngle, yawAngle);
                _rotationFeature.DisConnectPlayerIA();
                _rotationFeature.SetInput(new(0, 1));
            }
            if(context.canceled)
            {
                _cannonControl.EndAiming();
                _rotationFeature.ConnectPlayerIA();
            }
        }

        public void OnProjectileAiming(InputAction.CallbackContext context)
        {
            if (!IsEquipped || !_isControllerInitialized || !CanOwnerUseWeapon)
            {
                _aim = Vector2.zero;
                return;
            }
            if(!_cannonControl.IsAiming())
            {
                _aim = Vector2.zero;
                return;
            }
            if (context.performed)
            {
                _aim = context.ReadValue<Vector2>() * _cannonData.AimSensitity;
            }
            if(context.canceled)
            {
                _aim = Vector2.zero;
            }
        }

        public void OnFire(InputAction.CallbackContext context)
        {
            if (!IsEquipped || !_isControllerInitialized || !CanOwnerUseWeapon)
            {
                return;
            }
            if(!_cannonControl.IsAiming() || gameObject.activeSelf == false)
            {
                return;
            }
            if(context.performed)
            {
                if (_cannonControl.TryInterruptReload())
                {
                    return;
                }
                bool bScucessActivate = _cannonControl.Activate();
                if(bScucessActivate)
                {
                    int curBallCount = _cannonControl.CurBallCount;
                    int remainingCount = _cannonControl.RemainingBallCount;
                    _equipmentFeature.SetWeaponInfo(curBallCount, remainingCount);
                }
            }
        }

        /// <summary>
        /// 발사체 장전
        /// </summary>
        public void OnLoadCannonBall(CannonBallData cannonBallData)
        {
            _cannonControl.OnLoadCannonBall(cannonBallData);
            RefreshWeaponInfoUI();
        }

        /// <summary>
        /// 발사체 재장전
        /// </summary>
        private void OnReLoadCannonBall(InputAction.CallbackContext context)
        {
            if (!IsEquipped || !_isControllerInitialized || !CanOwnerUseWeapon)
            {
                return;
            }
            if (context.performed)
            {
                _cannonControl.OnReLoadCannonBall();
            }
        }

        protected override void ConnectPlayerIA()
        {
            DisConnectPlayerIA();
            if (!IsEquipped || !_isControllerInitialized || InputService.PlayerIA == null)
            {
                return;
            }
            InputService.PlayerIA.Player.Fire.performed += OnFire;
            InputService.PlayerIA.Player.FireLoad.performed += OnReLoadCannonBall;
            InputService.PlayerIA.Player.ProjectileAiming.performed += OnProjectileAiming;
            InputService.PlayerIA.Player.ProjectileAiming.canceled += OnProjectileAiming;
            InputService.PlayerIA.Player.StartProjectileAiming.performed += OnStartProjectileAiming;
            InputService.PlayerIA.Player.StartProjectileAiming.canceled += OnStartProjectileAiming;
        }

        protected override void DisConnectPlayerIA()
        {
            if (InputService.PlayerIA == null)
            {
                return;
            }
            InputService.PlayerIA.Player.Fire.performed -= OnFire;
            InputService.PlayerIA.Player.FireLoad.performed -= OnReLoadCannonBall;
            InputService.PlayerIA.Player.ProjectileAiming.performed -= OnProjectileAiming;
            InputService.PlayerIA.Player.ProjectileAiming.canceled -= OnProjectileAiming;
            InputService.PlayerIA.Player.StartProjectileAiming.performed -= OnStartProjectileAiming;
            InputService.PlayerIA.Player.StartProjectileAiming.canceled -= OnStartProjectileAiming;
        }
    }
}
