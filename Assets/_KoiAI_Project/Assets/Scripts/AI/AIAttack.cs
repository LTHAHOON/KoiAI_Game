using UnityEngine;
using System;

namespace KoiAI.AI
{
    using KoiAI.AnimatorSystem;
    using KoiAI.Item;
    using KoiAI.Player;
    using KoiAI.Utilities;

    [Serializable]
    public class AIAttackExtensionData : AIFeatureExtensionData
    {
        #region 공격 데이터
        [Range(0f, 30f)]
        [SerializeField]
        private float _shotSpreadAngle = 5f;

        #endregion
        public float ShotSpreadAngle => _shotSpreadAngle;
    }

    public class AIAttack : AIFeature
    {
        private AIAttackExtensionData _extensionData;
        private WeaponActivateGroup _weaponRandomGroup;
        private WeaponControllerBase _weaponController;
        private PlayerController _playerController;
        private bool _isKoiCompanion;
        private AIWeaponAim _weaponAim;
        private WeaponControllerBase _pendingShot;
        private int _pendingShotFrame = -1;
        private AnimatorParamData _animParamData;
        private Transform _cachedTarget;
        private Collider _targetCollider;
        private Transform _activeSwordSwingTarget;


        public override void InitFeature(AIFeatureValueData enemyFeatureValueData = null,
            AIFeatureExtensionData enemyFeatureExtensionData = null)
        {
            if(enemyFeatureExtensionData is not AIAttackExtensionData extensionData)
            {
                return;
            }
            _extensionData = extensionData;
            if(Brain.TryGetComponent(out _weaponAim))
            {
                _weaponAim.OnAimUpdated += OnAimUpdated;
                Brain.destroyCancellationToken.Register(() =>
                {
                    if (_weaponAim)
                    {
                        _weaponAim.OnAimUpdated -= OnAimUpdated;
                    }
                });
            }

            if (Brain.IsCompanion)
            {
                Brain.TryGetComponent(out _playerController);
                _isKoiCompanion = _playerController != null && _playerController.TryGetComponent<PlayerEquipment>(out _);
            }

            if(!Brain.TryGetComponent<WeaponActivateGroup>(out _weaponRandomGroup))
            {
                _weaponRandomGroup = Brain.GetComponentInChildren<WeaponActivateGroup>(true);
                if (_weaponRandomGroup == null)
                {
                    if (_playerController != null)
                    {
                        return;
                    }

                    Debug.LogError("This Object needs WeaponActivateRandomGroup Component");
                    return;
                }
            }

            if (Brain.AIAnimatorData.IsValid())
            {
                _animParamData = Brain.AIAnimatorData.AnimParamData;
            }

            for (int i = 0; i < _weaponRandomGroup.ActivateTargets.Count; i++)
            {
                WeaponControllerBase weapon = _weaponRandomGroup.ActivateTargets[i].ActivateTarget;
                weapon.OnReloadStateChanged -= OnReloadStateChanged;
                weapon.OnReloadStateChanged += OnReloadStateChanged;
                Brain.destroyCancellationToken.Register(() => weapon.OnReloadStateChanged -= OnReloadStateChanged);
                weapon.Init(null);
            }
        }

        private void OnReloadStateChanged(bool isReloading)
        {
            if (Brain && _animParamData)
            {
                _animParamData.SetReloadParameter(Brain.AIAnimator, isReloading && !Brain.IsDead);
            }
        }

        public override bool CheckEnable()
        {
            if (Brain && Brain.IsCompanion)
            {
                WeaponControllerBase weapon = GetAttackWeapon();
                if (weapon is CannonController || weapon is SwordController || weapon is GunController)
                {
                    return IsTargetValidAndInRange(weapon);
                }
            }

            return base.CheckEnable();
        }

