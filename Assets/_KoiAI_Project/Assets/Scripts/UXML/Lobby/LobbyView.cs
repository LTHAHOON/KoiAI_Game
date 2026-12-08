using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    public class LobbyView : VisualView<LobbyViewInfo>
    {
        private Button _playButton;
        private Button _characterSettingButton;
        private Button _controlsOpenButton;
        private Button _exitGameButton;
        private List<Button> _settingOpenButtons;

        public LobbyView(VisualElement root, LobbyViewInfo info) : base(root, info) { }

        protected override void Initalize(VisualElement root, LobbyViewInfo info)
        {
            _playButton = root.Q<Button>(info.PlayBtnName);
            _characterSettingButton = root.Q<Button>(info.CharSettingOpenBtn);
            string controlsBtnName = !string.IsNullOrEmpty(info.ControlsOpenBtnName) ? info.ControlsOpenBtnName : "controlsOpenBtn";
            _controlsOpenButton = root.Q<Button>(controlsBtnName);
            string exitGameBtnName = !string.IsNullOrEmpty(info.ExitGameBtn) ? info.ExitGameBtn : "exitGameBtn";
            _exitGameButton = root.Q<Button>(exitGameBtnName);
            _settingOpenButtons = !string.IsNullOrEmpty(info.SettingOpenBtnName)
                ? root.Query<Button>(info.SettingOpenBtnName).ToList()
                : new List<Button>();
        }

        public Button PlayButton => _playButton;
        public Button CharacterSettingButton => _characterSettingButton;
        public Button ControlsOpenButton => _controlsOpenButton;
        public Button ExitGameButton => _exitGameButton;
        public IReadOnlyList<Button> SettingOpenButtons => _settingOpenButtons;
    }
}
