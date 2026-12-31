using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;

namespace KoiAI.Core
{
    using KoiAI.AI;
    using KoiAI.UI;
    using KoiAI.Utilities;

    public enum CutsceneSpeakerType
    {
        Human02,
        Human03,
        Roi,
        Custom,
    }

    [Serializable]
    public class CutsceneDialogueLine
    {
        [SerializeField]
        private CutsceneSpeakerType _speaker;
        [SerializeField]
        private Transform _customAnchor;
        [TextArea(2, 4)]
        [SerializeField]
        private string _text;
        [SerializeField, Min(0f)]
        private float _delayBeforeStart = 0.3f;
        [SerializeField, Min(0.1f)]
        private float _displayDuration = 2.5f;
        [SerializeField]
        private bool _triggerReaction;
        [SerializeField]
        private bool _triggerSeizure;

        public CutsceneSpeakerType Speaker => _speaker;
        public Transform CustomAnchor => _customAnchor;
        public string Text => _text;
        public float DelayBeforeStart => _delayBeforeStart;
        public float DisplayDuration => _displayDuration;
        public bool TriggerReaction => _triggerReaction;
        public bool TriggerSeizure => _triggerSeizure;

        public CutsceneDialogueLine() { }

        public CutsceneDialogueLine(
            CutsceneSpeakerType speaker,
            string text,
            float delayBeforeStart,
            float displayDuration,
            bool triggerReaction = false,
            bool triggerSeizure = false)
        {
            _speaker = speaker;
            _text = text;
            _delayBeforeStart = delayBeforeStart;
            _displayDuration = displayDuration;
            _triggerReaction = triggerReaction;
            _triggerSeizure = triggerSeizure;
        }
    }

    [Serializable]
    public class Stage3EnemyCombatUnit
    {
        [SerializeField]
        private Animator _animator;
        [SerializeField]
        private AIBrain _aiBrain;
        [SerializeField]
        private AIWeaponAim _aiWeaponAim;
        [SerializeField]
        private GameObject _weaponObject;
        [SerializeField]
        private Transform _speakerAnchor;

        public Animator Animator => _animator;
        public Transform SpeakerAnchor => _speakerAnchor;

        public void SetCutsceneState()
        {
            if (_aiBrain)
            {
                _aiBrain.enabled = false;
            }

            if (_aiWeaponAim)
            {
                _aiWeaponAim.enabled = false;
            }

            if (_weaponObject)
            {
                StopWeaponEffects();
                _weaponObject.SetActive(false);
            }
        }

        public void SetCombatState(int endCutsceneHash)
        {
            if (_animator)
            {
                _animator.SetTrigger(endCutsceneHash);
            }

            if (_weaponObject)
            {
                _weaponObject.SetActive(true);
                StopWeaponEffects();
            }

            if (_aiWeaponAim)
            {
                _aiWeaponAim.enabled = true;
            }

            if (_aiBrain)
            {
                _aiBrain.enabled = true;
            }
        }

        private void StopWeaponEffects()
        {
            if (!_weaponObject)
            {
                return;
            }

            ParticleSystem[] particleSystems = _weaponObject.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particleSystems.Length; i++)
            {
                ParticleSystem particleSystem = particleSystems[i];
                if (particleSystem)
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }
    }

    public class Stage3TortureCutsceneController : MonoBehaviour
    {
        private static readonly int PlayReactionHash = Animator.StringToHash("PlayReaction");
        private static readonly int EndCutsceneHash = Animator.StringToHash("EndCutscene");
        private static readonly int PlaySeizureHash = Animator.StringToHash("PlaySeizure");

        [Header("Trigger")]
        [SerializeField]
        private bool _playOnOpeningCutscene = true;
        [SerializeField]
        private bool _playOnTriggerEnter = false;

        [Header("Camera (Timeline Controlled)")]
        [SerializeField]
        private CinemachineCamera _cutsceneCamera;
        [SerializeField]
        private CinemachineSplineDolly _splineDolly;

        [Header("Characters")]
        [SerializeField]
        private Stage3EnemyCombatUnit _human02 = new();
        [SerializeField]
        private Stage3EnemyCombatUnit _human03 = new();
        [SerializeField]
        private Animator _roiAnimator;
        [SerializeField]
        private Transform _roiSpeakerAnchor;

        [Header("Speech Bubble UI")]
        [SerializeField]
        private CutsceneSpeechBubbleUI _speechBubbleUI;
        [SerializeField]
        private List<CutsceneDialogueLine> _dialogueLines = new();

        [Header("Events")]
        [SerializeField]
        private UnityEvent _onCutsceneCompleted;

        private CancellationTokenSource _cutsceneCts;
        private bool _hasPlayed;
        private bool _isPlaying;
        private bool _combatActivated;

        public event Action CutsceneCompleted;
        public bool IsPlaying => _isPlaying;
        public bool HasPlayed => _hasPlayed;

        private void Awake()
        {
            ApplyInitialCutsceneState();
        }

