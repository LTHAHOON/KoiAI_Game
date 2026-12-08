using System;
using Cysharp.Threading.Tasks;

using Story.GraphToolkit.Runtime;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace KoiAI.Story
{
    using KoiAI.Input;
    using KoiAI.UI;
    using KoiAI.Utilities;

    public class StoryController : MonoBehaviour
    {
        [SerializeField]
        private StoryPresenter _storyPresenter;
        [SerializeField] 
        private StoryGraphRunner _storyGraphRunner;
        [Header("스토리 종료 연출 및 씬 전환")]
        [SerializeField, Min(0f)]
        private float _endStoryDelay = 1.5f;
        [SerializeField]
        private PlayableDirector _exitStoryDirector;
        [SerializeField]
        private PlayableAsset _exitStoryTimeline;
        [SerializeField]
        private SceneReference _nextSceneReference;

        private bool _isTransitioning;

        private void Awake()
        {
            if (InputService.PlayerIA != null)
            {
                InputService.ReconnectInputAction();
                InputService.SetEnableActionMap(InputActionMapContext.Global);
            }
        }

        private void Start()
        {
            if (InputService.PlayerIA != null)
            {
                InputService.ReconnectInputAction();
                InputService.SetEnableActionMap(InputActionMapContext.Global);
            }
            StartStory().Forget();
        }
        
        private async UniTask StartStory()
        {
            if (_storyPresenter == null || _storyGraphRunner == null)
            {
                Debug.LogError("[StoryController] StoryPresenter 또는 StoryGraphRunner 참조가 설정되지 않았습니다.");
                return;
            }

            await UniTask.WaitUntil(() => _storyPresenter.IsInitialized, cancellationToken: destroyCancellationToken);
            
            _storyGraphRunner.Initialize(_storyPresenter);
            
            await _storyGraphRunner.RunGraphAsync();

            if (this == null || destroyCancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (_endStoryDelay > 0f)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(_endStoryDelay), cancellationToken: destroyCancellationToken);
            }

            if (this == null || destroyCancellationToken.IsCancellationRequested)
            {
                return;
            }

            BeginExitTransition();
        }

        private void BeginExitTransition()
        {
            if (_isTransitioning)
            {
                return;
            }

            if (_exitStoryDirector != null && _exitStoryTimeline != null)
            {
                _exitStoryDirector.Play(_exitStoryTimeline);
                return;
            }

            LoadNextScene();
        }

        public void OnEndStoryExit_Signal()
        {
            LoadNextScene();
        }

        private void LoadNextScene()
        {
            if (_isTransitioning)
            {
                return;
            }

            if (_nextSceneReference == null || string.IsNullOrEmpty(_nextSceneReference.ScenePath))
            {
                Debug.LogError("[StoryController] Next SceneReference가 설정되지 않았습니다.");
                return;
            }

            _isTransitioning = true;
            IAsyncSceneChangeHandler sceneChangeHandler = AsyncSceneChanger.CreateAsyncSceneLoadHandler();
            sceneChangeHandler
                .SetLoadSceneMode(LoadSceneMode.Single)
                .StartChangeScene(this, _nextSceneReference, true);
        }
    }
}
