using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using KoiAI.AI;
using KoiAI.Input;
using KoiAI.Interact;
using KoiAI.Player;
using KoiAI.Quest;
using KoiAI.UI;
using KoiAI.Utilities;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace KoiAI.Core
{
    public enum BossVictoryReason
    {
        None = 0,
        BossHealthDepleted = 1,
        OxygenDepleted = 2,
    }

    public readonly struct BossOxygenTimerState
    {
        public bool IsActive { get; }
        public bool IsPaused { get; }
        public bool IsExpired { get; }
        public float RemainingSeconds { get; }
        public float DurationSeconds { get; }
        public float RemainingRatio => DurationSeconds > 0f ? Mathf.Clamp01(RemainingSeconds / DurationSeconds) : 0f;
        public float ElapsedRatio => 1f - RemainingRatio;
        public int DisplayWholeSeconds => Mathf.Max(0, Mathf.CeilToInt(RemainingSeconds));

        public BossOxygenTimerState(
            bool isActive,
            bool isPaused,
            bool isExpired,
            float remainingSeconds,
            float durationSeconds)
        {
            IsActive = isActive;
            IsPaused = isPaused;
            IsExpired = isExpired;
            RemainingSeconds = Mathf.Max(0f, remainingSeconds);
            DurationSeconds = Mathf.Max(0f, durationSeconds);
        }
    }

    public sealed class FinalBossEncounter : MonoBehaviour
    {
        private const string PostVictoryGuidance =
            "관제실 계단으로 내려가 항법 컴퓨터에서 [B]를 누른 뒤 코르비스를 선택하십시오.";
        private const float ArenaBarrierHalfSpanX = 42.5f;
        private const float ArenaBarrierHeight = 18f;
        private const float ArenaBarrierWidthZ = 48f;
        private const float ArenaBarrierThicknessX = 1f;

        [SerializeField] private CharacterSwitchController _characters;
        [SerializeField] private RoiRescueInteractable _rescue;
        [SerializeField] private GameOverWindow _gameOver;
        [SerializeField] private FinalBossCombat _boss;
        [SerializeField] private Transform _bossSpawn;
        [SerializeField] private Transform _partySpawn;
        [SerializeField] private PlayableDirector _intro;
        [SerializeField] private Camera _introCamera;
        [SerializeField] private Transform[] _exitPanels;
        [SerializeField] private Vector3[] _exitOpenOffsets;
        [SerializeField, Min(0.01f)] private float _exitOpenDuration = 1.6f;
        [SerializeField] private NavMeshObstacle _exitNavBlocker;
        [SerializeField] private UnityEvent _completed;
        [SerializeField, Min(1f)] private float _oxygenCountdownDuration = 300f;

        private Action _restoreItems;
        private Sequence _exitTween;
        private Vector3 _introStartEye;
        private Vector3 _introStartFocus;
        private Vector3 _introEndEye;
        private Vector3 _introEndFocus;
        private bool _exitOpened;
        private bool _started;
        private bool _finished;
        private bool _introPlaying;
        private bool _isRetryAttempt;
        private bool _retryQueued;
        private BossVictoryReason _victoryReason;
        private BossVictoryReason _deferredVictoryReason;
        private bool _oxygenTimerActive;
        private bool _oxygenTimerPaused;
        private bool _oxygenTimerExpired;
        private float _oxygenRemainingSeconds;
        private GameObject _westArenaBarrier;
        private GameObject _eastArenaBarrier;
        private CancellationTokenSource _pendingDefeat;

        public event Action BossDefeated;
        public event Action<Health.Health> BossHealthShown;
        public event Action<BossOxygenTimerState> OxygenTimerChanged;

        public bool IsBossDefeated => _finished;
        public BossVictoryReason VictoryReason => _victoryReason;
        public float OxygenCountdownDuration => _oxygenCountdownDuration;
        public float OxygenRemainingSeconds => _oxygenRemainingSeconds;
        public float OxygenRemainingRatio => _oxygenCountdownDuration > 0f
            ? Mathf.Clamp01(_oxygenRemainingSeconds / _oxygenCountdownDuration)
            : 0f;
        public bool IsOxygenTimerActive => _oxygenTimerActive;
        public BossOxygenTimerState CurrentOxygenTimerState => new(
            _oxygenTimerActive,
            _oxygenTimerPaused,
            _oxygenTimerExpired,
            _oxygenRemainingSeconds,
            _oxygenCountdownDuration);
        public bool AreArenaBarriersActive =>
            (_westArenaBarrier && _westArenaBarrier.activeSelf) ||
            (_eastArenaBarrier && _eastArenaBarrier.activeSelf);

        public Health.Health BossHealth => _started && !_finished && !_introPlaying &&
            !_retryQueued && !_characters.IsAllPlayersDead && !_boss.Health.IsDead ? _boss.Health : null;

        private bool IsSceneTransitionOwningSource =>
            AsyncSceneChanger.IsTransitionInProgress ||
            !gameObject.scene.isLoaded ||
            SceneManager.GetActiveScene() != gameObject.scene;

        private void Awake()
        {
            _oxygenRemainingSeconds = _oxygenCountdownDuration;
        }

        private void Start()
        {
            if (_characters)
                _characters.OnAllPlayersDead += OnAllPlayersDeadDuringBoss;
            GameOverWindow.GameOverStarted += OnGameOverStarted;
            _boss.Health.OnDeath += OnBossDeath;
            _intro.stopped += OnIntroStopped;
            _introCamera.enabled = false;
        }

        private void OnDisable()
        {
            _deferredVictoryReason = BossVictoryReason.None;
            _pendingDefeat?.Cancel();
            StopOxygenCountdown(resetRemaining: false, expired: false);
            SetArenaBarriersActive(false);
        }

        private void OnDestroy()
        {
            _deferredVictoryReason = BossVictoryReason.None;
            _pendingDefeat?.Cancel();
            StopOxygenCountdown(resetRemaining: false, expired: false);
            DestroyArenaBarriers();
            _exitTween?.Kill();
            GameOverWindow.GameOverStarted -= OnGameOverStarted;
            if (_gameOver)
                _gameOver.ClearCustomRetryHandler(TryRetry);
            if (_characters)
                _characters.OnAllPlayersDead -= OnAllPlayersDeadDuringBoss;
            if (_boss && _boss.Health)
                _boss.Health.OnDeath -= OnBossDeath;
            if (_intro)
                _intro.stopped -= OnIntroStopped;
            if (_started && _characters)
                _characters.EndBossItemTracking();
            InputService.ReleaseInputLock(this);
        }

        private void Update()
        {
            if (_pendingDefeat != null && IsSceneTransitionOwningSource)
            {
                _pendingDefeat.Cancel();
            }

            if (_deferredVictoryReason != BossVictoryReason.None && _pendingDefeat == null)
            {
                if (!_started || _finished || _retryQueued ||
                    !_characters || _characters.IsAllPlayersDead || !_characters.LivingPlayerTransform ||
                    GameOverWindow.IsGameOverFlowActive)
                {
                    _deferredVictoryReason = BossVictoryReason.None;
                }
                else if (!IsSceneTransitionOwningSource)
                {
                    BossVictoryReason resumeReason = _deferredVictoryReason;
                    BeginVictorySequenceAsync(resumeReason).Forget();
                }
                return;
            }

            if (!_oxygenTimerActive)
                return;

            if (!_started || _finished || _introPlaying || _retryQueued || _pendingDefeat != null)
            {
                StopOxygenCountdown(resetRemaining: false, expired: false);
                return;
            }

            if (!_characters || _characters.IsAllPlayersDead || !_characters.LivingPlayerTransform ||
                GameOverWindow.IsGameOverFlowActive)
            {
                StopOxygenCountdown(resetRemaining: false, expired: false);
                return;
            }

            bool transitionSuspended = IsSceneTransitionOwningSource;
            float dt = Time.deltaTime;
            bool paused = transitionSuspended || Time.timeScale <= 0f || dt <= 0f;
            if (paused)
            {
                if (!_oxygenTimerPaused)
                {
                    _oxygenTimerPaused = true;
                    PublishOxygenTimerState();
                }
                return;
            }

            _oxygenTimerPaused = false;
            _oxygenRemainingSeconds = Mathf.Max(0f, _oxygenRemainingSeconds - dt);

            if (_oxygenRemainingSeconds <= 0f)
            {
                _oxygenTimerActive = false;
                _oxygenTimerExpired = true;
                PublishOxygenTimerState();
                BeginVictorySequenceAsync(BossVictoryReason.OxygenDepleted).Forget();
                return;
            }

            PublishOxygenTimerState();
        }

        public void TryOpenExit(Transform player)
        {
            if (_exitOpened || _exitTween != null || !CanOpenPassage(player))
                return;

            _exitTween = OpenPassage(_exitPanels, _exitOpenOffsets, _exitNavBlocker, gameObject)
                .OnComplete(() => _exitOpened = true)
                .OnKill(() => _exitTween = null);
        }

        internal bool CanOpenPassage(Transform player) =>
            _rescue.IsRescued && _characters.IsRoiAvailable &&
            _characters.IsLivingPlayerInControl(player) && !GameOverWindow.IsGameOverFlowActive;

        internal bool CanOpenControlRoomPassage(Transform player) =>
            _finished && CanOpenPassage(player);

        internal Sequence OpenPassage(Transform[] panels, Vector3[] offsets,
            NavMeshObstacle blocker, GameObject owner)
        {
            Sequence opening = DOTween.Sequence().SetLink(owner);
            for (int i = 0; i < panels.Length; i++)
            {
                Transform panel = panels[i];
                opening.Join(panel.DOLocalMove(panel.localPosition + offsets[i], _exitOpenDuration)
                    .SetEase(Ease.InOutSine));
            }

            // The closed panels still block physics. Release navigation after they clear the passage.
            opening.AppendCallback(() =>
            {
                if (blocker)
                    blocker.enabled = false;
            });
            return opening;
        }

        public void TryStart(Transform player)
        {
            if (!_exitOpened || _started || !_characters.IsLivingPlayerInControl(player) ||
                GameOverWindow.IsGameOverFlowActive)
                return;

            _started = true;
            if (_gameOver)
                _gameOver.SetCustomRetryHandler(TryRetry);
            _restoreItems = _characters.CaptureBossItems();
            BeginIntro(false);
        }

        private void OnGameOverStarted(Scene source)
        {
            if (source != gameObject.scene || !_started || _finished || _retryQueued)
                return;

            _deferredVictoryReason = BossVictoryReason.None;
            _pendingDefeat?.Cancel();
            StopOxygenCountdown(resetRemaining: false, expired: false);
            SetArenaBarriersActive(false);

            if (_introPlaying)
            {
                _introPlaying = false;
                _introCamera.enabled = false;
                _intro.Stop();
            }
            _boss.StopFight();
            BossHealthShown?.Invoke(null);
            InputService.ReleaseInputLock(this);
        }

        private void OnAllPlayersDeadDuringBoss()
        {
            if (!_started || _finished)
                return;
            _deferredVictoryReason = BossVictoryReason.None;
            _pendingDefeat?.Cancel();
            StopOxygenCountdown(resetRemaining: false, expired: false);
            SetArenaBarriersActive(false);

            if (_introPlaying)
            {
                _introPlaying = false;
                _introCamera.enabled = false;
                _intro.Stop();
            }
            _boss.StopFight();
            BossHealthShown?.Invoke(null);
            InputService.ReleaseInputLock(this);
        }

        private bool TryRetry()
        {
            if (!_started || _finished || !_characters.IsAllPlayersDead)
                return false;
            if (_retryQueued)
                return true;

            _retryQueued = true;
            _deferredVictoryReason = BossVictoryReason.None;
            _pendingDefeat?.Cancel();
            StopOxygenCountdown(resetRemaining: true, expired: false);
            SetArenaBarriersActive(false);
            InputService.AcquireInputLock(this, InputLockMode.DisableAll);
            if (_introPlaying)
            {
                _introPlaying = false;
                _introCamera.enabled = false;
                _intro.Stop();
            }
            _boss.StopFight();
            BossHealthShown?.Invoke(null);
            GameOverWindow.NotifyCustomDeathFlowStarted(gameObject.scene);
            PopUpManager.Instance?.CloseAllPopUps();
            RetryNextFrame().Forget();
            return true;
        }

        private async UniTask RetryNextFrame()
        {
            if (await UniTask.NextFrame(destroyCancellationToken).SuppressCancellationThrow())
                return;
            _retryQueued = false;
            if (Time.timeScale == 0f)
                Time.timeScale = 1f;
            _restoreItems();
            BeginIntro(true);
        }

        private void BeginIntro(bool retry)
        {
            _introPlaying = true;
            _isRetryAttempt = retry;
            _deferredVictoryReason = BossVictoryReason.None;
            StopOxygenCountdown(resetRemaining: true, expired: false);
            SetArenaBarriersActive(false);
            InputService.AcquireInputLock(this, InputLockMode.DisableAll);
            _characters.StopControlForGameOver();
            if (retry)
                _characters.ResetBossParty(_partySpawn, true);
            _boss.ResetFight(_bossSpawn);
            QuestSystem.Instance?.ShowStageGuidance("최종 보스를 처치하십시오");

            Transform player = _characters.CurrentPlayerTransform;
            Vector3 travel = Vector3.ProjectOnPlane(_bossSpawn.position - player.position, Vector3.up).normalized;
            if (travel.sqrMagnitude < 0.0001f)
                travel = Vector3.right;
            Bounds silhouette = player.GetComponent<CapsuleCollider>().bounds;
            float cameraDistance = Mathf.Max(7f, silhouette.size.y * 1.1f);
            _introStartEye = new Vector3(player.position.x, silhouette.max.y + 2f, player.position.z)
                - travel * cameraDistance;
            _introStartFocus = silhouette.center + travel * 2f;

            // Scale 3 Necromancer bounds-aware reveal framing so the full body, hood/standards, and scythe
            // fit comfortably inside _introCamera's vertical FOV without clipping or ceiling collision.
            float bossHeight = 10.7f;
            if (_boss.TryGetVisualBounds(out Bounds bossBounds))
                bossHeight = Mathf.Max(3.5f, bossBounds.max.y - _bossSpawn.position.y);

            float halfFovRad = Mathf.Deg2Rad * Mathf.Max(20f, _introCamera ? _introCamera.fieldOfView * 0.5f : 22f);
            float requiredDistance = (bossHeight * 1.28f * 0.5f) / Mathf.Tan(halfFovRad);
            float revealDistance = Mathf.Clamp(requiredDistance, 9.5f, 20f);
            float focusHeight = Mathf.Clamp(bossHeight * 0.50f, 2.4f, 6.2f);
            float eyeHeight = Mathf.Clamp(bossHeight * 0.41f, 3.3f, 5.2f);

            _introEndEye = _bossSpawn.position - travel * revealDistance + Vector3.up * eyeHeight;
            _introEndFocus = _bossSpawn.position + Vector3.up * focusHeight;
            FrameIntro(0f);
            _introCamera.enabled = true;
            _intro.time = 0;
            _intro.Play();
        }

        private void LateUpdate()
        {
            if (_introPlaying)
                FrameIntro((float)(_intro.time / _intro.duration));
        }

        private void FrameIntro(float progress)
        {
            float move = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.82f, progress));
            Vector3 eye = Vector3.Lerp(_introStartEye, _introEndEye, move);
            Quaternion opening = Quaternion.LookRotation(_introStartFocus - _introStartEye);
            Quaternion reveal = Quaternion.LookRotation(_introEndFocus - eye);
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.46f, progress));
            _introCamera.transform.SetPositionAndRotation(eye, Quaternion.Slerp(opening, reveal, turn));
        }

        private void OnIntroStopped(PlayableDirector director)
        {
            if (!_introPlaying)
                return;
            _introPlaying = false;
            _introCamera.enabled = false;
            if (_characters.IsAllPlayersDead || GameOverWindow.IsGameOverFlowActive || IsSceneTransitionOwningSource)
            {
                InputService.ReleaseInputLock(this);
                return;
            }

            if (!_isRetryAttempt && _partySpawn)
                _characters.ResetBossParty(_partySpawn, false);

            _characters.RestoreControlAfterGameOver();
            _characters.FrameBossFight(_bossSpawn);
            InputService.ReleaseInputLock(this);
            if (PopUpManager.CanRestoreGameplayInput &&
                !EndingSequenceController.IsGameplayInteractionSuppressed &&
                InputService.CurrentInputLockMode == InputLockMode.None)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                InputService.SetEnableActionMap(InputActionMapContext.Player);
            }
            SetArenaBarriersActive(true);
            _boss.StartFight(_characters);
            StartOxygenCountdown();
            BossHealthShown?.Invoke(_boss.Health);
        }

        private UniTask OnBossDeath(EntityIdentity instigator) =>
            BeginVictorySequenceAsync(BossVictoryReason.BossHealthDepleted);

        private async UniTask BeginVictorySequenceAsync(BossVictoryReason reason)
        {
            if (!_started || _finished || _retryQueued || _pendingDefeat != null ||
                !_characters || _characters.IsAllPlayersDead || !_characters.LivingPlayerTransform ||
                GameOverWindow.IsGameOverFlowActive)
                return;

            if (_deferredVictoryReason == BossVictoryReason.None)
                _deferredVictoryReason = reason;
            BossVictoryReason effectiveReason = _deferredVictoryReason;

            StopOxygenCountdown(resetRemaining: false, expired: effectiveReason == BossVictoryReason.OxygenDepleted);

            if (IsSceneTransitionOwningSource)
            {
                _boss.StopFight();
                BossHealthShown?.Invoke(null);
                return;
            }

            using var defeat = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _pendingDefeat = defeat;
            try
            {
                _boss.StopFight();
                BossHealthShown?.Invoke(null);
                // Let every lethal hit in this frame settle before starting victory presentation.
                if (await UniTask.NextFrame(cancellationToken: defeat.Token, cancelImmediately: true)
                        .SuppressCancellationThrow() ||
                    !_characters || _characters.IsAllPlayersDead || !_characters.LivingPlayerTransform ||
                    GameOverWindow.IsGameOverFlowActive || IsSceneTransitionOwningSource)
                    return;

                await _boss.PlayDefeat(defeat.Token);
                if (defeat.IsCancellationRequested ||
                    !_characters || _characters.IsAllPlayersDead || !_characters.LivingPlayerTransform ||
                    GameOverWindow.IsGameOverFlowActive || IsSceneTransitionOwningSource)
                    return;

                _deferredVictoryReason = BossVictoryReason.None;
                _finished = true;
                _victoryReason = effectiveReason;
            }
            finally
            {
                _pendingDefeat = null;
            }

            SetArenaBarriersActive(false);
            if (_gameOver)
                _gameOver.ClearCustomRetryHandler(TryRetry);
            _characters.ReviveCompanionAfterBossVictory(_partySpawn);
            _characters.EndBossItemTracking();
            _restoreItems = null;
            QuestSystem.Instance?.ShowStageGuidance(PostVictoryGuidance);
            BossDefeated?.Invoke();
            _completed?.Invoke();
        }

        private void StartOxygenCountdown()
        {
            _oxygenRemainingSeconds = _oxygenCountdownDuration;
            _oxygenTimerActive = true;
            _oxygenTimerExpired = false;
            _oxygenTimerPaused = Time.timeScale <= 0f;
            PublishOxygenTimerState();
        }

        private void StopOxygenCountdown(bool resetRemaining, bool expired)
        {
            bool changed = _oxygenTimerActive || _oxygenTimerPaused || _oxygenTimerExpired != expired ||
                (resetRemaining && !Mathf.Approximately(_oxygenRemainingSeconds, _oxygenCountdownDuration));
            _oxygenTimerActive = false;
            _oxygenTimerPaused = false;
            _oxygenTimerExpired = expired;
            if (resetRemaining)
                _oxygenRemainingSeconds = _oxygenCountdownDuration;
            if (changed)
                PublishOxygenTimerState();
        }

        private void PublishOxygenTimerState()
        {
            OxygenTimerChanged?.Invoke(CurrentOxygenTimerState);
        }

        private void EnsureArenaBarriers()
        {
            if (_westArenaBarrier && _eastArenaBarrier)
                return;
            if (!_bossSpawn)
                return;

            Vector3 home = _bossSpawn.position;
            float centerY = home.y + ArenaBarrierHeight * 0.5f - 1.5f;
            float centerZ = home.z - 0.5f;
            int barrierLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (barrierLayer < 0)
                barrierLayer = 0;

            if (!_westArenaBarrier)
            {
                _westArenaBarrier = CreateArenaBarrier(
                    "Boss Arena West Barrier",
                    new Vector3(home.x - ArenaBarrierHalfSpanX, centerY, centerZ),
                    barrierLayer);
            }

            if (!_eastArenaBarrier)
            {
                _eastArenaBarrier = CreateArenaBarrier(
                    "Boss Arena East Barrier",
                    new Vector3(home.x + ArenaBarrierHalfSpanX, centerY, centerZ),
                    barrierLayer);
            }
        }

        private GameObject CreateArenaBarrier(string barrierName, Vector3 worldPosition, int layer)
        {
            var barrier = new GameObject(barrierName);
            barrier.layer = layer;
            barrier.transform.SetParent(transform, true);
            barrier.transform.SetPositionAndRotation(worldPosition, Quaternion.identity);

            var box = barrier.AddComponent<BoxCollider>();
            box.isTrigger = false;
            box.size = new Vector3(ArenaBarrierThicknessX, ArenaBarrierHeight, ArenaBarrierWidthZ);
            int projectileLayer = LayerMask.NameToLayer("Projectile");
            if (projectileLayer >= 0)
                box.excludeLayers = 1 << projectileLayer;

            var obstacle = barrier.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = new Vector3(ArenaBarrierThicknessX, ArenaBarrierHeight, ArenaBarrierWidthZ);
            obstacle.carving = true;

            barrier.SetActive(false);
            return barrier;
        }

        private void SetArenaBarriersActive(bool active)
        {
            if (active)
                EnsureArenaBarriers();

            if (_westArenaBarrier)
                _westArenaBarrier.SetActive(active);
            if (_eastArenaBarrier)
                _eastArenaBarrier.SetActive(active);

            if (_boss)
            {
                if (active && _bossSpawn)
                {
                    float innerHalfSpan = ArenaBarrierHalfSpanX - ArenaBarrierThicknessX * 0.5f;
                    _boss.SetArenaBarrierBounds(
                        _bossSpawn.position.x - innerHalfSpan,
                        _bossSpawn.position.x + innerHalfSpan);
                }
                else
                {
                    _boss.SetArenaBarrierBounds(null, null);
                }
            }
        }

        private void DestroyArenaBarriers()
        {
            if (_westArenaBarrier)
            {
                Destroy(_westArenaBarrier);
                _westArenaBarrier = null;
            }
            if (_eastArenaBarrier)
            {
                Destroy(_eastArenaBarrier);
                _eastArenaBarrier = null;
            }
        }
    }
}