        private void Start()
        {
            if (_playOnOpeningCutscene)
            {
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.OnCutSceneEnded += OnGameManagerCutSceneEnded;
                    if (GameManager.Instance.IsCutScenePlaying)
                    {
                        PlayCutscene();
                    }
                    else
                    {
                        ActivateEnemyCombatState();
                    }
                }
                else
                {
                    PlayCutscene();
                }
            }
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnCutSceneEnded -= OnGameManagerCutSceneEnded;
            }
            CancelCutscene();
        }

        private void OnGameManagerCutSceneEnded()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnCutSceneEnded -= OnGameManagerCutSceneEnded;
            }

            if (_speechBubbleUI)
            {
                _speechBubbleUI.HideImmediate();
            }

            ActivateEnemyCombatState();
            _isPlaying = false;
            CutsceneCompleted?.Invoke();
            _onCutsceneCompleted?.Invoke();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_playOnTriggerEnter || _hasPlayed || _isPlaying)
            {
                return;
            }

            if (!other.CompareTag(GameTags.Player))
            {
                return;
            }

            PlayCutscene();
        }

        public void PlayCutscene()
        {
            if (_isPlaying || _hasPlayed)
            {
                return;
            }

            _hasPlayed = true;
            _isPlaying = true;

            CancelCutscene();
            _cutsceneCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunCutsceneAsync(_cutsceneCts.Token).Forget();
        }

        private void ApplyInitialCutsceneState()
        {
            _human02.SetCutsceneState();
            _human03.SetCutsceneState();

            if (_speechBubbleUI)
            {
                _speechBubbleUI.HideImmediate();
            }
        }

        private async UniTaskVoid RunCutsceneAsync(CancellationToken cancellationToken)
        {
            bool reactionTriggered = false;
            bool seizureTriggered = false;

            try
            {
                if (_dialogueLines != null)
                {
                    for (int i = 0; i < _dialogueLines.Count; i++)
                    {
                        CutsceneDialogueLine line = _dialogueLines[i];
                        if (line == null)
                        {
                            continue;
                        }

                        if (line.DelayBeforeStart > 0f)
                        {
                            await UniTask.Delay(TimeSpan.FromSeconds(line.DelayBeforeStart), cancellationToken: cancellationToken);
                        }

                        if (line.TriggerReaction)
                        {
                            TriggerEnemyReaction();
                            reactionTriggered = true;
                        }

                        if (line.TriggerSeizure)
                        {
                            TriggerRoiSeizure();
                            seizureTriggered = true;
                        }

                        if (_speechBubbleUI && !string.IsNullOrEmpty(line.Text))
                        {
                            Transform anchor = ResolveSpeakerAnchor(line);
                            bool flipX = line.Speaker == CutsceneSpeakerType.Human02;
                            await _speechBubbleUI.ShowAsync(anchor, line.Text, cancellationToken, flipX);
                            await UniTask.Delay(TimeSpan.FromSeconds(line.DisplayDuration), cancellationToken: cancellationToken);
                            await _speechBubbleUI.HideAsync(cancellationToken);
                        }
                        else if (line.DisplayDuration > 0f)
                        {
                            await UniTask.Delay(TimeSpan.FromSeconds(line.DisplayDuration), cancellationToken: cancellationToken);
                        }
                    }
                }

                if (!reactionTriggered)
                {
                    TriggerEnemyReaction();
                }

                if (!seizureTriggered)
                {
                    TriggerRoiSeizure();
                }

                if (GameManager.Instance == null || !GameManager.Instance.IsCutScenePlaying)
                {
                    FinishCutsceneStandalone();
                }
            }
            catch (OperationCanceledException)
            {
                if (_speechBubbleUI)
                {
                    _speechBubbleUI.HideImmediate();
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                FinishCutsceneStandalone();
            }
        }

        private void TriggerEnemyReaction()
        {
            if (_human02.Animator)
            {
                _human02.Animator.SetTrigger(PlayReactionHash);
            }

            if (_human03.Animator)
            {
                _human03.Animator.SetTrigger(PlayReactionHash);
            }
        }

        private void TriggerRoiSeizure()
        {
            if (_roiAnimator)
            {
                _roiAnimator.ResetTrigger(PlaySeizureHash);
                _roiAnimator.SetTrigger(PlaySeizureHash);
            }
        }

        private Transform ResolveSpeakerAnchor(CutsceneDialogueLine line)
        {
            return line.Speaker switch
            {
                CutsceneSpeakerType.Human02 => _human02.SpeakerAnchor,
                CutsceneSpeakerType.Human03 => _human03.SpeakerAnchor,
                CutsceneSpeakerType.Roi => _roiSpeakerAnchor,
                CutsceneSpeakerType.Custom => line.CustomAnchor,
                _ => null,
            };
        }

        private void ActivateEnemyCombatState()
        {
            if (_combatActivated)
            {
                return;
            }

            _combatActivated = true;
            _human02.SetCombatState(EndCutsceneHash);
            _human03.SetCombatState(EndCutsceneHash);
        }

        private void FinishCutsceneStandalone()
        {
            if (_speechBubbleUI)
            {
                _speechBubbleUI.HideImmediate();
            }

            ActivateEnemyCombatState();
            _isPlaying = false;
            CutsceneCompleted?.Invoke();
            _onCutsceneCompleted?.Invoke();
        }

        private void CancelCutscene()
        {
            if (_cutsceneCts != null)
            {
                _cutsceneCts.Cancel();
                _cutsceneCts.Dispose();
                _cutsceneCts = null;
            }

            _isPlaying = false;
        }
    }
}
