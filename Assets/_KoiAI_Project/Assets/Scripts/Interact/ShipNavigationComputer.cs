using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Interact
{
    using KoiAI.Core;
    using KoiAI.Input;
    using KoiAI.Player;
    using KoiAI.Rendering;
    using KoiAI.UI;

    /// <summary>
    /// 항법 컴퓨터(1·2스테이지 공용) 상호작용 컴포넌트.
    /// 실제 UI/목적지/탈출 처리는 씬에 하나뿐인 ShipNavigationController가 맡는다.
    /// </summary>
    public sealed class ShipNavigationComputer : MonoBehaviour, IPlayerInteractable, IInteractPromptProvider
    {
        [SerializeField]
        private ShipNavigationController _controller;
        [SerializeField]
        private string _terminalName = "항법 컴퓨터";
        [SerializeField]
        private string _promptDescription = "항법 컴퓨터 사용";

        public void Interact(PlayerInteractor playerInteractor)
        {
            ShipNavigationController controller = ResolveController();
            if (!controller)
            {
                Debug.LogError("[ShipNavigationComputer] ShipNavigationController를 찾을 수 없습니다.", this);
                return;
            }

            controller.TryOpen(_terminalName);
        }

        public void OnCompletedSetOutlineRenderer()
        {
            if (!_controller || !_controller.IsOpen)
            {
                DetectMaskRendererFeature.SetInteractOutlineAlpha(1f);
            }
        }

        public bool TryGetInteractPrompt(out ContextPromptUIType promptType, out string description, out string keyText)
        {
            promptType = ContextPromptUIType.InteractPrompt;
            description = _promptDescription;
            keyText = InputService.PlayerIA != null
                ? InputService.PlayerIA.Player.Interact.GetBindingDisplayString()
                : string.Empty;

            ShipNavigationController controller = ResolveController();
            return controller && !controller.IsEscapeStarted;
        }

        private ShipNavigationController ResolveController()
        {
            if (!_controller)
            {
                // 씬에 하나만 존재하는 컨트롤러를 재사용한다. 새로 만들지 않는다.
                _controller = FindAnyObjectByType<ShipNavigationController>(FindObjectsInactive.Include);
            }

            return _controller;
        }
    }
}
