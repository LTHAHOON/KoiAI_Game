using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.Core;
    using KoiAI.Health;
    using KoiAI.Utilities;
    using KoiAI.Skin;

    public class CannonBallController : MonoBehaviour
    {
        private CannonBallSkin _cannonBallSkin;
        private HitEffectTrigger _hitEffectTrigger;

        private CannonBallData _cannonBallData;
        private EntityIdentity _instigator;
        public bool Init(CannonBallData cannonBallData, LayerMask targetLayerMask)
        {
            _cannonBallData = cannonBallData;
            if (!_cannonBallSkin)
            {
                _cannonBallSkin = GetComponentInChildren<CannonBallSkin>();
            }
            if (!_hitEffectTrigger)
            {
                _hitEffectTrigger = GetComponentInChildren<HitEffectTrigger>();
            }
            
            _hitEffectTrigger.Init(cannonBallData.MaxOverlapCount,cannonBallData.RadiusExplosion, OnHit,targetLayerMask);
            return true;
        }

        public void SetSkin(CannonBallSkin cannonBallSkin)
        {
            _cannonBallSkin = cannonBallSkin;
        }

        public void SetInstigator(EntityIdentity instigator)
        {
            _instigator = instigator;
        }

        private void OnHit(Collider[] targetColliders, int hitCount)
        {
            if (!_cannonBallData)
            {
                return;
            }
            _cannonBallSkin.TrailRenderer.enabled = false;
            if (_cannonBallData.ImpactImpulseData)
            {
                _cannonBallData.ImpactImpulseData.PlayImpulse(transform.position);
            }
            if (hitCount <= 0)
            {
                return;
            }

            for (int i = 0; i < targetColliders.Length; i++)
            {   
                if (targetColliders[i] && targetColliders[i].TryGetComponent(out Health health))
                {
                    health.ChangeHealth(-_cannonBallData.Damage, _instigator, hitImpulseData: _cannonBallData.PlayerHitImpulseData);
                }
            }
        }

        public CannonBallSkin GetCannonBallSkin() => _cannonBallSkin;
    }
}
