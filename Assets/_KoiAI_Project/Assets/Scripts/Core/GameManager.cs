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
        
        private bool _isCutScenePlaying;
        private bool _isApplicationFocused = true;

        public static GameManager Instance { get; private set; }
        public bool IsCutScenePlaying => _isCutScenePlaying;
        public event Action OnCutSceneEnded;

        private void Awake()
        {
            Instance = this;
            _isApplicationFocused = Application.isFocused;

            // CinemachineBrain의 IMGUI 디버그 레이아웃으로 인한 매 프레임 GC 할당(368B) 방지
            if (UnityEngine.Camera.main != null &&
                UnityEngine.Camera.main.TryGetComponent(out Unity.Cinemachine.CinemachineBrain brain))
            {
                brain.useGUILayout = false;
            }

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

        private void OnApplicationFocus(bool hasFocus)
        {
            _isApplicationFocused = hasFocus;

            if (hasFocus &&
                _isCutScenePlaying &&
                _playableDirector != null &&
                _playableDirector.playableAsset == _startCutSceneTimeline &&
                _playableDirector.state == PlayState.Paused &&
                _playableDirector.time < _playableDirector.duration)
            {
                _playableDirector.Resume();
            }
        }

        private void OnDestroy()
        {
            if (_playableDirector != null)
            {
                _playableDirector.stopped -= OnPlayableDirectorStopped;
            }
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
            _playableDirector.stopped -= OnPlayableDirectorStopped;
            _playableDirector.stopped += OnPlayableDirectorStopped;
            _playableDirector.Play(timelineAsset);
        }

        private void OnPlayableDirectorStopped(PlayableDirector director)
        {
            if (!_isCutScenePlaying || director != _playableDirector)
            {
                return;
            }

            if (!_isApplicationFocused && director.duration > 0d && director.time < director.duration - 0.05d)
            {
                return;
            }

            EndCutScene();
        }
    
        private void EndCutScene()
        {
            if (!_isCutScenePlaying)
            {
                return;
            }

            _isCutScenePlaying = false;
            if (_playableDirector != null)
            {
                _playableDirector.stopped -= OnPlayableDirectorStopped;
            }
            if (_playerInput)
            {
                _playerInput.enabled = true;
            }
            InputService.SetEnableActionMap(InputActionMapContext.Player);
            OnCutSceneEnded?.Invoke();
        }
    
    }   

}
