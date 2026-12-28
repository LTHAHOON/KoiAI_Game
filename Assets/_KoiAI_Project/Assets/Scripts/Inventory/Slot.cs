using System;
using System.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Player;

    [Serializable]
    public enum ItemSlotType
    {
        NotEquipped,
        Equipped,
    }
    
    [RequireComponent(typeof(RectTransform))]
    public class Slot : MonoBehaviour
    {
        [SerializeField]
        private TextMeshProUGUI _itemCountText;
        [SerializeField]
        private RectTransform _itemDataParent;
        [SerializeField]
        private TextMeshProUGUI _companionWeaponText;
        [SerializeField]
        private TextMeshProUGUI _externalWeaponText;

        private ItemBase _item;
        private WeaponControllerBase _externalWeapon;
        private PlayerController _externalWeaponOwner;
        private int _slotIndex;
        private RectTransform _rectTransform;
        private Vector2 _defaultItemDataParentPos;
        private bool _hasDefaultItemDataParentPos;
        private bool _isSelected = false;
        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            if (_itemDataParent)
            {
                _defaultItemDataParentPos = _itemDataParent.anchoredPosition;
                _hasDefaultItemDataParentPos = true;
            }
        }

        public void Init(int slotIndex, ItemSlotType itemSlotType, StringBuilder sb)
        {
            _slotIndex = slotIndex;
            if (itemSlotType == ItemSlotType.Equipped)
            {
                sb.Append(slotIndex + 1);
                SetItemCountText(sb);
            }
        }
        public void Select(RectTransform selectedOutlineRect)
        {
            if (!_rectTransform || !selectedOutlineRect)
            {
                return;
            }
            selectedOutlineRect.localPosition = _rectTransform.localPosition;
            _isSelected = true;
            SetItemInSlotActive(true);
        }

        public void DeSelect()
        {
            _isSelected = false;
            SetItemInSlotActive(false);
        }

        public void DeSelectKeepingItemActive()
        {
            _isSelected = false;
        }

        public void SetExternalWeapon(PlayerController owner, WeaponControllerBase weapon)
        {
            _externalWeaponOwner = owner;
            _externalWeapon = weapon;
            if (!_externalWeaponText || !_companionWeaponText)
            {
                Debug.LogError("동료 무기 슬롯의 무기 이름 또는 사용 중 표시가 연결되지 않았습니다.", this);
                return;
            }
            _externalWeaponText.text = weapon && weapon.GetWeaponData() ? weapon.GetWeaponData().ItemName : "";
        }

        public void RefreshCompanionWeaponText(PlayerController companionPlayer, Slot companionUsedSlot)
        {
            if (!_companionWeaponText)
            {
                return;
            }

            bool isInUse = companionPlayer != null && companionUsedSlot == this;
            string ownerName = companionPlayer && companionPlayer.PlayerData ? companionPlayer.PlayerData.CharacterBaseName : "";
            _companionWeaponText.text = isInUse
                ? (string.IsNullOrEmpty(ownerName) ? "동료 사용중" : $"{ownerName} 사용중")
                : "";
        }

        public void PushItem(ItemBase item)
        {
            item.SetItemCountInSlot();
            Renderer itemUI = item.GetItemUI();
            itemUI.transform.SetParent(_itemDataParent);
            itemUI.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _item = item;
            SetItemInSlotActive(_isSelected);
        }
    
        internal void SetItemInSlotActive(bool active)
        {
            if (_item)
            {
                _item.SetItemActive(active);
            }
            if (_externalWeapon)
            {
                _externalWeapon.gameObject.SetActive(active);
            }
        }

        public void ClearSlot(bool bDestroy)
        {
            _itemCountText.text = "";
            ItemBase itemToClear = _item;
            _item = null;
            if (bDestroy)
            {
                if (itemToClear != null && itemToClear.gameObject.scene.IsValid() && itemToClear.gameObject.scene.isLoaded)
                {
                    Renderer itemUI = itemToClear.GetItemUI();
                    if (itemUI != null)
                    {
                        Destroy(itemUI.gameObject);
                    }
                    Destroy(itemToClear.gameObject);
                }
            }
        }

        public void PlayUseBlockedFeedback()
        {
            if (!_itemDataParent)
            {
                return;
            }

            if (!_hasDefaultItemDataParentPos)
            {
                _defaultItemDataParentPos = _itemDataParent.anchoredPosition;
                _hasDefaultItemDataParentPos = true;
            }

            _itemDataParent.DOKill();
            _itemDataParent.anchoredPosition = _defaultItemDataParentPos;
            _itemDataParent.DOShakeAnchorPos(0.22f, new Vector2(8f, 0f), 20, 0f, false, true)
                .SetUpdate(true)
                .SetLink(gameObject)
                .OnComplete(() =>
                {
                    if (_itemDataParent)
                    {
                        _itemDataParent.anchoredPosition = _defaultItemDataParentPos;
                    }
                });
        }
    

        public void SetItemCountText(StringBuilder sb)
        {
            _itemCountText.SetText(sb);
        }

        public ItemBase GetItem()
        {
            return _item;
        }
    
        ///<summary>
        ///슬롯 인덱스가 같은 경우 True 아닐 경우 False
        ///</summary>
        public bool CompareIndex(int index) => _slotIndex == index;

        ///<summary>
        ///슬롯에 아이템이 없을 경우 True 아닐 경우 False
        ///</summary>
        public bool IsEmpty() => _item == null && _externalWeapon == null;
        public bool IsSelected() => _isSelected;
        public int SlotIndex => _slotIndex;
        public PlayerController WeaponOwner => _externalWeapon ? _externalWeaponOwner : _item ? _item.ItemOwner : null;
        public WeaponControllerBase ExternalWeapon => _externalWeapon;
    }
}
