
using System;
using UnityEngine;
using static KoiAI.Player.PlayerSFXAudioFeature;

namespace KoiAI.Item
{
    using KoiAI.Skin;
    using KoiAI.Audio;
    using KoiAI.Pool;
    using KoiAI.Utilities;
    
    public class CannonController : WeaponControllerBase
    {
        public float AimSensitivity => _cannonData ? _cannonData.AimSensitity : 15f;

        [SerializeField]
        private float _pitchAngle = 35f;
        [SerializeField]
        private float _yawAngle = 0f;
        [SerializeField]
        private int _maxSteps = 40;
        [SerializeField]
        private float _timeStep = 0.08f;
        [SerializeField]
        private CannonData _cannonData;
        [SerializeField] 
        private LayerMask _targetLayerMask;
    
        private SurfaceAngleFinder _surfaceAngleFinder;
        private CannonAim _cannonAim;
        private CannonSkin _cannonSkin;
        private Pool<CannonBallItem> _pool;
        private Vector3 _hitPoint;
        private bool _hasHitPoint;
        private SphereCollider _companionProjectileSphere;
        private HitEffectTrigger _companionImpactTrigger;
        private Collider[] _companionTriggerHits = new Collider[8];
        private Collider[] _previousCompanionTriggerHits = new Collider[8];
        private Collider[] _companionSplashHits;

        private int _curBallCount = 0;
        private AudioSFXTarget _attackAuidoTarget;
        private int _curBallLoadCount;
        private int _remainingBallCount = 0;
        private int _remainingBallLoadCount = 0;
        private float _curLoadTime = 0f;
        private float _targetLoadTime = 0f;
        private bool _isFireLoading = false;
        private int _reloadBallCount;
        private Action OnPlayFireEffect;

        private void Update()
        {
            if (!_cannonData)
            {
                return;
            }
            if (IsFireLoading())
            {
                #region 발사체 장전 로직
                _curLoadTime += Time.deltaTime;
                float progress = _targetLoadTime > 0f ? Mathf.Clamp01(_curLoadTime / _targetLoadTime) : 1f;
                int count = Mathf.FloorToInt(_reloadBallCount * progress);
                _curBallLoadCount = _curBallCount + count;
                _remainingBallLoadCount = _cannonData.IsInfiniteLoad ? _remainingBallCount : _remainingBallCount - count;
                if (progress >= 1f)
                {
                    CompleteReload();
                }
                #endregion
            }
            if (_cannonSkin && IsAiming())
            {
                ShowAiming();
            }
        }

        public override void Init(WeaponBase wepaonItem)
        {
            ResolveOwnerIdentity(wepaonItem);
            CancelReload();
            _curBallCount = _cannonData.IsInfiniteLoad ? Mathf.Max(0, _cannonData.LoadMaxCount) : 0;
            _remainingBallCount = 0;
            _curBallLoadCount = _curBallCount;
            _remainingBallLoadCount = 0;
            OnPlayFireEffect = () => PlayFireEffect(wepaonItem);
            CannonBallData cannonBallData = _cannonData.CannonBallData;
            ulong id =  gameObject.GetEntityULongID();
            CannonBallItem projectilePrefab = (CannonBallItem)cannonBallData.ItemPrefab;
            PoolManager.Instance.AddPool<CannonBallItem>(id, projectilePrefab, cannonBallData.CannonBallPoolSize, PoolName.Projectile, ownsInstances: true);
            PoolManager.Instance.TryGetPool<CannonBallItem>(id, out _pool);
            CannonBallItem[] cannonBalls = _pool.GetAllInstanceArray();
            _companionProjectileSphere = null;
            _companionImpactTrigger = null;
            for (int i = 0; i < cannonBalls.Length; i++)
            {
                //발사체 스킨 생성
                if (cannonBalls[i].SetupController(_targetLayerMask) && !_companionProjectileSphere)
                {
                    CannonBallSkin skin = cannonBalls[i].CannonBallController.GetCannonBallSkin();
                    skin.TryGetComponent(out _companionProjectileSphere);
                    skin.TryGetComponent(out _companionImpactTrigger);
                }
            }
            _cannonAim = Instantiate(_cannonData.AimPrefab, transform);
            if (_cannonAim)
            {
                _cannonAim.gameObject.SetActive(false);
            }
            _surfaceAngleFinder = new(5);
            InitSkin();
        }

