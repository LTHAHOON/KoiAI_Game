using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace KoiAI.Player
{
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Rendering;
    using KoiAI.UI;

    public interface IPlayerInteractable
    {
        void Interact(PlayerInteractor playerInteractor);
        void OnCompletedSetOutlineRenderer();
    }

    public interface IInteractPromptProvider
    {
        bool TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText);
    }

    public class PlayerInteractor : MonoBehaviour
    {
        private static PlayerInteractor _feedbackOwner;

        [Header("상호작용 설정")]
        [SerializeField]
        private Transform _rayOrigin;
        [SerializeField]
        [Min(0.01f)]
        private float _interactRadius = 0.2f;
        [SerializeField]
        [Min(0f)]
        private float _interactDistance = 3f;
        [SerializeField]
        private LayerMask _interactableLayerMask = ~0;
        [SerializeField]
        [Min(1)]
        private int _maxHitCount = 16;
        [SerializeField]
        [Min(0f)]
        private float _scanInterval = 0.05f;
        [SerializeField]
        private string _playerInteractableTag = "PlayerInteractable";
        private RaycastHit[] _sphereCastHits;
        private Transform _cachedRayOrigin;
        private bool _isInputSubscribed;
        private RaycastHit _currentHit;
        private float _scanTimer;

        private void Awake()
        {
            int hitCount = Mathf.Max(1, _maxHitCount);
            _sphereCastHits = new RaycastHit[hitCount];
        }

        private void Start()
        {
            // InputService가 먼저 초기화되지 않은 경우를 대비해 한 번 더 연결을 시도합니다.
            SubscribeInput();
        }

        private void Update()
        {
            if (_scanInterval > 0f)
            {
                _scanTimer -= Time.deltaTime;
                if (_scanTimer > 0f)
                {
                    return;
                }
                _scanTimer = _scanInterval;
            }

            if (!TryGetNearestHit(out RaycastHit hit))
            {
                _currentHit = default;
                ReleaseTargetFeedback();
                return;
            }
            if (_feedbackOwner == this && _currentHit.collider == hit.collider)
            {
                return;
            }

            if (!TryGetInteractable(hit, out IPlayerInteractable interactable))
            {
                _currentHit = default;
                ReleaseTargetFeedback();
                return;
            }

            _currentHit = hit;
            ShowPromptForInteractable(hit.collider.gameObject, interactable);
        }

        public void RefreshCurrentPrompt()
        {
            if (_feedbackOwner != this || _currentHit.collider == null)
            {
                return;
            }

            if (TryGetInteractable(_currentHit, out IPlayerInteractable interactable))
            {
                ShowPromptForInteractable(_currentHit.collider.gameObject, interactable);
            }
        }

        private void ShowPromptForInteractable(GameObject targetObject, IPlayerInteractable interactable)
        {
            if (interactable is IInteractPromptProvider promptProvider)
            {
                if (promptProvider.TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText))
                {
                    ContextPromptUIType otherType = promptType == ContextPromptUIType.InteractPrompt
                        ? ContextPromptUIType.LockedInteractPrompt
                        : ContextPromptUIType.InteractPrompt;
                    ContextUI.Hide(otherType);
                    ContextUI.Show(promptType, targetObject, description, keyText, false);
                }
                else
                {
                    HideAllPrompts();
                }
                return;
            }

            ContextUI.Hide(ContextPromptUIType.LockedInteractPrompt);
            ContextUI.Show(ContextPromptUIType.InteractPrompt, targetObject, "상호작용", InputService.PlayerIA.Player.Interact.GetBindingDisplayString(), false);
        }

        internal static void ClearSceneTargets(Scene scene)
        {
            if (_feedbackOwner != null && _feedbackOwner.gameObject.scene == scene)
            {
                _feedbackOwner = null;
            }

            foreach (PlayerInteractor interactor in FindObjectsByType<PlayerInteractor>(
                         FindObjectsInactive.Include))
            {
                if (interactor.gameObject.scene == scene)
                {
                    interactor._currentHit = default;
                    interactor._scanTimer = 0f;
                }
            }

            HideAllPrompts();
        }

        private static void HideAllPrompts()
        {
            ContextUI.Hide(ContextPromptUIType.InteractPrompt);
            ContextUI.Hide(ContextPromptUIType.LockedInteractPrompt);
        }

        private void OnEnable()
        {
            _scanTimer = 0f;
            SubscribeInput();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            _currentHit = default;
            ReleaseTargetFeedback();
        }

        private void ReleaseTargetFeedback()
        {
            if (_feedbackOwner != this)
            {
                return;
            }

            _feedbackOwner = null;
            DetectMaskRendererFeature.ClearInteractableRenderers();
            HideAllPrompts();
        }

        #region Input

        private void SubscribeInput()
        {
            if (_isInputSubscribed || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Interact.performed += OnInteract;
            _isInputSubscribed = true;
        }

        private void UnsubscribeInput()
        {
            if (!_isInputSubscribed || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Player.Interact.performed -= OnInteract;
            _isInputSubscribed = false;
        }

        private void OnInteract(InputAction.CallbackContext context)
        {
            if (_feedbackOwner != this || _currentHit.collider == null ||
                !TryGetInteractable(_currentHit, out IPlayerInteractable interactable))
            {
                return;
            }

            interactable.Interact(this);
        }

        #endregion


        #region Interactable Search

        public bool TryGetInteractable(RaycastHit hit, out IPlayerInteractable interactable)
        {
            interactable = null;
            if (!isActiveAndEnabled || hit.collider == null ||
                EndingSequenceController.IsGameplayInteractionSuppressed)
            {
                return false;
            }

            interactable = hit.collider.GetComponentInParent<IPlayerInteractable>();
            if (interactable == null)
            {
                return false;
            }

            Transform rendererRoot = hit.transform.parent != null ? hit.transform.parent : hit.transform;
            DetectMaskRendererFeature.SetInteractableRenderers(rendererRoot.GetComponentsInChildren<Renderer>());
            _feedbackOwner = this;
            interactable.OnCompletedSetOutlineRenderer();
            return true;
        }

        public bool TryGetInteractable<T>(out T interactable) where T : Component
        {
            interactable = null;
            if (!TryGetNearestHit(out RaycastHit hit))
            {
                return false;
            }

            interactable = hit.collider.GetComponent<T>();
            return interactable != null;
        }

        private bool TryGetNearestHit(out RaycastHit hit)
        {
            hit = default;
            if (EndingSequenceController.IsGameplayInteractionSuppressed)
            {
                return false;
            }

            Transform rayOrigin = GetRayOrigin();
            if (rayOrigin == null || _interactDistance <= 0f)
            {
                return false;
            }

            int hitCount = Physics.SphereCastNonAlloc(rayOrigin.position, _interactRadius, rayOrigin.forward, _sphereCastHits, _interactDistance, _interactableLayerMask, QueryTriggerInteraction.Collide);

            float nearestDistance = float.PositiveInfinity;
            bool isFound = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidateHit = _sphereCastHits[i];
                if (candidateHit.collider == null || !candidateHit.collider.CompareTag(_playerInteractableTag))
                {
                    continue;
                }

                if (candidateHit.distance >= nearestDistance)
                {
                    continue;
                }

                hit = candidateHit;
                nearestDistance = candidateHit.distance;
                isFound = true;
            }

            return isFound;
        }

        private Transform GetRayOrigin()
        {
            if (_rayOrigin != null)
            {
                return _rayOrigin;
            }

            if (_cachedRayOrigin == null && Camera.main != null)
            {
                _cachedRayOrigin = Camera.main.transform;
            }

            return _cachedRayOrigin;
        }

        #endregion
    }
}

