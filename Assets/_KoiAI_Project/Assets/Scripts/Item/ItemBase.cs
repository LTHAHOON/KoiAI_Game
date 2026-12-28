using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Player;
    using static KoiAI.Player.PlayerFeature;

    public abstract class ItemBase: MonoBehaviour
    {
        private ItemData _itemData;
        private PlayerController _itemOwner;
        private Renderer _itemUI;
        private ItemSlotType _currentSlotType;
        public abstract ItemCategory Category { get; }

        public virtual void Init(PlayerController itemOwner, Renderer itemUI, ItemSlotType curSlotType)
        {
            _itemUI = itemUI;
            SetCurrentSlotType(curSlotType);
            SetItemOwner(itemOwner);
        }

        public virtual void SetItemData(ItemData itemData)
        {
            _itemData = itemData;
        }

        public virtual void SetItemCountInSlot() { }

        public void SetItemOwner(PlayerController itemOwner)
        {
            _itemOwner = itemOwner;
        }


        public void SetCurrentSlotType(ItemSlotType curSlotType)
        {
            _currentSlotType = curSlotType;
        }
        public void SetItemActive(bool active)
        {
            enabled = active;
            gameObject.SetActive(active);
        }
        public bool TryGetItemChildClass<T>(out T item) where T : ItemBase
        {
            if(this is T itemClass)
            {
                item = itemClass;
                return true;
            }
            item = null;
            return false;
        }
        public void UseItem() => TryUseItem();
        public abstract bool TryUseItem();
        public abstract ItemData GetItemData();

        protected ItemData InitializedItemData => _itemData;
        public Renderer GetItemUI() => _itemUI;
        public ItemSlotType GetCurrentSlotType() => _currentSlotType;
        public PlayerController ItemOwner => _itemOwner;
    }
    public abstract class WeaponBase : ItemBase
    {
        protected PlayerEquipment _equipmentFeature;

        private WeaponControllerBase _reloadController;
        private bool _isReloadAnimationPlaying;
        private bool _suppressDefaultAmmoCreation;

        public bool SuppressDefaultAmmoCreationEnabled => _suppressDefaultAmmoCreation;
        public bool CanOwnerUseWeapon => ItemOwner != null && ItemOwner.isActiveAndEnabled;
        public string OwnerDisplayName =>
            ItemOwner != null && ItemOwner.PlayerData != null && !string.IsNullOrEmpty(ItemOwner.PlayerData.CharacterBaseName)
                ? ItemOwner.PlayerData.CharacterBaseName
                : string.Empty;

        public virtual void RefreshWeaponInfoUI() { }
        public virtual void CancelAimingIfNeeded() { }

        public void SuppressDefaultAmmoCreation()
        {
            _suppressDefaultAmmoCreation = true;
        }

        internal void BindInventoryEquipment(PlayerEquipment equipment)
        {
            _equipmentFeature = equipment;
        }

        public override void Init(PlayerController itemOwner, Renderer itemUI, ItemSlotType curSlotType)
        {
            base.Init(itemOwner, itemUI, curSlotType);
            if (!_equipmentFeature && ItemOwner)
                _equipmentFeature = (PlayerEquipment)ItemOwner.GetPlayerFeatureWithProperty(PlayerFeatureProperty.Equipment);

            if (_reloadController)
            {
                return;
            }
            _reloadController = GetComponent<WeaponControllerBase>();
            if (_reloadController)
            {
                _reloadController.OnReloadStateChanged += OnReloadStateChanged;
                destroyCancellationToken.Register(DisconnectReloadAnimation);
            }
        }

        private void OnReloadStateChanged(bool isReloading)
        {
            if (!ItemOwner || (isReloading && (!isActiveAndEnabled || GetCurrentSlotType() != ItemSlotType.Equipped)))
            {
                return;
            }
            if (!isReloading && !_isReloadAnimationPlaying)
            {
                return;
            }
            var animParamData = ItemOwner.PlayerAnimatorData.AnimParamData;
            if (animParamData)
            {
                animParamData.SetReloadParameter(ItemOwner.PlayerAnimator, isReloading);
            }
            _isReloadAnimationPlaying = isReloading;
        }

        private void DisconnectReloadAnimation()
        {
            OnReloadStateChanged(false);
            if (_reloadController)
            {
                _reloadController.OnReloadStateChanged -= OnReloadStateChanged;
            }
        }

        protected abstract void ConnectPlayerIA();
        protected abstract void DisConnectPlayerIA();

        public override ItemCategory Category => ItemCategory.Weapon;
    }
    public abstract class ResourceBase : ItemBase
    {
        public override void SetItemCountInSlot()
        {
            if (!ItemOwner)
            {
                return;
            }

            PlayerFeature feature = ItemOwner.GetPlayerFeatureWithProperty(PlayerFeatureProperty.Equipment);
            if(feature is not PlayerEquipment equipment)
            {
                Debug.LogError("ERROR: PlayerFeautre is not playerEquipment");
                return;
            }
            ItemData itemData = GetItemData();
            if (equipment && itemData)
            {
                equipment.SetItemCount(this, itemData.ItemCount);
            }
        }

        public override ItemCategory Category => ItemCategory.Resource;
    }
}