        public override bool CheckDisable()
        {
            if (Brain && Brain.IsCompanion)
            {
                WeaponControllerBase weapon = GetAttackWeapon();
                if (weapon is CannonController || weapon is SwordController || weapon is GunController)
                {
                    return !IsTargetValidAndInRange(weapon);
                }
            }

            return base.CheckDisable();
        }

        public override void EnterFeature()
        {
            if (Brain.IsDead)
            {
                return;
            }

            _weaponController = GetAttackWeapon();
            if (_weaponController)
            {
                _weaponController.StartAiming();
            }
        }

        public override void UpdateFeature()
        {
            if (_playerController)
            {
                WeaponControllerBase desiredWeapon = GetAttackWeapon();
                if (_weaponController != desiredWeapon)
                {
                    if (_weaponController)
                    {
                        _weaponController.EndAiming();
                    }
                    _weaponController = desiredWeapon;
                    if (_weaponController)
                    {
                        _weaponController.StartAiming();
                    }
                }
            }

            if (Brain.IsDead || !_weaponController)
            {
                return;
            }

            if (Brain.IsCompanion && Brain.IsCompanionDefending)
            {
                _pendingShot = null;
                return;
            }

            if (_weaponController is SwordController activeSword && activeSword.IsAttacking)
            {
                Transform currentTarget = Brain.TargetContext.HasTarget ? Brain.TargetContext.Target : null;
                if (!IsTargetValidAndInRange(activeSword) ||
                    !currentTarget ||
                    (_activeSwordSwingTarget != null && !AIBrain.IsSameTargetEntity(_activeSwordSwingTarget, currentTarget)))
                {
                    activeSword.CancelActiveAttack(exitAnimatorState: true);
                    _activeSwordSwingTarget = null;
                    _pendingShot = null;
                }
            }

            if (Brain.IsCompanion &&
                _weaponController is GunController companionGun &&
                !companionGun.IsFireLoading() &&
                companionGun.CurBallCount <= 0)
            {
                companionGun.OnReLoadBullet();
                return;
            }

            if (Brain.IsCompanion &&
                _weaponController is CannonController companionCannon &&
                !companionCannon.IsFireLoading() &&
                companionCannon.CurBallCount <= 0 &&
                companionCannon.CannonData &&
                (companionCannon.CannonData.IsInfiniteLoad || companionCannon.RemainingBallCount > 0))
            {
                companionCannon.OnReLoadCannonBall();
                return;
            }

            if (!IsTargetValidAndInRange(_weaponController))
            {
                _pendingShot = null;
                return;
            }

            if (_weaponController.IsFireLoading() || !_weaponController.CanAttack())
            {
                return;
            }

            _pendingShot = null;
            _weaponController = GetAttackWeapon();
            if (_weaponController && IsTargetValidAndInRange(_weaponController))
            {
                if (_weaponAim && _weaponAim.isActiveAndEnabled && _weaponAim.Weapon == _weaponController)
                {
                    _pendingShot = _weaponController;
                    _pendingShotFrame = Time.frameCount;
                }
                else
                {
                    float spread = GetShotSpreadAngle(_weaponController);
                    if (_weaponController is SwordController)
                    {
                        _activeSwordSwingTarget = Brain.TargetContext.HasTarget ? Brain.TargetContext.Target : null;
                    }
                    ActivateAimedWeapon(_weaponController, spread);
                }
            }
        }

        private WeaponControllerBase GetCompanionEquippedWeapon()
        {
            if (!_playerController)
            {
                return null;
            }

            WeaponControllerBase weapon = _playerController.CurrentWeaponController;
            if (_isKoiCompanion && weapon is SwordController)
            {
                return null;
            }

            return weapon;
        }

        private WeaponControllerBase GetAttackWeapon()
        {
            WeaponControllerBase equipped = GetCompanionEquippedWeapon();
            if (equipped != null)
            {
                return equipped;
            }

            WeaponControllerBase fallback = _weaponRandomGroup ? ActivateRandom.GetRandomActivateTarget(_weaponRandomGroup) : null;
            if (_isKoiCompanion && fallback is SwordController)
            {
                return null;
            }

            return fallback;
        }

