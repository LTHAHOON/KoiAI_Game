using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KoiAI.UI
{
    public sealed class NavigationPlanetButton : Button
    {
        [SerializeField] private RectTransform _planetVisual;

        private Tween _scaleTween;
        private bool _isPointerInside;

        public override void OnPointerEnter(PointerEventData eventData)
        {
            _isPointerInside = true;
            base.OnPointerEnter(eventData);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            _isPointerInside = false;
            base.OnPointerExit(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);

            if (!_planetVisual || !isActiveAndEnabled)
                return;

            float scale = state switch
            {
                SelectionState.Highlighted => 1.12f,
                SelectionState.Selected when _isPointerInside => 1.12f,
                SelectionState.Pressed => 0.96f,
                _ => 1f
            };

            _scaleTween?.Kill();
            if (instant)
                _planetVisual.localScale = Vector3.one * scale;
            else
                _scaleTween = _planetVisual.DOScale(scale, 0.16f).SetEase(Ease.OutCubic)
                    .SetUpdate(true).SetLink(gameObject);
        }

        protected override void OnDisable()
        {
            _isPointerInside = false;
            _scaleTween?.Kill();
            _scaleTween = null;
            if (_planetVisual)
                _planetVisual.localScale = Vector3.one;

            base.OnDisable();
        }
    }
}
