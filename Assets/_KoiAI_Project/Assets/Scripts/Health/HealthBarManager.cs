using System;
using System.Collections.Generic;
using R3;
using UnityEngine;

namespace KoiAI.Health
{
    public class HealthBarManager : MonoBehaviour
    {
        [Serializable]
        private struct HealthBarConnectData
        {
            #region 수동으로 연결할 체력바 데이터

            [SerializeField] 
            private HealthBar _healthBar;       
            [SerializeField]
            private Health _health;
        
            public HealthBar HealthBar => _healthBar;
            public Health Health => _health;

            #endregion
        }

        [Serializable]
        private struct HealthBarParentData
        {
            #region 체력 생성 위치 데이터

            [SerializeField]
            private HealthBarType _healthBarType;
            [SerializeField] 
            private Transform _parent;   
        
            public HealthBarType HealthBarType => _healthBarType;
            public Transform Parent => _parent;

            #endregion
        }
    
        [Header("수동으로 연결할 체력바 데이터")]
        [SerializeField]
        private HealthBarConnectData[] _healthBarConnectDatas;
        [Header("체력 생성 위치 데이터")]
        [SerializeField]
        private HealthBarParentData[] _healthBarParentDatas;
    
        private Dictionary<Health, HealthBar> _dicHealthBar;
        private HealthBar _playerHudHealthBar;
        private Health _playerHudBoundHealth;
        public static HealthBarManager Instance { get; private set; }
    
        private void Awake()
        {
            Instance = this;
            Init();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Init()
        {
            _dicHealthBar = new();
            _playerHudHealthBar = null;
            _playerHudBoundHealth = null;
            for (int i = 0; i < _healthBarConnectDatas.Length; i++)
            {
                Health health = _healthBarConnectDatas[i].Health;
                HealthBar healthBar = _healthBarConnectDatas[i].HealthBar;
                if (health && healthBar)
                {
                    _dicHealthBar.TryAdd(health, healthBar);
                    if (_playerHudHealthBar == null)
                    {
                        _playerHudHealthBar = healthBar;
                        _playerHudBoundHealth = health;
                    }
                }
            }
        }

        public void RebindPlayerHealthBar(Health targetHealth)
        {
            if (!_playerHudHealthBar && _healthBarConnectDatas != null && _healthBarConnectDatas.Length > 0)
            {
                _playerHudHealthBar = _healthBarConnectDatas[0].HealthBar;
            }

            if (!_playerHudHealthBar || !targetHealth)
            {
                return;
            }

            if (_playerHudBoundHealth &&
                _playerHudBoundHealth != targetHealth &&
                _dicHealthBar.TryGetValue(_playerHudBoundHealth, out HealthBar existing) &&
                existing == _playerHudHealthBar)
            {
                _dicHealthBar.Remove(_playerHudBoundHealth);
            }

            _playerHudBoundHealth = targetHealth;
            _dicHealthBar[targetHealth] = _playerHudHealthBar;
            _playerHudHealthBar.Rebind(targetHealth);
        }



        /// <summary>
        /// 체력바 생성
        /// </summary>
        public void AddHealthBar(Health health)
        {
            if(health && !_dicHealthBar.ContainsKey(health))
            {
                HealthBarData healthBarData = health.HealthData.HealthBarData;
                if (healthBarData && healthBarData.HealthBarPrefab)
                {
                    bool bGet = TryGetHealthBarParent(healthBarData.HealthBarType, out Transform parent);
                    if (bGet)
                    {
                        HealthBar newHealthBar = Instantiate(healthBarData.HealthBarPrefab, parent);
                        _dicHealthBar.Add(health, newHealthBar);
                    }
                }
            }
        }

        /// <summary>
        /// 체력바 삭제 로직 연결
        /// </summary>
        public void RemoveHealthBar(Health health)
        {
            if (health && _dicHealthBar.TryGetValue(health, out HealthBar healthBar))
            {
                if (healthBar != null && !healthBar.DestroyOnDeath)
                {
                    return;
                }
                _dicHealthBar.Remove(health);
            }
        }
    
        /// <summary>
        /// TryGet: 체력바 생성할 위치 가져오기 
        /// </summary>
        private bool TryGetHealthBarParent(HealthBarType healthBarType, out Transform parent)
        {
            if (_healthBarParentDatas.Length > 0)
            {
                for (int i = 0; i < _healthBarParentDatas.Length; i++)
                {
                    if (_healthBarParentDatas[i].HealthBarType == healthBarType)
                    {
                        parent = _healthBarParentDatas[i].Parent;
                        return true;
                    }
                }
            }
            parent = null;
            return false;
        }
    
        /// <summary>
        ///  체력바 생성 로직 실행
        /// </summary>
        private HealthBar CreateHealthBar(Health health)
        {
            AddHealthBar(health);
            if (_dicHealthBar.TryGetValue(health, out HealthBar newHealthBar))
            {
                return newHealthBar;       
            }
            return null;
        }

        /// <summary>
        ///  TryGet: 체력바 객체 반환
        /// </summary>
        private bool TryGetHealthBar(Health health, out HealthBar healthBar)
        {
            bool isExist = IsExistHealthBar(health);
            if (isExist)
            {
                healthBar = _dicHealthBar[health];
            }
            else
            {
                healthBar = null;
            }
            return isExist;
        }
    
        public HealthBar CreateOrGetHealthBar(Health health)
        {
            HealthData healthData = health.HealthData;
            bool bGet = TryGetHealthBar(health, out HealthBar healthBar);
            if (!bGet)
            {
                healthBar = CreateHealthBar(health);
            }
            if (healthBar != null)
            {
                healthBar.Init(health, healthData.HealthBarData, health.CurrentHealth, healthData.MaxHealth);
            }
            return healthBar;
        }

        /// <summary>
        /// Is: 체력바 존재에 대한 여부
        /// </summary>
        private bool IsExistHealthBar(Health health)
        {
            bool isExist = false;
            if (_dicHealthBar.Count > 0)
            {
                isExist = _dicHealthBar.ContainsKey(health);
            }
            return isExist;
        }
    }
}
