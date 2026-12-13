using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Utilities;

    public class LobbyPresenter : VisualPresenter<LobbyView, LobbyViewInfo>
    {
        [SerializeField]
        private SceneReference _loadSceneReference;
        [SerializeField]
        private PlayableDirector _exitLobbyDirector;
        [SerializeField]
        private PlayableAsset _exitLobbyTimeline;

        protected override void Initalize(UIDocument uiDocument, ref LobbyView visualView, LobbyViewInfo visualViewInfo)
        {
            SettingService.EnsureInstance();
            visualView = new LobbyView(uiDocument.rootVisualElement, visualViewInfo);
            
            visualView.PlayButton.clicked += OnClickPlayButton;
            visualView.CharacterSettingButton.clicked += OnClickCharacterSettingButton;
            if (visualView.ControlsOpenButton != null)
            {
                visualView.ControlsOpenButton.clicked += OnClickControlsButton;
            }
            if (visualView.ExitGameButton != null)
            {
                visualView.ExitGameButton.clicked += OnClickExitGameButton;
            }
            else
            {
                Debug.LogWarning("[LobbyPresenter] ExitGameButton을 찾지 못했습니다. Lobby.uxml 및 LobbyViewInfo.ExitGameBtn 설정을 확인하세요.");
            }
            if (visualView.SettingOpenButtons != null)
            {
                for (int i = 0; i < visualView.SettingOpenButtons.Count; i++)
                {
                    visualView.SettingOpenButtons[i].clicked += OnClickSettingButton;
                }
            }

            InputService.SetEnableActionMap(InputActionMapContext.Lobbdy);
        }

        private void OnClickPlayButton()
        {
            _exitLobbyDirector.Play(_exitLobbyTimeline);
        }
        
        private void OnClickCharacterSettingButton()
        {
            PopUpWindow[] popUpWindows =  GetPopUpWindows();
            CharacterSettingWindow characterSettingWindow = PopUpManager.Instance.FindPopUpWindow<CharacterSettingWindow>(popUpWindows);
            PopUpManager.Instance.ChangePopUpState(PopUpState.Open, characterSettingWindow);
        }

        private void OnClickSettingButton()
        {
            PopUpWindow[] popUpWindows = GetPopUpWindows();
            LobbySettingWindow settingWindow = PopUpManager.Instance.FindPopUpWindow<LobbySettingWindow>(popUpWindows);
            PopUpManager.Instance.ChangePopUpState(PopUpState.Open, settingWindow);
        }

        private void OnClickControlsButton()
        {
            PopUpWindow[] popUpWindows = GetPopUpWindows();
            LobbyControlsWindow controlsWindow = PopUpManager.Instance.FindPopUpWindow<LobbyControlsWindow>(popUpWindows);
            PopUpManager.Instance.ChangePopUpState(PopUpState.Open, controlsWindow);
        }

        private void OnClickExitGameButton()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void OnDisable()
        {
            AsyncSceneChanger.NotifyRunnerInvalidated(this);
        }

        private void OnDestroy()
        {
            AsyncSceneChanger.NotifyRunnerInvalidated(this);
            LobbyView visualView = GetVisualView();
            if (visualView == null)
            {
                return;
            }

            if (visualView.PlayButton != null) visualView.PlayButton.clicked -= OnClickPlayButton;
            if (visualView.CharacterSettingButton != null) visualView.CharacterSettingButton.clicked -= OnClickCharacterSettingButton;
            if (visualView.ControlsOpenButton != null) visualView.ControlsOpenButton.clicked -= OnClickControlsButton;
            if (visualView.ExitGameButton != null) visualView.ExitGameButton.clicked -= OnClickExitGameButton;
            if (visualView.SettingOpenButtons != null)
            {
                for (int i = 0; i < visualView.SettingOpenButtons.Count; i++)
                {
                    if (visualView.SettingOpenButtons[i] != null)
                    {
                        visualView.SettingOpenButtons[i].clicked -= OnClickSettingButton;
                    }
                }
            }
        }

        //TODO: FadeIn-End 타임라인 시그널로 인해 호출되어 로딩화면 씬으로 전환합니다. 
        public void OnEndLobbyExit_Signal()
        {
            if (!isActiveAndEnabled || AsyncSceneChanger.IsTransitionInProgress)
            {
                return;
            }

            IAsyncSceneChangeHandler sceneChangeHandler =  AsyncSceneChanger.CreateAsyncSceneLoadHandler();
            sceneChangeHandler
                .SetLoadSceneMode(LoadSceneMode.Additive)
                .AssignOnLoadCompleted(OnLoadCompleted)
                .StartChangeScene(this, _loadSceneReference, true);
        }

        private void OnLoadCompleted(Scene prevScene)
        {
            Debug.Log("Completed: Exit Lobby Scene");
        }
    }
}
