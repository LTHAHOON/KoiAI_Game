using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

namespace KoiAI.Interact
{
    using KoiAI.AI;
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Nav;
    using KoiAI.Player;
    using KoiAI.Quest;
    using KoiAI.Rendering;
    using KoiAI.UI;
    using UnityEngine.InputSystem;

    public class RoiRescueInteractable : BaseInteractable<PlayerInteractor>, IPlayerInteractable, IInteractPromptProvider
    {
        private static readonly int RescueHash = Animator.StringToHash("Rescue");

        [Header("Quest")]
        [SerializeField]
        private QuestData _rescueKillQuest;
        [SerializeField]
        private StageZoneTrigger _stage3Trigger;

        [Header("Roi Companion Components")]
        [SerializeField]
        private Animator _roiAnimator;
        [SerializeField]
        private AIBrain _roiBrain;
        [SerializeField]
        private AIWeaponAim _roiWeaponAim;
        [SerializeField]
        private NavMeshAgent _roiNavAgent;
        [SerializeField]
        private GameObject _roiWeaponObject;
        [SerializeField]
        private Collider _roiCollider;
        [SerializeField]
        private Transform _followTarget;
        [SerializeField]
        private Collider _interactCollider;

        [Header("Rescue Settings")]
        [SerializeField, Min(0f)]
        private float _rescueStandUpDelay = 1.0f;
        [SerializeField]
        private string _lockedPromptDescription = "주변 적을 모두 처치하세요";
        [SerializeField]
        private string _rescuePromptDescription = "Roi 구출하기";

        [Header("Events")]
        [SerializeField]
        private UnityEvent _onRoiRescued;

        private bool _isKillQuestCleared;
        private bool _isRescued;
        private PlayerInteractor _lastPromptInteractor;

        public event Action OnRoiRescued;
        public bool IsRescued => _isRescued;

        private void Awake()
        {
            ApplyPreRescueState();
        }

        private void OnEnable()
        {
            QuestEvents.OnQuestCleared += OnQuestCleared;
            if (_stage3Trigger != null)
            {
                _stage3Trigger.PlayerEntered += OnStage3Entered;
            }
        }

        private void Start()
        {
            RefreshQuestClearedFlag();
        }

        private void OnDisable()
        {
            QuestEvents.OnQuestCleared -= OnQuestCleared;
            if (_stage3Trigger != null)
            {
                _stage3Trigger.PlayerEntered -= OnStage3Entered;
            }
        }

        private void ApplyPreRescueState()
        {
            if (_roiBrain)
            {
                _roiBrain.enabled = false;
            }

            if (_roiWeaponAim)
            {
                _roiWeaponAim.enabled = false;
            }

            if (_roiNavAgent)
            {
                _roiNavAgent.enabled = false;
            }

            if (_roiWeaponObject)
            {
                _roiWeaponObject.SetActive(false);
            }

            if (_roiCollider)
            {
                _roiCollider.enabled = false;
            }
        }

        private void OnStage3Entered(int _)
        {
            EnsureRescueQuestAccepted();
        }

        private void EnsureRescueQuestAccepted()
        {
            if (_rescueKillQuest != null && QuestSystem.Instance != null)
            {
                QuestSystem.Instance.EnsureQuestAccepted(_rescueKillQuest);
            }
        }

        private void OnQuestCleared(QuestData clearedQuest)
        {
            if (_rescueKillQuest == null || clearedQuest == null)
            {
                return;
            }

            if (clearedQuest.QuestID == _rescueKillQuest.QuestID)
            {
                _isKillQuestCleared = true;
                QuestSystem.Instance?.ShowStageGuidance("Roi를 구출하십시오");
                if (_lastPromptInteractor != null)
                {
                    _lastPromptInteractor.RefreshCurrentPrompt();
                }
            }
        }

        private void RefreshQuestClearedFlag()
        {
            if (_rescueKillQuest != null && QuestSystem.Instance != null)
            {
                _isKillQuestCleared = QuestSystem.Instance.IsQuestCleared(_rescueKillQuest.QuestID);
            }
        }

