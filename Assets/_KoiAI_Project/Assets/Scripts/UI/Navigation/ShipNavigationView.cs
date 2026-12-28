using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KoiAI.UI
{
    public enum NavigationDestination
    {
        Earth,
        Corvis
    }

    public readonly struct ShipNavigationData
    {
        public ShipNavigationData(string terminalName, string status, bool canSelectEarth, bool canSelectCorvis)
        {
            TerminalName = terminalName;
            Status = status;
            CanSelectEarth = canSelectEarth;
            CanSelectCorvis = canSelectCorvis;
        }

        public string TerminalName { get; }
        public string Status { get; }
        public bool CanSelectEarth { get; }
        public bool CanSelectCorvis { get; }
    }

    public sealed class ShipNavigationView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _terminalName;
        [SerializeField] private TMP_Text _status;
        [SerializeField] private NavigationPlanetButton _earthButton;
        [SerializeField] private NavigationPlanetButton _corvisButton;
        [SerializeField] private TMP_Text _earthAvailability;
        [SerializeField] private TMP_Text _corvisAvailability;
        [SerializeField] private Button _closeButton;

        internal event Action<NavigationDestination> DestinationClicked;
        internal event Action CloseClicked;

        internal bool HasReferences => _terminalName && _status && _earthButton && _corvisButton &&
            _earthAvailability && _corvisAvailability && _closeButton;

        private void OnEnable()
        {
            if (!HasReferences)
            {
                Debug.LogError("Ship navigation view references are missing.", this);
                return;
            }

            _earthButton.onClick.AddListener(OnClickEarth);
            _corvisButton.onClick.AddListener(OnClickCorvis);
            _closeButton.onClick.AddListener(OnClickClose);
        }

        private void OnDisable()
        {
            if (_earthButton)
                _earthButton.onClick.RemoveListener(OnClickEarth);
            if (_corvisButton)
                _corvisButton.onClick.RemoveListener(OnClickCorvis);
            if (_closeButton)
                _closeButton.onClick.RemoveListener(OnClickClose);
        }

        internal void Render(ShipNavigationData data)
        {
            _terminalName.text = data.TerminalName ?? string.Empty;
            _status.text = data.Status ?? string.Empty;
            _earthButton.interactable = data.CanSelectEarth;
            _corvisButton.interactable = data.CanSelectCorvis;
            _earthAvailability.text = data.CanSelectEarth ? "AVAILABLE" : "UNAVAILABLE";
            _corvisAvailability.text = data.CanSelectCorvis ? "AVAILABLE" : "UNAVAILABLE";
        }

        internal void ClearSelection()
        {
            var eventSystem = EventSystem.current;
            if (!eventSystem || eventSystem.alreadySelecting)
                return;

            var selected = eventSystem.currentSelectedGameObject;
            if (selected && selected.transform.IsChildOf(transform))
                eventSystem.SetSelectedGameObject(null);
        }

        private void OnClickEarth()
        {
            if (_earthButton.IsInteractable())
                DestinationClicked?.Invoke(NavigationDestination.Earth);
        }

        private void OnClickCorvis()
        {
            if (_corvisButton.IsInteractable())
                DestinationClicked?.Invoke(NavigationDestination.Corvis);
        }

        private void OnClickClose() => CloseClicked?.Invoke();
    }
}
