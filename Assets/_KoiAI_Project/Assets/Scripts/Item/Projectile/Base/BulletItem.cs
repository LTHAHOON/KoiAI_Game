using KoiAI.Player;
using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Skin;

    [RequireComponent(typeof(BulletController))]
    public class BulletItem : ResourceBase
    {
        [SerializeField]
        private BulletData _bulletData;
        [SerializeField]
        private BulletController _bulletController;

        private PlayerEquipment _equipmentFeature;
        private BulletSkin _bulletSkin;
        private bool _isControllerInitialized;

        public override void SetItemData(ItemData itemData)
        {
            base.SetItemData(itemData);
            _bulletData = itemData as BulletData;
        }

        public override ItemData GetItemData()
        {
            return InitializedItemData ?? _bulletData;
        }

        public override void Init(PlayerController itemOwner, Renderer itemUI, ItemSlotType curSlotType)
        {
            base.Init(itemOwner, itemUI, curSlotType);
            #region PlayerEquipment 참조
            _equipmentFeature = (PlayerEquipment)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment);
            #endregion

        }

        public bool SetupController()
        {
            if (_isControllerInitialized || !_bulletController || !_bulletData || !_bulletData.BulletSkin)
            {
                return _isControllerInitialized;
            }

            _bulletSkin = Instantiate(_bulletData.BulletSkin, transform);
            _bulletController.SetSkin(_bulletSkin);
            _isControllerInitialized = _bulletController.Init(_bulletData);
            if (!_isControllerInitialized)
            {
                Destroy(_bulletSkin.gameObject);
                _bulletSkin = null;
            }
            return _isControllerInitialized;
        }

        public override bool TryUseItem()
        {
            if (!_equipmentFeature || !_bulletData)
            {
                return false;
            }
            Slot weaponSlot = _equipmentFeature.GetSelectedSlot(ItemSlotType.Equipped);
            if (!weaponSlot || weaponSlot.GetItem() is not GunItem gunItem)
            {
                return false;
            }

            BulletData compatibleAmmo = gunItem.GetGunData()?.BulletData;
            if (!compatibleAmmo || compatibleAmmo.ProjectileType != _bulletData.ProjectileType ||
                compatibleAmmo.ItemPrefab != _bulletData.ItemPrefab)
            {
                return false;
            }

            gunItem.OnLoadCannonBall(_bulletData);
            _equipmentFeature.RemoveItemInSlot(this);
            return true;
        }

        public BulletController BulletController => _bulletController;
        public bool IsEmptyController() => !_isControllerInitialized;

    }
}
