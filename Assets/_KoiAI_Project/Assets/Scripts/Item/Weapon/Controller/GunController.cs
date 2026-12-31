using System;
using UnityEngine;
using static KoiAI.Player.PlayerSFXAudioFeature;

namespace KoiAI.Item
{
    using KoiAI.Pool;
    using KoiAI.Skin;
    using KoiAI.Utilities;
    using KoiAI.Audio;
    using KoiAI.KoiCamera;
    using KoiAI.VFX;

    public class GunController : WeaponControllerBase
    {
        public float AimSensitivity => _gunData ? _gunData.AimSensitity : 15f;
        public event Action TargetHit;

        [SerializeField]
        private LayerMask _targetLayerMask;
        [SerializeField]
        private bool _useFirePointForShot;
        [Header("Bullet Tracer")]
        [SerializeField]
        private GunTracerSystem _tracerSystem;
        [SerializeField, Min(1)]
        private int _tracerInterval = 3;

        private uint _shotCount;
        private GunData _gunData;
        private GunSkin _gunSkin;
        private Pool<BulletItem> _pool;
        private bool _isPlayerGun;
        private UnityEngine.Camera _playerAimCamera;
        private AimCameraPivot _aimCameraPivot;

        private int _curBallCount = 0;
        private AudioSFXTarget _attackAuidoTarget;
        private int _curBallLoadCount;
        private int _remainingBallCount = 0;
        private int _remainingBallLoadCount = 0;
        private float _curLoadTime = 0f;
        private float _targetLoadTime = 0f;
        private bool _isFireLoading = false;
        private int _reloadBallCount;
        private float _pitchAngle;
        private float _yawAngle;
        private Action OnPlayFireEffect;

        private void Update()
        {
            if (!_gunData || !IsFireLoading())
            {
                return;
            }
            #region 발사체 장전 로직
            _curLoadTime += Time.deltaTime;
            float progress = _targetLoadTime > 0f ? Mathf.Clamp01(_curLoadTime / _targetLoadTime) : 1f;
            int count = Mathf.FloorToInt(_reloadBallCount * progress);
            _curBallLoadCount = _curBallCount + count;
            _remainingBallLoadCount = _gunData.IsInfiniteLoad ? _remainingBallCount : _remainingBallCount - count;
            if (progress >= 1f)
            {
                CompleteReload();
            }
            #endregion
        }

        private void OnDisable()
        {
            CancelReload();
            StopFireEffect();
        }

        public override void Init(WeaponBase weaponItem)
        {
            ResolveOwnerIdentity(weaponItem);
            _gunData = GetWeaponData<GunData>();
            _isPlayerGun = weaponItem && weaponItem.ItemOwner;
            if (_isPlayerGun)
            {
                _tracerSystem = weaponItem.ItemOwner.GunTracerSystem;
                _playerAimCamera = weaponItem.ItemOwner.WeaponAimCamera;
                _aimCameraPivot = weaponItem.ItemOwner.AimCameraPivot;
                if (!_playerAimCamera)
                {
                    Debug.LogError("Player gun requires the weapon aim camera on PlayerController.", this);
                }
                if (_gunData.TracerPrefab && !_tracerSystem)
                {
                    Debug.LogError("Player gun requires the gun tracer system on PlayerController.", this);
                }
            }
            CancelReload();
            _curBallCount = _gunData.IsInfiniteLoad ? Mathf.Max(0, _gunData.LoadMaxCount) : 0;
            _remainingBallCount = 0;
            _curBallLoadCount = _curBallCount;
            _remainingBallLoadCount = 0;
            OnPlayFireEffect = () => PlayFireEffect(weaponItem);
            BulletData bulletData = _gunData.BulletData;
            ulong id = gameObject.GetEntityULongID();
            BulletItem projectilePrefab = (BulletItem)bulletData.ItemPrefab;
            PoolManager.Instance.AddPool<BulletItem>(id, projectilePrefab, bulletData.BulletPoolSize, PoolName.Projectile, ownsInstances: true);
            PoolManager.Instance.TryGetPool<BulletItem>(id, out _pool);
            BulletItem[] bullets = _pool.GetAllInstanceArray();
            for (int i = 0; i < bullets.Length; i++)
            {
                //발사체 스킨 생성
                bullets[i].SetupController();
            }
            InitSkin();
            if (_isPlayerGun && (!_gunSkin || !_gunSkin.FirePoint))
            {
                Debug.LogError("Player gun requires a gun skin with a fire point.", this);
            }
        }
        
        private void PlayFireEffect(WeaponBase weaponItem)
        {
            if (!_gunSkin)
            {
                return;
            }
            if (_gunSkin.FirePT)
            {
                _gunSkin.FirePT.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _gunSkin.FirePT.Play(true);
            }
            if (_gunSkin.FireAudioData)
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
                Vector3 audioPosition = _gunSkin.FirePoint ? _gunSkin.FirePoint.position : transform.position;
                AudioManager.Instance.PlaySFX(_attackAuidoTarget, _gunSkin.FireAudioData, audioPosition);
            }
        }

