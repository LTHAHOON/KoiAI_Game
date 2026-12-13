using UnityEngine;
using UnityEngine.AI;

namespace KoiAI.Health
{
    using KoiAI.AI;

    public class RagdollDeath : Death
    {
        [Header("References")]
        [SerializeField]
        private Animator _animator;
        [SerializeField]
        private NavMeshAgent _navMeshAgent;
        [SerializeField]
        private AIWeaponAim _weaponAim;
        [SerializeField]
        private Rigidbody _hipsRigidbody;
        [SerializeField]
        private Rigidbody[] _ragdollRigidbodies;
        [SerializeField]
        private Collider[] _ragdollColliders;

        [Header("Collapse Impulse")]
        [SerializeField]
        private float _backwardImpulse = 8f;
        [SerializeField]
        private float _upwardImpulse = 2f;

        private Collider _rootCollider;
        private Rigidbody _rootRigidbody;

        public override void Initialize()
        {
            if (!_animator)
            {
                TryGetComponent(out _animator);
            }
            if (!_navMeshAgent)
            {
                TryGetComponent(out _navMeshAgent);
            }
            if (!_weaponAim)
            {
                TryGetComponent(out _weaponAim);
            }
            TryGetComponent(out _rootCollider);
            TryGetComponent(out _rootRigidbody);

            SetRagdollActive(false);
        }

        public override void OnDeath(Health health)
        {
            if (_weaponAim)
            {
                _weaponAim.enabled = false;
            }
            if (_animator)
            {
                _animator.enabled = false;
            }
            if (_navMeshAgent)
            {
                _navMeshAgent.enabled = false;
            }
            if (_rootCollider)
            {
                _rootCollider.enabled = false;
            }
            if (_rootRigidbody)
            {
                if (!_rootRigidbody.isKinematic)
                {
                    _rootRigidbody.linearVelocity = Vector3.zero;
                    _rootRigidbody.angularVelocity = Vector3.zero;
                }
                _rootRigidbody.isKinematic = true;
                _rootRigidbody.detectCollisions = false;
            }

            SetRagdollActive(true);

            if (_hipsRigidbody)
            {
                Vector3 impulse = -transform.forward * _backwardImpulse + Vector3.up * _upwardImpulse;
                _hipsRigidbody.AddForce(impulse, ForceMode.VelocityChange);
            }
        }

        private void SetRagdollActive(bool isActive)
        {
            if (_ragdollColliders != null)
            {
                for (int i = 0; i < _ragdollColliders.Length; i++)
                {
                    if (_ragdollColliders[i])
                    {
                        _ragdollColliders[i].enabled = isActive;
                    }
                }
            }

            if (_ragdollRigidbodies != null)
            {
                for (int i = 0; i < _ragdollRigidbodies.Length; i++)
                {
                    Rigidbody rb = _ragdollRigidbodies[i];
                    if (!rb)
                    {
                        continue;
                    }

                    rb.isKinematic = !isActive;
                    rb.useGravity = isActive;
                    rb.detectCollisions = isActive;
                    if (isActive)
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                }
            }
        }
    }
}
