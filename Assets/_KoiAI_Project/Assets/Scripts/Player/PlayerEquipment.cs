using NaughtyAttributes;
using R3;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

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
        private ItemPickUpInteractable _companionItemInteractable;
        private readonly Dictionary<ItemCategory, Transform> _dicItemParentPoint = new();
        private readonly StringBuilder _sb = new();
        private ItemBase _dropHoldItem;
        private bool _isDropHolding;
        private Slot _companionWeaponSlot;
        private Slot _koiSelectedWeaponSlot;
        private Slot _roiSelectedWeaponSlot;
        private PlayerController _activePlayer;
        private PlayerController _roiPlayer;
        private Transform _roiWeaponAttachPoint;

        public PlayerController ActivePlayer => _activePlayer ? _activePlayer : Owner;
        private PlayerController CompanionPlayer => ActivePlayer == Owner ? _roiPlayer : Owner;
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
                    TryHandleCharacterPickUp(Owner, itemPickUpEvent));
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

        private void Update()
        {
            if (_companionWeaponSlot && _companionWeaponSlot.IsSelected() &&
                _companionWeaponSlot.WeaponOwner == _activePlayer &&
                _companionWeaponSlot.ExternalWeapon is GunController gun && gun.IsFireLoading())
            {
                RefreshExternalGunInfo(gun);
            }
        }

        private void OnDestroy()
        {
            if (_companionWeaponSlot && _companionWeaponSlot.ExternalWeapon)
                _companionWeaponSlot.ExternalWeapon.OnReloadStateChanged -= OnCompanionReloadStateChanged;
            if (InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.DropItem.started -= OnDropItem;
            InputService.PlayerIA.Player.DropItem.performed -= OnDropItem;
            InputService.PlayerIA.Player.DropItem.canceled -= OnDropItem;
            InputService.PlayerIA.Player.SelectItem_Equip.performed -= OnSelectEquipItem;
            InputService.PlayerIA.Player.SelectItem_NotEquip.performed -= OnSelectNotEquipItem;
            InputService.PlayerIA.Player.UseItem.performed -= OnUseItem;
        }

        private void OnDropItem(InputAction.CallbackContext context)
        {
            if (!ActivePlayer || !ActivePlayer.isActiveAndEnabled)
            {
                _dropHoldItem = null;
                _isDropHolding = false;
                return;
            }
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
            int runtimeDropCount = selectedItem is HealPotionItem healPotion ? healPotion.CurrentCount : 0;
            PlayerController activePlayer = ActivePlayer;
            if (!activePlayer || !_itemPropDropper.TryDropItemProp(
                itemData,
                activePlayer.transform.position,
                activePlayer.transform.forward,
                dropScale,
                ownerSize,
                IsAmmoWeapon(itemData),
                runtimeDropCount))
            {
                return;
            }

            TryDropRemainingAmmo(selectedItem, dropScale, ownerSize);

            if (selectedItem is WeaponBase && selectedItem.TryGetComponent(out WeaponControllerBase weaponController) && activePlayer.CurrentWeaponController == weaponController)
            {
                activePlayer.UnregisterWeaponController(weaponController);
                SetWeaponInfo(0, 0);
            }

            RemoveItemInSlot(selectedItem);
            RefreshCompanionWeaponTexts();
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
            return PickUpItem(itemData, slotType, false, 0);
        }

        public bool PickUpItem(
            ItemData itemData,
            ItemSlotType slotType,
            bool suppressDefaultAmmoCreation)
        {
            return PickUpItem(itemData, slotType, suppressDefaultAmmoCreation, 0);
        }

        public bool PickUpItem(
            ItemData itemData,
            ItemSlotType slotType,
            bool suppressDefaultAmmoCreation,
            int runtimeItemCount)
        {
            if (itemData == null)
            {
                return false;
            }

            if (itemData is HealPotionData healPotionData)
            {
                return TryPickUpHealPotion(healPotionData, slotType, runtimeItemCount);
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
                    RefreshCompanionWeaponTexts();
                    return true;
                }
            }

            return false;
        }

        private bool TryPickUpHealPotion(HealPotionData potionData, ItemSlotType slotType, int runtimeItemCount)
        {
            if (potionData == null || potionData.ItemPrefab == null || _inventorySystem == null)
            {
                return false;
            }

            int amountToAdd = runtimeItemCount > 0 ? runtimeItemCount : potionData.ItemCount;
            if (amountToAdd <= 0)
            {
                return false;
            }

            if (!_inventorySystem.TryGetInventorySlot(slotType, out var inventorySlot) || inventorySlot?.SlotList == null)
            {
                return false;
            }

            var itemList = GetItemList(slotType);
            if (itemList == null)
            {
                return false;
            }

            int totalAvailableSpace = 0;
            int maxStack = potionData.MaxStackCount;
            for (int i = 0; i < inventorySlot.SlotList.Count; i++)
            {
                Slot slot = inventorySlot.SlotList[i];
                if (slot == null)
                {
                    continue;
                }

                if (slot.IsEmpty())
                {
                    totalAvailableSpace += maxStack;
                }
                else if (slot.GetItem() is HealPotionItem existingPotion && existingPotion.HasRemainingStackSpace)
                {
                    totalAvailableSpace += Mathf.Max(0, existingPotion.MaxStackCount - existingPotion.CurrentCount);
                }
            }

            if (totalAvailableSpace < amountToAdd)
            {
                return false;
            }

            int remaining = amountToAdd;
            for (int i = 0; i < inventorySlot.SlotList.Count && remaining > 0; i++)
            {
                Slot slot = inventorySlot.SlotList[i];
                if (slot != null && slot.GetItem() is HealPotionItem existingPotion && existingPotion.HasRemainingStackSpace)
                {
                    if (existingPotion.TryAddStack(remaining, out int added))
                    {
                        remaining -= added;
                    }
                }
            }

            if (remaining > 0)
            {
                Transform parent = _dicItemParentPoint[potionData.ItemPrefab.Category];
                while (remaining > 0)
                {
                    int chunk = Mathf.Min(remaining, maxStack);
                    if (!_inventorySystem.TryCreateAndPushItem(Owner, parent, slotType, potionData))
                    {
                        break;
                    }

                    itemList.Add(potionData);
                    if (_inventorySystem.GetLastCreatedItem(slotType) is HealPotionItem createdPotion)
                    {
                        createdPotion.InitializeStackCount(chunk);
                    }
                    remaining -= chunk;
                }
            }

            RefreshCompanionWeaponTexts();
            return remaining < amountToAdd;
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
            if (!context.performed)
            {
                return;
            }

            Slot selectedSlot = GetSelectedSlot(ItemSlotType.NotEquipped);
            ItemBase item = selectedSlot ? selectedSlot.GetItem() : null;
            if (!item)
            {
                return;
            }

            if (!ActivePlayer || !ActivePlayer.isActiveAndEnabled || !item.TryUseItem())
            {
                selectedSlot.PlayUseBlockedFeedback();
                return;
            }

            RefreshCompanionWeaponTexts();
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
            if (!ActivePlayer || !ActivePlayer.isActiveAndEnabled)
                return;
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
                TrySelectEquipSlot(Mathf.RoundToInt(context.ReadValue<float>() - 1));
            }
        }

        private bool TrySelectEquipSlot(int index)
        {
            PlayerController activePlayer = ActivePlayer;
            if (!activePlayer || !activePlayer.isActiveAndEnabled || index < 0 ||
                !_inventorySystem.TryGetInventorySlot(ItemSlotType.Equipped, out var inventorySlot))
                return false;

            Slot slot = _inventorySystem.FindSlotWithIndex(inventorySlot, index);
            if (!slot || !slot.gameObject.activeInHierarchy)
                return false;

            if (activePlayer == Owner &&
                (slot == _companionWeaponSlot || slot.ExternalWeapon is SwordController))
                return false;

            PlayerController companion = CompanionPlayer;
            bool isCompanionAlive = companion && !IsPlayerDead(companion);
            Slot companionSlot = isCompanionAlive ? GetCharacterWeaponSlot(companion) : null;
            if (companionSlot == slot)
                return false;

            int previousIndex = _inventorySystem.FindSelectedIndex(ItemSlotType.Equipped);
            Slot previousSlot = _inventorySystem.FindSlotWithIndex(inventorySlot, previousIndex);
            if (previousSlot == _companionWeaponSlot && previousSlot.ExternalWeapon &&
                activePlayer.CurrentWeaponController == previousSlot.ExternalWeapon)
            {
                activePlayer.UnregisterWeaponController(previousSlot.ExternalWeapon);
            }
            _inventorySystem.DeSelectItemSlot(ItemSlotType.Equipped, previousIndex);

            if (slot.GetItem() is WeaponBase selectedWeapon)
                AttachWeaponToPlayer(selectedWeapon, activePlayer);

            _inventorySystem.SelectItemSlot(ItemSlotType.Equipped, index);
            SetCharacterWeaponSlot(activePlayer, slot);
            if (slot == _companionWeaponSlot && slot.ExternalWeapon)
                activePlayer.RegisterWeaponController(slot.ExternalWeapon);

            if (slot.IsEmpty())
            {
                if (activePlayer.CurrentWeaponController)
                    activePlayer.UnregisterWeaponController(activePlayer.CurrentWeaponController);
                SetWeaponInfo(0, 0);
            }
            else
            {
                RefreshSelectedEquippedWeaponInfo();
            }
            RefreshCompanionWeaponTexts();
            return true;
        }

        public bool RegisterCompanionWeapon(PlayerController companion, WeaponControllerBase weapon, Transform attachPoint = null)
        {
            if (companion)
            {
                EnsureCompanionPickupInteractable(companion);
            }
            if (_companionWeaponSlot)
                return true;
            if (!companion || !_inventorySystem ||
                !_inventorySystem.TryGetInventorySlot(ItemSlotType.Equipped, out var inventorySlot))
            {
                Debug.LogError("동료 무기 슬롯에 필요한 캐릭터 또는 인벤토리 참조가 없습니다.", this);
                return false;
            }
            _roiPlayer = companion;
            _roiWeaponAttachPoint = attachPoint ? attachPoint : (weapon ? weapon.transform.parent : null);
            _companionWeaponSlot = inventorySlot.AddExternalWeaponSlot(companion, weapon);
            _roiSelectedWeaponSlot ??= _companionWeaponSlot;
            _companionWeaponSlot.gameObject.SetActive(ActivePlayer == _roiPlayer);
            RebuildEquippedLayout(inventorySlot);
            if (weapon)
            {
                weapon.OnReloadStateChanged += OnCompanionReloadStateChanged;
            }
            RefreshCompanionWeaponTexts();
            return true;
        }

        private void OnCompanionReloadStateChanged(bool isReloading)
        {
            if (_companionWeaponSlot && _companionWeaponSlot.IsSelected() &&
                _companionWeaponSlot.WeaponOwner == _activePlayer &&
                _companionWeaponSlot.ExternalWeapon is GunController gun)
            {
                RefreshExternalGunInfo(gun);
            }
        }

        private void RefreshExternalGunInfo(GunController gun)
        {
            if (gun.IsFireLoading())
                SetWeaponInfo(gun.CurBallLoadCount, gun.RemainingBallLoadCount);
            else
                SetWeaponInfo(gun.CurBallCount, gun.RemainingBallCount);
        }

        private readonly List<ItemProp> _bossDrops = new();

        internal System.Action CaptureBossItems()
        {
            if (_itemPropDropper != null)
                _itemPropDropper.RuntimeItemDropped += OnBossItemDropped;
            var items = new List<(ItemSlotType Type, Slot Slot, ItemData Data, PlayerController Owner,
                Transform Parent, int Count, int Loaded, int Reserve, bool SuppressDefaultAmmo)>();
            var equipped = new List<ItemData>(_equipDatas);
            var unequipped = new List<ItemData>(_notEquipDatas);
            var koiWeapon = _koiSelectedWeaponSlot;
            var roiWeapon = _roiSelectedWeaponSlot;
            var active = ActivePlayer;
            var activeWeapon = GetSelectedSlot(ItemSlotType.Equipped);
            int selectedItem = _inventorySystem.FindSelectedIndex(ItemSlotType.NotEquipped);
            var externalGun = _companionWeaponSlot ? _companionWeaponSlot.ExternalWeapon as GunController : null;
            int externalLoaded = externalGun ? externalGun.CurBallCount : 0;
            int externalReserve = externalGun ? externalGun.RemainingBallCount : 0;

            foreach (var type in new[] { ItemSlotType.Equipped, ItemSlotType.NotEquipped })
            {
                if (!_inventorySystem.TryGetInventorySlot(type, out var inventory))
                    continue;
                foreach (var slot in inventory.SlotList)
                {
                    if (!slot.GetItem())
                        continue;
                    ItemBase item = slot.GetItem();
                    int count = item is HealPotionItem potion ? potion.CurrentCount : 0;
                    int loaded = 0, reserve = 0;
                    if (item.TryGetComponent(out GunController gun))
                        (loaded, reserve) = (gun.CurBallCount, gun.RemainingBallCount);
                    else if (item.TryGetComponent(out CannonController cannon))
                        (loaded, reserve) = (cannon.CurBallCount, cannon.RemainingBallCount);
                    bool suppressDefaultAmmo = item is WeaponBase weapon && weapon.SuppressDefaultAmmoCreationEnabled;
                    items.Add((type, slot, item.GetItemData(), item.ItemOwner, item.transform.parent,
                        count, loaded, reserve, suppressDefaultAmmo));
                }
            }

            return () =>
            {
                foreach (var drop in _bossDrops)
                {
                    if (drop)
                    {
                        drop.gameObject.SetActive(false);
                        Destroy(drop.gameObject);
                    }
                }
                _bossDrops.Clear();

                foreach (var type in new[] { ItemSlotType.Equipped, ItemSlotType.NotEquipped })
                {
                    if (!_inventorySystem.TryGetInventorySlot(type, out var inventory))
                        continue;
                    foreach (var slot in inventory.SlotList)
                    {
                        // PushItem uses the slot's selection state to activate the new weapon.
                        if (type == ItemSlotType.Equipped)
                            slot.DeSelect();

                        var item = slot.GetItem();
                        if (!item)
                            continue;
                        if (type != ItemSlotType.Equipped)
                            item.SetItemActive(false);
                        if (item.TryGetComponent(out WeaponControllerBase controller))
                            controller.ReleaseProjectilePool();
                        _inventorySystem.RemoveItem(slot, type);
                    }
                }

                _equipDatas.Clear();
                _equipDatas.AddRange(equipped);
                _notEquipDatas.Clear();
                _notEquipDatas.AddRange(unequipped);

                foreach (var entry in items)
                {
                    var item = _inventorySystem.CreateAndPushItemAt(entry.Owner, entry.Parent, entry.Type, entry.Data,
                        entry.Slot, this);
                    if (item is HealPotionItem potion)
                        potion.InitializeStackCount(entry.Count);
                    if (entry.SuppressDefaultAmmo && item is WeaponBase weapon)
                        weapon.SuppressDefaultAmmoCreation();
                    if (item && item.TryGetComponent(out GunController gun))
                        gun.RestoreBossAmmo(entry.Loaded, entry.Reserve);
                    else if (item && item.TryGetComponent(out CannonController cannon))
                        cannon.RestoreBossAmmo(entry.Loaded, entry.Reserve);
                }

                if (externalGun)
                    externalGun.RestoreBossAmmo(externalLoaded, externalReserve);
                _koiSelectedWeaponSlot = active == Owner ? activeWeapon : koiWeapon;
                _roiSelectedWeaponSlot = active == _roiPlayer ? activeWeapon : roiWeapon;
                _inventorySystem.DeSelectItemSlot(ItemSlotType.NotEquipped,
                    _inventorySystem.FindSelectedIndex(ItemSlotType.NotEquipped));
                _curSelectNotEquipIndex = Mathf.Max(0, selectedItem);
                _inventorySystem.SelectItemSlot(ItemSlotType.NotEquipped, selectedItem);
                SetActiveCharacter(active);

                PlayerController companion = CompanionPlayer;
                Slot companionSlot = GetCharacterWeaponSlot(companion);
                if (companion == _roiPlayer && (!companionSlot || companionSlot.IsEmpty()) && _companionWeaponSlot)
                {
                    companionSlot = _companionWeaponSlot;
                    _roiSelectedWeaponSlot = _companionWeaponSlot;
                }
                if (companionSlot && companionSlot != GetSelectedSlot(ItemSlotType.Equipped))
                {
                    if (companionSlot.ExternalWeapon is SwordController companionSword)
                    {
                        companionSword.CancelActiveAttack(exitAnimatorState: true);
                        companionSlot.SetItemInSlotActive(true);
                        if (companion)
                            companion.RegisterWeaponController(companionSword);
                    }
                    else
                    {
                        companionSlot.SetItemInSlotActive(true);
                        if (companionSlot.ExternalWeapon)
                            companion.RegisterWeaponController(companionSlot.ExternalWeapon);
                    }
                }
            };
        }

        private void OnBossItemDropped(ItemProp drop)
        {
            _bossDrops.RemoveAll(item => !item);
            _bossDrops.Add(drop);
        }

        internal void EndBossItemTracking()
        {
            if (_itemPropDropper != null)
                _itemPropDropper.RuntimeItemDropped -= OnBossItemDropped;
            _bossDrops.Clear();
        }

        public void SetActiveCharacter(PlayerController activePlayer)
        {
            if (!activePlayer || !_inventorySystem ||
                !_inventorySystem.TryGetInventorySlot(ItemSlotType.Equipped, out var inventorySlot))
            {
                Debug.LogError("활성 캐릭터 또는 무기 인벤토리 참조가 없습니다.", this);
                return;
            }

            PlayerController previousPlayer = ActivePlayer;
            Slot previous = inventorySlot.SelectedSlot;
            if (previous && previous.IsSelected())
            {
                SetCharacterWeaponSlot(previousPlayer, previous);
                if (previousPlayer != activePlayer)
                {
                    if (previous.GetItem() is WeaponBase previousWeapon)
                        previousWeapon.CancelAimingIfNeeded();

                    if (previous == _companionWeaponSlot && previous.ExternalWeapon is SwordController previousSword)
                    {
                        previousSword.CancelActiveAttack(exitAnimatorState: true);
                        if (previousPlayer && previousPlayer.CurrentWeaponController != previousSword)
                            previousPlayer.RegisterWeaponController(previousSword);
                        previous.DeSelectKeepingItemActive();
                    }
                    else
                    {
                        previous.DeSelectKeepingItemActive();
                    }
                }
                else
                {
                    previous.DeSelectKeepingItemActive();
                }
            }

            _activePlayer = activePlayer;
            if (activePlayer != Owner)
            {
                EnsureCompanionPickupInteractable(activePlayer);
            }
            if (Health.HealthBarManager.Instance != null && activePlayer.TryGetComponent(out Health.Health activeHealth))
            {
                Health.HealthBarManager.Instance.RebindPlayerHealthBar(activeHealth);
            }
            if (_companionWeaponSlot)
                _companionWeaponSlot.gameObject.SetActive(activePlayer != Owner);
            RebuildEquippedLayout(inventorySlot);

            Slot target = GetCharacterWeaponSlot(activePlayer);
            if (activePlayer == Owner &&
                target && (target == _companionWeaponSlot || target.ExternalWeapon is SwordController))
            {
                target = null;
            }
            if (!target)
            {
                target = activePlayer == Owner
                    ? (inventorySlot.SlotList != null && inventorySlot.SlotList.Count > 0 ? inventorySlot.SlotList[0] : null)
                    : _companionWeaponSlot;
            }

            if (target)
            {
                if (target.GetItem() is WeaponBase targetWeapon)
                    AttachWeaponToPlayer(targetWeapon, activePlayer);
                inventorySlot.SelectSlot(target);
                SetCharacterWeaponSlot(activePlayer, target);
                if (target == _companionWeaponSlot)
                {
                    if (target.ExternalWeapon)
                        activePlayer.RegisterWeaponController(target.ExternalWeapon);
                    else if (activePlayer.CurrentWeaponController)
                        activePlayer.UnregisterWeaponController(activePlayer.CurrentWeaponController);
                }
            }
            else
            {
                SetWeaponInfo(0, 0);
            }
            RefreshSelectedEquippedWeaponInfo();
            RefreshCompanionWeaponTexts();
        }

        private Slot GetCharacterWeaponSlot(PlayerController player)
        {
            if (!player)
                return null;
            if (player == Owner)
            {
                if (!_koiSelectedWeaponSlot && _inventorySystem &&
                    _inventorySystem.TryGetInventorySlot(ItemSlotType.Equipped, out var inventorySlot))
                {
                    _koiSelectedWeaponSlot = inventorySlot.SelectedSlot;
                }
                return _koiSelectedWeaponSlot;
            }
            if (player == _roiPlayer)
                return _roiSelectedWeaponSlot;
            return null;
        }

        private void SetCharacterWeaponSlot(PlayerController player, Slot slot)
        {
            if (player == Owner)
                _koiSelectedWeaponSlot = slot;
            else if (player == _roiPlayer)
                _roiSelectedWeaponSlot = slot;
        }

        internal bool TryPrepareWeaponUse(WeaponBase weapon, out bool isDuplicate)
        {
            isDuplicate = false;
            if (!ActivePlayer || !ActivePlayer.isActiveAndEnabled || !weapon.GetItemData())
            {
                return false;
            }

            isDuplicate = IsExistSameID(weapon, ItemSlotType.Equipped);
            if (isDuplicate)
            {
                return true;
            }

            if (GetRemainingSlotCountFor(ItemSlotType.Equipped) == 0)
            {
                return false;
            }

            AttachWeaponToPlayer(weapon, ActivePlayer);
            return true;
        }

        private void AttachWeaponToPlayer(WeaponBase weapon, PlayerController targetPlayer)
        {
            if (!weapon || !targetPlayer)
                return;

            Transform targetParent = targetPlayer == Owner
                ? GetItemParent(ItemCategory.Weapon)
                : _roiWeaponAttachPoint;

            if (targetParent && weapon.transform.parent != targetParent)
            {
                weapon.transform.SetParent(targetParent, false);
                weapon.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            if (weapon.ItemOwner != targetPlayer)
                weapon.SetItemOwner(targetPlayer);
        }

        private static void RebuildEquippedLayout(InventorySystem.InventorySlot inventorySlot)
        {
            if (inventorySlot?.SlotParent is RectTransform slotParentRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(slotParentRect);
            }
        }

        public void CancelCurrentWeaponAim()
        {
            Slot selectedSlot = GetSelectedSlot(ItemSlotType.Equipped);
            if (!selectedSlot)
            {
                return;
            }

            if (selectedSlot.GetItem() is WeaponBase selectedWeapon)
            {
                selectedWeapon.CancelAimingIfNeeded();
            }

            if (selectedSlot.ExternalWeapon is SwordController selectedSword)
            {
                selectedSword.CancelActiveAttack(exitAnimatorState: true);
            }
        }

        private bool TryHandleCharacterPickUp(PlayerController character, ItemPickUpEvent itemPickUpEvent)
        {
            if (!character || character != ActivePlayer || !character.isActiveAndEnabled)
            {
                return false;
            }

            if (character.TryGetComponent(out Health.Health characterHealth) && characterHealth.IsDead)
            {
                return false;
            }

            return PickUpItem(
                itemPickUpEvent.ItemData,
                ItemSlotType.NotEquipped,
                itemPickUpEvent.SuppressDefaultAmmoCreation,
                itemPickUpEvent.RuntimeItemCount);
        }

        private void EnsureCompanionPickupInteractable(PlayerController companion)
        {
            if (!companion || companion == Owner)
            {
                return;
            }

            if (!companion.TryGetComponent(out ItemPickUpConditionBinder binder))
            {
                binder = companion.gameObject.AddComponent<ItemPickUpConditionBinder>();
            }
            binder.AddProvider(this);

            if (!companion.TryGetComponent(out ItemPickUpInteractable interactable))
            {
                interactable = companion.gameObject.AddComponent<ItemPickUpInteractable>();
            }

            interactable.ConfigureRuntime(binder, _itemInteractable ? _itemInteractable.MainSFXTarget : null);

            if (_companionItemInteractable == interactable)
            {
                return;
            }

            _companionItemInteractable = interactable;
            _companionItemInteractable.OnInteract.Subscribe(itemPickUpEvent =>
            {
                _companionItemInteractable.SetInteractionResult(
                    TryHandleCharacterPickUp(companion, itemPickUpEvent));
            }).AddTo(this);
        }

        public void RefreshCompanionWeaponTexts()
        {
            if (!_inventorySystem || !_inventorySystem.TryGetInventorySlot(ItemSlotType.Equipped, out var inventorySlot) ||
                inventorySlot.SlotList == null)
                return;

            PlayerController companion = CompanionPlayer;
            bool isCompanionAlive = companion && !IsPlayerDead(companion);
            Slot companionSlot = isCompanionAlive ? GetCharacterWeaponSlot(companion) : null;
            foreach (Slot slot in inventorySlot.SlotList)
                slot.RefreshCompanionWeaponText(isCompanionAlive ? companion : null, companionSlot);
        }

        private static bool IsPlayerDead(PlayerController player)
        {
            return player != null &&
                   player.TryGetComponent(out Health.Health health) &&
                   health.IsDead;
        }

        public void PushItemInSlot(ItemBase item, ItemSlotType slotTypeToPush)
        {
            Slot curSlot = _inventorySystem.GetSlotWithItem(item);
            if (curSlot == null)
            {
                return;
            }
            _inventorySystem.PushItem(curSlot, slotTypeToPush);
            RefreshCompanionWeaponTexts();
        }

        public bool TryCreateAndPushItemInSlot(ItemSlotType slotTypeToPush, ItemData itemData)
        {
            if (!itemData || !itemData.ItemPrefab)
            {
                return false;
            }

            IList<ItemData> itemList = GetItemList(slotTypeToPush);
            if (itemList == null)
            {
                return false;
            }

            Transform itemParent = GetItemParent(itemData.ItemPrefab.Category);
            if (!_inventorySystem.TryCreateAndPushItem(Owner, itemParent, slotTypeToPush, itemData))
            {
                return false;
            }

            itemList.Add(itemData);
            return true;
        }

        internal bool TryRedeemDuplicateWeapon(WeaponBase weapon, ItemData ammoData)
        {
            if (weapon.GetCurrentSlotType() != ItemSlotType.NotEquipped || !_inventorySystem.GetSlotWithItem(weapon))
            {
                return false;
            }

            if (weapon.SuppressDefaultAmmoCreationEnabled ||
                !TryCreateAndPushItemInSlot(ItemSlotType.NotEquipped, ammoData))
            {
                return false;
            }

            RemoveItemInSlot(weapon);
            return true;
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
                }
                else
                {
                    weapon.RefreshWeaponInfoUI();
                }
            }
            else if (slot.ExternalWeapon is GunController gun)
            {
                RefreshExternalGunInfo(gun);
            }
            else if (slot.ExternalWeapon)
            {
                SetWeaponInfo(0, 0);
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