        private void PlayFireEffect(WeaponBase weaponItem)
        {
            if (_cannonSkin.FirePT)
            {
                _cannonSkin.FirePT.Play();
            }
            if (_cannonSkin.FireAudioData)
            {
                var owner = weaponItem ? weaponItem.ItemOwner : null;
                if (!owner)
                {
                    return;
                }
                if (_attackAuidoTarget == null)
                {
                    _attackAuidoTarget = owner.GetAudioSFXTarget(PlayerSFXAuidoProperty.Attack);
                }
                AudioManager.Instance.PlaySFX(_attackAuidoTarget, _cannonSkin.FireAudioData, _cannonSkin.FirePoint.position);
            }
        }

        public override Vector3 GetShotOriginPosition() =>
            (_cannonSkin && _cannonSkin.FirePoint) ? _cannonSkin.FirePoint.position : transform.position;

        public override bool Activate()
        {
            return ActivateWithSpread(0f);
        }

        public override float AttackDelayTime => _cannonData ? _cannonData.AttackDelayTime : base.AttackDelayTime;

        public override bool ActivateWithSpread(float spreadAngle)
        {
            return FireWithDirection(null, spreadAngle);
        }

        public override bool ActivateWithDirection(Vector3 direction, float spreadAngle = 0f)
        {
            Vector3? overrideDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : null;
            return FireWithDirection(overrideDirection, spreadAngle);
        }

        internal float LevelGroundShotRange
        {
            get
            {
                CannonData data = CannonData;
                if (!data || !data.CannonBallData)
                    return 0f;

                float speed = data.LaunchSpeed;
                float gravity = Mathf.Abs(Physics.gravity.y);
                float flightTime = data.CannonBallData.CannonBallLifeTime;
                if (gravity <= 0.001f)
                    return speed * flightTime;

                // At level height, the longest low arc is at 45 degrees unless
                // the projectile lifetime requires a flatter shot.
                float time = Mathf.Min(flightTime, Mathf.Sqrt(2f) * speed / gravity);
                float verticalSpeed = gravity * time * 0.5f;
                return time * Mathf.Sqrt(Mathf.Max(0f, speed * speed - verticalSpeed * verticalSpeed));
            }
        }

        public bool TryCalculateBallisticLaunchDirection(Vector3 targetPoint, out Vector3 launchDirection)
        {
            return TryCalculateBallisticLaunchDirection(GetShotOriginPosition(), targetPoint, out launchDirection);
        }

        internal bool CanHitWithCompanionAim(Transform target, Vector3 aimPoint, Vector3 origin)
        {
            return CanHitWithCompanionAim(target, aimPoint, origin, null);
        }

        internal bool CanHitWithCompanionAim(Transform target, Vector3 aimPoint, Vector3 origin, Vector3? movementOffset)
        {
            Vector3 attackOrigin = GetAttackerOriginPosition() + (movementOffset ?? Vector3.zero);
            return TryCalculateBallisticLaunchDirection(origin, aimPoint, out Vector3 direction) &&
                CanDamageWithCompanionShot(target, origin, direction, attackOrigin, movementOffset.HasValue ? attackOrigin : null);
        }

        internal bool ActivateCompanionShot(Transform target, Vector3 direction, float spreadAngle)
        {
            return target && FireWithDirection(direction, spreadAngle, target);
        }

