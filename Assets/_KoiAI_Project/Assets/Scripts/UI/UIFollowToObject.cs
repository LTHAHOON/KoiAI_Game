using UnityEngine;

namespace KoiAI.Utilities
{
    using KoiAI.UI;
    
    [DefaultExecutionOrder(300)]
    [RequireComponent(typeof(RectTransform))]
    public class UIFollowToObject : MonoBehaviour
    {
        [SerializeField]
        private CanvasType _parentCanvasType;
        [SerializeField]
        private GameObject _targetObject;
        [SerializeField]
        private Vector3 _viewPortOffset;
        [SerializeField]
        private Vector3 _worldOffset;
        [SerializeField]
        private Vector3 _scaleOffset;
        [SerializeField]
        private float _maxDistance;
        [SerializeField]
        private float _scaleMax;
        [SerializeField]
        private float _scaleMin;
    
        private RectTransform _rectTransform;
        private Camera _camera;
        private Vector2 _lastAnchoredPos;
        private Vector3 _lastScale;
        private bool _hasLastTransform;

        private void Awake()
        {
            _camera = Camera.main;
            _rectTransform = GetComponent<RectTransform>();
        }

        private void OnEnable()
        {
            _hasLastTransform = false;
        }

        private void LateUpdate()
        {
            UIFollowProcess();
        }

        private void UIFollowProcess()
        {
            if (!_targetObject || !_camera || !_rectTransform)
            {
                return;
            }
            Vector3 targetWorldPos = _targetObject.transform.position + _worldOffset;
            Vector3 targetViewPortPos = _camera.WorldToViewportPoint(targetWorldPos) + _viewPortOffset;
            if (targetViewPortPos.z <= 0)
            {
                return;
            }

            Vector2 nextAnchoredPos = UIManager.Instance.ViewPortToAnchoredPoint(targetViewPortPos, _parentCanvasType);

            Vector3 dir = _camera.transform.position - _targetObject.transform.position;
            float distance = dir.sqrMagnitude;
            float scale = distance / _maxDistance;
            scale = Mathf.Clamp(scale, _scaleMin, _scaleMax);
            Vector3 nextScale = new Vector3(scale, scale, scale) + _scaleOffset;

            if (!_hasLastTransform || (nextAnchoredPos - _lastAnchoredPos).sqrMagnitude > 0.0001f)
            {
                _rectTransform.anchoredPosition = nextAnchoredPos;
                _lastAnchoredPos = nextAnchoredPos;
            }

            if (!_hasLastTransform || (nextScale - _lastScale).sqrMagnitude > 0.00001f)
            {
                transform.localScale = nextScale;
                _lastScale = nextScale;
            }

            _hasLastTransform = true;
        }

        public Vector3 ViewPortOffset
        {
            get => _viewPortOffset;
            set => _viewPortOffset = value;
        }

        public void SetTargetObject(GameObject targetObj)
        {
            _targetObject = targetObj;
        }
    }
}
