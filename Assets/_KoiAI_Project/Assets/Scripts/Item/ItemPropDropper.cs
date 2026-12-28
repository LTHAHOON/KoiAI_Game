using System;
using System.Collections.Generic;
using DG.Tweening;
using NaughtyAttributes;
using UnityEngine;

namespace KoiAI.Item
{
    [Serializable]
    public class ItemPropDropper
    {
        public event System.Action<ItemProp> RuntimeItemDropped;
        [Header("드랍 아이템 데이터 리스트")]
        [SerializeField]
        private List<ItemData> _dropItemDataList;
        [Header("드랍 아이템 프리팹 리스트 (레거시)")]
        [SerializeField]
        private List<ItemProp> _dropItemPropList;
        [SerializeField]
        private ItemProp _runtimeItemPropPrefab;
        [SerializeField]
        private bool _useRandomItemProp = false;
        [AllowNesting]
        [EnableIf(nameof(_useRandomItemProp))]
        [SerializeField, Min(1)]
        private int _minDropItemPropCount = 1;
        [AllowNesting]
        [EnableIf(nameof(_useRandomItemProp))]
        [Tooltip("0이면 드랍 리스트 전체 개수를 최대치로 사용합니다.")]
        [SerializeField, Min(0)]
        private int _maxDropItemPropCount = 0;
        [SerializeField]
        private float _dropRadius = 5f;
        [SerializeField]
        private float _dropJumpPower = 3f;
        [SerializeField]
        private float _dropJumpDuration = 0.7f;
        [SerializeField, Min(0f)]
        private float _additionalGroundClearance;
        [SerializeField]
        private bool _useAutoDropOrgin = true;
        [AllowNesting]
        [DisableIf(nameof(_useAutoDropOrgin))]
        [SerializeField]
        private Vector3 _dropOrigin = Vector3.zero;
        [SerializeField]
        private bool _useDropOriginOffset = true;
        [AllowNesting]
        [EnableIf(nameof(_useDropOriginOffset))]
        [SerializeField]
        private Vector3 _dropOriginOffset = new(0, 1, 0);

        public void SetRuntimeItemPropPrefab(ItemProp itemPropPrefab)
        {
            _runtimeItemPropPrefab = itemPropPrefab;
        }
        
        public void DropItemProps(Vector3 origin)
        {
            DropItemProps(origin, 1f, ItemPickUpSize.None);
        }

        public void DropItemProps(Vector3 origin, float dropScale, ItemPickUpSize ownerSize)
        {
            if (!_useAutoDropOrgin)
            {
                origin = _dropOrigin;
            }
            if (_useDropOriginOffset)
            {
                origin += _dropOriginOffset;
            }

            if (_dropItemDataList != null && _dropItemDataList.Count > 0)
            {
                if (!_runtimeItemPropPrefab)
                {
                    Debug.LogError("Error: _dropItemDataList를 사용하려면 _runtimeItemPropPrefab이 필요합니다.");
                    return;
                }

                DropFromItemDataList(origin, dropScale, ownerSize);
                return;
            }

            List<ItemProp> selectedProps = SelectDropItems(_dropItemPropList);
            for (int i = 0; i < selectedProps.Count; ++i)
            {
                ItemProp newDropItemProp = UnityEngine.Object.Instantiate(selectedProps[i], origin, Quaternion.identity);
                if (!newDropItemProp)
                {
                    continue;
                }

                Vector3 targetPos = GetDropTargetPosition(origin, PrepareDropGroundOffset(newDropItemProp, 0.15f));
                newDropItemProp.transform.DOJump(targetPos, _dropJumpPower, 1, _dropJumpDuration)
                    .SetLink(newDropItemProp.gameObject);
            }
        }

        private void DropFromItemDataList(Vector3 origin, float dropScale, ItemPickUpSize ownerSize)
        {
            List<ItemData> selectedItems = SelectDropItems(_dropItemDataList);
            if (selectedItems.Count == 0)
            {
                return;
            }

            dropScale = Mathf.Max(0.1f, dropScale);

            for (int i = 0; i < selectedItems.Count; ++i)
            {
                ItemData itemData = selectedItems[i];
                ItemProp newDropItemProp = UnityEngine.Object.Instantiate(_runtimeItemPropPrefab, origin, Quaternion.identity);
                if (!newDropItemProp)
                {
                    continue;
                }

                newDropItemProp.InitializeRuntime(itemData, ownerSize);
                newDropItemProp.transform.localScale = Vector3.one * dropScale;

                Vector3 targetPos = GetDropTargetPosition(origin, PrepareDropGroundOffset(newDropItemProp, 0.15f * dropScale));
                newDropItemProp.transform.DOJump(targetPos, _dropJumpPower, 1, _dropJumpDuration)
                    .SetLink(newDropItemProp.gameObject);
            }
        }

        private float PrepareDropGroundOffset(ItemProp itemProp, float minimumOffset)
        {
            if (!itemProp.TryGetComponent(out Renderer itemRenderer))
            {
                Debug.LogError($"Item prop '{itemProp.name}' is missing its renderer.", itemProp);
                return minimumOffset;
            }

            if (itemProp.TryGetComponent(out BoxCollider pickupCollider) && pickupCollider.isTrigger &&
                itemProp.TryGetComponent(out MeshFilter meshFilter) && meshFilter.sharedMesh)
            {
                Vector3 center = pickupCollider.center;
                center.y = Mathf.Max(center.y, meshFilter.sharedMesh.bounds.min.y + pickupCollider.size.y * 0.5f);
                pickupCollider.center = center;
            }

            float meshOffset = itemProp.transform.position.y - itemRenderer.bounds.min.y;
            return Mathf.Max(minimumOffset, meshOffset + 0.02f) + _additionalGroundClearance;
        }

