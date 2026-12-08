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
        private static InputService _instance;
        private static PlayerInput _playerInput;
        private static PlayerInputAction _playerIA;
        private static bool _isInInputUpdate;
        private static bool _hasPendingActionMap;
        private static InputActionMapContext _pendingActionMap;
        private static bool _pendingDisableAll;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            _playerInput = GetComponent<PlayerInput>();
            _playerIA = new();
            _playerInput.actions = _playerIA.asset;
            _playerIA.devices = null;

            InputSystem.onBeforeUpdate += OnBeforeInputUpdate;
            InputSystem.onAfterUpdate += OnAfterInputUpdate;
        }

        private void OnDestroy()
        {
            if (_instance != this)
            {
                return;
            }

            InputSystem.onBeforeUpdate -= OnBeforeInputUpdate;
            InputSystem.onAfterUpdate -= OnAfterInputUpdate;
            _isInInputUpdate = false;
            _hasPendingActionMap = false;
            _pendingDisableAll = false;

            _playerIA?.Disable();
            _playerIA?.Dispose();
            _playerIA = null;
            _playerInput = null;
            _instance = null;
        }

        private static void OnBeforeInputUpdate()
        {
            _isInInputUpdate = true;
        }

        private static void OnAfterInputUpdate()
        {
            _isInInputUpdate = false;

            if (_pendingDisableAll)
            {
                _pendingDisableAll = false;
                _hasPendingActionMap = false;
                ApplyDisableAllInput();
                return;
            }

            if (_hasPendingActionMap)
            {
                InputActionMapContext nextMap = _pendingActionMap;
                _hasPendingActionMap = false;
                ApplyEnableActionMap(nextMap);
            }
        }

        public static void SwitchCurrentActionMap(InputActionMapContext actionMap)
        {
            SetEnableActionMap(actionMap);
        }

        public static void SetEnableActionMap(InputActionMapContext actionMap)
        {
            if (_playerIA == null)
            {
                return;
            }

            if (_isInInputUpdate)
            {
                _pendingDisableAll = false;
                _pendingActionMap = actionMap;
                _hasPendingActionMap = true;
                return;
            }

            ApplyEnableActionMap(actionMap);
        }

        private static void ApplyEnableActionMap(InputActionMapContext actionMap)
        {
            if (_playerIA == null)
            {
                return;
            }

            if (_playerInput != null && !_playerInput.inputIsActive)
            {
                _playerInput.ActivateInput();
            }

            switch (actionMap)
            {
                case InputActionMapContext.Global:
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
            if (_isInInputUpdate)
            {
                _hasPendingActionMap = false;
                _pendingDisableAll = true;
                return;
            }

            ApplyDisableAllInput();
        }

        private static void ApplyDisableAllInput()
        {
            _playerIA?.Disable();
            if (_playerInput != null && _playerInput.inputIsActive)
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
