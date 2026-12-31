using UnityEngine;

namespace KoiAI.Item
{
    using KoiAI.AI;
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
        private Vector3? _attackOrigin;
        private uint _attackSequence;
        private Transform _intendedTarget;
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
            
            _hitEffectTrigger.Init(cannonBallData.MaxOverlapCount, cannonBallData.RadiusExplosion, OnHit, targetLayerMask);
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

        public void SetAttackOrigin(Vector3? attackOrigin)
        {
            _attackOrigin = attackOrigin;
        }

        public void SetAttackSequence(uint attackSequence)
        {
            _attackSequence = attackSequence;
        }

        public void SetIntendedTarget(Transform intendedTarget)
        {
            _intendedTarget = intendedTarget;
        }

        private void OnDisable()
        {
            _instigator = null;
            _attackOrigin = null;
            _attackSequence = 0;
            _intendedTarget = null;
        }

        private void OnHit(Collider triggerCollider, Collider[] targetColliders, int hitCount)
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
            Transform triggerEnemyTransform = WeaponControllerBase.ResolveEnemyHealthTransform(triggerCollider, _instigator);
            Transform damagedTriggerTarget = null;
            bool triggerTargetKilled = false;
            Transform closestDamagedTarget = null;
            float closestDamagedDistSqr = float.MaxValue;
            bool damagedIntendedTarget = false;
            Vector3 explosionCenter = _cannonBallSkin ? _cannonBallSkin.transform.position : transform.position;

            if (hitCount > 0 && targetColliders != null)
            {
                int count = Mathf.Min(hitCount, targetColliders.Length);
                for (int i = 0; i < count; i++)
                {
                    Collider col = targetColliders[i];
                    Health health = ResolveDamageHealth(col);
                    if (!health)
                    {
                        continue;
                    }

                    float healthBefore = health.CurrentHealth;
                    bool wasDead = health.IsDead;
                    health.ChangeHealth(-_cannonBallData.Damage, _instigator, hitImpulseData: _cannonBallData.PlayerHitImpulseData, attackOrigin: _attackOrigin, attackSequence: _attackSequence, impactPosition: explosionCenter);

                    bool didDamage = !wasDead && health.CurrentHealth < healthBefore;
                    if (!didDamage)
                    {
                        continue;
                    }

                    if (triggerEnemyTransform && AIBrain.IsSameTargetEntity(health.transform, triggerEnemyTransform))
                    {
                        if (health.IsDead)
                        {
                            triggerTargetKilled = true;
                        }
                        else
                        {
                            damagedTriggerTarget = health.transform;
                        }
                    }

                    if (_intendedTarget && AIBrain.IsSameTargetEntity(health.transform, _intendedTarget))
                    {
                        damagedIntendedTarget = !health.IsDead;
                    }

                    Transform enemyTransform = WeaponControllerBase.ResolveEnemyHealthTransform(col, _instigator);
                    if (!enemyTransform)
                    {
                        continue;
                    }

                    float distSqr = (enemyTransform.position - explosionCenter).sqrMagnitude;
                    if (distSqr < closestDamagedDistSqr)
                    {
                        closestDamagedDistSqr = distSqr;
                        closestDamagedTarget = enemyTransform;
                    }
                }
            }

            if (_instigator && _attackSequence > 0)
            {
                if (triggerTargetKilled)
                {
                    WeaponControllerBase.NotifyAttackIntent(_instigator, null, _attackSequence, clearWhenNull: true);
                }
                else if (damagedTriggerTarget)
                {
                    WeaponControllerBase.NotifyAttackIntent(_instigator, damagedTriggerTarget, _attackSequence, clearWhenNull: false);
                }
                else if (!damagedIntendedTarget)
                {
                    if (closestDamagedTarget)
                    {
                        WeaponControllerBase.NotifyAttackIntent(_instigator, closestDamagedTarget, _attackSequence, clearWhenNull: false);
                    }
                    else
                    {
                        WeaponControllerBase.NotifyAttackIntent(_instigator, null, _attackSequence, clearWhenNull: true);
                    }
                }
            }
        }

        public CannonBallSkin GetCannonBallSkin() => _cannonBallSkin;

        internal static Health ResolveDamageHealth(Collider collider)
        {
            if (!collider)
                return null;
            return collider.TryGetComponent(out Health health) ? health : collider.GetComponentInParent<Health>();
        }
    }
}
