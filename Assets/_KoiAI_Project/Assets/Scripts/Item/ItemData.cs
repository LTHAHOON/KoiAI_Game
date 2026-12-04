using UnityEngine;

namespace KoiAI.Item
{
    using System;
    using KoiAI.Core;
    using KoiAI.KoiCamera;

    public enum WeaponType
    {
        Cannon,
        Gun,
        Sword,
    
    }

    public enum ProjectileType
    {
        CannonBall,
        Bullet,
    }

    public class WeaponData : ItemData
    {
        [SerializeField]
        private WeaponType _weaponType;
        [SerializeField]
        private float _weaponDamage;
        [SerializeField, Min(0f)]
        [Tooltip("공격 후 다음 공격까지 대기할 시간(초)입니다.")]
        private float _attackDelayTime = 0.25f;
        [SerializeField]
        [Tooltip("조준 카메라의 Pitch 범위를 이 무기의 값으로 변경합니다.")]
        private bool _overrideAimCameraPitch;
        [SerializeField]
        private float _aimCameraMinPitch = -35f;
        [SerializeField]
        private float _aimCameraMaxPitch = 60f;
        [Header("Camera Impulse")]
        [SerializeField]
        [Tooltip("무기 발사 시 발생할 시네머신 임펄스 데이터입니다.")]
        private CameraImpulseData _fireImpulseData;

        public WeaponType WeaponType => _weaponType;
        public float WeaponDamage => _weaponDamage;
        public float AttackDelayTime => _attackDelayTime;
        public bool OverrideAimCameraPitch => _overrideAimCameraPitch;
        public float AimCameraMinPitch => _aimCameraMinPitch;
        public float AimCameraMaxPitch => _aimCameraMaxPitch;
        public CameraImpulseData FireImpulseData => _fireImpulseData;
    }

    public class ProjectileData : ItemData
    {
        [SerializeField]
        private ProjectileType _projectileType;
        [SerializeField]
        private float _projectileDamage;
        [Header("Camera Impulse")]
        [SerializeField]
        [Tooltip("발사체 충돌 시 발생할 시네머신 임펄스 데이터입니다.")]
        private CameraImpulseData _impactImpulseData;
        [SerializeField]
        [Tooltip("이 발사체가 플레이어에게 데미지를 입힐 때 발생할 시네머신 임펄스 데이터입니다.")]
        private CameraImpulseData _playerHitImpulseData;

        public ProjectileType ProjectileType => _projectileType;
        public float Damage => _projectileDamage;
        public CameraImpulseData ImpactImpulseData => _impactImpulseData;
        public CameraImpulseData PlayerHitImpulseData => _playerHitImpulseData;
    }

    public abstract class ItemData : EntityData
    {
        [SerializeField]
        [Tooltip("null이면 프리팹의 기존 픽업 이벤트 조건을 사용합니다.")]
        private ItemPickUpCondition _itemPickUpCondition;

        [SerializeField]
        [Min(1)]
        private int _itemCount = 1;
        [SerializeField]
        private ItemBase _itemPrefab;

        [SerializeField]
        private Texture2D _itemTex;
        [SerializeField]
        private Mesh _itemMesh;
        [SerializeField]
        private Material[] _itemMaterials;
        [SerializeField]
        private string _itemName;
        [SerializeField]
        private string _itemDescription;
        [SerializeField]
        private bool _isCreatableObj = false;
        
        private Sprite _itemIcon;

        public Sprite ItemIcon
        {
            get
            {
                if (_itemIcon == null && _itemTex != null)
                {
                    _itemIcon = Sprite.Create(
                        _itemTex,
                        new Rect(0f, 0f, _itemTex.width, _itemTex.height),
                        new Vector2(0.5f, 0.5f));
                }
                return _itemIcon;
            }
        }   

        public Mesh ItemMesh => _itemMesh;
        public Material[] ItemMaterials => _itemMaterials;
        public bool IsCreatableObj => _isCreatableObj;
        public int ItemCount => _itemCount;
        public ItemBase ItemPrefab => _itemPrefab;
        public Texture2D ItemTex => _itemTex;
        public string ItemName => _itemName;
        public string ItemDescription => _itemDescription;
        public ItemPickUpCondition ItemPickUpCondition => _itemPickUpCondition;
        public Guid ItemId => GetEntityID();
    }
}