        private bool TryCalculateBallisticLaunchDirection(Vector3 origin, Vector3 targetPoint, out Vector3 launchDirection)
        {
            launchDirection = Vector3.forward;
            if (!_cannonData || _cannonData.LaunchSpeed <= 0.01f)
            {
                return false;
            }

            Vector3 toTarget = targetPoint - origin;
            Vector3 planar = new Vector3(toTarget.x, 0f, toTarget.z);
            float horizontalDist = planar.magnitude;
            float verticalOffset = toTarget.y;
            float speed = _cannonData.LaunchSpeed;
            float gravity = Mathf.Abs(Physics.gravity.y);
            float maxLifeTime = _cannonData.CannonBallData && _cannonData.CannonBallData.CannonBallLifeTime > 0f
                ? _cannonData.CannonBallData.CannonBallLifeTime
                : 6f;

            if (horizontalDist < 0.05f)
            {
                if (verticalOffset <= 0f)
                {
                    launchDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.down;
                    return true;
                }

                if (gravity <= 0.001f)
                {
                    launchDirection = Vector3.up;
                    return verticalOffset <= speed * maxLifeTime;
                }

                float apexHeight = (speed * speed) / (2f * gravity);
                if (verticalOffset > apexHeight)
                {
                    return false;
                }

                float timeToTarget = (speed - Mathf.Sqrt(Mathf.Max(0f, speed * speed - 2f * gravity * verticalOffset))) / gravity;
                if (timeToTarget > maxLifeTime)
                {
                    return false;
                }

                launchDirection = Vector3.up;
                return true;
            }

            if (gravity <= 0.001f)
            {
                float straightDist = toTarget.magnitude;
                if (straightDist > speed * maxLifeTime)
                {
                    return false;
                }

                launchDirection = toTarget / straightDist;
                return true;
            }

            float v2 = speed * speed;
            float v4 = v2 * v2;
            float discriminant = v4 - gravity * (gravity * horizontalDist * horizontalDist + 2f * verticalOffset * v2);
            if (discriminant < 0f)
            {
                return false;
            }

            float tanTheta = (v2 - Mathf.Sqrt(discriminant)) / (gravity * horizontalDist);
            float angleRad = Mathf.Atan(tanTheta);
            float cosTheta = Mathf.Cos(angleRad);
            float flightTime = cosTheta > 0.001f ? horizontalDist / (speed * cosTheta) : float.MaxValue;
            if (flightTime > maxLifeTime)
            {
                return false;
            }

            Vector3 planarDir = planar / horizontalDist;
            launchDirection = (planarDir * cosTheta + Vector3.up * Mathf.Sin(angleRad)).normalized;
            return true;
        }

        private bool FireWithDirection(Vector3? overrideDirection, float spreadAngle, Transform companionTarget = null)
        {
            if (!_cannonData || _isFireLoading || !CanAttack())
            {
                return false;
            }
            if (_curBallCount <= 0)
            {
                TryAutoReload();
                return false;
            }
            if (_pool == null || !_cannonSkin || !_cannonSkin.FirePoint)
            {
                return false;
            }

            Vector3? companionAttackOrigin = null;
            if (companionTarget)
            {
                companionAttackOrigin = GetAttackerOriginPosition();
                overrideDirection = ApplySpread(overrideDirection.Value, Vector3.up, spreadAngle);
                spreadAngle = 0f;
            }

            CannonBallItem cannonballItem = _pool.Pop();
            if(!cannonballItem)
            {
                return false;
            }
            if (cannonballItem.IsEmptyController())
            {
                if (!cannonballItem.SetupController(_targetLayerMask))
                {
                    _pool.Return(cannonballItem);
                    return false;
                }
            }
            Rigidbody bulletRigid = cannonballItem.Rigidbody;
            if (!bulletRigid ||
                (companionTarget && (!bulletRigid.TryGetComponent(out SphereCollider sphere) ||
                 !bulletRigid.TryGetComponent(out HitEffectTrigger trigger) ||
                 !CanDamageWithCompanionShot(companionTarget, _cannonSkin.FirePoint.position, overrideDirection.Value,
                     companionAttackOrigin.Value, null, sphere, trigger))))
            {
                _pool.Return(cannonballItem);
                return false;
            }

            Vector3 attackerOrigin = companionAttackOrigin ?? GetAttackerOriginPosition();
            uint attackSequence = NextAttackSequence();
            cannonballItem.CannonBallController.SetInstigator(_ownerIdentity);
            cannonballItem.CannonBallController.SetAttackOrigin(attackerOrigin);
            cannonballItem.CannonBallController.SetAttackSequence(attackSequence);
            cannonballItem.TrailRenderer.Clear();
            cannonballItem.TrailRenderer.enabled = false;
            cannonballItem.TrailRenderer.enabled = true;
            --_curBallCount;
            ConsumeAttackCooldown();
            OnPlayFireEffect.Invoke();

            Vector3 fireOrigin = _cannonSkin.FirePoint.position;
            Vector3 launchDirection;
            if (overrideDirection.HasValue)
            {
                launchDirection = ApplySpread(overrideDirection.Value, Vector3.up, spreadAngle);
            }
            else
            {
                Vector3 launchVelocity = GetLaunchVelocity();
                launchDirection = ApplySpread(launchVelocity.normalized, _cannonSkin.FirePoint.up, spreadAngle);
            }
            Vector3 initialVelocity = launchDirection * _cannonData.LaunchSpeed;

            Transform intendedTarget = ResolveCannonAttackIntentTarget(fireOrigin, initialVelocity, cannonballItem);
            cannonballItem.CannonBallController.SetIntendedTarget(intendedTarget);
            NotifyAttackIntent(_ownerIdentity, intendedTarget, attackSequence, clearWhenNull: true);

            bulletRigid.transform.SetPositionAndRotation(
                fireOrigin,
                Quaternion.LookRotation(launchDirection, Vector3.up));
            bulletRigid.angularVelocity = Vector3.zero;
            bulletRigid.linearDamping = _cannonData.LinearDamping;
            bulletRigid.useGravity = true;
            bulletRigid.linearVelocity = initialVelocity;
            if (_cannonData.FireImpulseData)
            {
                _cannonData.FireImpulseData.PlayImpulse(_cannonSkin.FirePoint.position, -launchDirection);
            }
            PoolManager.Instance.ReturnDelay(_pool, cannonballItem, _cannonData.CannonBallData.CannonBallLifeTime);
            TryAutoReload();
            return true;
        }

