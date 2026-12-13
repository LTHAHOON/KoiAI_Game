using System;
using UnityEngine;
using R3;

namespace KoiAI.Health
{
    using KoiAI.Utilities;

    public abstract class HealthBar : FollowableUI
    {
        private float _maxHealth = -1f;
        private IDisposable _healthSubscription;

        protected virtual bool ShouldDestroyOnZeroHealth => true;

        public void Init(Health health, HealthBarData healthBarData, float curHealth, float maxHealth)
        {
            _maxHealth = maxHealth;
            Init(healthBarData);
            BindHealth(health, curHealth, maxHealth);
        }

        public void Rebind(Health health)
        {
            if (health == null || health.HealthData == null)
            {
                return;
            }

            _maxHealth = health.MaxHealth;
            if (health.HealthData.HealthBarData != null)
            {
                Init(health.HealthData.HealthBarData);
            }
            BindHealth(health, health.CurrentHealth, health.MaxHealth);
        }

        private void BindHealth(Health health, float curHealth, float maxHealth)
        {
            _healthSubscription?.Dispose();
            _healthSubscription = null;

            if (health == null || maxHealth <= 0f)
            {
                return;
            }

            _maxHealth = maxHealth;
            float normHealth = Mathf.Clamp01(curHealth / maxHealth);
            SetHealthBarValue(normHealth);

            if (curHealth <= 0f && ShouldDestroyOnZeroHealth)
            {
                if (HealthBarManager.Instance != null)
                {
                    HealthBarManager.Instance.RemoveHealthBar(health);
                }
                Destroy(gameObject);
                return;
            }

            _healthSubscription = health.CurrentHealthReactive
                .Skip(1)
                .Subscribe(currentHealth =>
                {
                    ChangeHealthBar(currentHealth);
                    if (currentHealth <= 0f && ShouldDestroyOnZeroHealth)
                    {
                        if (HealthBarManager.Instance != null)
                        {
                            HealthBarManager.Instance.RemoveHealthBar(health);
                        }
                        Destroy(gameObject);
                    }
                });
        }

        private void OnDestroy()
        {
            _healthSubscription?.Dispose();
            _healthSubscription = null;
        }

        private void ChangeHealthBar(float currentHealth)
        {
            if (_maxHealth <= 0)
            {
                return;
            }
            float normHealth = Mathf.Clamp01(currentHealth / _maxHealth);
            SetHealthBarValue(normHealth);
        }

        protected abstract void Init(HealthBarData healthBarData);
        protected abstract void SetHealthBarValue(float normHealth);
    }
}
