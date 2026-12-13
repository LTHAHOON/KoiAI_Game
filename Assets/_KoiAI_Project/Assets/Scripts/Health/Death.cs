using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using NaughtyAttributes;
using DG.Tweening;
using UnityEngine;

namespace KoiAI.Health
{
    using JetBrains.Annotations;
    using KoiAI.Core;
    using KoiAI.Item;
    using KoiAI.Player;

    [RequireComponent(typeof(Health), typeof(Collider), typeof(EntityIdentity))]
    public abstract class Death : MonoBehaviour
    {
        [SerializeField]
        private LayerMask _excludeLayersWhenDie;
        [SerializeField]
        private float _destroyDuration = 1f;
        [SerializeField]
        private float _ditherDuration = 0.6f;
        [SerializeField]
        private ParticleSystem _deathParticlePrefab;
        [SerializeField]
        private Vector3 _deathParticlePosOffset;
        [SerializeField]
        private bool _useDropItemProp;
        [ShowIf(nameof(_useDropItemProp))]
        [SerializeField]
        private ItemPropDropper _itemPropDropper;
        
        private static readonly int DitherAlphaID = Shader.PropertyToID("_Dither_Alpha");
        private Material[] _materials;
        private EntityIdentity _myIdentity;
        private Rigidbody _rigidbody;
        private Health _health;
        private Collider _collider;

        private void Awake()
        {
            MeshRenderer[] meshRenderers = GetComponentsInChildren<MeshRenderer>();
            if (meshRenderers != null && meshRenderers.Length > 0)
            {
                _materials = meshRenderers.Select(meshRenderer => meshRenderer.material).ToArray();
            }
            else
            {
                 SkinnedMeshRenderer[] skinnedMeshRenderers = GetComponentsInChildren<SkinnedMeshRenderer>();
                if (skinnedMeshRenderers != null && skinnedMeshRenderers.Length > 0)
                {
                    _materials = skinnedMeshRenderers.Select(skinnedMeshRenderer => skinnedMeshRenderer.material).ToArray();
                }
            }
            _health = GetComponent<Health>();
            _myIdentity = GetComponent<EntityIdentity>();
            _collider = GetComponent<Collider>();
            TryGetComponent<Rigidbody>(out _rigidbody);
            _health.OnDeath += OnDeath;
            Initialize();
        }

        private async UniTask OnDeath(EntityIdentity instigatorIdentity)
        {
            GameplayEvents.OnKilled?.Invoke(new ObjectiveProgressEventData(instigatorIdentity, _myIdentity));
            if (_rigidbody)
            {
                _rigidbody.excludeLayers = _excludeLayersWhenDie;
            }
            _collider.excludeLayers = _excludeLayersWhenDie;
            ParticleSystem deathParticle = null;
            if(_deathParticlePrefab)
            {
                deathParticle = Instantiate(_deathParticlePrefab);
                deathParticle.transform.position = transform.position + _deathParticlePosOffset;
                if(deathParticle)
                {
                    deathParticle.Play();    
                }    
            }
            if(_useDropItemProp)
            {
                float dropScale = 1f;
                ItemPickUpSize ownerSize = ItemPickUpSize.None;
                if (instigatorIdentity && instigatorIdentity.TryGetComponent(out PlayerEquipment equipment))
                {
                    dropScale = equipment.ItemDropScale;
                    ownerSize = equipment.ItemPickUpSize;
                }
                _itemPropDropper.DropItemProps(transform.position, dropScale, ownerSize);
            }
            OnDeath(_health);

            if (_materials != null)
            {
                for (int i = 0; i < _materials.Length; ++i)
                {
                    if (_materials[i] && _materials[i].HasProperty(DitherAlphaID))
                    {
                        _materials[i].DOFloat(0f, DitherAlphaID, _ditherDuration);
                    }
                }
            }
            try
            {
                await UniTask.WhenAll(
                    DeathDelayTask(destroyCancellationToken),
                    WaitUntilStopDeathParticle(deathParticle, destroyCancellationToken));
            }
            catch (OperationCanceledException)
            {
                if (deathParticle)
                {
                    Destroy(deathParticle.gameObject);
                }
                return;
            }

            if (deathParticle)
            {
                Destroy(deathParticle.gameObject);
            }
            if (_health)
            {
                Destroy(_health.gameObject);
            }
        }

        private async UniTask DeathDelayTask(System.Threading.CancellationToken cancellationToken)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(_destroyDuration), cancellationToken: cancellationToken);
        }
        
        private async UniTask WaitUntilStopDeathParticle(ParticleSystem deathParticle, System.Threading.CancellationToken cancellationToken)
        {
            if (deathParticle)
            {
                await UniTask.WaitUntil(() => !deathParticle || deathParticle.isStopped, cancellationToken: cancellationToken);
            }
        }


        public abstract void Initialize();
        public abstract void OnDeath(Health health);
    }
}