        private static float ResolveProjectileTriggerSphere(CannonBallItem cannonballItem, out LayerMask excludeLayers)
        {
            excludeLayers = 0;
            if (!cannonballItem)
            {
                return 0f;
            }

            SphereCollider sphereCollider = cannonballItem.Rigidbody
                ? cannonballItem.Rigidbody.GetComponent<SphereCollider>()
                : cannonballItem.GetComponentInChildren<SphereCollider>();
            if (!sphereCollider || !sphereCollider.enabled)
            {
                return 0f;
            }

            excludeLayers = sphereCollider.excludeLayers;
            return GetWorldSphereRadius(sphereCollider);
        }

        private static float GetWorldSphereRadius(SphereCollider sphereCollider)
        {
            Vector3 lossyScale = sphereCollider.transform.lossyScale;
            float maxScale = Mathf.Max(
                Mathf.Abs(lossyScale.x),
                Mathf.Abs(lossyScale.y),
                Mathf.Abs(lossyScale.z));
            return sphereCollider.radius * maxScale;
        }

        private bool CanDamageWithCompanionShot(Transform target, Vector3 origin, Vector3 direction,
            Vector3 attackOrigin, Vector3? sourceFloor)
        {
            SphereCollider sphere = _companionProjectileSphere;
            HitEffectTrigger trigger = _companionImpactTrigger;
            if (_pool != null)
            {
                foreach (CannonBallItem next in _pool.GetAllInstanceArray())
                {
                    if (!next)
                        continue;
                    if (!next.IsEmptyController() && next.Rigidbody is Rigidbody body)
                    {
                        body.TryGetComponent(out sphere);
                        body.TryGetComponent(out trigger);
                    }
                    break;
                }
            }
            return CanDamageWithCompanionShot(target, origin, direction, attackOrigin, sourceFloor, sphere, trigger);
        }