        internal bool TryGetCompanionAttackRadius(out float radius, out bool ranged)
        {
            WeaponControllerBase weapon = GetAttackWeapon();
            ranged = weapon is not SwordController;
            if (weapon is SwordController sword && sword.GetWeaponData() is SwordData swordData)
            {
                // Allow room for the vertical component of the sword's hit sphere.
                radius = swordData.AttackRange * 0.45f;
                return radius > 0f;
            }

            float weaponRange = weapon switch
            {
                GunController => GunController.ShotRange,
                CannonController cannon => cannon.LevelGroundShotRange,
                _ => Brain.CompanionAttackRange
            };
            // Leave headroom for target movement and the difference between the muzzle
            // and the point the navigation controller moves to.
            radius = Mathf.Min(Brain.CompanionAttackRange, weaponRange) * 0.75f;
            return weapon && radius > 0f;
        }

        internal bool CanEngageFromHere(Transform target)
        {
            return target && IsTargetValidAndInRange(GetAttackWeapon(), target);
        }

        internal bool CanEngageFromPosition(Transform target, Vector3 position)
        {
            return IsTargetValidAndInRange(GetAttackWeapon(), target, position);
        }

        private bool IsTargetValidAndInRange(WeaponControllerBase weapon)
        {
            return IsTargetValidAndInRange(weapon, Brain ? Brain.TargetContext.Target : null);
        }

        private bool IsTargetValidAndInRange(WeaponControllerBase weapon, Transform target)
        {
            return IsTargetValidAndInRange(weapon, target, null);
        }

