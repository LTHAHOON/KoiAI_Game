using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Audio;
    using KoiAI.Health;
    using KoiAI.Player;

    /// <summary>
    /// 런타임용 생명수(체력 회복 소비 아이템)
    /// </summary>
    public class HealPotionItem : ResourceBase
    {
        [SerializeField]
        private HealPotionData _healPotionData;

        private PlayerEquipment _equipmentFeature;
        private int _currentCount;
        private bool _isCountInitialized;
        private bool _isDepleted;

        public int CurrentCount => _currentCount;
        public int MaxStackCount => GetHealPotionData() is { } data ? data.MaxStackCount : 30;
        public bool HasRemainingStackSpace => !_isDepleted && _currentCount < MaxStackCount;

        public override void SetItemData(ItemData itemData)
        {
            base.SetItemData(itemData);
            _healPotionData = itemData as HealPotionData;
        }

        public override ItemData GetItemData() => InitializedItemData ?? _healPotionData;

        public HealPotionData GetHealPotionData() => GetItemData() as HealPotionData;

        public override void Init(PlayerController itemOwner, Renderer itemUI, ItemSlotType curSlotType)
        {
            base.Init(itemOwner, itemUI, curSlotType);
            if (ItemOwner != null)
            {
                _equipmentFeature = ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment) as PlayerEquipment;
            }

            if (!_isCountInitialized)
            {
                ItemData itemData = GetItemData();
                int initialCount = itemData != null ? itemData.ItemCount : 1;
                _currentCount = Mathf.Clamp(initialCount, 1, MaxStackCount);
                _isCountInitialized = true;
                _isDepleted = false;
            }
        }

        public override void SetItemCountInSlot()
        {
            if (_isDepleted)
            {
                return;
            }

            if (!_equipmentFeature && ItemOwner != null)
            {
                _equipmentFeature = ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment) as PlayerEquipment;
            }

            if (_equipmentFeature != null)
            {
                _equipmentFeature.SetItemCount(this, _currentCount);
            }
        }

        public void InitializeStackCount(int count)
        {
            _currentCount = Mathf.Clamp(count, 1, MaxStackCount);
            _isCountInitialized = true;
            _isDepleted = false;
            SetItemCountInSlot();
        }

        public bool TryAddStack(int amount, out int addedAmount)
        {
            if (_isDepleted || amount <= 0)
            {
                addedAmount = 0;
                return false;
            }

            int space = Mathf.Max(0, MaxStackCount - _currentCount);
            if (space <= 0)
            {
                addedAmount = 0;
                return false;
            }

            addedAmount = Mathf.Min(space, amount);
            _currentCount += addedAmount;
            SetItemCountInSlot();
            return true;
        }

        public override bool TryUseItem()
        {
            if (_isDepleted || _currentCount <= 0)
            {
                return false;
            }

            if (!_equipmentFeature && ItemOwner != null)
            {
                _equipmentFeature = ItemOwner.GetPlayerFeatureWithProperty(PlayerFeature.PlayerFeatureProperty.Equipment) as PlayerEquipment;
            }

            PlayerController targetPlayer = _equipmentFeature != null ? _equipmentFeature.ActivePlayer : ItemOwner;
            if (targetPlayer == null || !targetPlayer.isActiveAndEnabled)
            {
                return false;
            }

            HealPotionData potionData = GetHealPotionData();
            if (potionData == null || potionData.HealAmount <= 0f)
            {
                return false;
            }

            if (!targetPlayer.TryGetComponent(out Health targetHealth) || targetHealth.IsDead || targetHealth.IsFullHealth)
            {
                return false;
            }

            _currentCount--;
            bool depletedNow = _currentCount <= 0;
            if (depletedNow)
            {
                _isDepleted = true;
            }

            targetHealth.ChangeHealth(potionData.HealAmount);
            SpawnHealEffect(targetPlayer, potionData);
            PlayUseAudio(targetPlayer, potionData);

            if (depletedNow)
            {
                _equipmentFeature?.RemoveItemInSlot(this);
            }
            else
            {
                SetItemCountInSlot();
            }

            return true;
        }

        private static void SpawnHealEffect(PlayerController targetPlayer, HealPotionData potionData)
        {
            if (targetPlayer == null || potionData == null || potionData.HealEffectPrefab == null)
            {
                return;
            }

            Vector3 spawnPos = targetPlayer.transform.position + potionData.HealEffectOffset;
            GameObject effectObj = Instantiate(potionData.HealEffectPrefab, spawnPos, Quaternion.identity, targetPlayer.transform);
            if (effectObj == null)
            {
                return;
            }

            foreach (ParticleSystem ps in effectObj.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Play(true);
            }

            Destroy(effectObj, potionData.HealEffectDuration);
        }

        private static void PlayUseAudio(PlayerController targetPlayer, HealPotionData potionData)
        {
            if (targetPlayer == null || potionData == null || potionData.UseAudioData == null || AudioManager.Instance == null)
            {
                return;
            }

            AudioSFXTarget sfxTarget = targetPlayer.GetAudioSFXTarget(PlayerSFXAudioFeature.PlayerSFXAuidoProperty.Main);
            if (sfxTarget != null)
            {
                AudioManager.Instance.PlaySFX(sfxTarget, potionData.UseAudioData, targetPlayer.transform.position);
            }
        }
    }
}
