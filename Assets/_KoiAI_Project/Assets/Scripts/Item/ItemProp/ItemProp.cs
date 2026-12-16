using System;
using UnityEngine;
using NaughtyAttributes;

namespace KoiAI.Item
{
    using KoiAI.Audio;
    using KoiAI.Core;
    using KoiAI.Utilities;
    using KoiAI.Interact;

    public enum ItemPickUpSize : int
    {
        None = 0,
        Small = 5,
        Middle = 10,
        Large = 15
    }

    [Serializable]
    public class ItemPickUpCondition
    {
        [Tooltip("해당 ComparisonType이 None일 경우 True 반환")]
        [Header("비교할 Pick Up 크기")]
        public CompareEnumCondition<ItemPickUpSize> itemSizeCompareCondition;
        [Tooltip("해당 ComparisonType이 None일 경우 True 반환")]
        [Header("비교할 HP비율")]
        public CompareValueCondition<float> hpCompareCondition;
        [Tooltip("해당 ComparisonType이 None일 경우 True 반환")]
        [Header("비교할 슬롯 갯수(자동으로 정해집니다.)")]
        public CompareValueCondition<int> slotCountCompareCondition;
        
        public bool CheckCanPickUp(ItemPickUpCondition currentConditionData = null)
        {
            if (this == null)
            {
                return true;
            }
            if (currentConditionData == null)
            {
                //조건이 없을 경우 true 반환
                return true;
            }
            var curOwnerSizeData = currentConditionData.itemSizeCompareCondition;
            var curHpRatioData = currentConditionData.hpCompareCondition;
            var curSlotCountData = currentConditionData.slotCountCompareCondition;

            bool bValidOwnerSize =  curOwnerSizeData.CompareValue.CompareEnumWithCondition<ItemPickUpSize, int>(itemSizeCompareCondition);
            bool bValidHpRatio =  curHpRatioData.CompareValue.CompareWithCondition(hpCompareCondition);
            bool bValidSlotCount;
            if (!slotCountCompareCondition.IsDataOnly &&
                (slotCountCompareCondition.ComparisonType == ComparisonType.Less ||
                 slotCountCompareCondition.ComparisonType == ComparisonType.LessEqual))
            {
                bValidSlotCount = curSlotCountData.CompareValue >= 1;
            }
            else
            {
                bValidSlotCount = curSlotCountData.CompareValue.CompareWithCondition(slotCountCompareCondition);
            }

            if(bValidOwnerSize && bValidHpRatio && bValidSlotCount)
            {
                return true;
            }
            return false;
        }
        public bool IsAllDataOnly(ItemPickUpCondition currentConditionData) => 
            currentConditionData.itemSizeCompareCondition.IsDataOnly && 
            currentConditionData.hpCompareCondition.IsDataOnly && 
            currentConditionData.slotCountCompareCondition.IsDataOnly;
    }

    [Serializable]
    public struct ItemPickUpEvent
    {
        [SerializeField] 
        private ItemData _itemData;
        [SerializeField] 
        private AudioData _itemAudioData;
        [SerializeField]
        [Header("비교 방향: CurXX (==) CompareXX")]
        private ItemPickUpCondition _itemPickUpCondition;
        private bool _suppressDefaultAmmoCreation;
        private int _runtimeItemCount;
    
        public ItemData ItemData => _itemData;
        public AudioData ItemAudioData => _itemAudioData;
        public ItemPickUpCondition ItemPickUpCondition => _itemPickUpCondition;
        public EntityIdentity ItemIdentity { get; private set; }
        public bool SuppressDefaultAmmoCreation => _suppressDefaultAmmoCreation;
        public int RuntimeItemCount => _runtimeItemCount;
        public int EffectiveItemCount => _runtimeItemCount > 0 ? _runtimeItemCount : (_itemData != null ? _itemData.ItemCount : 0);

        public static ItemPickUpEvent Create(ItemData itemData)
        {
            return new ItemPickUpEvent
            {
                _itemData = itemData
            };
        }

        public static ItemPickUpEvent CreateRuntime(ItemPickUpEvent source, ItemData itemData)
        {
            source._itemData = itemData;
            return source;
        }

        public static ItemPickUpEvent CreateRuntimeWithCondition(
            ItemPickUpEvent source,
            ItemPickUpCondition itemPickUpCondition)
        {
            source._itemPickUpCondition = itemPickUpCondition;
            return source;
        }

        public void SetItemIdentity(EntityIdentity identity)
        {
            ItemIdentity = identity;
        }

        public void SetSuppressDefaultAmmoCreation(bool suppress)
        {
            _suppressDefaultAmmoCreation = suppress;
        }

        public void SetRuntimeItemCount(int count)
        {
            _runtimeItemCount = Mathf.Max(0, count);
        }
    }

    [RequireComponent(typeof(MeshRenderer), typeof(MeshFilter), typeof(EntityIdentity))]
    [RequireComponent(typeof(Rigidbody))]
    public class ItemProp : MonoBehaviour
    {
        [BoxGroup]
        [SerializeField]
        private ItemPickUpEvent _itemPickUpEvent;
        [SerializeField]
        private GameTagName _itemOwnerTag;

        private MeshRenderer _meshRenderer;
        private MeshFilter _meshFilter;
        private EntityIdentity _itemIdentity;
        private bool _isPickingUp;
        private float _pickupBlockedUntil;

