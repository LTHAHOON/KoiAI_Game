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
    using KoiAI.Utilities;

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
        private bool _shouldSkipStartCutScene;

        public static GameManager Instance { get; private set; }
        public bool IsCutScenePlaying => _isCutScenePlaying;
        public bool IsStartCutSceneSkipped => _shouldSkipStartCutScene;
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

            _shouldSkipStartCutScene = LoadingScreenNavigation.ConsumeSkipStartCutScene();

            InputService.ReconnectInputAction();
            if (!_shouldSkipStartCutScene && _playableDirector && _startCutSceneTimeline)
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

            if (!hasFocus || !_isCutScenePlaying || _playableDirector == null ||
                _playableDirector.playableAsset != _startCutSceneTimeline)
            {
                return;
            }

            if (_playableDirector.playableGraph.IsValid() &&
                _playableDirector.state == PlayState.Paused &&
                _playableDirector.time < _playableDirector.duration)
            {
                _playableDirector.Resume();
                return;
            }

            if (!_playableDirector.playableGraph.IsValid() || _playableDirector.state != PlayState.Playing)
            {
                EndCutScene();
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

            if (_shouldSkipStartCutScene)
            {
                SkipStartCutScene();
                return;
            }

            PlayCutScene(_startCutSceneTimeline);
        }

        private void SkipStartCutScene()
        {
            _isCutScenePlaying = false;

            if (_playableDirector && _startCutSceneTimeline)
            {
                _playableDirector.stopped -= OnPlayableDirectorStopped;
                _playableDirector.playableAsset = _startCutSceneTimeline;
                _playableDirector.time = _startCutSceneTimeline.duration;
                _playableDirector.Evaluate();
                _playableDirector.Stop();
                AlignSkippedCutSceneOrbitalCamera();
            }

            if (_playerInput)
            {
                _playerInput.enabled = true;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            InputService.SetEnableActionMap(InputActionMapContext.Player);
            OnCutSceneEnded?.Invoke();
        }

        private void AlignSkippedCutSceneOrbitalCamera()
        {
            foreach (TrackAsset track in _startCutSceneTimeline.GetOutputTracks())
            {
                if (track is not AnimationTrack)
                {
                    continue;
                }

                Component binding = _playableDirector.GetGenericBinding(track) as Component;
                if (binding == null || !binding.TryGetComponent(out Unity.Cinemachine.CinemachineOrbitalFollow orbitalFollow))
                {
                    continue;
                }

                // 타임라인 스킵 시 Recentering 구간을 건너뛰므로
                // 정상 컷신 종료 시와 동일하게 FollowTarget 방향 기준으로 수평/수직 축을 정렬한다.
                Unity.Cinemachine.InputAxis horizontalAxis = orbitalFollow.HorizontalAxis;
                float targetHorizontal = horizontalAxis.Center;
                if (orbitalFollow.TrackerSettings.BindingMode == Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace &&
                    orbitalFollow.FollowTarget != null)
                {
                    targetHorizontal += orbitalFollow.FollowTarget.eulerAngles.y;
                }

                horizontalAxis.Value = horizontalAxis.ClampValue(targetHorizontal);
                horizontalAxis.CancelRecentering();
                orbitalFollow.HorizontalAxis = horizontalAxis;

                Unity.Cinemachine.InputAxis verticalAxis = orbitalFollow.VerticalAxis;
                verticalAxis.Value = verticalAxis.ClampValue(verticalAxis.Center);
                verticalAxis.CancelRecentering();
                orbitalFollow.VerticalAxis = verticalAxis;
            }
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
            if (!this || !isActiveAndEnabled || !_isCutScenePlaying || director != _playableDirector)
            {
                return;
            }

            // WrapMode.None 자연 종료 시에는 playableGraph가 무효화되고 time이 0으로 리셋되므로
            // 실제로 일시정지된 유효 그래프가 중간 시점에 멈춘 경우만 포커스 복귀를 기다린다.
            bool isPausedMidTimeline =
                director.playableGraph.IsValid() &&
                director.duration > 0d &&
                director.time > 0d &&
                director.time < director.duration - 0.05d;

            if (!_isApplicationFocused && isPausedMidTimeline)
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
