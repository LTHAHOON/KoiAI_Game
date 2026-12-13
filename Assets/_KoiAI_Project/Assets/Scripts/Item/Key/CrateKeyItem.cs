using UnityEngine;

using KoiAI.Interact;
using KoiAI.Player;

namespace KoiAI.Item
{
    /// <summary>
    /// 런타임용 상자 키 아이템
    /// </summary>
    public class CrateKeyItem : ResourceBase
    {
        private CrateKeyData _crateKeyData;

        public override ItemData GetItemData() => InitializedItemData ?? _crateKeyData;

        public CrateKeyType KeyType => _crateKeyData != null
            ? _crateKeyData.KeyType
            : CrateKeyType.None;

        public override bool TryUseItem()
        {
            if (ItemOwner == null || !ItemOwner.TryGetComponent(out PlayerInteractor playerInteractor) ||
                !playerInteractor.TryGetInteractable(out CrateInteractable crate))
            {
                return false;
            }

            return crate.TryInteract(new CrateInteractContext { KeyType = KeyType });
        }
    }
}