        private Vector3 GetDropTargetPosition(Vector3 origin, float groundOffset)
        {
            Vector3 randomOffset = UnityEngine.Random.insideUnitSphere * _dropRadius;
            randomOffset.y = 0f;
            Vector3 targetPos = origin + randomOffset;
            Vector3 rayOrigin = new Vector3(targetPos.x, Mathf.Max(origin.y, targetPos.y) + 1.5f, targetPos.z);
            if (TryFindDropGround(rayOrigin, out RaycastHit hit))
            {
                targetPos = hit.point + Vector3.up * groundOffset;
            }

            return targetPos;
        }

        private static bool TryFindDropGround(Vector3 rayOrigin, out RaycastHit hit)
        {
            // A drop should land on the level even when another item or a character is underneath it.
            int groundMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("ItemProp", "Player", "Enemy", "Projectile");
            return Physics.Raycast(rayOrigin, Vector3.down, out hit, 50f, groundMask, QueryTriggerInteraction.Ignore);
        }

        private List<T> SelectDropItems<T>(IReadOnlyList<T> sourceList) where T : UnityEngine.Object
        {
            List<T> candidates = new();
            if (sourceList == null || sourceList.Count == 0)
            {
                return candidates;
            }

            for (int i = 0; i < sourceList.Count; i++)
            {
                if (sourceList[i] != null)
                {
                    candidates.Add(sourceList[i]);
                }
            }

            if (candidates.Count == 0 || !_useRandomItemProp)
            {
                return candidates;
            }

            List<int> selectedIndices = ResolveDropIndices(candidates.Count);
            List<T> selected = new(selectedIndices.Count);
            for (int i = 0; i < selectedIndices.Count; i++)
            {
                selected.Add(candidates[selectedIndices[i]]);
            }

            return selected;
        }

        public List<int> ResolveDropIndices(int totalCount)
        {
            List<int> indices = new(Mathf.Max(0, totalCount));
            if (totalCount <= 0)
            {
                return indices;
            }

            for (int i = 0; i < totalCount; i++)
            {
                indices.Add(i);
            }

            if (!_useRandomItemProp)
            {
                return indices;
            }

            int minCount = Mathf.Clamp(_minDropItemPropCount, 1, totalCount);
            int maxCount = _maxDropItemPropCount > 0
                ? Mathf.Clamp(_maxDropItemPropCount, minCount, totalCount)
                : totalCount;
            int dropCount = UnityEngine.Random.Range(minCount, maxCount + 1);

            // Fisher-Yates 부분 셔플로 리스트 전체에서 균등 비복원 무작위 추출
            for (int i = 0; i < dropCount; i++)
            {
                int swapIndex = UnityEngine.Random.Range(i, totalCount);
                (indices[i], indices[swapIndex]) = (indices[swapIndex], indices[i]);
            }

            if (dropCount < indices.Count)
            {
                indices.RemoveRange(dropCount, indices.Count - dropCount);
            }
            return indices;
        }

        public bool TryDropItemProp(ItemData itemData, Vector3 origin, Vector3 forward)
        {
            return TryDropItemProp(itemData, origin, forward, 1f, ItemPickUpSize.None);
        }

        public bool TryDropItemProp(
            ItemData itemData,
            Vector3 origin,
            Vector3 forward,
            float dropScale,
            ItemPickUpSize ownerSize)
        {
            return TryDropItemProp(
                itemData,
                origin,
                forward,
                dropScale,
                ownerSize,
                false);
        }

        public bool TryDropItemProp(
            ItemData itemData,
            Vector3 origin,
            Vector3 forward,
            float dropScale,
            ItemPickUpSize ownerSize,
            bool suppressDefaultAmmoCreation)
        {
            return TryDropItemProp(
                itemData,
                origin,
                forward,
                dropScale,
                ownerSize,
                suppressDefaultAmmoCreation,
                0);
        }

        public bool TryDropItemProp(
            ItemData itemData,
            Vector3 origin,
            Vector3 forward,
            float dropScale,
            ItemPickUpSize ownerSize,
            bool suppressDefaultAmmoCreation,
            int runtimeItemCount)
        {
            if (itemData == null || !_runtimeItemPropPrefab)
            {
                return false;
            }

            dropScale = Mathf.Max(0.1f, dropScale);

            Vector3 flatForward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (flatForward.sqrMagnitude < 0.001f)
            {
                flatForward = Vector3.forward;
            }

            Vector3 spawnPosition = origin + flatForward * 1.25f + Vector3.up * 0.75f;
            ItemProp droppedItem = UnityEngine.Object.Instantiate(_runtimeItemPropPrefab, spawnPosition, Quaternion.identity);
            if (!droppedItem)
            {
                return false;
            }

            droppedItem.InitializeRuntime(
                itemData,
                ownerSize,
                suppressDefaultAmmoCreation,
                runtimeItemCount);
            droppedItem.transform.localScale = Vector3.one * dropScale;
            droppedItem.BeginPickupGrace(0.75f);
            float groundOffset = PrepareDropGroundOffset(droppedItem, 0.15f * dropScale);
            Vector3 rayOrigin = origin + Vector3.up * 1f;
            Vector3 targetPosition = origin - Vector3.up * 0.6f;
            if (TryFindDropGround(rayOrigin, out RaycastHit hit))
            {
                targetPosition = hit.point + Vector3.up * groundOffset;
            }
            droppedItem.transform.DOJump(targetPosition, _dropJumpPower, 1, _dropJumpDuration)
                .SetLink(droppedItem.gameObject);
            RuntimeItemDropped?.Invoke(droppedItem);
            return true;
        }
    }
}
