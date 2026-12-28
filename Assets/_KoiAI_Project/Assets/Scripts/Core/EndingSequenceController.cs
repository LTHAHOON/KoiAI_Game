using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace KoiAI.Core
{
    using KoiAI.Input;
    using KoiAI.Player;
    using KoiAI.Rendering;
    using KoiAI.UI;
    using KoiAI.Utilities;

    /// <summary>
    /// 탈출(엔딩) 시퀀스: Timeline 카메라 이동 → 우주 공간 지점으로 전환 → 투명 중앙 크레딧 → 입력 대기 → 로딩 화면을 거쳐 로비 복귀.
    /// </summary>
    public sealed class EndingSequenceController : MonoBehaviour
    {
        private const double CameraBlendTimeoutSeconds = 5d;
        private static EndingSequenceController _interactionSuppressionOwner;

        [Header("Timeline")]
        [SerializeField]
        private PlayableDirector _director;
        [SerializeField]
        private CinemachineCamera _timelineCamera;
        [SerializeField]
        [Tooltip("Timeline 종료 후 크레딧 배경으로 사용할 우주 공간 지점의 카메라")]
        private CinemachineCamera _outsideCamera;
        [SerializeField, Min(0f)]
        private float _creditsDelayAfterOutside = 1.5f;

        [Header("Credits")]
        [SerializeField]
        private EndingCreditsView _creditsView;
        [SerializeField]
        [Tooltip("엔딩 중 숨길 HUD/인벤토리 등 게임플레이 UI")]
        private GameObject[] _hideDuringEnding;

        [Header("Scene")]
        [SerializeField]
        private SceneReference _loadingSceneReference;
        [SerializeField]
        private SceneReference _lobbySceneReference;

        private CancellationTokenSource _sequenceCancellation;
        private readonly List<GameObject> _hiddenObjects = new();
        private bool _abortedByGameOver;

        internal static bool IsGameplayInteractionSuppressed => _interactionSuppressionOwner != null;
        public bool IsPlaying => _sequenceCancellation != null && !_sequenceCancellation.IsCancellationRequested;
        internal event Action PresentationAborted;

        private void Awake()
        {
            GameOverWindow.GameOverStarted += OnGameOverStarted;
        }

        private void OnDestroy()
        {
            GameOverWindow.GameOverStarted -= OnGameOverStarted;
            ReleaseInteractionSuppression();
            InputService.ReleaseInputLock(this);
        }

        public bool TryBegin()
        {
            if (_sequenceCancellation != null || IsGameplayInteractionSuppressed ||
                !isActiveAndEnabled || AsyncSceneChanger.IsTransitionInProgress)
            {
                return false;
            }

            if (GameOverWindow.RecheckAllPlayersDead(gameObject.scene) ||
                GameOverWindow.IsGameOverFlowActive)
            {
                return false;
            }

            _abortedByGameOver = false;
            _sequenceCancellation = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunAsync(_sequenceCancellation.Token).Forget();
            return true;
        }

        private void OnGameOverStarted(Scene source)
        {
            if (source != gameObject.scene || !IsPlaying)
            {
                return;
            }

            _abortedByGameOver = true;
            StopPresentation();
            _sequenceCancellation.Cancel();
        }

        private void StopPresentation()
        {
            if (_director && _director.playableGraph.IsValid())
            {
                _director.Stop();
            }

            if (_timelineCamera)
            {
                _timelineCamera.gameObject.SetActive(false);
            }

            if (_outsideCamera)
            {
                _outsideCamera.gameObject.SetActive(false);
            }

            if (_creditsView)
            {
                _creditsView.Hide();
            }

            foreach (GameObject target in _hiddenObjects)
            {
                if (target)
                {
                    target.SetActive(true);
                }
            }
            _hiddenObjects.Clear();
            ReleaseInteractionSuppression();
            InputService.ReleaseInputLock(this);
        }

        private void ReleaseInteractionSuppression()
        {
            if (_interactionSuppressionOwner == this)
            {
                _interactionSuppressionOwner = null;
            }
        }

        private async UniTaskVoid RunAsync(CancellationToken token)
        {
            bool presentationAborted = false;
            try
            {
                PrepareScene();

                Camera mainCamera = Camera.main;
                if (!mainCamera || !mainCamera.TryGetComponent(out CinemachineBrain brain))
                {
                    throw new InvalidOperationException("엔딩 메인 카메라의 CinemachineBrain을 찾을 수 없습니다.");
                }

                if (!await PlayTimelineAsync(brain, token) || !await ShowOutsideAsync(brain, token))
                {
                    presentationAborted = true;
                    RestoreGameplayAfterAbort();
                    return;
                }

                token.ThrowIfCancellationRequested();

                if (_creditsView)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(_creditsDelayAfterOutside), ignoreTimeScale: true, cancellationToken: token);
                    await _creditsView.PlayAsync(token);
                }
                else
                {
                    Debug.LogError("[EndingSequenceController] EndingCreditsView 참조가 없어 크레딧을 건너뜁니다.", this);
                }

                await ReturnToLobbyAsync(token);
            }
            catch (OperationCanceledException)
            {
                // 씬 종료 등으로 취소됨.
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                if (!token.IsCancellationRequested)
                {
                    presentationAborted = true;
                    RestoreGameplayAfterAbort();
                }
            }
            finally
            {
                bool shouldNotifyAbort = presentationAborted || _abortedByGameOver;
                _abortedByGameOver = false;
                ReleaseInteractionSuppression();
                _sequenceCancellation.Dispose();
                _sequenceCancellation = null;

                if (shouldNotifyAbort)
                {
                    PresentationAborted?.Invoke();
                }
            }
        }

        private void RestoreGameplayAfterAbort()
        {
            StopPresentation();
            if (PopUpManager.CanRestoreGameplayInput)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                InputService.SetEnableActionMap(InputActionMapContext.Player);
            }
        }

        private void PrepareScene()
        {
            _interactionSuppressionOwner = this;
            PlayerInteractor.ClearSceneTargets(gameObject.scene);
            DetectMaskRendererFeature.ResetInteractionFeedback();

            Time.timeScale = 1f;
            InputService.AcquireInputLock(this, InputLockMode.DisableAll);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            _hiddenObjects.Clear();
            if (_hideDuringEnding != null)
            {
                foreach (GameObject target in _hideDuringEnding)
                {
                    if (target && target.activeSelf)
                    {
                        _hiddenObjects.Add(target);
                        target.SetActive(false);
                    }
                }
            }
        }

        private async UniTask<bool> PlayTimelineAsync(CinemachineBrain brain, CancellationToken token)
        {
            if (!_timelineCamera || !_director || !_director.playableAsset)
            {
                throw new InvalidOperationException("엔딩 Timeline 또는 카메라 참조가 누락되었습니다.");
            }

            _timelineCamera.gameObject.SetActive(true);
            if (!await WaitForCameraBlendAsync(brain, _timelineCamera, token))
            {
                return false;
            }

            token.ThrowIfCancellationRequested();

            // 선외 카메라로 블렌드하는 동안 창을 통과한 최종 위치를 유지한다.
            _director.extrapolationMode = DirectorWrapMode.Hold;
            _director.time = 0d;
            _director.Play();

            // Cinemachine이 마지막 Timeline 위치를 출력한 뒤 선외 카메라를 켠다.
            await UniTask.WaitUntil(IsTimelineFinished, PlayerLoopTiming.LastPostLateUpdate, token);
            token.ThrowIfCancellationRequested();
            if (!_director.playableGraph.IsValid() || _director.time < _director.duration)
            {
                Debug.LogWarning("전면 창을 통과하는 엔딩 Timeline이 완료되기 전에 중단되었습니다.", this);
                return false;
            }

            return true;
        }

        private bool IsTimelineFinished()
        {
            return !_director.playableGraph.IsValid() ||
                   _director.state != PlayState.Playing ||
                   _director.time >= _director.duration;
        }

        private UniTask<bool> ShowOutsideAsync(CinemachineBrain brain, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!_outsideCamera)
            {
                throw new InvalidOperationException("선외 엔딩 카메라 참조가 누락되었습니다.");
            }

            _outsideCamera.gameObject.SetActive(true);
            return WaitForCameraBlendAsync(brain, _outsideCamera, token);
        }

        private static async UniTask<bool> WaitForCameraBlendAsync(
            CinemachineBrain brain, CinemachineCamera expectedCamera, CancellationToken token)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + CameraBlendTimeoutSeconds;
            do
            {
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate, token);
                token.ThrowIfCancellationRequested();

                if (!brain || !expectedCamera)
                {
                    throw new InvalidOperationException("엔딩 카메라 전환 중 CinemachineBrain 또는 대상 카메라가 제거되었습니다.");
                }

                if (!brain.IsBlending && ReferenceEquals(brain.ActiveVirtualCamera, expectedCamera))
                {
                    return true;
                }
            }
            while (Time.realtimeSinceStartupAsDouble < deadline);

            Debug.LogWarning($"엔딩 카메라 '{expectedCamera.name}' 전환이 {CameraBlendTimeoutSeconds}초 안에 완료되지 않았습니다.", expectedCamera);
            return false;
        }

        private async UniTask ReturnToLobbyAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                if (TryPrepareLobbyTransition())
                {
                    if (GameOverWindow.RecheckAllPlayersDead(gameObject.scene))
                    {
                        return;
                    }
                    token.ThrowIfCancellationRequested();

                    Time.timeScale = 1f;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    InputService.ReleaseInputLock(this);
                    InputService.SetEnableActionMap(InputActionMapContext.Global);
                    LoadingScreenNavigation.SetNextScene(_lobbySceneReference);

                    bool succeeded = false;
                    try
                    {
                        succeeded = await AsyncSceneChanger.CreateAsyncSceneLoadHandler()
                            .SetLoadSceneMode(LoadSceneMode.Additive)
                            .StartChangeSceneAsync(this, _loadingSceneReference, true);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        Debug.LogException(exception, this);
                    }

                    if (succeeded)
                    {
                        return;
                    }

                    LoadingScreenNavigation.Clear();
                    // AsyncSceneChanger owns the load until it commits or rolls back.
                    // On rollback, give any deferred death the scene before retrying.
                    if (GameOverWindow.RecheckAllPlayersDead(gameObject.scene))
                    {
                        return;
                    }
                    token.ThrowIfCancellationRequested();
                    InputService.AcquireInputLock(this, InputLockMode.DisableAll);
                    Debug.LogError("[EndingSequenceController] 로비 전환에 실패했습니다. 1초 후 다시 시도합니다.", this);
                }

                // 전환 실패/불가 시 잠시 후 재시도한다.
                await UniTask.Delay(TimeSpan.FromSeconds(1d), ignoreTimeScale: true, cancellationToken: token);
            }
        }

        private bool TryPrepareLobbyTransition()
        {
            if (AsyncSceneChanger.IsTransitionInProgress)
            {
                return false;
            }

            if (_loadingSceneReference == null || string.IsNullOrEmpty(_loadingSceneReference.ScenePath) ||
                _lobbySceneReference == null || string.IsNullOrEmpty(_lobbySceneReference.ScenePath))
            {
                Debug.LogError("[EndingSequenceController] LoadingScene 또는 LobbyScene 참조가 설정되지 않았습니다.", this);
                return false;
            }

            if (SceneUtility.GetBuildIndexByScenePath(_loadingSceneReference.ScenePath) < 0 ||
                SceneUtility.GetBuildIndexByScenePath(_lobbySceneReference.ScenePath) < 0)
            {
                Debug.LogError("[EndingSequenceController] LoadingScene 또는 LobbyScene이 Build Settings에 등록되지 않았습니다.", this);
                return false;
            }

            return true;
        }
    }
}
