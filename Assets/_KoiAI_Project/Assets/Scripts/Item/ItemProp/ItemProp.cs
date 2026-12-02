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
            bool bValidSlotCount = curSlotCountData.CompareValue.CompareWithCondition(slotCountCompareCondition);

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
    
        public ItemData ItemData => _itemData;
        public AudioData ItemAudioData => _itemAudioData;
        public ItemPickUpCondition ItemPickUpCondition => _itemPickUpCondition;
        public EntityIdentity ItemIdentity { get; private set; }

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

        public void SetItemIdentity(EntityIdentity identity)
        {
            ItemIdentity = identity;
        }
    }

    [RequireComponent (typeof(MeshRenderer), typeof(MeshFilter), typeof(EntityIdentity))]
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
        private string _ownerTag;
        private bool _isPickingUp;

        public ItemData ItemData => _itemPickUpEvent.ItemData;
        private void Awake()
        {
            _ownerTag = GameTags.GetGameTag(_itemOwnerTag);
            _meshRenderer = GetComponent<MeshRenderer>();
            _meshFilter = GetComponent<MeshFilter>();
            _itemIdentity = GetComponent<EntityIdentity>();
            if (_itemPickUpEvent.ItemData != null)
            {
                _itemIdentity.SetEntityData(_itemPickUpEvent.ItemData);
            }
            SetItemProp();
        }

        private void SetItemProp()
        {
            ItemData itemData = _itemPickUpEvent.ItemData;
            if(itemData == null || _meshFilter.mesh == null || _meshRenderer.material == null)
            {
                return;
            }
            _meshFilter.mesh = itemData.ItemMesh;
            _meshRenderer.materials = itemData.ItemMaterials;
        }

        public void InitializeRuntime(ItemData itemData)
        {
            if (itemData == null)
            {
                return;
            }

            _itemPickUpEvent = ItemPickUpEvent.CreateRuntime(_itemPickUpEvent, itemData);
            _itemIdentity.SetEntityData(itemData);
            SetItemProp();
        }

        private void OnTriggerEnter(Collider other)
        {
            if(other.CompareTag(_ownerTag))
            {
                if (other.TryGetComponent(out ItemPickUpInteractable interactable))
                {
                    ItemPickUpCondition currentConditionData = interactable.GetItemPickUpConditionData();
                    ItemPickUpConditionBinder conditionBinder = interactable.GetItemPickUpConditionBinder();
                    conditionBinder.RefreshProviders(currentConditionData, _itemPickUpEvent.ItemPickUpCondition);

                    bool canPickUp = _itemPickUpEvent.ItemPickUpCondition.CheckCanPickUp(currentConditionData);
                    if (!canPickUp)
                    {
                        return;
                    }
                    ItemPickUpEvent pickUpEvent = _itemPickUpEvent;
                    pickUpEvent.SetItemIdentity(_itemIdentity);
                    interactable.Interact(pickUpEvent);
                    Destroy(gameObject);
                }
            }
        }
    }
}
