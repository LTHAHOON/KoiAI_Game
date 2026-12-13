using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Player;
    using KoiAI.Skin;

    [RequireComponent(typeof(CannonBallController))]
    public class CannonBallItem : ResourceBase
    {
        [SerializeField]
        private CannonBallData _cannonBallData;
        [SerializeField]
        private CannonBallController _cannonBallController;

        private PlayerEquipment _equipmentFeature;
        private CannonBallSkin _cannonBallSkin;
        private bool _isControllerInitialized;

        public override void SetItemData(ItemData itemData)
        {
            base.SetItemData(itemData);
            _cannonBallData = itemData as CannonBallData;
        }

        public override ItemData GetItemData()
        {
            return InitializedItemData ?? _cannonBallData;
        }

        public override void Init(PlayerController itemOwner, Renderer itemUI, ItemSlotType curSlotType)
        {
            base.Init(itemOwner, itemUI, curSlotType);
            #region PlayerEquipment 참조
            _equipmentFeature = (PlayerEquipment)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment);
            #endregion

        }

        public bool SetupController(LayerMask targetLayerMask)
        {
            if (_isControllerInitialized || !_cannonBallController || !_cannonBallData || !_cannonBallData.CannonBallSkin)
            {
                if (!_cannonBallData)
                {
                    Debug.LogError($"{nameof(CannonBallItem)} has no {nameof(CannonBallData)} assigned.", this);
                }
                return _isControllerInitialized;
            }

            _cannonBallSkin = Instantiate(_cannonBallData.CannonBallSkin, transform);
            _cannonBallController.SetSkin(_cannonBallSkin);
            _isControllerInitialized = _cannonBallController.Init(_cannonBallData, targetLayerMask);
            if (!_isControllerInitialized)
            {
                Destroy(_cannonBallSkin.gameObject);
                _cannonBallSkin = null;
            }
            return _isControllerInitialized;
        }

        public override bool TryUseItem()
        {
            if (!_equipmentFeature || !_cannonBallData)
            {
                return false;
            }
            Slot weaponSlot = _equipmentFeature.GetSelectedSlot(ItemSlotType.Equipped);
            if (!weaponSlot || weaponSlot.GetItem() is not CannonItem cannonItem)
            {
                return false;
            }

            CannonBallData compatibleAmmo = cannonItem.GetCannonData()?.CannonBallData;
            if (!compatibleAmmo || compatibleAmmo.ProjectileType != _cannonBallData.ProjectileType ||
                compatibleAmmo.ItemPrefab != _cannonBallData.ItemPrefab)
            {
                return false;
            }

            cannonItem.OnLoadCannonBall(_cannonBallData);
            _equipmentFeature.RemoveItemInSlot(this);
            return true;
        }

        public bool IsEmptyController() => !_isControllerInitialized;

        public CannonBallController CannonBallController => _cannonBallController;
        public Rigidbody Rigidbody => _cannonBallController.GetCannonBallSkin().Rigidbody;
        public TrailRenderer TrailRenderer => _cannonBallController.GetCannonBallSkin().TrailRenderer;
    }
}
