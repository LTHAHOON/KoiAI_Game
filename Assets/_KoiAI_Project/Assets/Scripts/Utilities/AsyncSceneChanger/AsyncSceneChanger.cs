using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KoiAI.Utilities
{
    //확장클래스와 함수명 겹치는 문제와 은닉화를 위해 인터페이스 활용 
    public interface IAsyncSceneChangeHandler 
    {
        /// <summary>
        /// 비동기 로드 실행
        /// </summary>
        public void StartChangeScene(MonoBehaviour mono, SceneReference sceneReference, bool bUnloadPrevScene);

        /// <summary>
        /// 비동기 로드 실행 및 성공/취소·실패 결과 반환
        /// </summary>
        public UniTask<bool> StartChangeSceneAsync(MonoBehaviour mono, SceneReference sceneReference, bool bUnloadPrevScene = true);
        
        /// <summary>
        /// 진행률(0~100%)
        /// </summary>
        public ReactiveProperty<float> CurrentLoadProgressPct { get; }
    }

    public class AsyncSceneChanger : IAsyncSceneChangeHandler
    {
        private static bool _isSceneTransitionInProgress;
        private static bool _isUnloadingPrevScene;
        private static bool _isActiveTransitionInvalidated;
        private static bool _isActiveTransitionCommitted;
        private static int _transitionSequence;
        private static int _activeTransitionId;
        private static MonoBehaviour _activeRunner;
        private static AsyncSceneChanger _activeChanger;
        private static AsyncOperation _activeLoadOperation;
        private static AsyncOperation _activeUnloadOperation;

        private readonly ReactiveProperty<float> _curProgressPct = new(0);
        private LoadSceneMode _loadSceneMode = LoadSceneMode.Single;
        private float _loadDelayTime = 0f;
        private AsyncOperation _asyncOperation;
        private bool _hasStarted;
        private bool _isInvalidated;
        private bool _isCommitted;
        /// <summary>
        /// Parameter: Scene Previous NotActiveScene
        /// </summary>
        public Action<Scene> OnLoadCompleted;
        /// <summary>
        /// Parameter: bool succeeded (false when canceled or failed)
        /// </summary>
        public Action<bool> OnTransitionCompleted;

        public static bool IsTransitionInProgress
        {
            get
            {
                if (!_isSceneTransitionInProgress)
                {
                    return false;
                }

                if (!Application.isPlaying)
                {
                    if (_activeLoadOperation != null && !_activeLoadOperation.allowSceneActivation)
                    {
                        _activeLoadOperation.allowSceneActivation = true;
                    }

                    ClearTransitionState();
                    return false;
                }

                if (!_isActiveTransitionCommitted && !_isUnloadingPrevScene && !IsRunnerAlive(_activeRunner))
                {
                    MarkActiveTransitionInvalidated();
                }

                return true;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _transitionSequence = 0;
            ClearTransitionState();
        }

        public static void NotifyRunnerInvalidated(MonoBehaviour runner)
        {
            if (!_isSceneTransitionInProgress || runner == null || _activeRunner != runner)
            {
                return;
            }

            if (_isActiveTransitionCommitted || _isUnloadingPrevScene)
            {
                return;
            }

            MarkActiveTransitionInvalidated();
        }

        private static void MarkActiveTransitionInvalidated()
        {
            _isActiveTransitionInvalidated = true;
            if (_activeChanger != null)
            {
                _activeChanger._isInvalidated = true;
            }

            if (_activeLoadOperation != null && !_activeLoadOperation.allowSceneActivation)
            {
                _activeLoadOperation.allowSceneActivation = true;
            }
        }

        private void MarkTransitionInvalidated(int transitionId)
        {
            _isInvalidated = true;
            if (_activeTransitionId == transitionId)
            {
                MarkActiveTransitionInvalidated();
            }
            else if (_asyncOperation != null && !_asyncOperation.allowSceneActivation)
            {
                _asyncOperation.allowSceneActivation = true;
            }
        }

        private void MarkTransitionCommitted(int transitionId)
        {
            _isCommitted = true;
            if (_activeTransitionId == transitionId)
            {
                _isActiveTransitionCommitted = true;
            }
        }

        private bool IsTransitionInvalidated(int transitionId, MonoBehaviour runner)
        {
            if (_isCommitted)
            {
                return false;
            }

            if (_isInvalidated || (_activeTransitionId == transitionId && _isActiveTransitionInvalidated))
            {
                _isInvalidated = true;
                return true;
            }

            if (!IsRunnerAlive(runner))
            {
                MarkTransitionInvalidated(transitionId);
                return true;
            }

            return false;
        }

        private static bool IsRunnerAlive(MonoBehaviour runner)
        {
            return runner != null && runner.isActiveAndEnabled;
        }

        private static void ClearTransitionState()
        {
            _isSceneTransitionInProgress = false;
            _isUnloadingPrevScene = false;
            _isActiveTransitionInvalidated = false;
            _isActiveTransitionCommitted = false;
            _activeTransitionId = 0;
            _activeRunner = null;
            _activeChanger = null;
            _activeLoadOperation = null;
            _activeUnloadOperation = null;
        }

        private static void ClearTransitionState(int transitionId)
        {
            if (_activeTransitionId == transitionId)
            {
                ClearTransitionState();
            }
        }
        
        public static IAsyncSceneChangeHandler CreateAsyncSceneLoadHandler()
        {
            IAsyncSceneChangeHandler changeHandler = new AsyncSceneChanger();
            return changeHandler;
        }

        public void StartChangeScene(MonoBehaviour mono, SceneReference sceneReference, bool bUnloadPrevScene = true)
        {
            StartChangeSceneAsync(mono, sceneReference, bUnloadPrevScene).Forget();
        }

        public UniTask<bool> StartChangeSceneAsync(MonoBehaviour mono, SceneReference sceneReference, bool bUnloadPrevScene = true)
        {
            if (_hasStarted || IsTransitionInProgress)
            {
                OnTransitionCompleted?.Invoke(false);
                return UniTask.FromResult(false);
            }

            if (!IsRunnerAlive(mono) || sceneReference == null || string.IsNullOrEmpty(sceneReference.ScenePath))
            {
                Debug.LogError("[AsyncSceneChanger] 씬 전환을 시작할 수 없습니다. Runner 또는 SceneReference가 유효하지 않습니다.");
                OnTransitionCompleted?.Invoke(false);
                return UniTask.FromResult(false);
            }

            int buildIndex = SceneUtility.GetBuildIndexByScenePath(sceneReference.ScenePath);
            if (buildIndex < 0)
            {
                Debug.LogError($"[AsyncSceneChanger] Build Settings에 등록되지 않은 씬입니다: {sceneReference.ScenePath}");
                OnTransitionCompleted?.Invoke(false);
                return UniTask.FromResult(false);
            }

            int transitionId = ++_transitionSequence;
            _hasStarted = true;
            _isInvalidated = false;
            _isCommitted = false;
            _isSceneTransitionInProgress = true;
            _isUnloadingPrevScene = false;
            _isActiveTransitionInvalidated = false;
            _isActiveTransitionCommitted = false;
            _activeTransitionId = transitionId;
            _activeRunner = mono;
            _activeChanger = this;
            _activeLoadOperation = null;
            _activeUnloadOperation = null;

            return RunChangeSceneAsync(mono, buildIndex, bUnloadPrevScene, transitionId);
        }

        private async UniTask<bool> RunChangeSceneAsync(MonoBehaviour runner, int buildIndex, bool bUnloadPrevScene, int transitionId)
        {
            bool succeeded = false;
            try
            {
                if (_loadSceneMode == LoadSceneMode.Additive)
                {
                    succeeded = await ChangeSceneAsyncAdditive(runner, buildIndex, bUnloadPrevScene, transitionId);
                }
                else
                {
                    succeeded = await ChangeSceneAsyncSingle(runner, buildIndex, transitionId);
                }
            }
            finally
            {
                if (_asyncOperation != null && !_asyncOperation.allowSceneActivation)
                {
                    _asyncOperation.allowSceneActivation = true;
                }

                ClearTransitionState(transitionId);
            }

            OnTransitionCompleted?.Invoke(succeeded);
            return succeeded;
        }

        private async UniTask<bool> ChangeSceneAsyncSingle(MonoBehaviour runner, int buildIndex, int transitionId)
        {
            Scene prevScene = SceneManager.GetActiveScene();
            bool completedNormally = await LoadSceneAsync(runner, buildIndex, prevScene, _loadSceneMode, transitionId);
            if (!completedNormally || IsTransitionInvalidated(transitionId, runner))
            {
                return false;
            }

            MarkTransitionCommitted(transitionId);
            Debug.Log("Scene Loaded");
            _curProgressPct.Value = 100f;
            OnLoadCompleted?.Invoke(prevScene);
            return true;
        }

        private async UniTask<bool> ChangeSceneAsyncAdditive(MonoBehaviour runner, int buildIndex, bool bUnloadPrevScene, int transitionId)
        {
            Scene prevScene = SceneManager.GetActiveScene();
            if (!prevScene.IsValid())
            {
                return false;
            }

            HashSet<Scene> existingScenes = CaptureLoadedScenes();
            bool completedNormally = await LoadSceneAsync(runner, buildIndex, prevScene, _loadSceneMode, transitionId);
            if (_asyncOperation == null)
            {
                return false;
            }

            Scene mainScene = FindNewlyLoadedScene(buildIndex, existingScenes);
            if (!completedNormally || IsTransitionInvalidated(transitionId, runner))
            {
                await RollbackLoadedSceneAsync(mainScene, prevScene);
                return false;
            }

            while ((!mainScene.IsValid() || !mainScene.isLoaded) && Application.isPlaying)
            {
                if (IsTransitionInvalidated(transitionId, runner))
                {
                    await RollbackLoadedSceneAsync(mainScene, prevScene);
                    return false;
                }

                await UniTask.Yield(PlayerLoopTiming.Update);
                mainScene = FindNewlyLoadedScene(buildIndex, existingScenes);
            }

            if (!Application.isPlaying || !mainScene.IsValid() || !mainScene.isLoaded)
            {
                await RollbackLoadedSceneAsync(mainScene, prevScene);
                return false;
            }

            if (IsTransitionInvalidated(transitionId, runner))
            {
                await RollbackLoadedSceneAsync(mainScene, prevScene);
                return false;
            }

            MarkTransitionCommitted(transitionId);
            SceneManager.SetActiveScene(mainScene);
            Debug.Log("Scene Loaded");
            _curProgressPct.Value = 100f;
            OnLoadCompleted?.Invoke(prevScene);

            if (bUnloadPrevScene && prevScene.IsValid() && prevScene.isLoaded && prevScene != mainScene)
            {
                _isUnloadingPrevScene = true;
                GameObject[] objsToUnload = prevScene.GetRootGameObjects();
                for (int i = 0; i < objsToUnload.Length; i++)
                {
                    objsToUnload[i].SetActive(false);
                }

                _activeUnloadOperation = SceneManager.UnloadSceneAsync(prevScene);
                while (_activeUnloadOperation != null && !_activeUnloadOperation.isDone && Application.isPlaying)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update);
                }
                _isUnloadingPrevScene = false;
            }

            return true;
        }

        private async UniTask RollbackLoadedSceneAsync(Scene mainScene, Scene prevScene)
        {
            if (!Application.isPlaying ||
                !mainScene.IsValid() ||
                !mainScene.isLoaded ||
                mainScene == prevScene ||
                SceneManager.sceneCount <= 1)
            {
                return;
            }

            GameObject[] objsToUnload = mainScene.GetRootGameObjects();
            for (int i = 0; i < objsToUnload.Length; i++)
            {
                if (objsToUnload[i] != null)
                {
                    objsToUnload[i].SetActive(false);
                }
            }

            _activeUnloadOperation = SceneManager.UnloadSceneAsync(mainScene);
            while (_activeUnloadOperation != null && !_activeUnloadOperation.isDone && Application.isPlaying)
            {
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
        }

        private async UniTask<bool> LoadSceneAsync(MonoBehaviour runner, int buildIndex, Scene prevScene, LoadSceneMode loadSceneMode, int transitionId)
        {
            _asyncOperation = SceneManager.LoadSceneAsync(buildIndex, loadSceneMode);
            _activeLoadOperation = _asyncOperation;
            if (_asyncOperation == null)
            {
                return false;
            }

            _asyncOperation.allowSceneActivation = false;
            bool runnerInvalidated = IsTransitionInvalidated(transitionId, runner);

            while (!_asyncOperation.isDone && !runnerInvalidated)
            {
                if (!Application.isPlaying)
                {
                    _asyncOperation.allowSceneActivation = true;
                    return false;
                }

                if (IsTransitionInvalidated(transitionId, runner))
                {
                    runnerInvalidated = true;
                    break;
                }

                float curProgress = _asyncOperation.progress;
                _curProgressPct.Value = Mathf.Clamp((curProgress / 0.9f) * 100f, 0f, 100f);
                if (curProgress >= 0.9f)
                {
                    if (_loadDelayTime > 0f)
                    {
                        float delayEndTime = Time.realtimeSinceStartup + _loadDelayTime;
                        while (Time.realtimeSinceStartup < delayEndTime)
                        {
                            if (!Application.isPlaying)
                            {
                                _asyncOperation.allowSceneActivation = true;
                                return false;
                            }

                            if (IsTransitionInvalidated(transitionId, runner))
                            {
                                runnerInvalidated = true;
                                break;
                            }

                            await UniTask.Yield(PlayerLoopTiming.Update);
                        }
                    }
                    break;
                }

                await UniTask.Yield(PlayerLoopTiming.Update);
            }

            _asyncOperation.allowSceneActivation = true;
            while (!_asyncOperation.isDone && Application.isPlaying)
            {
                if (IsTransitionInvalidated(transitionId, runner))
                {
                    runnerInvalidated = true;
                }

                await UniTask.Yield(PlayerLoopTiming.Update);
            }

            if (runnerInvalidated || !Application.isPlaying || IsTransitionInvalidated(transitionId, runner))
            {
                return false;
            }

            return true;
        }

        private static HashSet<Scene> CaptureLoadedScenes()
        {
            HashSet<Scene> scenes = new();
            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                scenes.Add(SceneManager.GetSceneAt(i));
            }
            return scenes;
        }

        private static Scene FindNewlyLoadedScene(int buildIndex, HashSet<Scene> existingScenes)
        {
            int sceneCount = SceneManager.sceneCount;
            for (int i = sceneCount - 1; i >= 0; i--)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.buildIndex == buildIndex && !existingScenes.Contains(candidate))
                {
                    return candidate;
                }
            }

            return default;
        }
        
        public void SetLoadSceneMode(LoadSceneMode loadSceneMode)
        {
            _loadSceneMode = loadSceneMode;
        }
        
        public void SetLoadDelayTime(float delayTime)
        {
            _loadDelayTime = delayTime;
        }
        
        public ReactiveProperty<float> CurrentLoadProgressPct => _curProgressPct;
    }
}
