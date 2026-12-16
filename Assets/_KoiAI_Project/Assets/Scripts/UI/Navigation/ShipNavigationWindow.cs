using System;
using KoiAI.Utilities;
using UnityEngine;

namespace KoiAI.UI
{
    public sealed class ShipNavigationWindow : PopUpWindow_Canvas
    {
        [SerializeField] private ShipNavigationView _view;
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private CanvasGroupFadeSettings _fadeSettings = new(0.2f, useUnscaledTime: true);

        private bool _hasOpenSession;
        private bool _isFinishingSession;
        private bool _isDestroying;

        public event Action<NavigationDestination> DestinationRequested;
        public event Action Closed;

        private void OnEnable()
        {
            if (_view)
            {
                _view.DestinationClicked += OnClickDestination;
                _view.CloseClicked += Close;
            }
        }

        private void OnDisable()
        {
            if (_view)
            {
                _view.DestinationClicked -= OnClickDestination;
                _view.CloseClicked -= Close;
            }

            EndInterruptedSession();
        }

        private void OnDestroy()
        {
            _isDestroying = true;
            EndInterruptedSession();

            var manager = PopUpManager.Instance;
            if (manager)
                manager.RemovePopUpFromStack(this);
        }

        public void Bind(ShipNavigationData data)
        {
            if (!_hasOpenSession || GetPopUpWindowContainer()?.CurrentPopUpState != PopUpState.Open)
                return;

            if (!_view || !_view.HasReferences)
            {
                Debug.LogError("Ship navigation view is missing or incomplete.", this);
                return;
            }

            _view.Render(data);
        }

        // The owning computer manages cursor and input and restores them on Closed
        // only when pause, another popup, or a scene transition has not taken ownership.
        public bool Open(ShipNavigationData data)
        {
            if (_hasOpenSession || _isFinishingSession || _isDestroying)
                return false;

            var manager = PopUpManager.Instance;
            var container = GetPopUpWindowContainer();
            if (!isActiveAndEnabled || !manager || !_view || !_view.HasReferences ||
                !_canvasGroup || container?.Window != _canvasGroup.gameObject)
            {
                Debug.LogError("Ship navigation requires its wired prefab and an active PopUpManager.", this);
                return false;
            }

            if (container.CurrentPopUpState != PopUpState.Close)
                return false;

            _view.ClearSelection();
            _view.Render(data);
            _hasOpenSession = true;
            manager.ChangePopUpState(PopUpState.Open, this);
            if (container.CurrentPopUpState == PopUpState.Open)
                return true;

            if (_hasOpenSession)
            {
                _hasOpenSession = false;
                _view.Render(default);
            }
            return false;
        }

        public void Close()
        {
            var container = GetPopUpWindowContainer();
            if (container?.CurrentPopUpState != PopUpState.Open)
                return;

            var manager = PopUpManager.Instance;
            if (manager)
            {
                manager.ChangePopUpState(PopUpState.Close, this);
                return;
            }

            // During scene teardown the manager can be destroyed before the window.
            container.SetCurrentPopUpState(PopUpState.Close);
            if (_canvasGroup)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
            }
            FinishSession();
        }

        public override bool TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings)
        {
            canvasGroup = _canvasGroup;
            settings = new CanvasGroupFadeSettings(_fadeSettings.Duration, _fadeSettings.Ease, true);
            return canvasGroup != null;
        }

        public override void OnBeginClose()
        {
            if (_view)
                _view.ClearSelection();
        }

        public override void OnCompleteClose() => FinishSession();

        private void EndInterruptedSession()
        {
            if (!_hasOpenSession)
                return;

            Close();
            FinishSession();
        }

        private void FinishSession()
        {
            if (!_hasOpenSession)
                return;

            _hasOpenSession = false;
            _isFinishingSession = true;
            try
            {
                if (_view && _view.HasReferences)
                {
                    _view.ClearSelection();
                    _view.Render(default);
                }
                Closed?.Invoke();
            }
            finally
            {
                _isFinishingSession = false;
            }
        }

        private void OnClickDestination(NavigationDestination destination)
        {
            if (_hasOpenSession && GetPopUpWindowContainer()?.CurrentPopUpState == PopUpState.Open)
                DestinationRequested?.Invoke(destination);
        }
    }
}