        private bool CanDamageWithCompanionShot(Transform target, Vector3 origin, Vector3 direction,
            Vector3 attackOrigin, Vector3? sourceFloor, SphereCollider sphere, HitEffectTrigger trigger)
        {
            CannonBallData data = _cannonData ? _cannonData.CannonBallData : null;
            if (!data || data.CannonBallLifeTime <= 0f || data.MaxOverlapCount <= 0 || !sphere ||
                !sphere.enabled || !sphere.isTrigger || !trigger ||
                !TryFindCompanionImpact(origin, direction, sphere, trigger, data, out Vector3 impactCenter))
                return false;

            if (_companionSplashHits == null || _companionSplashHits.Length != data.MaxOverlapCount)
                _companionSplashHits = new Collider[data.MaxOverlapCount];
            int count = HitEffectTrigger.CollectDamageTargets(impactCenter, data.RadiusExplosion,
                _companionSplashHits, _targetLayerMask);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _companionSplashHits[i];
                var health = CannonBallController.ResolveDamageHealth(collider);
                if (health && !collider.CompareTag(GameTags.Player) && !health.CompareTag(GameTags.Player) &&
                    (!_ownerIdentity || health.transform.root != _ownerIdentity.transform.root) &&
                    KoiAI.AI.AIBrain.IsSameTargetEntity(target, health.transform) &&
                    health.CanPreviewDamage(_ownerIdentity, attackOrigin, sourceFloor, impactCenter))
                    return true;
            }
            return false;
        }

        private bool TryFindCompanionImpact(Vector3 origin, Vector3 direction, SphereCollider sphere,
            HitEffectTrigger trigger, CannonBallData data, out Vector3 impactCenter)
        {
            int layer = sphere.gameObject.layer;
            int collisionMask = 0;
            for (int candidateLayer = 0; candidateLayer < 32; candidateLayer++)
            {
                if (!Physics.GetIgnoreLayerCollision(layer, candidateLayer))
                    collisionMask |= 1 << candidateLayer;
            }
            if (sphere.attachedRigidbody is Rigidbody body)
                collisionMask = (collisionMask | body.includeLayers.value) & ~body.excludeLayers.value;
            collisionMask = (collisionMask | sphere.includeLayers.value) & ~sphere.excludeLayers.value;

            Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
            Vector3 centerOffset = rotation * Vector3.Scale(sphere.center, sphere.transform.lossyScale);
            float radius = GetWorldSphereRadius(sphere);
            float step = Time.fixedDeltaTime;
            int stepCount = Mathf.FloorToInt(data.CannonBallLifeTime / step);
            float damping = Mathf.Max(0f, 1f - _cannonData.LinearDamping * step);
            Vector3 velocity = direction * _cannonData.LaunchSpeed;
            impactCenter = origin;

            int previousCount = 0;
            // PhysX detects the enter at the start of the step. OnTriggerEnter reads the
            // updated transform at the end of that step when placing the explosion.
            for (int i = 0; i < stepCount; i++)
            {
                int count = Physics.OverlapSphereNonAlloc(impactCenter + centerOffset, radius,
                    _companionTriggerHits, collisionMask, QueryTriggerInteraction.Collide);
                while (count == _companionTriggerHits.Length)
                {
                    Array.Resize(ref _companionTriggerHits, count * 2);
                    count = Physics.OverlapSphereNonAlloc(impactCenter + centerOffset, radius,
                        _companionTriggerHits, collisionMask, QueryTriggerInteraction.Collide);
                }
                velocity = (velocity + Physics.gravity * step) * damping;
                impactCenter += velocity * step;
                for (int j = 0; j < count; j++)
                {
                    Collider other = _companionTriggerHits[j];
                    if (other != sphere && !Physics.GetIgnoreCollision(sphere, other) &&
                        (other.excludeLayers.value & (1 << layer)) == 0 &&
                        Array.IndexOf(_previousCompanionTriggerHits, other, 0, previousCount) == -1 &&
                        trigger.CanTriggerAt(impactCenter, data.RadiusExplosion))
                        return true;
                }
                (_companionTriggerHits, _previousCompanionTriggerHits) =
                    (_previousCompanionTriggerHits, _companionTriggerHits);
                previousCount = count;
            }
            return false;
        }