        private bool IsTargetValidAndInRange(WeaponControllerBase weapon, Transform target, Vector3? candidatePosition)
        {
            if (!Brain || !weapon || !target)
                return false;
            if (!target.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (target.TryGetComponent(out Health.Health targetHealth) ||
                (targetHealth = target.GetComponentInParent<Health.Health>()) != null)
            {
                if (targetHealth.IsDead)
                {
                    return false;
                }
            }

            if (!Brain.IsCompanion)
            {
                return true;
            }

            if (_cachedTarget != target)
            {
                _cachedTarget = target;
                _targetCollider = target.GetComponent<Collider>();
                if (!_targetCollider)
                {
                    _targetCollider = target.GetComponentInChildren<Collider>();
                }
            }

            Vector3 position = candidatePosition ?? Brain.transform.position;
            if (weapon is SwordController sword)
            {
                return sword.CanHitFromPosition(target, position);
            }

            Vector3 aimPoint = _targetCollider ? _targetCollider.bounds.center : target.position;
            Vector3 origin = weapon.GetShotOriginPosition();
            if (candidatePosition.HasValue)
            {
                Vector3 facing = Vector3.ProjectOnPlane(aimPoint - position, Vector3.up);
                Quaternion aimRotation = facing.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(facing)
                    : Brain.transform.rotation;
                origin = position + aimRotation * Brain.transform.InverseTransformDirection(origin - Brain.transform.position);
            }

            if (weapon is CannonController cannon)
            {
                return cannon.CanHitWithCompanionAim(target, aimPoint, origin,
                    candidatePosition.HasValue ? position - Brain.transform.position : null);
            }

            float maxRange = weapon is GunController
                ? Mathf.Min(Brain.CompanionAttackRange, GunController.ShotRange)
                : Brain.CompanionAttackRange;

            Vector3 targetPoint = _targetCollider
                ? _targetCollider.ClosestPoint(position)
                : target.position;
            Vector3 planarOffset = targetPoint - position;
            planarOffset.y = 0f;
            return planarOffset.magnitude <= maxRange &&
                (weapon is not GunController gun ||
                 gun.CanHitWithCompanionAim(target, aimPoint, origin));
        }

        private Vector3 GetOwnerForwardAimDirection(WeaponControllerBase weapon)
        {
            Vector3 forward = Vector3.ProjectOnPlane(Brain.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = Brain.transform.forward;
            }
            forward.Normalize();

            if (!Brain.TargetContext.HasTarget || !Brain.TargetContext.Target)
            {
                return forward;
            }

            Transform target = Brain.TargetContext.Target;
            if (_cachedTarget != target)
            {
                _cachedTarget = target;
                _targetCollider = target.GetComponent<Collider>();
                if (!_targetCollider)
                {
                    _targetCollider = target.GetComponentInChildren<Collider>();
                }
            }

            Vector3 targetPoint = _targetCollider ? _targetCollider.bounds.center : target.position;
            if (Brain.IsCompanion && weapon is SwordController sword &&
                sword.TryGetMeleeHitPoint(target, out Vector3 meleeHitPoint))
            {
                Vector3 toMeleePoint = Vector3.ProjectOnPlane(meleeHitPoint - Brain.transform.position, Vector3.up);
                if (toMeleePoint.sqrMagnitude > 0.0001f)
                {
                    return toMeleePoint.normalized;
                }
            }

            if (Brain.IsCompanion && weapon is CannonController cannon &&
                cannon.TryCalculateBallisticLaunchDirection(targetPoint, out Vector3 ballisticDir))
            {
                return ballisticDir;
            }

            Vector3 toTarget = targetPoint - weapon.GetShotOriginPosition();
            if (Brain.IsCompanion && toTarget.sqrMagnitude > 0.0001f)
            {
                return toTarget.normalized;
            }

            float horizontalDist = new Vector2(toTarget.x, toTarget.z).magnitude;
            if (horizontalDist > 0.0001f)
            {
                return (forward * horizontalDist + Vector3.up * toTarget.y).normalized;
            }

            return toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : forward;
        }

        private float GetShotSpreadAngle(WeaponControllerBase weapon)
        {
            float spread = _extensionData != null ? _extensionData.ShotSpreadAngle : 0f;
            if (Brain && Brain.IsCompanion && weapon is CannonController)
            {
                return Mathf.Min(spread, 2f);
            }
            return spread;
        }

        private void ActivateAimedWeapon(WeaponControllerBase weapon, float spread)
        {
            Vector3 direction = GetOwnerForwardAimDirection(weapon);
            if (Brain.IsCompanion && weapon is CannonController cannon)
                cannon.ActivateCompanionShot(Brain.TargetContext.Target, direction, spread);
            else
                weapon.ActivateWithDirection(direction, spread);
        }

        private void OnAimUpdated()
        {
            if (!Brain.isActiveAndEnabled || Brain.IsDead || Brain.IsCompanionDefending || !Brain.TargetContext.HasTarget)
            {
                _pendingShot = null;
                return;
            }
            if (!_pendingShot || _pendingShotFrame != Time.frameCount || _pendingShot != _weaponController)
            {
                return;
            }
            if(!_pendingShot.IsAiming() || _pendingShot.IsFireLoading() || !IsTargetValidAndInRange(_pendingShot))
            {
                _pendingShot = null;
                return;
            }

            if (Brain.IsCompanion)
            {
                ActivateAimedWeapon(_pendingShot, GetShotSpreadAngle(_pendingShot));
            }
            else
            {
                _pendingShot.ActivateWithSpread(_extensionData.ShotSpreadAngle);
            }
            _pendingShot = null;
        }

        public override void ExitFeature()
        {
            _pendingShot = null;
            _activeSwordSwingTarget = null;
            if (_weaponController is SwordController activeSword)
            {
                activeSword.CancelActiveAttack(exitAnimatorState: true);
            }
            if(Brain.IsDead)
            {
                return;
            }
            if (_weaponController)
            {
                _weaponController.EndAiming();
                _weaponController = null;
            }
        }
    }
}
