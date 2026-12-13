using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using KoiAI.UI;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    using KoiAI.Utilities;
    using UnityEngine.SceneManagement;

    public class LoadingScreenPresenter : VisualPresenter<LoadingScreenView, LoadingScreenViewInfo>
    {
        [SerializeField]
        private PlayableDirector _exitLoadingDirector;
        [SerializeField]
        private PlayableAsset _exitLoadingTimeline;
        [SerializeField]
        private UIScaleTransitionData _gameIconScaleTransitionData;
        [Header("로드할 씬")]
        [SerializeField]
        private SceneReference _loadSceneReference;
         
        private UIScaleTransition _gameIconScaleTransition;
        private bool _isLoadingTargetScene;
        private bool _resumeOnEnable;
        private int _transitionAttemptId;
        private CancellationTokenSource _transitionCts;
        private SceneReference _pendingTargetScene;
        private bool _pendingSkipStartCutScene;
        
        protected override void Initalize(UIDocument uiDocument, ref LoadingScreenView visualView, LoadingScreenViewInfo visualViewInfo)
        {
            visualView = new(uiDocument.rootVisualElement, visualViewInfo);
            _gameIconScaleTransition = new(gameObject, visualView.GameIconImage,_gameIconScaleTransitionData);
            _gameIconScaleTransition.ActivateTransition();
            
            //드래그를 막기 위해 BubbleUp(버블단계)가 아닌 TrickleDown(캡쳐단계)에서 이벤트가 호출되도록합니다.
            //드래그 이벤트는 BubbleUp단계에서 실행되기 때문에 이보다 더 빠른 단계인 TrickleDown단계에서 해야합니다.
            visualView.LoadingSlider.RegisterCallback<PointerDownEvent>(e =>
            {
                //해당 UI의 모든 이벤트처리를 막아줍니다.(StopPropagation같은 경우 사용자가 등록한 이벤트는 막지 못합니다.)
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
        }

        private void OnEnable()
        {
            if (_resumeOnEnable)
            {
                _resumeOnEnable = false;
                OnEndLoadingScreenEnter_Signal();
            }
        }

        private void OnDisable()
        {
            // 외부 Timeline의 진입 신호는 비활성화 중 지나가도 재전송되지 않는다.
            _resumeOnEnable = true;
            CancelTransitionLifecycle();
        }

        private void OnDestroy()
        {
            CancelTransitionLifecycle();
        }

        private void CancelTransitionLifecycle()
        {
            _transitionAttemptId++;
            _isLoadingTargetScene = false;
            if (_transitionCts != null)
            {
                _transitionCts.Cancel();
                _transitionCts.Dispose();
                _transitionCts = null;
            }

            AsyncSceneChanger.NotifyRunnerInvalidated(this);
        }

        //TODO: FadeOut-End 타임라인 시그널로 인해 호출되어 목표 씬으로 전환합니다.
        public void OnEndLoadingScreenEnter_Signal()
        {
            if (!isActiveAndEnabled)
            {
                _resumeOnEnable = true;
                return;
            }

            if (_isLoadingTargetScene)
            {
                return;
            }

            BeginTargetSceneTransitionAsync().Forget();
        }

        private async UniTaskVoid BeginTargetSceneTransitionAsync()
        {
            int attemptId = ++_transitionAttemptId;
            _isLoadingTargetScene = true;

            if (_transitionCts != null)
            {
                _transitionCts.Cancel();
                _transitionCts.Dispose();
            }

            CancellationTokenSource attemptCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _transitionCts = attemptCts;
            CancellationToken cancellationToken = attemptCts.Token;
            bool succeeded = false;

            try
            {
                if (AsyncSceneChanger.IsTransitionInProgress)
                {
                    await UniTask.WaitWhile(
                        () => AsyncSceneChanger.IsTransitionInProgress,
                        cancellationToken: cancellationToken);
                }

                if (!this || !isActiveAndEnabled || cancellationToken.IsCancellationRequested || _transitionAttemptId != attemptId)
                {
                    return;
                }

                SceneReference consumedOverride = LoadingScreenNavigation.ConsumeNextScene();
                if (consumedOverride != null)
                {
                    _pendingTargetScene = consumedOverride;
                    _pendingSkipStartCutScene = LoadingScreenNavigation.PeekSkipStartCutScene();
                }
                else if (_pendingTargetScene != null && _pendingSkipStartCutScene)
                {
                    LoadingScreenNavigation.SetSkipStartCutScene(true);
                }

                SceneReference targetScene = _pendingTargetScene ?? _loadSceneReference;
                if (targetScene == null || string.IsNullOrEmpty(targetScene.ScenePath))
                {
                    Debug.LogError("Error: Target SceneReference is null or empty");
                    return;
                }

                if (SceneUtility.GetBuildIndexByScenePath(targetScene.ScenePath) < 0)
                {
                    Debug.LogError($"Error: Target scene is not registered in Build Settings: {targetScene.ScenePath}");
                    return;
                }

                LoadingScreenView visualView = GetVisualView();

                //로딩 화면에서 인게임 화면으로 갈 때는 메모리를 줄이기 위해서 Unload를 해줍니다.(Single대신 Additive + Unload 사용)
                IAsyncSceneChangeHandler sceneChangeHandler = AsyncSceneChanger.CreateAsyncSceneLoadHandler();
                succeeded = await sceneChangeHandler
                    .SetLoadSceneMode(LoadSceneMode.Additive)
                    .SetLoadDelayTime(0.7f)
                    .SetProgressSubscribe(pct =>
                    {
                        if (visualView != null && visualView.LoadingSlider != null)
                        {
                            visualView.LoadingSlider.value = pct;
                        }
                    }, cancellationToken)
                    .StartChangeSceneAsync(this, targetScene, true);
            }
            catch (OperationCanceledException)
            {
                succeeded = false;
            }
            finally
            {
                if (_transitionAttemptId == attemptId)
                {
                    if (!succeeded)
                    {
                        _isLoadingTargetScene = false;
                        LoadingScreenView visualView = GetVisualView();
                        if (visualView != null && visualView.LoadingSlider != null)
                        {
                            visualView.LoadingSlider.value = 0f;
                        }
                    }

                    if (_transitionCts == attemptCts)
                    {
                        _transitionCts.Dispose();
                        _transitionCts = null;
                    }
                }
            }
        }
        
    }
    
}