        private Transform ResolveCannonAttackIntentTarget(Vector3 origin, Vector3 initialVelocity, CannonBallItem cannonballItem)
        {
            if (!_cannonData)
            {
                return null;
            }

            float triggerRadius = ResolveProjectileTriggerSphere(cannonballItem, out LayerMask excludeLayers);
            LayerMask impactLayerMask = (_cannonData.LayerMaskForAim | _targetLayerMask) & ~excludeLayers;
            if (!TrySimulateBallisticHit(
                origin,
                initialVelocity,
                impactLayerMask,
                out Vector3 impactPoint,
                out Collider hitCollider,
                out _,
                castRadius: triggerRadius))
            {
                return null;
            }

            Transform directTarget = ResolveEnemyHealthTransform(hitCollider, _ownerIdentity);
            if (directTarget)
            {
                return directTarget;
            }

            float radius = _cannonData.CannonBallData
                ? Mathf.Max(_cannonData.CannonBallData.RadiusExplosion, 3f)
                : 6f;
            Collider[] cols = Physics.OverlapSphere(impactPoint, radius, _targetLayerMask, QueryTriggerInteraction.Collide);
            Transform best = null;
            float bestDistSqr = float.MaxValue;
            for (int i = 0; i < cols.Length; i++)
            {
                Transform candidate = ResolveEnemyHealthTransform(cols[i], _ownerIdentity);
                if (!candidate)
                {
                    continue;
                }

                float distSqr = (candidate.position - impactPoint).sqrMagnitude;
                if (distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    best = candidate;
                }
            }

            return best;
        }

        private bool TrySimulateBallisticHit(
            Vector3 origin,
            Vector3 initialVelocity,
            LayerMask hitLayerMask,
            out Vector3 hitPoint,
            out Collider hitCollider,
            out Vector3 finalPosition,
            CannonAim aimVisual = null,
            float castRadius = 0f)
        {
            Vector3 position = origin;
            Vector3 velocity = initialVelocity;
            hitPoint = Vector3.zero;
            hitCollider = null;
            const QueryTriggerInteraction triggerQuery = QueryTriggerInteraction.UseGlobal;

            if (aimVisual)
            {
                aimVisual.InitLine(_maxSteps);
            }

            if (castRadius > 0.0001f)
            {
                Collider[] initialOverlaps = Physics.OverlapSphere(position, castRadius, hitLayerMask, triggerQuery);
                if (initialOverlaps.Length > 0)
                {
                    Collider closest = null;
                    float closestDistSqr = float.MaxValue;
                    for (int j = 0; j < initialOverlaps.Length; j++)
                    {
                        Collider overlap = initialOverlaps[j];
                        if (!overlap)
                        {
                            continue;
                        }

                        Vector3 closestPoint = overlap.ClosestPointOnBounds(position);
                        float distSqr = (closestPoint - position).sqrMagnitude;
                        if (distSqr < closestDistSqr)
                        {
                            closestDistSqr = distSqr;
                            closest = overlap;
                        }
                    }

                    if (closest)
                    {
                        hitPoint = position;
                        hitCollider = closest;
                        finalPosition = position;
                        if (aimVisual)
                        {
                            aimVisual.ClearEmptyLine();
                        }
                        return true;
                    }
                }
            }

            for (int i = 0; i < _maxSteps; i++)
            {
                Vector3 previousPosition = position;
                velocity *= 1f - _cannonData.LinearDamping * _timeStep;
                velocity += Physics.gravity * _timeStep;
                position += velocity * _timeStep;
                Vector3 move = position - previousPosition;
                float distance = move.magnitude;

                if (distance > 0.0001f)
                {
                    Vector3 direction = move / distance;
                    bool didHit = castRadius > 0.0001f
                        ? Physics.SphereCast(previousPosition, castRadius, direction, out RaycastHit hit, distance, hitLayerMask, triggerQuery)
                        : Physics.Raycast(previousPosition, direction, out hit, distance, hitLayerMask, triggerQuery);
                    if (didHit)
                    {
                        hitPoint = castRadius > 0.0001f
                            ? previousPosition + direction * hit.distance
                            : hit.point;
                        hitCollider = hit.collider;
                        finalPosition = hitPoint;
                        if (aimVisual)
                        {
                            aimVisual.ClearEmptyLine();
                        }
                        return true;
                    }
                }

                if (aimVisual)
                {
                    aimVisual.SetLinePosition(i, position);
                }
            }

            finalPosition = position;
            return false;
        }
        public override void SetAim(Vector2 aim)
        {
            _yawAngle += aim.x * Time.deltaTime * 10f;
            _yawAngle = Mathf.Clamp(_yawAngle, _cannonData.MinYawAngle, _cannonData.MaxYawAngle);
            _pitchAngle += -aim.y * Time.deltaTime * 10f;
            _pitchAngle = Mathf.Clamp(_pitchAngle, _cannonData.MinPitchAngle, _cannonData.MaxPitchAngle);
        }

