using R3;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace KoiAI.Core
{
    using System;
    using Cysharp.Threading.Tasks;
    using KoiAI.Input;

    public class GameManager : MonoBehaviour
    {
        [SerializeField]
        private TimelineAsset _startCutSceneTimeline;
        [SerializeField]
        private PlayableDirector _playableDirector;
        [SerializeField]
        private PlayerInput _playerInput;
        
        private IDisposable _curSceneDisposable;
        private Subject<PlayableDirector> _cutSceneSubject = new();
        private bool _isCutScenePlaying;

        public static GameManager Instance { get; private set; }
        public bool IsCutScenePlaying => _isCutScenePlaying;
        public event Action OnCutSceneEnded;

        private void Awake()
        {
            Instance = this;
            _cutSceneSubject
                .Subscribe(playableDirector =>
                {
                    _curSceneDisposable?.Dispose();
                    _curSceneDisposable = Observable.EveryUpdate()
                        .Where(_ => playableDirector && playableDirector.state == PlayState.Paused)
                        .Take(1)
                        .Subscribe(_ => EndCutScene())
                        .AddTo(this);
                })
                .AddTo(this);
            InputService.ReconnectInputAction();
            if (_playableDirector && _startCutSceneTimeline)
            {
                InputService.DisableAllInput();
            }
            else
            {
                InputService.SetEnableActionMap(InputActionMapContext.Player);
            }
        }

        private void OnEnable()
        {
            GameStart();
        }

        private void OnDestroy()
        {
            _curSceneDisposable?.Dispose();
            OnCutSceneEnded = null;
            if (Instance == this)
            {
                Instance = null;
            }
        }
        
        private void GameStart()
        {
            if (!_playableDirector || !_startCutSceneTimeline)
            {
                _isCutScenePlaying = false;
                InputService.SetEnableActionMap(InputActionMapContext.Player);
                OnCutSceneEnded?.Invoke();
                return;
            }
            PlayCutScene(_startCutSceneTimeline);
        }

        private void PlayCutScene(TimelineAsset timelineAsset)
        {
            _isCutScenePlaying = true;
            if (_playerInput)
            {
                _playerInput.enabled = false;
            }
            InputService.DisableAllInput();
            _playableDirector.Play(timelineAsset);
            _cutSceneSubject.OnNext(_playableDirector);
        }
    
        private void EndCutScene()
        {
            _isCutScenePlaying = false;
            if (_playerInput)
            {
                _playerInput.enabled = true;
            }
            InputService.SetEnableActionMap(InputActionMapContext.Player);
            _curSceneDisposable?.Dispose();
            OnCutSceneEnded?.Invoke();
        }
    
    }   

}
