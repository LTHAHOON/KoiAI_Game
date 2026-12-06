using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    public class LobbyView : VisualView<LobbyViewInfo>
    {
        private Button _playButton;
        private Button _characterSettingButton;
        private List<Button> _settingOpenButtons;

        public LobbyView(VisualElement root, LobbyViewInfo info) : base(root, info) { }

        protected override void Initalize(VisualElement root, LobbyViewInfo info)
        {
            _playButton = root.Q<Button>(info.PlayBtnName);
            _characterSettingButton = root.Q<Button>(info.CharSettingOpenBtn);
            _settingOpenButtons = !string.IsNullOrEmpty(info.SettingOpenBtnName)
                ? root.Query<Button>(info.SettingOpenBtnName).ToList()
                : new List<Button>();
        }

        public Button PlayButton => _playButton;
        public Button CharacterSettingButton => _characterSettingButton;
        public IReadOnlyList<Button> SettingOpenButtons => _settingOpenButtons;
    }
}