        public override void StartAiming(float startPitchAngle = 0, float startYawAngle = 0)
        {
            NotifyAimStateChanged(true);
            _hasHitPoint = false;
            _hitPoint = Vector3.zero;
            _pitchAngle = startPitchAngle;
            _yawAngle = startYawAngle;
            if (_cannonAim)
            {
                _cannonAim.gameObject.SetActive(true);
            }
        }

        public override void EndAiming()
        {
            NotifyAimStateChanged(false);
            _hasHitPoint = false;
            _hitPoint = Vector3.zero;
            if (_cannonAim)
            {
                _cannonAim.gameObject.SetActive(false);
            }
        }

        public void OnLoadCannonBall(CannonBallData cannonBallData)
        {
            if (!_cannonData || !cannonBallData)
            {
                return;
            }
            if (!_cannonData.IsInfiniteLoad)
            {
                _remainingBallCount += cannonBallData.ItemCount;
            }
            TryAutoReload();
        }

        private void TryAutoReload()
        {
            if (_cannonData && _cannonData.IsAutoLoad && _curBallCount <= 0)
            {
                OnReLoadCannonBall();
            }
        }

        public void OnReLoadCannonBall()
        {
            //중복 장전 차단
            if (!_cannonData || _isFireLoading)
            {
                return;
            }
            //탄이 꽉 차있거나 남은 탄이 없을 경우 리턴
            int missingCount = Mathf.Max(0, _cannonData.LoadMaxCount - _curBallCount);
            if (missingCount == 0 || (!_cannonData.IsInfiniteLoad && _remainingBallCount <= 0))
            {
                return;
            }
            _reloadBallCount = _cannonData.IsInfiniteLoad ? missingCount : Mathf.Min(missingCount, _remainingBallCount);
            _curLoadTime = 0f;
            // 빈 탄창을 채우는 속도를 기준으로 보충할 탄 수만큼 장전합니다.
            _targetLoadTime = Mathf.Max(0f, _cannonData.LoadTime) * _reloadBallCount / _cannonData.LoadMaxCount;
            _curBallLoadCount = _curBallCount;
            _remainingBallLoadCount = _remainingBallCount;
            _isFireLoading = true;
            NotifyReloadStateChanged(true);
            if (_targetLoadTime <= 0f)
            {
                CompleteReload();
            }
        }

        public override bool TryInterruptReload()
        {
            if (!_isFireLoading)
            {
                return false;
            }
            // 공격 입력으로 중단할 때는 지금까지 장전된 탄을 유지합니다.
            _curBallCount = _curBallLoadCount;
            _remainingBallCount = _remainingBallLoadCount;
            CancelReload();
            return true;
        }

        private void CompleteReload()
        {
            _curBallCount += _reloadBallCount;
            if (!_cannonData.IsInfiniteLoad)
            {
                _remainingBallCount -= _reloadBallCount;
            }
            CancelReload();
        }

        private void CancelReload()
        {
            bool wasReloading = _isFireLoading;
            _isFireLoading = false;
            _reloadBallCount = 0;
            _curLoadTime = 0f;
            _targetLoadTime = 0f;
            _curBallLoadCount = _curBallCount;
            _remainingBallLoadCount = _remainingBallCount;
            if (wasReloading)
            {
                NotifyReloadStateChanged(false);
            }
        }

        internal void RestoreBossAmmo(int loaded, int reserve)
        {
            CancelReload();
            _curBallCount = _curBallLoadCount = loaded;
            _remainingBallCount = _remainingBallLoadCount = reserve;
        }

