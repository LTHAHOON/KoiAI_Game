
using System.Collections.Generic;
using UnityEngine;

namespace KoiAI.Interact
{
    using KoiAI.Item;

    public class ItemPickUpConditionBinder : MonoBehaviour
    {
        private readonly List<IItemPickUpConditionProvider> _conditionProviders = new();
        private bool _isInitialized;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;
            IItemPickUpConditionProvider[] localProviders = GetComponents<IItemPickUpConditionProvider>();
            for (int i = 0; i < localProviders.Length; i++)
            {
                if (localProviders[i] != null && !_conditionProviders.Contains(localProviders[i]))
                {
                    _conditionProviders.Add(localProviders[i]);
                }
            }
        }

        public void AddProvider(IItemPickUpConditionProvider provider)
        {
            EnsureInitialized();
            if (provider != null && !_conditionProviders.Contains(provider))
            {
                _conditionProviders.Add(provider);
            }
        }

        /// <summary>
        /// 현재 아이템 픽업 조건 데이터 새로고침
        /// </summary>
        public void RefreshProviders(ItemPickUpCondition currentConditionData, ItemPickUpCondition compareCondition)
        {
            EnsureInitialized();
            for (int i = 0; i < _conditionProviders.Count; i++)
            {
                _conditionProviders[i]?.RefreshItemPickUpCondition(currentConditionData, compareCondition);
            }
        }
    }
}
