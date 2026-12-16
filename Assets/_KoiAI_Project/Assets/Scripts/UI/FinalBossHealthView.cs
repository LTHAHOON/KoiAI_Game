using KoiAI.Core;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.UI
{
    public sealed class FinalBossHealthView : MonoBehaviour
    {
        [SerializeField] private FinalBossEncounter _encounter;
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private Image _fill;
        private System.IDisposable _subscription;

        private void OnEnable()
        {
            _encounter.BossHealthShown += Bind;
            Bind(_encounter.BossHealth);
        }

        private void OnDisable()
        {
            _encounter.BossHealthShown -= Bind;
            _subscription?.Dispose();
            _subscription = null;
        }

        private void Bind(Health.Health health)
        {
            _subscription?.Dispose();
            _subscription = null;
            _group.alpha = health ? 1 : 0;
            if (health)
                _subscription = health.CurrentHealthReactive.Subscribe(value => _fill.fillAmount = value / health.MaxHealth);
        }
    }
}
