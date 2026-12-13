using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace KoiAI.Health
{
    public class HealthImageMaterialBar : HealthBar
    {
        [SerializeField]
        private Image _healthImage;
        [SerializeField]
        private string _healthColorProperty = "_Main_Color";
        [SerializeField]
        private string _healthAmountProperty = "_Gauge_Amount";
        [SerializeField]
        private RectTransform _healthBarRect;
        [SerializeField]
        private Color _healFlashColor = new(0.35f, 1.45f, 0.75f, 0.9f);
    
        private int _healthAmountID = -1;
        private int _healthColorID = -1;
        private Material _material;
        private Color _baseHealthColor;
        private bool _hasBaseHealthColor;
        private Vector3 _defaultScale = Vector3.one;
        private bool _hasDefaultScale;
        private Tween _healColorTween;

        protected override bool ShouldDestroyOnZeroHealth => false;
    
        private void OnDisable()
        {
            _healColorTween?.Kill();
            _healColorTween = null;
            if (_healthBarRect)
            {
                _healthBarRect.DOKill();
                if (_hasDefaultScale)
                {
                    _healthBarRect.localScale = _defaultScale;
                }
            }
            if (_material && _material.HasProperty(_healthAmountID))
            {
                _material.SetFloat(_healthAmountID, 1);
            }
            if (_material && _hasBaseHealthColor && _material.HasProperty(_healthColorID))
            {
                _material.SetColor(_healthColorID, _baseHealthColor);
            }
        }
    
        protected override void Init(HealthBarData healthBarData)
        {
            if (healthBarData is not HealthImageMaterialData healthImageMaterialData || !_healthBarRect || !_healthImage)
            {
                return;
            }

            if (!_hasDefaultScale)
            {
                _defaultScale = _healthBarRect.localScale;
                _hasDefaultScale = true;
            }

            if(!_material)
            {
                InitMaterialProperty();
                if (!_material || !_material.HasProperty(_healthColorProperty)|| !_material.HasProperty(_healthAmountID))
                {
                    return;
                }
            }
            _baseHealthColor = healthImageMaterialData.HealthColor;
            _hasBaseHealthColor = true;
            _material.SetFloat(_healthAmountID, 1);
            _material.SetColor(_healthColorID, _baseHealthColor);
            _healthBarRect.rect.Set(0f, 0f, healthImageMaterialData.Width, healthImageMaterialData.Height);
        }

        protected override void OnRebound()
        {
            _healColorTween?.Kill();
            _healColorTween = null;
            if (_healthBarRect)
            {
                _healthBarRect.DOKill();
                if (_hasDefaultScale)
                {
                    _healthBarRect.localScale = _defaultScale;
                }
            }
            if (_material && _hasBaseHealthColor && _material.HasProperty(_healthColorID))
            {
                _material.SetColor(_healthColorID, _baseHealthColor);
            }
        }

        protected override void OnHealed(float healedAmount)
        {
            if (_healthBarRect)
            {
                if (!_hasDefaultScale)
                {
                    _defaultScale = _healthBarRect.localScale;
                    _hasDefaultScale = true;
                }
                _healthBarRect.DOKill();
                _healthBarRect.localScale = _defaultScale;
                _healthBarRect.DOPunchScale(Vector3.one * 0.08f, 0.25f, 6, 0.5f)
                    .SetUpdate(true)
                    .SetLink(gameObject);
            }

            if (_material && _hasBaseHealthColor && _material.HasProperty(_healthColorID))
            {
                _healColorTween?.Kill();
                _material.SetColor(_healthColorID, _healFlashColor);
                _healColorTween = _material.DOColor(_baseHealthColor, _healthColorID, 0.35f)
                    .SetUpdate(true)
                    .SetLink(gameObject);
            }
        }
    
        private void InitMaterialProperty()
        {
            _material = _healthImage.material;
            _healthColorID = Shader.PropertyToID(_healthColorProperty);
            _healthAmountID = Shader.PropertyToID(_healthAmountProperty);
        }
    
        protected override void SetHealthBarValue(float normHealth)
        {
            if (!_material || !_material.HasProperty(_healthColorProperty))
            {
                return;
            }

            //같은 material이 있을 경우 주의 요망
            _material.SetFloat(_healthAmountID, normHealth);
        }

    }
}
