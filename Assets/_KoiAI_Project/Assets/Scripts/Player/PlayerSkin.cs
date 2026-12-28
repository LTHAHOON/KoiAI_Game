using DG.Tweening;
using UnityEngine;

namespace KoiAI.Player
{
    using KoiAI.Skin;
    
    public class PlayerSkin : Skin
    {
        [SerializeField]
        private Material _faceMaterial;
        [SerializeField]
        private Material _bodyMaterial;
        [SerializeField] 
        private Transform _resoucePoint;
        [SerializeField] 
        private Transform _weaponPoint;
        [SerializeField]
        private Transform _feetPoint;
        [SerializeField]
        private Transform _capPoint;
        [SerializeField]
        private Transform _glassesPoint;
        [SerializeField]
        private Transform _capePoint;

        private Tween _deathTween;
        private Animator _deathAnimator;
        private bool _deathAnimatorWasEnabled;
        private Transform _deathHead;
        private Transform _deathBody;
        private Vector3 _headPosition;
        private Vector3 _bodyPosition;
        private Quaternion _headRotation;
        private Quaternion _bodyRotation;

        internal void PlayDeathSeparation(Animator animator, LayerMask groundMask)
        {
            if (_deathHead || !_capPoint || !_capPoint.parent || !_capPoint.parent.parent)
                return;

            // The costume sockets identify the head and its rigid body mount.
            _deathHead = _capPoint.parent;
            _deathBody = _deathHead.parent;
            _headPosition = _deathHead.localPosition;
            _headRotation = _deathHead.localRotation;
            _bodyPosition = _deathBody.localPosition;
            _bodyRotation = _deathBody.localRotation;
            _deathAnimator = animator;
            _deathAnimatorWasEnabled = animator && animator.enabled;
            if (animator)
                animator.enabled = false;

            Vector3 headStart = _deathHead.position;
            float height = Vector3.Distance(headStart, _deathBody.position);
            Vector3 side = transform.right;
            float spread = height * 0.95f;
            if (Physics.SphereCast(headStart, height * 0.22f, side, out RaycastHit wall,
                    spread, groundMask, QueryTriggerInteraction.Ignore))
                spread = Mathf.Max(0f, wall.distance - height * 0.05f);

            Vector3 rest = headStart + side * spread - Vector3.up * (height * 0.4f);
            if (Physics.Raycast(rest + Vector3.up * height, Vector3.down, out RaycastHit floor,
                    height * 3f, groundMask, QueryTriggerInteraction.Ignore))
                rest.y = Mathf.Max(rest.y, floor.point.y + height * 0.42f);
            // Keep the whole presentation with the skin if the actor is repositioned.
            Vector3 headStartOnSkin = transform.InverseTransformPoint(headStart);
            Vector3 restOnSkin = transform.InverseTransformPoint(rest);
            Vector3 arcOnSkin = transform.InverseTransformVector(Vector3.up * (height * 0.35f));
            Quaternion headStartRotation = Quaternion.Inverse(transform.rotation) * _deathHead.rotation;
            Quaternion headRestRotation = Quaternion.AngleAxis(75f, Vector3.forward) * headStartRotation;

            _deathTween = DOVirtual.Float(0f, 1f, 0.75f, progress =>
            {
                float settle = Mathf.SmoothStep(0f, 1f, progress);
                _deathBody.localRotation = _bodyRotation * Quaternion.AngleAxis(-20f * settle, Vector3.forward);
                _deathBody.localPosition = _bodyPosition - Vector3.up * (height * 0.08f * settle);
                Vector3 headPosition = Vector3.Lerp(headStartOnSkin, restOnSkin, settle) +
                    Mathf.Sin(progress * Mathf.PI) * arcOnSkin;
                _deathHead.SetPositionAndRotation(transform.TransformPoint(headPosition),
                    transform.rotation * Quaternion.Slerp(headStartRotation, headRestRotation, settle));
            }).SetEase(Ease.Linear).SetUpdate(true).SetLink(gameObject);
        }

        internal void RestoreDeathSeparation()
        {
            _deathTween?.Kill();
            _deathTween = null;
            if (_deathBody)
                _deathBody.SetLocalPositionAndRotation(_bodyPosition, _bodyRotation);
            if (_deathHead)
                _deathHead.SetLocalPositionAndRotation(_headPosition, _headRotation);
            if (_deathAnimator)
                _deathAnimator.enabled = _deathAnimatorWasEnabled;
            _deathBody = null;
            _deathHead = null;
            _deathAnimator = null;
        }

        private void OnDisable()
        {
            RestoreDeathSeparation();
        }

        public void SetDontDestroy()
        {
            DontDestroyOnLoad(this);
        }

        public Material FaceMaterial => _faceMaterial;
        public Material BodyMaterial => _bodyMaterial;  
        public Transform ResoucePoint => _resoucePoint;
        public Transform WeaponPoint => _weaponPoint;
        public Transform FeetPoint => _feetPoint;
        public Transform CapPoint => _capPoint;
        public Transform GlassesPoint => _glassesPoint;
        public Transform CapePoint => _capePoint;
    }
}
