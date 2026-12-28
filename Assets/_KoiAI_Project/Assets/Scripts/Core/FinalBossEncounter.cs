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
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.Playables;

namespace KoiAI.Core
{
    public sealed class FinalBossEncounter : MonoBehaviour
    {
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
        private bool _retryQueued;
        private CancellationTokenSource _pendingDefeat;

        public event Action BossDefeated;
        public event Action<Health.Health> BossHealthShown;
        public Health.Health BossHealth => _started && !_finished && !_introPlaying &&
            !_retryQueued && !_characters.IsAllPlayersDead && !_boss.Health.IsDead ? _boss.Health : null;

        private void Start()
        {
            if (_characters)
                _characters.OnAllPlayersDead += OnAllPlayersDeadDuringBoss;
            _boss.Health.OnDeath += OnBossDeath;
            _intro.stopped += OnIntroStopped;
            _introCamera.enabled = false;
        }

        private void OnDestroy()
        {
            _exitTween?.Kill();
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

        private void OnAllPlayersDeadDuringBoss()
        {
            if (!_started || _finished)
                return;
            _pendingDefeat?.Cancel();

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
            _pendingDefeat?.Cancel();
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
            if (_characters.IsAllPlayersDead || GameOverWindow.IsGameOverFlowActive)
            {
                InputService.ReleaseInputLock(this);
                return;
            }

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
            _boss.StartFight(_characters);
            BossHealthShown?.Invoke(_boss.Health);
        }

        private async UniTask OnBossDeath(EntityIdentity instigator)
        {
            if (!_started || _finished || _retryQueued || _pendingDefeat != null ||
                !_characters.LivingPlayerTransform)
                return;

            using var defeat = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _pendingDefeat = defeat;
            try
            {
                _boss.StopFight();
                BossHealthShown?.Invoke(null);
                // Let every lethal hit in this frame settle before starting victory presentation.
                if (await UniTask.NextFrame(cancellationToken: defeat.Token, cancelImmediately: true)
                        .SuppressCancellationThrow() || !_characters.LivingPlayerTransform)
                    return;

                await _boss.PlayDefeat(defeat.Token);
                if (defeat.IsCancellationRequested || !_characters.LivingPlayerTransform)
                    return;

                _finished = true;
            }
            finally
            {
                _pendingDefeat = null;
            }

            if (_gameOver)
                _gameOver.ClearCustomRetryHandler(TryRetry);
            _characters.ReviveCompanionAfterBossVictory(_partySpawn);
            _characters.EndBossItemTracking();
            _restoreItems = null;
            QuestSystem.Instance?.ShowStageGuidance("최종 보스 처치 완료");
            BossDefeated?.Invoke();
            _completed?.Invoke();
        }
    }
}
