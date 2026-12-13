using System;
using UnityEngine;
using R3;

namespace KoiAI.Health
{
    using KoiAI.Utilities;

    public abstract class HealthBar : FollowableUI
    {
        private float _maxHealth = -1f;
        private Health _boundHealth;
        private IDisposable _healthSubscription;
        private bool _destroyOnDeath = true;

        public bool DestroyOnDeath => _destroyOnDeath;

        public void Init(Health health, HealthBarData healthBarData, float curHealth, float maxHealth)
        {
            _destroyOnDeath = healthBarData == null || healthBarData.HealthBarType != HealthBarType.BaseUI;
            _maxHealth = maxHealth;
            BindHealth(health);
            float normHealth = maxHealth > 0f ? Mathf.Clamp01(curHealth / maxHealth) : 0f;
            SetHealthBarValue(normHealth);
            Init(healthBarData);
        }

        public void Rebind(Health health)
        {
            if (health == null || health == _boundHealth)
            {
                return;
            }

            _maxHealth = health.MaxHealth;
            BindHealth(health);
            OnRebound();
            ChangeHealthBar(health.CurrentHealth);
        }

        private void BindHealth(Health health)
        {
            UnbindHealth();

            _boundHealth = health;
            if (_boundHealth == null)
            {
                return;
            }

            _boundHealth.OnHealed += HandleHealed;
            _healthSubscription = _boundHealth.CurrentHealthReactive.Subscribe(currentHealth =>
            {
                ChangeHealthBar(currentHealth);
                if (currentHealth <= 0f && _destroyOnDeath)
                {
                    HealthBarManager.Instance?.RemoveHealthBar(health);
                    Destroy(gameObject);
                }
            });
        }

        private void UnbindHealth()
        {
            if (_healthSubscription != null)
            {
                _healthSubscription.Dispose();
                _healthSubscription = null;
            }

            if (_boundHealth != null)
            {
                _boundHealth.OnHealed -= HandleHealed;
                _boundHealth = null;
            }
        }

        protected virtual void OnDestroy()
        {
            UnbindHealth();
        }

        private void HandleHealed(float healedAmount)
        {
            OnHealed(healedAmount);
        }

        protected virtual void OnHealed(float healedAmount) { }
        protected virtual void OnRebound() { }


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
