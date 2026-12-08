using NaughtyAttributes;
using R3;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Player
{
    using KoiAI.Input;
    using KoiAI.Interact;
    using KoiAI.Item;
    using KoiAI.UI.HUD;

    [Serializable]
    public class PlayerEquipmentValueData : PlayerFeatureValueData
    {
        [SerializeField]
        private ItemPickUpSize _itemPickUpSize;
        [SerializeField, Min(0.1f)]
        private float _itemDropScale = 1f;

        public ItemPickUpSize ItemPickUpSize => _itemPickUpSize;
        public float ItemDropScale => Mathf.Max(0.1f, _itemDropScale);
    }

    [RequireComponent(typeof(ItemPickUpInteractable), typeof(ItemPickUpConditionBinder))]
    public class PlayerEquipment : PlayerFeature, IEquipmentProvider
    {
        [Serializable]
        private struct PlayerEquipmentPoint
        {
            #region 특성에 따른 장비 저장 위치정보
            [SerializeField]
            private ItemCategory _category;
            [SerializeField]
            private Transform _point;
            public readonly ItemCategory Category => _category;
            public readonly Transform Point => _point;
            #endregion

            public PlayerEquipmentPoint(ItemCategory category, Transform point)
            {
                _category = category;
                _point = point;
            }
        }

        [ReadOnly]
        [SerializeField]
        private PlayerEquipmentValueData _valueData;
        [SerializeField]
        private InventorySystem _inventorySystem;
        [SerializeField]
        private WeaponInfoControl _weaponInfoControl;
        [SerializeField]
        private ItemPropDropper _itemPropDropper;
        [SerializeField]
        private ItemProp _itemPropPrefab;
        [Header("장착된 아이템")]
        [SerializeField]
        private List<ItemData> _equipDatas = new();
        [Header("장착되지 않은 아이템 ")]
        [SerializeField]
        private List<ItemData> _notEquipDatas = new();
        [Header("장비 저장 위치")]
        [SerializeField]
        private List<PlayerEquipmentPoint> _itemParentPoints = new();

        private ItemPickUpInteractable _itemInteractable;
        private readonly Dictionary<ItemCategory, Transform> _dicItemParentPoint = new();
        private readonly StringBuilder _sb = new();
        private ItemBase _dropHoldItem;
        private bool _isDropHolding;
        public override PlayerFeatureProperty FeatureProperty => PlayerFeatureProperty.Equipment;
        public override void InitAutoInEnditor()
        {
            _inventorySystem = FindAnyObjectByType<InventorySystem>();
            _weaponInfoControl = FindAnyObjectByType<WeaponInfoControl>();
        }

        public override void Init(PlayerFeatureValueData playerFeatureValueData = null, PlayerFeatureExtensionData playerFeatureExtensionData = null)
        {
            PlayerSkin playerSkin = Owner.CurrentPlayerSkin;
            if (playerSkin == null)
            {
                return;
            }
            if (playerFeatureValueData is not PlayerEquipmentValueData valueData)
            {
                return;
            }
            _valueData = valueData;
            #region 아이템 생성 위치 초기화
            AddItemParent(ItemCategory.Weapon, playerSkin.WeaponPoint);
            AddItemParent(ItemCategory.Resource, playerSkin.ResoucePoint);
            #endregion

            #region 인스펙터 아이템 저장 위치 세팅
            for (int i = 0; i < _itemParentPoints.Count; i++)
            {
                _dicItemParentPoint.TryAdd(_itemParentPoints[i].Category, _itemParentPoints[i].Point);
            }
            #endregion

            #region 아이템 생성
            int equipDataCount = _equipDatas.Count;
            int notEquipDataCount = _notEquipDatas.Count;
            for (int i = 0; i < equipDataCount; i++)
            {
                Transform parent = _dicItemParentPoint[_equipDatas[i].ItemPrefab.Category];
                _inventorySystem.CreateAndPushItem(Owner, parent, ItemSlotType.Equipped, _equipDatas[i]);
            }

            for (int i = 0; i < notEquipDataCount; i++)
            {
                Transform parent = _dicItemParentPoint[_notEquipDatas[i].ItemPrefab.Category];
                _inventorySystem.CreateAndPushItem(Owner, parent, ItemSlotType.NotEquipped, _notEquipDatas[i]);
            }
            #endregion

            #region ItemInteractable 구독

            _itemInteractable = GetComponent<ItemPickUpInteractable>();
            _itemInteractable.OnInteract.Subscribe(itemPickUpEvent =>
            {
                _itemInteractable.SetInteractionResult(
                    PickUpItem(
                        itemPickUpEvent.ItemData,
                        ItemSlotType.NotEquipped,
                        itemPickUpEvent.SuppressDefaultAmmoCreation));
            }).AddTo(this);

            #endregion

            InputService.PlayerIA.Player.SelectItem_Equip.performed += OnSelectEquipItem;
            InputService.PlayerIA.Player.SelectItem_NotEquip.performed += OnSelectNotEquipItem;
            InputService.PlayerIA.Player.UseItem.performed += OnUseItem;
            InputService.PlayerIA.Player.DropItem.started += OnDropItem;
            InputService.PlayerIA.Player.DropItem.performed += OnDropItem;
            InputService.PlayerIA.Player.DropItem.canceled += OnDropItem;
            if (_inventorySystem.TryGetInventorySlot(ItemSlotType.NotEquipped, out var inventorySlot))
            {
                _maxSelectNotEquipIndex = inventorySlot.SlotData.SlotCount;
            }
        }

        public override void UpdateFeature() { }

        private void OnDestroy()
        {
            if (InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.DropItem.started -= OnDropItem;
            InputService.PlayerIA.Player.DropItem.performed -= OnDropItem;
            InputService.PlayerIA.Player.DropItem.canceled -= OnDropItem;
        }

        private void OnDropItem(InputAction.CallbackContext context)
        {
            if (context.started)
            {
                _dropHoldItem = GetSelectedItem();
                _isDropHolding = _dropHoldItem != null;
                return;
            }

            if (context.performed && _isDropHolding)
            {
                TryDropSelectedItem();
            }

            if (context.canceled || context.performed)
            {
                _dropHoldItem = null;
                _isDropHolding = false;
            }
        }

        private ItemBase GetSelectedItem()
        {
            Slot selectedSlot = GetSelectedSlot(ItemSlotType.NotEquipped);
            ItemBase selectedItem = selectedSlot ? selectedSlot.GetItem() : null;
            if (selectedItem != null)
            {
                return selectedItem;
            }

            selectedSlot = GetSelectedSlot(ItemSlotType.Equipped);
            return selectedSlot ? selectedSlot.GetItem() : null;
        }

        private void TryDropSelectedItem()
        {
            ItemBase selectedItem = GetSelectedItem();
            if (selectedItem == null || selectedItem != _dropHoldItem || _itemPropDropper == null)
            {
                return;
            }

            _itemPropDropper.SetRuntimeItemPropPrefab(_itemPropPrefab);

            ItemData itemData = selectedItem.GetItemData();
            float dropScale = _valueData != null ? _valueData.ItemDropScale : 1f;
            ItemPickUpSize ownerSize = _valueData != null ? _valueData.ItemPickUpSize : ItemPickUpSize.None;
            if (!_itemPropDropper.TryDropItemProp(
                itemData,
                Owner.transform.position,
                Owner.transform.forward,
                dropScale,
                ownerSize,
                IsAmmoWeapon(itemData)))
            {
                return;
            }

            TryDropRemainingAmmo(selectedItem, dropScale, ownerSize);

            if (selectedItem is WeaponBase && selectedItem.TryGetComponent(out WeaponControllerBase weaponController) && Owner.CurrentWeaponController == weaponController)
            {
                Owner.UnregisterWeaponController(weaponController);
                SetWeaponInfo(0, 0);
            }

            RemoveItemInSlot(selectedItem);
        }

        private static bool IsAmmoWeapon(ItemData itemData)
        {
            if (itemData == null || itemData.ItemPrefab == null)
            {
                return false;
            }
            return itemData.ItemPrefab is CannonItem || itemData.ItemPrefab is GunItem;
        }

        private void TryDropRemainingAmmo(ItemBase selectedItem, float dropScale, ItemPickUpSize ownerSize)
        {
            int remainingAmmoCount = 0;
            ItemData[] candidates = null;
            ItemData fallbackCandidate = null;

            if (selectedItem is CannonItem cannonItem)
            {
                remainingAmmoCount = cannonItem.RemainingAmmoCount;
                candidates = GetCannonAmmoCandidates(cannonItem.GetCannonData());
                if (candidates == null || candidates.Length == 0)
                {
                    CannonData cannonData = cannonItem.GetCannonData();
                    fallbackCandidate = cannonData != null ? cannonData.CannonBallData : null;
                }
            }
            else if (selectedItem is GunItem gunItem)
            {
                remainingAmmoCount = gunItem.RemainingAmmoCount;
                candidates = GetGunAmmoCandidates(gunItem.GetGunData());
                if (candidates == null || candidates.Length == 0)
                {
                    GunData gunData = gunItem.GetGunData();
                    fallbackCandidate = gunData != null ? gunData.BulletData : null;
                }
            }

            if (remainingAmmoCount <= 0)
            {
                return;
            }

            if (candidates != null && candidates.Length > 0)
            {
                TryDropAmmoCandidates(candidates, remainingAmmoCount, dropScale, ownerSize);
                return;
            }

            if (fallbackCandidate != null)
            {
                TryDropAmmoCandidates(
                    fallbackCandidate,
                    remainingAmmoCount,
                    dropScale,
                    ownerSize);
            }
        }

        private void TryDropAmmoCandidates(ItemData[] candidates, int remainingAmmoCount, float dropScale, ItemPickUpSize ownerSize)
        {
            int remaining = remainingAmmoCount;
            int propCount = 0;
            while (remaining > 0)
            {
                ItemData candidate = GetLargestAmmoCandidate(candidates, remaining);
                if (candidate == null)
                {
                    break;
                }

                int stackCount = remaining / candidate.ItemCount;
                propCount += stackCount;
                remaining -= stackCount * candidate.ItemCount;
            }

            if (remaining > 0)
            {
                Debug.Log($"잔여 탄약 {remaining}발을 기존 후보 데이터로 표현할 수 없습니다.");
            }

            Vector3 right = Vector3.ProjectOnPlane(Owner.transform.right, Vector3.up).normalized;
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.right;
            }

            remaining = remainingAmmoCount;
            int propIndex = 0;
            while (remaining > 0)
            {
                ItemData candidate = GetLargestAmmoCandidate(candidates, remaining);
                if (candidate == null)
                {
                    break;
                }

                int stackCount = remaining / candidate.ItemCount;
                for (int stack = 0; stack < stackCount; stack++)
                {
                    float horizontalOffset = (propIndex - (propCount - 1) * 0.5f) * 0.5f;
                    Vector3 dropOrigin = Owner.transform.position + right * horizontalOffset;
                    _itemPropDropper.TryDropItemProp(candidate, dropOrigin, Owner.transform.forward, dropScale, ownerSize);
                    propIndex++;
                }
                remaining -= stackCount * candidate.ItemCount;
            }
        }

        private void TryDropAmmoCandidates(ItemData candidate, int remainingAmmoCount, float dropScale, ItemPickUpSize ownerSize)
        {
            if (candidate == null || candidate.ItemCount <= 0)
            {
                return;
            }

            int propCount = remainingAmmoCount / candidate.ItemCount;
            int remaining = remainingAmmoCount - propCount * candidate.ItemCount;
            if (remaining > 0)
            {
                Debug.LogWarning(
                    $"잔여 탄약 {remaining}발을 기존 후보 데이터로 표현할 수 없습니다.",
                    this);
            }

            Vector3 right = Vector3.ProjectOnPlane(Owner.transform.right, Vector3.up).normalized;
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.right;
            }

            for (int i = 0; i < propCount; i++)
            {
                float horizontalOffset = (i - (propCount - 1) * 0.5f) * 0.5f;
                Vector3 dropOrigin = Owner.transform.position + right * horizontalOffset;
                _itemPropDropper.TryDropItemProp(candidate, dropOrigin, Owner.transform.forward, dropScale, ownerSize);
            }
        }

        private static ItemData GetLargestAmmoCandidate(ItemData[] candidates, int remainingAmmoCount)
        {
            ItemData largest = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                ItemData candidate = candidates[i];
                if (candidate == null || candidate.ItemCount <= 0 || candidate.ItemCount > remainingAmmoCount)
                {
                    continue;
                }
                if (largest == null || candidate.ItemCount > largest.ItemCount)
                {
                    largest = candidate;
                }
            }
            return largest;
        }

        private static ItemData[] GetCannonAmmoCandidates(CannonData cannonData)
        {
            if (cannonData == null)
            {
                return null;
            }
            if (cannonData.CannonBallDropData != null && cannonData.CannonBallDropData.Length > 0)
            {
                return cannonData.CannonBallDropData;
            }
            return null;
        }

        private static ItemData[] GetGunAmmoCandidates(GunData gunData)
        {
            if (gunData == null)
            {
                return null;
            }
            if (gunData.BulletDropData != null && gunData.BulletDropData.Length > 0)
            {
                return gunData.BulletDropData;
            }
            return null;
        }

        public bool PickUpItem(ItemData itemData, ItemSlotType slotType = ItemSlotType.NotEquipped)
        {
            return PickUpItem(itemData, slotType, false);
        }

        public bool PickUpItem(
            ItemData itemData,
            ItemSlotType slotType,
            bool suppressDefaultAmmoCreation)
        {
            if (itemData == null)
            {
                return false;
            }

            var itemList = GetItemList(slotType);
            bool isExistEmptySlot = IsExistEmptySlot(itemList, slotType);
            if (isExistEmptySlot)
            {
                Transform parent = _dicItemParentPoint[itemData.ItemPrefab.Category];
                bool registered = _inventorySystem.TryCreateAndPushItem(Owner, parent, slotType, itemData);
                if (registered)
                {
                    itemList.Add(itemData);
                    if (suppressDefaultAmmoCreation)
                    {
                        ItemBase pickedUpItem = _inventorySystem.GetLastCreatedItem(slotType);
                        if (pickedUpItem is WeaponBase weapon)
                        {
                            weapon.SuppressDefaultAmmoCreation();
                        }
                    }
                    return true;
                }
            }

            return false;
        }

        private List<ItemData> GetItemList(ItemSlotType itemSlotType)
        {
            switch (itemSlotType)
            {
                case ItemSlotType.Equipped:
                    {
                        return _equipDatas;
                    }
                case ItemSlotType.NotEquipped:
                    {
                        return _notEquipDatas;
                    }
                default:
                    return null;
            }
        }

        private void OnUseItem(InputAction.CallbackContext context)
        {
            if (context.performed)
            {
                Slot selectedSlot = GetSelectedSlot(ItemSlotType.NotEquipped);
                if (!selectedSlot)
                    return;
                ItemBase item = selectedSlot.GetItem();
                if (item != null)
                {
                    if (item is WeaponBase weapon && !weapon.CanOwnerUseWeapon)
                    {
                        return;
                    }
                    item.UseItem();
                }
            }
        }

        public void SetItemCount(ItemBase item, int count)
        {
            if (!item)
            {
                return;
            }

            Slot slot = _inventorySystem.GetSlotWithItem(item);
            if (slot)
            {
                _sb.Append(count);
                slot.SetItemCountText(_sb);
                _sb.Clear();
            }
        }

        public void EquipItem(ItemBase item)
        {
            ItemData itemData = item.GetItemData();
            if (!_notEquipDatas.Contains(itemData))
            {
                return;
            }
            _notEquipDatas.Remove(item.GetItemData());
            _equipDatas.Add(item.GetItemData());
        }

        private int _curSelectNotEquipIndex = 0;
        private int _maxSelectNotEquipIndex = 0;
        private void OnSelectNotEquipItem(InputAction.CallbackContext context)
        {
            if (context.performed)
            {
                float value = context.ReadValue<float>();
                int iValue = Mathf.RoundToInt(value);
                _curSelectNotEquipIndex += iValue;
                if (_curSelectNotEquipIndex < 0)
                {
                    _curSelectNotEquipIndex = _maxSelectNotEquipIndex - 1;
                }
                _curSelectNotEquipIndex %= _maxSelectNotEquipIndex;

                int prevSelectedIndex = _inventorySystem.FindSelectedIndex(ItemSlotType.NotEquipped);
                _inventorySystem.DeSelectItemSlot(ItemSlotType.NotEquipped, prevSelectedIndex);
                _inventorySystem.SelectItemSlot(ItemSlotType.NotEquipped, _curSelectNotEquipIndex);
            }
        }

        private void OnSelectEquipItem(InputAction.CallbackContext context)
        {
            if (context.performed)
            {
                float value = context.ReadValue<float>();
                int curSelectedIndex = Mathf.RoundToInt(value - 1);
                if (curSelectedIndex < 0)
                    return;
                int prevSelectedIndex = _inventorySystem.FindSelectedIndex(ItemSlotType.Equipped);
                _inventorySystem.DeSelectItemSlot(ItemSlotType.Equipped, prevSelectedIndex);
                _inventorySystem.SelectItemSlot(ItemSlotType.Equipped, curSelectedIndex);

                _inventorySystem.TryGetInventorySlot(ItemSlotType.Equipped, out var inventorySlot);
                Slot slot = _inventorySystem.FindSlotWithIndex(inventorySlot, curSelectedIndex);
                if (!slot)
                {
                    return;
                }
                if (slot.IsEmpty())
                {
                    SetWeaponInfo(0, 0);
                }
                else if (slot.GetItem() is WeaponBase weapon)
                {
                    if (!weapon.CanOwnerUseWeapon)
                    {
                        SetOtherCharacterWeaponInfo(weapon.OwnerDisplayName);
                    }
                    else
                    {
                        weapon.RefreshWeaponInfoUI();
                    }
                }
            }
        }

        public void PushItemInSlot(ItemBase item, ItemSlotType slotTypeToPush)
        {
            Slot curSlot = _inventorySystem.GetSlotWithItem(item);
            if (curSlot == null)
            {
                return;
            }
            _inventorySystem.PushItem(curSlot, slotTypeToPush);
        }

        public void CreateAndPushItemInSlot(ItemSlotType slotTypeToPush, ItemData itemData)
        {
            if (itemData == null)
            {
                return;
            }
            IList<ItemData> itemList = GetItemList(slotTypeToPush);
            if (itemList == null)
            {
                return;
            }

            itemList.Add(itemData);
            Transform itemParent = GetItemParent(itemData.ItemPrefab.Category);
            _inventorySystem.CreateAndPushItem(Owner, itemParent, slotTypeToPush, itemData);
        }

        public void RemoveItemInSlot(ItemBase item)
        {
            Slot slot = _inventorySystem.GetSlotWithItem(item);
            ItemSlotType itemSlotType = item.GetCurrentSlotType();

            IList<ItemData> itemDatas = GetItemList(itemSlotType);
            ItemData itemData = item.GetItemData();
            if (itemDatas == null || itemData == null || slot == null)
            {
                return;
            }
            itemDatas.Remove(itemData);
            _inventorySystem.RemoveItem(slot, itemSlotType);
        }

        public void SetWeaponInfo(int curCount, int remainingCount)
        {
            if (!_weaponInfoControl || _sb == null)
            {
                return;
            }
            _sb.Append(curCount);
            _weaponInfoControl.SetCurCountText(_sb);
            _sb.Clear();
            _sb.Append(remainingCount);
            _weaponInfoControl.SetRemainingCountText(_sb);
            _sb.Clear();
        }

        public void SetOtherCharacterWeaponInfo(string ownerName)
        {
            if (!_weaponInfoControl)
            {
                return;
            }
            _weaponInfoControl.SetOtherOwnerWeaponText(ownerName);
        }

        public void RefreshSelectedEquippedWeaponInfo()
        {
            Slot slot = GetSelectedSlot(ItemSlotType.Equipped);
            if (!slot || slot.IsEmpty())
            {
                SetWeaponInfo(0, 0);
                return;
            }

            if (slot.GetItem() is WeaponBase weapon)
            {
                if (!weapon.CanOwnerUseWeapon)
                {
                    weapon.CancelAimingIfNeeded();
                    SetOtherCharacterWeaponInfo(weapon.OwnerDisplayName);
                }
                else
                {
                    weapon.RefreshWeaponInfoUI();
                }
            }
        }

        public Slot GetSelectedSlot(ItemSlotType itemSlotType)
        {
            int selectedIndex = _inventorySystem.FindSelectedIndex(itemSlotType);
            bool bGet = _inventorySystem.TryGetInventorySlot(itemSlotType, out var inventorySlot);
            if (!bGet)
            {
                return null;
            }
            Slot selectedSlot = _inventorySystem.FindSlotWithIndex(inventorySlot, selectedIndex);
            return selectedSlot;
        }


        private void AddItemParent(ItemCategory category, Transform parent)
        {
            PlayerEquipmentPoint point = new PlayerEquipmentPoint(category, parent);
            _itemParentPoints.Add(point);
            _dicItemParentPoint.TryAdd(point.Category, point.Point);
        }

        public Transform GetItemParent(ItemCategory category)
        {
            if (_dicItemParentPoint.TryGetValue(category, out Transform parent))
            {
                return parent;
            }
            return null;
        }

        public bool IsExistSameID(ItemBase item, ItemSlotType slotTypeToFind)
        {
            var itemList = GetItemList(slotTypeToFind);
            for (int i = 0; i < itemList.Count; i++)
            {
                if (itemList[i].ItemId == item.GetItemData().ItemId)
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsExistEmptySlot(List<ItemData> itemList, ItemSlotType slotType)
        {
            return GetRemainingSlotCountFor(slotType) > 0;
        }

        public void RefreshItemPickUpCondition(ItemPickUpCondition currentConditionData, ItemPickUpCondition compareCondition)
        {
            if (currentConditionData == null)
            {
                return;
            }

            int remainingSlotCount = GetRemainingSlotCount();

            var conditionSlotCountData = currentConditionData.slotCountCompareCondition;
            conditionSlotCountData.SetCompareValue(remainingSlotCount);
            currentConditionData.slotCountCompareCondition = conditionSlotCountData;

            var conditionItemSizeData = currentConditionData.itemSizeCompareCondition;
            conditionItemSizeData.SetCompareValue(ItemPickUpSize);
            currentConditionData.itemSizeCompareCondition = conditionItemSizeData;
        }

        public int GetMaxSlotCount()
        {
            if (_inventorySystem != null &&
                _inventorySystem.TryGetInventorySlot(ItemSlotType.NotEquipped, out var inventorySlot) &&
                inventorySlot != null &&
                inventorySlot.SlotData != null)
            {
                return inventorySlot.SlotData.SlotCount;
            }
            return 0;
        }

        private int GetRemainingSlotCountFor(ItemSlotType slotType)
        {
            if (_inventorySystem == null ||
                !_inventorySystem.TryGetInventorySlot(slotType, out var inventorySlot) ||
                inventorySlot == null ||
                inventorySlot.SlotList == null)
            {
                return 0;
            }

            int remainingCount = 0;
            for (int i = 0; i < inventorySlot.SlotList.Count; i++)
            {
                if (inventorySlot.SlotList[i].IsEmpty())
                {
                    remainingCount++;
                }
            }
            return remainingCount;
        }

        public int GetRemainingSlotCount() => GetRemainingSlotCountFor(ItemSlotType.NotEquipped);


        public ItemPickUpSize ItemPickUpSize => _valueData != null ? _valueData.ItemPickUpSize : ItemPickUpSize.None;
        public float ItemDropScale => _valueData != null ? _valueData.ItemDropScale : 1f;
    }
}