        private void StopFireEffect()
        {
            if (_gunSkin && _gunSkin.FirePT)
            {
                _gunSkin.FirePT.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        public override Vector3 GetShotOriginPosition() => GetShotOrigin().position;

        private Transform GetShotOrigin() => (_useFirePointForShot && _gunSkin && _gunSkin.FirePoint) ? _gunSkin.FirePoint : transform;

        public override bool Activate()
        {
            return ActivateWithSpread(0f);
        }

        public override bool ActivateWithSpread(float spreadAngle)
        {
            return FireWithDirection(null, spreadAngle);
        }

        public override bool ActivateWithDirection(Vector3 direction, float spreadAngle = 0f)
        {
            Vector3? overrideDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : null;
            return FireWithDirection(overrideDirection, spreadAngle);
        }

        private bool FireWithDirection(Vector3? overrideDirection, float spreadAngle)
        {
            if (!_gunData || _isFireLoading || !CanAttack())
            {
                return false;
            }
            if (_isPlayerGun && !_playerAimCamera)
            {
                Debug.LogError("Player gun cannot fire without its weapon aim camera.", this);
                return false;
            }
            if (_isPlayerGun && (!_gunSkin || !_gunSkin.FirePoint))
            {
                Debug.LogError("Player gun cannot fire without its gun skin and fire point.", this);
                return false;
            }
            if (_curBallCount <= 0)
            {
                TryAutoReload();
                return false;
            }
            if (_pool == null)
            {
                return false;
            }

            BulletItem bulletItem = _pool.Pop();
            if (!bulletItem)
            {
                return false;
            }
            --_curBallCount;
            ConsumeAttackCooldown();
            
            if (bulletItem.IsEmptyController())
            {
                if (!bulletItem.SetupController())
                {
                    return false;
                }
            }
            Vector3 attackerOrigin = GetAttackerOriginPosition();
            uint attackSequence = NextAttackSequence();
            bulletItem.BulletController.SetInstigator(_ownerIdentity);
            bulletItem.BulletController.SetAttackOrigin(attackerOrigin);
            bulletItem.BulletController.SetAttackSequence(attackSequence);
            OnPlayFireEffect.Invoke();

            Transform shotOrigin = GetShotOrigin();
            Vector3 shotDirection;
            Transform intendedTarget = null;
            if (overrideDirection.HasValue)
            {
                shotDirection = overrideDirection.Value;
                if (Physics.Raycast(shotOrigin.position, shotDirection, out RaycastHit dirHit, ShotRange, _targetLayerMask))
                {
                    intendedTarget = ResolveEnemyHealthTransform(dirHit.collider, _ownerIdentity);
                }
            }
            else if (_isPlayerGun)
            {
                Ray aimRay = _playerAimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                bool hasAimHit = Physics.Raycast(aimRay, out RaycastHit aimHit, ShotRange, _targetLayerMask);
                Vector3 aimPoint = hasAimHit
                    ? aimHit.point
                    : aimRay.GetPoint(ShotRange);
                if (hasAimHit)
                {
                    intendedTarget = ResolveEnemyHealthTransform(aimHit.collider, _ownerIdentity);
                }
                Vector3 toAimPoint = aimPoint - shotOrigin.position;
                shotDirection = Vector3.Dot(toAimPoint, aimRay.direction) > 0f
                    ? toAimPoint.normalized
                    : aimRay.direction;
            }
            else
            {
                shotDirection = shotOrigin.rotation * (Quaternion.Euler(_pitchAngle, _yawAngle, 0f) * Vector3.forward);
            }
            NotifyAttackIntent(_ownerIdentity, intendedTarget, attackSequence, clearWhenNull: true);
            shotDirection = ApplySpread(shotDirection, shotOrigin.up, spreadAngle);

            if (_isPlayerGun && !overrideDirection.HasValue && _aimCameraPivot)
            {
                _aimCameraPivot.AddRecoil(
                    _gunData.RecoilVertical,
                    _gunData.RecoilHorizontal,
                    _gunData.RecoilSnappiness,
                    _gunData.RecoilRecoverySpeed,
                    _gunData.MaxRecoilPitch);
            }
            if (_gunData.FireImpulseData)
            {
                _gunData.FireImpulseData.PlayImpulse(shotOrigin.position, -shotDirection);
            }

            Vector3 end = shotOrigin.position + shotDirection * ShotRange;
            if(Physics.Raycast(shotOrigin.position, shotDirection, out RaycastHit hit, ShotRange, _targetLayerMask))
            {
                end = hit.point;
                bool didHitTarget = bulletItem.BulletController.OnHit(hit);
                if (_isPlayerGun && didHitTarget)
                {
                    TargetHit?.Invoke();
                }
            }

            // 기존 Raycast 결과로 시각적 Tracer 생성
            if (_tracerSystem)
            {
                ++_shotCount;

                if (_shotCount % (uint)_tracerInterval == 0)
                {
                    _tracerSystem.Play(shotOrigin.position, end, _gunData.TracerPrefab);
                }
            }


            PoolManager.Instance.ReturnDelay(_pool, bulletItem, 2f);

            if (_curBallCount <= 0)
            {
                TryAutoReload();
            }

            return true;
        }
        public override void SetAim(Vector2 aim)
        {
            if (!_gunData)
            {
                return;
            }
            _yawAngle = Mathf.Clamp(_yawAngle + aim.x * Time.deltaTime * 10f, _gunData.MinYawAngle, _gunData.MaxYawAngle);
            _pitchAngle = Mathf.Clamp(_pitchAngle - aim.y * Time.deltaTime * 10f, _gunData.MinPitchAngle, _gunData.MaxPitchAngle);
        }

        public override void StartAiming(float startPitchAngle = 0, float startYawAngle = 0)
        {
            NotifyAimStateChanged(true);
            _pitchAngle = startPitchAngle;
            _yawAngle = startYawAngle;
            if (_isPlayerGun && _playerAimCamera)
            {
                Ray aimRay = _playerAimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(aimRay, out RaycastHit aimHit, ShotRange, _targetLayerMask))
                {
                    Transform aimedEnemy = ResolveEnemyHealthTransform(aimHit.collider, _ownerIdentity);
                    if (aimedEnemy)
                    {
                        NotifyAttackIntent(_ownerIdentity, aimedEnemy, NextAttackSequence(), clearWhenNull: false);
                    }
                }
            }
        }

        public override void EndAiming()
        {
            NotifyAimStateChanged(false);
        }

        public void OnLoadCannonBall(BulletData bulletData)
        {
            if (!_gunData || !bulletData)
            {
                return;
            }
            if (!_gunData.IsInfiniteLoad)
            {
                _remainingBallCount += bulletData.ItemCount;
            }
            TryAutoReload();
        }

        private void TryAutoReload()
        {
            if (_gunData && _gunData.IsAutoLoad && _curBallCount <= 0)
            {
                OnReLoadBullet();
            }
        }

        public void OnReLoadBullet()
        {
            //중복 장전 차단
            if (!_gunData || _isFireLoading)
            {
                return;
            }
            //탄이 꽉 차있거나 남은 탄이 없을 경우 리턴
            int missingCount = Mathf.Max(0, _gunData.LoadMaxCount - _curBallCount);
            if (missingCount == 0 || (!_gunData.IsInfiniteLoad && _remainingBallCount <= 0))
            {
                return;
            }
            _reloadBallCount = _gunData.IsInfiniteLoad ? missingCount : Mathf.Min(missingCount, _remainingBallCount);
            _curLoadTime = 0f;
            // 빈 탄창을 채우는 속도를 기준으로 보충할 탄 수만큼 장전합니다.
            _targetLoadTime = Mathf.Max(0f, _gunData.LoadTime) * _reloadBallCount / _gunData.LoadMaxCount;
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
            if (!_gunData.IsInfiniteLoad)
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

        protected override void InitSkin()
        {
            if (_gunSkin)
            {
                Destroy(_gunSkin);
            }
            var skin = GetSkin();
            if (skin is GunSkin gunSkin)
            {
                if (IsSkinPrefab())
                {
                    _gunSkin = Instantiate(gunSkin, transform);
                }
                else
                {
                    _gunSkin = gunSkin;
                }
            }
            StopFireEffect();

        }

        public override void ChangeSkin()
        {
            if (_gunSkin)
            {
                Destroy(_gunSkin);
            }

            var skinPrefab = GetSkin();
            if (skinPrefab != null)
            {
                if (skinPrefab is GunSkin gunSkinPrefab)
                {
                    _gunSkin = Instantiate(gunSkinPrefab, transform);
                }
            }
        }

        public override bool IsFireLoading() => _isFireLoading;
        internal const float ShotRange = 500f;

        internal bool CanHitWithCompanionAim(Transform target, Vector3 aimPoint, Vector3 origin)
        {
            Vector3 direction = aimPoint - origin;
            return Physics.Raycast(origin, direction.normalized, out RaycastHit hit, ShotRange, _targetLayerMask) &&
                KoiAI.AI.AIBrain.IsSameTargetEntity(target, hit.transform);
        }

        public GunData GunData => _gunData ? _gunData : GetWeaponData<GunData>();
        public int CurBallCount => _curBallCount;
        public int RemainingBallCount => _remainingBallCount;
        public int CurBallLoadCount => _curBallLoadCount;
        public int RemainingBallLoadCount => _remainingBallLoadCount;
        public int TotalBallCount => _gunData != null && _gunData.IsInfiniteLoad
            ? 0
            : IsFireLoading()
                ? CurBallLoadCount + RemainingBallLoadCount
                : CurBallCount + RemainingBallCount;
    }
}
