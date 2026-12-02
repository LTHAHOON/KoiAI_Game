using UnityEngine;

namespace KoiAI.Item
{
    using System;
    using KoiAI.Core;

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

        public WeaponType WeaponType => _weaponType;
        public float WeaponDamage => _weaponDamage;
    }

    public class ProjectileData : ItemData
    {
        [SerializeField]
        private ProjectileType _projectileType;
        [SerializeField]
        private float _projectileDamage;

        public ProjectileType ProjectileType => _projectileType;
        public float Damage => _projectileDamage;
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