        private bool CanRescueNow()
        {
            if (_isRescued)
            {
                return false;
            }

            RefreshQuestClearedFlag();
            return _isKillQuestCleared || _rescueKillQuest == null;
        }

        public bool TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText)
        {
            if (_isRescued)
            {
                promptType = ContextPromptUIType.InteractPrompt;
                description = string.Empty;
                keyText = string.Empty;
                return false;
            }

            if (!CanRescueNow())
            {
                promptType = ContextPromptUIType.LockedInteractPrompt;
                description = _lockedPromptDescription;
                keyText = string.Empty;
                return true;
            }

            promptType = ContextPromptUIType.InteractPrompt;
            description = _rescuePromptDescription;
            keyText = InputService.PlayerIA != null
                ? InputService.PlayerIA.Player.Interact.GetBindingDisplayString()
                : "B";
            return true;
        }

        public void OnCompletedSetOutlineRenderer()
        {
            DetectMaskRendererFeature.SetInteractOutlineAlpha(_isRescued ? 0f : 1f);
        }

        public override void Interact(PlayerInteractor playerInteractor)
        {
            _lastPromptInteractor = playerInteractor;

            if (!CanRescueNow())
            {
                return;
            }

            _isRescued = true;
            base.Interact(playerInteractor);

            DetectMaskRendererFeature.SetInteractOutlineAlpha(0f);
            DetectMaskRendererFeature.ClearInteractableRenderers();
            ContextUI.Hide(ContextPromptUIType.InteractPrompt);
            ContextUI.Hide(ContextPromptUIType.LockedInteractPrompt);

            if (_interactCollider)
            {
                _interactCollider.enabled = false;
            }

            if (_roiAnimator)
            {
                _roiAnimator.ResetTrigger(RescueHash);
                _roiAnimator.SetTrigger(RescueHash);
            }

            Transform target = _followTarget
                ? _followTarget
                : (playerInteractor ? playerInteractor.transform.root : null);

            ActivateCompanionAfterStandUpAsync(target, destroyCancellationToken).Forget();
        }

        private async UniTaskVoid ActivateCompanionAfterStandUpAsync(Transform followTarget, CancellationToken cancellationToken)
        {
            if (_rescueStandUpDelay > 0f)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(_rescueStandUpDelay), cancellationToken: cancellationToken);
            }

            if (_roiWeaponObject)
            {
                _roiWeaponObject.SetActive(true);
            }

            if (_roiCollider)
            {
                _roiCollider.enabled = true;
            }

            bool isPlayerControlled = _roiBrain &&
                _roiBrain.TryGetComponent(out PlayerController playerController) &&
                playerController.isActiveAndEnabled;

            if (!isPlayerControlled && _roiNavAgent)
            {
                NavigationController navController = null;
                if (_roiNavAgent.TryGetComponent(out navController) &&
                    _roiNavAgent.TryGetComponent(out Rigidbody roiRigidbody))
                {
                    roiRigidbody.isKinematic = !navController.IsRigidPhysics;
                }

                _roiNavAgent.enabled = true;
                if (navController != null)
                {
                    navController.SetCompanionPhysics(true);
                    navController.EnsureOnNavMesh();
                }
            }

            if (!isPlayerControlled && _roiWeaponAim)
            {
                _roiWeaponAim.enabled = true;
            }

            if (!isPlayerControlled && _roiBrain)
            {
                _roiBrain.SetCompanionMode(true, followTarget);
                _roiBrain.enabled = true;

                AISystem aiSystem = FindAnyObjectByType<AISystem>();
                if (aiSystem != null)
                {
                    aiSystem.RegisterBrain(_roiBrain);
                }
            }

            QuestSystem.Instance?.ShowStageGuidance("문을 통해 탈출하십시오");
            OnRoiRescued?.Invoke();
            _onRoiRescued?.Invoke();
        }
    }
}
