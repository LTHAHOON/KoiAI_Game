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
        private AIWeaponAim _weaponAim;
        private WeaponControllerBase _pendingShot;
        private int _pendingShotFrame = -1;
        private AnimatorParamData _animParamData;
        private Transform _cachedTarget;
        private Collider _targetCollider;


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
                WeaponControllerBase equippedWeapon = _playerController.CurrentWeaponController;
                if (_weaponController != equippedWeapon)
                {
                    if (_weaponController)
                    {
                        _weaponController.EndAiming();
                    }
                    _weaponController = equippedWeapon;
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

            if (_weaponController.IsFireLoading() || !_weaponController.CanAttack())
            {
                return;
            }

            _pendingShot = null;
            _weaponController = GetAttackWeapon();
            if (_weaponController)
            {
                if (_weaponAim && _weaponAim.isActiveAndEnabled && _weaponAim.Weapon == _weaponController)
                {
                    _pendingShot = _weaponController;
                    _pendingShotFrame = Time.frameCount;
                }
                else
                {
                    _weaponController.ActivateWithDirection(
                        GetOwnerForwardAimDirection(_weaponController),
                        _extensionData.ShotSpreadAngle);
                }
            }
        }

        private WeaponControllerBase GetAttackWeapon()
        {
            if (_playerController && _playerController.CurrentWeaponController != null)
            {
                return _playerController.CurrentWeaponController;
            }

            return _weaponRandomGroup ? ActivateRandom.GetRandomActivateTarget(_weaponRandomGroup) : null;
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
            Vector3 toTarget = targetPoint - weapon.GetShotOriginPosition();
            float horizontalDist = new Vector2(toTarget.x, toTarget.z).magnitude;
            if (horizontalDist > 0.0001f)
            {
                return (forward * horizontalDist + Vector3.up * toTarget.y).normalized;
            }

            return toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : forward;
        }

        private void OnAimUpdated()
        {
            if(Brain.IsDead || !Brain.TargetContext.HasTarget)
            {
                return;
            }
            if (!_pendingShot || _pendingShotFrame != Time.frameCount || _pendingShot != _weaponController)
            {
                return;
            }
            if(!_pendingShot.IsAiming() || _pendingShot.IsFireLoading())
            {
                return;
            }

            _pendingShot.ActivateWithSpread(_extensionData.ShotSpreadAngle);
            _pendingShot = null;
        }

        public override void ExitFeature()
        {
            _pendingShot = null;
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