        public ItemData ItemData => _itemPickUpEvent.ItemData;
        public int EffectiveItemCount => _itemPickUpEvent.EffectiveItemCount;
        private void Awake()
        {
            _meshRenderer = GetComponent<MeshRenderer>();
            _meshFilter = GetComponent<MeshFilter>();
            _itemIdentity = GetComponent<EntityIdentity>();
            if (_itemIdentity == null)
            {
                _itemIdentity = gameObject.AddComponent<EntityIdentity>();
            }
            Rigidbody rigidbody = GetComponent<Rigidbody>();
            if (rigidbody == null)
            {
                rigidbody = gameObject.AddComponent<Rigidbody>();
            }
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false;
            if (_itemPickUpEvent.ItemData != null)
            {
                _itemIdentity.SetEntityData(_itemPickUpEvent.ItemData);
            }
            SetItemProp();
        }

        private void SetItemProp()
        {
            ItemData itemData = _itemPickUpEvent.ItemData;
            if (itemData == null)
            {
                return;
            }
            if (_meshFilter != null && itemData.ItemMesh != null)
            {
                _meshFilter.sharedMesh = itemData.ItemMesh;
            }
            if (_meshRenderer != null && itemData.ItemMaterials != null && itemData.ItemMaterials.Length > 0)
            {
                _meshRenderer.sharedMaterials = itemData.ItemMaterials;
            }
        }

        public void InitializeRuntime(ItemData itemData)
        {
            InitializeRuntime(itemData, ItemPickUpSize.None);
        }

        public void InitializeRuntime(ItemData itemData, ItemPickUpSize ownerSize)
        {
            InitializeRuntime(itemData, ownerSize, false);
        }

        public void InitializeRuntime(
            ItemData itemData,
            ItemPickUpSize ownerSize,
            bool suppressDefaultAmmoCreation)
        {
            InitializeRuntime(itemData, ownerSize, suppressDefaultAmmoCreation, 0);
        }

        public void InitializeRuntime(
            ItemData itemData,
            ItemPickUpSize ownerSize,
            bool suppressDefaultAmmoCreation,
            int runtimeItemCount)
        {
            if (itemData == null)
            {
                return;
            }

            if (_itemIdentity == null)
            {
                _itemIdentity = GetComponent<EntityIdentity>();
                if (_itemIdentity == null)
                {
                    _itemIdentity = gameObject.AddComponent<EntityIdentity>();
                }
            }
            _itemPickUpEvent = ItemPickUpEvent.CreateRuntime(_itemPickUpEvent, itemData);
            if (itemData.ItemPickUpCondition != null)
            {
                _itemPickUpEvent = ItemPickUpEvent.CreateRuntimeWithCondition(
                    _itemPickUpEvent,
                    itemData.ItemPickUpCondition);
            }
            else
            {
                _itemPickUpEvent = ItemPickUpEvent.CreateRuntimeWithCondition(
                    _itemPickUpEvent,
                    new ItemPickUpCondition());
            }
            if (ownerSize != ItemPickUpSize.None &&
                itemData.ItemPickUpCondition != null &&
                itemData.ItemPickUpCondition.itemSizeCompareCondition.ComparisonType != ComparisonType.None)
            {
                ItemPickUpCondition runtimeCondition = _itemPickUpEvent.ItemPickUpCondition;
                runtimeCondition.itemSizeCompareCondition =
                    new CompareEnumCondition<ItemPickUpSize>(
                        ownerSize,
                        ComparisonType.Equal,
                        false);
                runtimeCondition.hpCompareCondition =
                    itemData.ItemPickUpCondition != null
                        ? itemData.ItemPickUpCondition.hpCompareCondition
                        : runtimeCondition.hpCompareCondition;
                runtimeCondition.slotCountCompareCondition =
                    itemData.ItemPickUpCondition != null
                        ? itemData.ItemPickUpCondition.slotCountCompareCondition
                        : runtimeCondition.slotCountCompareCondition;
                _itemPickUpEvent = ItemPickUpEvent.CreateRuntimeWithCondition(
                    _itemPickUpEvent,
                    runtimeCondition);
            }
            _itemPickUpEvent.SetSuppressDefaultAmmoCreation(suppressDefaultAmmoCreation);
            _itemPickUpEvent.SetRuntimeItemCount(runtimeItemCount);
            _itemIdentity.SetEntityData(itemData);
            SetItemProp();
        }

        public void BeginPickupGrace(float duration = 0.75f)
        {
            _pickupBlockedUntil = Time.time + Mathf.Max(0f, duration);
            _isPickingUp = false;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryPickup(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryPickup(other);
        }

        private void TryPickup(Collider other)
        {
            if (_isPickingUp || Time.time < _pickupBlockedUntil)
            {
                return;
            }

            if (!other.TryGetComponent(out ItemPickUpInteractable interactable))
            {
                interactable = other.GetComponentInParent<ItemPickUpInteractable>();
            }
            if (interactable == null)
            {
                return;
            }

            TryPickup(interactable);
        }

        private void TryPickup(ItemPickUpInteractable interactable)
        {
            if (_isPickingUp || Time.time < _pickupBlockedUntil)
            {
                return;
            }

            _isPickingUp = true;
            ItemPickUpCondition currentConditionData = interactable.GetItemPickUpConditionData();
            ItemPickUpConditionBinder conditionBinder = interactable.GetItemPickUpConditionBinder();
            if (conditionBinder != null)
            {
                conditionBinder.RefreshProviders(currentConditionData, _itemPickUpEvent.ItemPickUpCondition);
            }

            bool canPickUp = _itemPickUpEvent.ItemPickUpCondition == null ||
                             _itemPickUpEvent.ItemPickUpCondition.CheckCanPickUp(currentConditionData);
            if (!canPickUp)
            {
                _isPickingUp = false;
                return;
            }

            ItemPickUpEvent pickUpEvent = _itemPickUpEvent;
            pickUpEvent.SetItemIdentity(_itemIdentity);
            bool pickedUp = interactable.TryInteract(pickUpEvent);
            if (pickedUp)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }

            _isPickingUp = false;
        }
    }
}
