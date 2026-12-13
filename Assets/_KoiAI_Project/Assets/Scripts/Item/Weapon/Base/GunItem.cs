using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Item
{
    using KoiAI.Input;
    using KoiAI.Player;

    [RequireComponent(typeof(GunController))]
    public class GunItem : WeaponBase
    {
        private GunController _gunControl;
        private PlayerEquipment _equipmentFeature;
        private PlayerRotation _rotationFeature;
        private GunData _gunData;
        private bool _isControllerInitialized;

        private bool IsEquipped => isActiveAndEnabled && GetCurrentSlotType() == ItemSlotType.Equipped;

        public int RemainingAmmoCount => _gunControl != null ? _gunControl.TotalBallCount : 0;

        private void Awake()
        {
            _gunControl = GetComponent<GunController>();
            _gunData = _gunControl.GunData;
        }

        private void Update()
        {
            if (!_gunControl || !_gunData)
            {
                return;
            }
            //장전 중일 경우 무기 정보(탄 갯수 Text) 설정
            if (_equipmentFeature && IsEquipped && CanOwnerUseWeapon && _gunControl.IsFireLoading())
            {
                _equipmentFeature.SetWeaponInfo(_gunControl.CurBallLoadCount, _gunControl.RemainingBallLoadCount);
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
            bool wasAiming = _gunControl && _gunControl.IsAiming();
            if (_gunControl)
            {
                _gunControl.EndAiming();
            }
            DisConnectPlayerIA();
            if (ItemOwner && _gunControl && ItemOwner.CurrentWeaponController == _gunControl)
            {
                ItemOwner.UnregisterWeaponController(_gunControl);
            }
            if (wasAiming && _rotationFeature && _rotationFeature.isActiveAndEnabled)
            {
                _rotationFeature.ConnectPlayerIA();
            }
        }
        private void OnDestroy()
        {
            if (_gunControl)
            {
                _gunControl.OnReloadStateChanged -= OnReloadAmmoChanged;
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
            if (!_gunControl)
            {
                _gunControl = GetComponent<GunController>();
            }
            _gunData = _gunControl.GunData;
            if (!_equipmentFeature && ItemOwner)
            {
                _equipmentFeature = (PlayerEquipment)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment);
            }
            _gunControl.OnReloadStateChanged -= OnReloadAmmoChanged;
            _gunControl.OnReloadStateChanged += OnReloadAmmoChanged;
            if (curSlotType == ItemSlotType.Equipped)
            {
                InitializeWeapon();
            }
        }

        private void InitializeWeapon()
        {
            if (!_isControllerInitialized)
            {
                _gunControl.Init(this);
                _isControllerInitialized = true;
            }
            else
            {
                _gunControl.UpdateOwnerIdentity(this);
            }
            _rotationFeature = ItemOwner ? ItemOwner.GetComponent<PlayerRotation>() : null;
            if (IsEquipped && ItemOwner)
            {
                ItemOwner.RegisterWeaponController(_gunControl);
                ConnectPlayerIA();
                RefreshWeaponInfoUI();
            }
        }

        public override void RefreshWeaponInfoUI()
        {
            if (!_equipmentFeature || !_gunControl || !IsEquipped)
            {
                return;
            }
            if (!CanOwnerUseWeapon)
            {
                return;
            }
            _equipmentFeature.SetWeaponInfo(_gunControl.CurBallCount, _gunControl.RemainingBallCount);
        }

        public override void CancelAimingIfNeeded()
        {
            if (_gunControl && _gunControl.IsAiming())
            {
                _gunControl.EndAiming();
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
            return _gunControl.GunData;
        }

        public GunData GetGunData()
        {
            return _gunControl.GunData;
        }

        public override bool TryUseItem()
        {
            if (!_equipmentFeature || !_gunData || !_equipmentFeature.TryPrepareWeaponUse(this, out bool bExistSameItem))
            {
                return false;
            }
            if (bExistSameItem)
            {
                return _equipmentFeature.TryRedeemDuplicateWeapon(this, _gunData.BulletData);
            }

            _rotationFeature = (PlayerRotation)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Rotation);
            ConnectPlayerIA();
            _equipmentFeature.PushItemInSlot(this, ItemSlotType.Equipped);
            _equipmentFeature.EquipItem(this);

            if (!SuppressDefaultAmmoCreationEnabled)
            {
                _equipmentFeature.TryCreateAndPushItemInSlot(ItemSlotType.NotEquipped, _gunData.BulletData);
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
            if (context.performed)
            {
                float pitchAngle = (_gunData.MinPitchAngle + _gunData.MaxPitchAngle) / 2;
                float yawAngle = (_gunData.MinYawAngle + _gunData.MaxYawAngle) / 2;
                _gunControl.StartAiming(pitchAngle, yawAngle);
                _rotationFeature.DisConnectPlayerIA();
                _rotationFeature.SetInput(new(0, 1));
            }
            if (context.canceled)
            {
                _gunControl.EndAiming();
                _rotationFeature.ConnectPlayerIA();
            }
        }

  

        public void OnFire(InputAction.CallbackContext context)
        {
            if (!IsEquipped || !_isControllerInitialized || !CanOwnerUseWeapon)
            {
                return;
            }
            if (!_gunControl.IsAiming() || gameObject.activeSelf == false)
            {
                return;
            }
            if (context.performed)
            {
                if (_gunControl.TryInterruptReload())
                {
                    return;
                }
                bool bScucessActivate = _gunControl.Activate();
                if (bScucessActivate)
                {
                    int curBallCount = _gunControl.CurBallCount;
                    int remainingCount = _gunControl.RemainingBallCount;
                    _equipmentFeature.SetWeaponInfo(curBallCount, remainingCount);
                }
            }
        }

        /// <summary>
        /// 발사체 장전
        /// </summary>
        public void OnLoadCannonBall(BulletData bulletData)
        {
            _gunControl.OnLoadCannonBall(bulletData);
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
                _gunControl.OnReLoadBullet();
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
            InputService.PlayerIA.Player.StartProjectileAiming.performed -= OnStartProjectileAiming;
            InputService.PlayerIA.Player.StartProjectileAiming.canceled -= OnStartProjectileAiming;
        }
    }
}