        private void OnDisable()
        {
            _hasHitPoint = false;
            _hitPoint = Vector3.zero;
            CancelReload();
        }

        protected override void InitSkin()
        {
            if (_cannonSkin)
            {
                Destroy(_cannonSkin);
            }
            var skin = GetSkin();
            if (skin is CannonSkin cannonSkin)
            {
                if (IsSkinPrefab())
                {
                    _cannonSkin = Instantiate(cannonSkin, transform);
                }
                else
                {
                    _cannonSkin = cannonSkin;
                }
            }

        }

        public override void ChangeSkin()
        {
            if (_cannonSkin)
            {
                Destroy(_cannonSkin);
            }

            var skinPrefab = GetSkin();
            if (skinPrefab != null)
            {
                if (skinPrefab is CannonSkin cannonSkinPrefab)
                {
                    _cannonSkin = Instantiate(cannonSkinPrefab, transform);
                }
            }
        }

        /// <summary>
        /// hitPoint로 향하는 Yaw, Pitch 구하는 함수
        /// </summary>
        public override bool TryGetYawPitch( Vector3 hitPoint, out float yawDeg, out float pitchDeg)
        {
            yawDeg = 0f;
            pitchDeg = 0f;

            var fp = _cannonSkin.FirePoint;
            Vector3 toTarget = hitPoint - fp.position;
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            //바라보는 회전을 계산
            Quaternion lookWorld = Quaternion.LookRotation(toTarget.normalized, Vector3.up);

            //기준 로컬 회전
            Quaternion lookLocal = Quaternion.Inverse(fp.rotation) * lookWorld;

            //로컬 yaw/pitch 추출
            Vector3 e = lookLocal.eulerAngles;
            pitchDeg = Mathf.Repeat(e.x + 180f, 360f) - 180f;
            yawDeg   = Mathf.Repeat(e.y + 180f, 360f) - 180f;

            pitchDeg = -pitchDeg;
            return true;
        }
    
        public Vector3 GetLaunchVelocity()
        {
            var fp = _cannonSkin.FirePoint;

            // yaw/pitch는 fp 로컬 기준 회전 (원래 너가 쓰던 컨벤션 유지)
            Quaternion localAim = Quaternion.Euler(_pitchAngle, _yawAngle, 0f);

            // fp의 현재 회전을 기준으로 월드 방향 생성
            Vector3 worldDir = fp.rotation * (localAim * Vector3.forward);

            return worldDir.normalized * _cannonData.LaunchSpeed;
        }
        private void ShowAiming()
        {
            if(!_cannonAim)
            {
                return;
            }
            bool foundHit = TrySimulateBallisticHit(
                _cannonSkin.FirePoint.position,
                GetLaunchVelocity(),
                _cannonData.LayerMaskForAim,
                out Vector3 rawHitPoint,
                out _,
                out Vector3 finalPosition,
                _cannonAim);

            _hasHitPoint = foundHit;
            if (foundHit)
            {
                _hitPoint = rawHitPoint;
                _hitPoint.y += 0.3f;
            }
            else
            {
                _hitPoint = Vector3.zero;
            }
            //해당 Aim오브젝트는 Local, World 축 차이가 없기 때문에 world기준으로 구하기
            _surfaceAngleFinder.TryGetWorldSurfaceAngle(out Vector3 angleVec, _cannonAim.transform);
            _cannonAim.transform.eulerAngles = angleVec;
            _cannonAim.transform.position = _hasHitPoint ? _hitPoint : finalPosition;
        }

        public override bool IsFireLoading() => _isFireLoading;
        public CannonData CannonData => _cannonData;
        public int CurBallCount => _curBallCount;
        public int RemainingBallCount => _remainingBallCount;
        public int CurBallLoadCount => _curBallLoadCount;
        public int RemainingBallLoadCount => _remainingBallLoadCount;
        public int TotalBallCount => _cannonData != null && _cannonData.IsInfiniteLoad
            ? 0
            : IsFireLoading()
                ? CurBallLoadCount + RemainingBallLoadCount
                : CurBallCount + RemainingBallCount;
    }
}
