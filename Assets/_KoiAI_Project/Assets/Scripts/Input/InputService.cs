using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KoiAI.Input
{
    public enum InputActionMapContext
    {
        Global,
        Player,
        Lobbdy,
        Monitor,
        Handwheel,
    }

    [RequireComponent(typeof(PlayerInput))]
    public class InputService : MonoBehaviour
    {
        private static PlayerInput _playerInput;

        private static PlayerInputAction _playerIA;
        private void Awake()
        {
            DontDestroyOnLoad(gameObject);

            _playerInput = GetComponent<PlayerInput>();
            _playerIA = new();
            _playerInput.actions = _playerIA.asset;
            _playerIA.devices = null;
        }

        public static void SwitchCurrentActionMap(InputActionMapContext actionMap)
        {
            _playerInput.SwitchCurrentActionMap(actionMap.ToString());
            _playerIA.Global.Enable();
        }

        public static void SetEnableActionMap(InputActionMapContext actionMap)
        {
            if (_playerIA == null)
            {
                return;
            }

            if (_playerInput != null)
            {
                _playerInput.ActivateInput();
            }

            switch (actionMap)
            {
                case InputActionMapContext.Global:
                    if (_playerInput != null)
                    {
                        _playerInput.SwitchCurrentActionMap(actionMap.ToString());
                    }
                    _playerIA.Player.Disable();
                    _playerIA.Lobby.Disable();
                    _playerIA.Monitor.Disable();
                    _playerIA.Handwheel.Disable();
                    _playerIA.Global.Enable();
                    return;
                case InputActionMapContext.Player:
                    _playerIA.Lobby.Disable();
                    _playerIA.Monitor.Disable();
                    _playerIA.Handwheel.Disable();
                    _playerIA.Player.Enable();
                    break;
                case InputActionMapContext.Lobbdy:
                    _playerIA.Player.Disable();
                    _playerIA.Monitor.Disable();
                    _playerIA.Handwheel.Disable();
                    _playerIA.Lobby.Enable();
                    break;
                case InputActionMapContext.Monitor:
                    _playerIA.Player.Disable();
                    _playerIA.Handwheel.Disable();
                    _playerIA.Monitor.Enable();
                    break;
                case InputActionMapContext.Handwheel:
                    _playerIA.Player.Disable();
                    _playerIA.Monitor.Disable();
                    _playerIA.Handwheel.Enable();
                    break;
            }
            _playerIA.Global.Enable();
        }

        public static void DisableAllInput()
        {
            _playerIA?.Disable();
            if (_playerInput != null)
            {
                _playerInput.DeactivateInput();
            }
        }

        /// <summary>
        /// playerIA 재연결
        /// </summary>
        public static void ReconnectInputAction()
        {
            _playerIA.Disable();
            _playerIA.devices = null;
            _playerIA.Enable();
        }

        public static PlayerInputAction PlayerIA => _playerIA;

    }
}
