using DG.Tweening;
using KoiAI.Utilities;
using KoiAI.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace KoiAI.UI
{
    public enum PopUpState
    {
        Open, //열기
        Close, //닫기
    }

    public enum PopUpRenderType
    {
        Canvas,
        UIDocument,
    }

    public class PopUpManager : MonoBehaviour
    {
        private Stack<PopUpWindow> _popUpWindowStack;
        private readonly Dictionary<CanvasGroup, Tween> _fadeTweens = new();
        private readonly HashSet<PopUpWindow_Canvas> _fadingOutPopUps = new();
        private Func<bool> _cancelInputHandler;
        private bool _isCancelInputConnected;
        private bool _isClosingAllPopUps;

        public static PopUpManager Instance { get; private set; }
        public static bool CanRestoreGameplayInput =>
            !GameOverWindow.IsGameOverFlowActive &&
            !AsyncSceneChanger.IsTransitionInProgress &&
            (Instance == null || Instance.OpenPopUpCount == 0);
        public PopUpWindow TopPopUpWindow
        {
            get
            {
                PruneDestroyedPopUps();
                return _popUpWindowStack != null && _popUpWindowStack.Count > 0 ? _popUpWindowStack.Peek() : null;
            }
        }
        public int OpenPopUpCount
        {
            get
            {
                PruneDestroyedPopUps();
                return _popUpWindowStack?.Count ?? 0;
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _popUpWindowStack = new();
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            ConnectPopUpStateInput();
        }

        private void ConnectPopUpStateInput()
        {
            if (_isCancelInputConnected || InputService.PlayerIA == null)
            {
                return;
            }

            InputService.PlayerIA.Global.Cancel.performed += OnCancelInputPerformed;
            _isCancelInputConnected = true;
        }

        private void OnCancelInputPerformed(UnityEngine.InputSystem.InputAction.CallbackContext context)
        {
            if (_cancelInputHandler != null && _cancelInputHandler())
            {
                return;
            }

            ChangeCurrentPopUpState(PopUpState.Close);
        }

        public void SetCancelInputHandler(Func<bool> cancelInputHandler)
        {
            _cancelInputHandler = cancelInputHandler;
        }

        public void ClearCancelInputHandler(Func<bool> cancelInputHandler)
        {
            if (_cancelInputHandler == cancelInputHandler)
            {
                _cancelInputHandler = null;
            }
        }

        private void ChangeCurrentPopUpState(PopUpState popUpStateToChange)
        {
            PruneDestroyedPopUps();
            if (_popUpWindowStack == null || _popUpWindowStack.Count <= 0)
            {
                return;
            }
            PopUpWindow popUpWindow = _popUpWindowStack.Peek();
            ChangePopUpState(popUpStateToChange, popUpWindow);
        }

        private void PruneDestroyedPopUps()
        {
            if (_popUpWindowStack == null || _popUpWindowStack.Count == 0)
            {
                return;
            }

            while (_popUpWindowStack.Count > 0 && !_popUpWindowStack.Peek())
            {
                _popUpWindowStack.Pop();
            }
        }

        public void RemovePopUpFromStack(PopUpWindow popUpWindow)
        {
            if (popUpWindow == null)
            {
                return;
            }

            if (popUpWindow is PopUpWindow_Canvas canvasWindow)
            {
                _fadingOutPopUps.Remove(canvasWindow);
            }

            if (_popUpWindowStack == null || _popUpWindowStack.Count == 0)
            {
                return;
            }

            PopUpWindow[] remaining = _popUpWindowStack
                .Where(window => window && window != popUpWindow)
                .Reverse()
                .ToArray();
            _popUpWindowStack = new Stack<PopUpWindow>(remaining);
        }

        public void CloseAllPopUps()
        {
            PruneDestroyedPopUps();

            bool hasOpenWindows = _popUpWindowStack != null && _popUpWindowStack.Count > 0;
            bool hasFadingOutWindows = _fadingOutPopUps.Count > 0;
            if (!hasOpenWindows && !hasFadingOutWindows)
            {
                return;
            }

            bool previousClosingFlag = _isClosingAllPopUps;
            _isClosingAllPopUps = true;
            try
            {
                if (hasOpenWindows)
                {
                    PopUpWindow[] openWindows = _popUpWindowStack.ToArray();
                    _popUpWindowStack.Clear();

                    for (int i = 0; i < openWindows.Length; i++)
                    {
                        PopUpWindow window = openWindows[i];
                        if (!window)
                        {
                            continue;
                        }

                        ClosePopUpImmediate(window);
                    }
                }

                if (_fadingOutPopUps.Count > 0)
                {
                    PopUpWindow_Canvas[] fadingOutWindows = _fadingOutPopUps.ToArray();
                    _fadingOutPopUps.Clear();

                    for (int i = 0; i < fadingOutWindows.Length; i++)
                    {
                        FinalizeFadingOutPopUpImmediate(fadingOutWindows[i]);
                    }
                }
            }
            finally
            {
                _isClosingAllPopUps = previousClosingFlag;
            }
        }

        private void FinalizeFadingOutPopUpImmediate(PopUpWindow_Canvas canvasWindow)
        {
            if (!canvasWindow)
            {
                return;
            }

            if (canvasWindow.TryGetFadeSettings(out CanvasGroup canvasGroup, out _) && canvasGroup)
            {
                if (_fadeTweens.Remove(canvasGroup, out Tween previousTween))
                {
                    previousTween.Kill();
                }

                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
                canvasGroup.gameObject.SetActive(false);
            }

            PopUpWindowContainer<Transform, GameObject> canvasContainer = canvasWindow.GetPopUpWindowContainer();
            if (canvasContainer != null && canvasContainer.Window)
            {
                canvasContainer.Window.SetActive(false);
            }

            if (canvasContainer != null && canvasContainer.CurrentPopUpState == PopUpState.Close)
            {
                CallOnCompleted(canvasWindow);
            }
        }

        private void ClosePopUpImmediate(PopUpWindow popUpWindow)
        {
            if (!popUpWindow)
            {
                return;
            }

            if (popUpWindow is PopUpWindow_Canvas fadingCanvasWindow)
            {
                _fadingOutPopUps.Remove(fadingCanvasWindow);
            }

            IPopUpWindowContainer windowContainer = popUpWindow.GetIPopUpWindowContainer();
            if (windowContainer == null || windowContainer.CurrentPopUpState == PopUpState.Close)
            {
                return;
            }

            windowContainer.SetCurrentPopUpState(PopUpState.Close);
            popUpWindow.OnBeginClose();

            if (popUpWindow is PopUpWindow_Canvas canvasWindow)
            {
                if (canvasWindow.TryGetFadeSettings(out CanvasGroup canvasGroup, out _) && canvasGroup)
                {
                    if (_fadeTweens.Remove(canvasGroup, out Tween previousTween))
                    {
                        previousTween.Kill();
                    }

                    canvasGroup.alpha = 0f;
                    canvasGroup.interactable = false;
                    canvasGroup.blocksRaycasts = false;
                    canvasGroup.gameObject.SetActive(false);
                }

                PopUpWindowContainer<Transform, GameObject> canvasContainer = canvasWindow.GetPopUpWindowContainer();
                if (canvasContainer != null && canvasContainer.Window)
                {
                    canvasContainer.Window.SetActive(false);
                }
            }
            else if (popUpWindow is PopUpWindow_UID uidWindow)
            {
                PopUpWindowContainer<UIDocument, string> uidContainer = uidWindow.GetPopUpWindowContainer();
                if (uidContainer != null && uidContainer.Parent && uidContainer.Parent.rootVisualElement != null)
                {
                    VisualElement element = uidContainer.Parent.rootVisualElement.Q<VisualElement>(uidContainer.Window);
                    if (element != null)
                    {
                        element.visible = false;
                    }
                }
            }

            CallOnCompleted(popUpWindow);
        }

        public void ChangePopUpState(PopUpState popUpStateToChange, PopUpWindow popUpWindow)
        {
            if(!popUpWindow)
            {
                return;
            }

            if (popUpStateToChange == PopUpState.Open &&
                GameOverWindow.IsGameOverFlowActive &&
                popUpWindow is not GameOverWindow)
            {
                return;
            }

            if (_isClosingAllPopUps && popUpStateToChange == PopUpState.Close)
            {
                ClosePopUpImmediate(popUpWindow);
                return;
            }

            if (popUpWindow is PopUpWindow_Canvas canvasWindow &&
                canvasWindow.TryGetFadeSettings(out CanvasGroup canvasGroup, out CanvasGroupFadeSettings settings))
            {
                ChangePopUpStateWithFade(popUpStateToChange, canvasWindow, canvasGroup, settings);
                return;
            }

            IPopUpWindowContainer windowContainer =  popUpWindow.GetIPopUpWindowContainer();
            if (windowContainer.CurrentPopUpState == popUpStateToChange) 
            {
                return;
            }
            
            windowContainer.SetCurrentPopUpState(popUpStateToChange);
            if (popUpStateToChange == PopUpState.Open)
                popUpWindow.OnBeginOpen();
            else
                popUpWindow.OnBeginClose();
            switch (windowContainer.PopUpRenderType)
            {
                case PopUpRenderType.Canvas:
                    ChangePopUpState_Canvas(popUpStateToChange, (PopUpWindow_Canvas)popUpWindow);
                    break;
                case PopUpRenderType.UIDocument:
                    ChangePopUpState_UID(popUpStateToChange, (PopUpWindow_UID)popUpWindow);
                    break;
            }
        }

        private void ChangePopUpState_UID(PopUpState popUpStateToChange, PopUpWindow_UID popUpWindow)
        {
            if(popUpWindow == null)
            {
                return;
            }

            PopUpWindowContainer<UIDocument, string> windowContainer =  popUpWindow.GetPopUpWindowContainer();
            VisualElement window = windowContainer.Parent.rootVisualElement.Q<VisualElement>(windowContainer.Window);
            if (window != null)
            {
                bool visible = popUpStateToChange == PopUpState.Open;
                window.visible = visible;
            }
            RefreshPopUpStack(popUpWindow);
            CallOnCompleted(popUpWindow);
        }

        private void ChangePopUpState_Canvas(PopUpState popUpStateToChange, PopUpWindow_Canvas popUpWindow)
        {
            if (popUpWindow == null)
            {
                return;
            }

            PopUpWindowContainer<Transform, GameObject> windowContainer = popUpWindow.GetPopUpWindowContainer();
            bool active = popUpStateToChange == PopUpState.Open;

            if (windowContainer.Parent == windowContainer.Window.transform.parent)
            {
                windowContainer.Window.SetActive(active);
            }
            else
            {
                GameObject newWindow = Instantiate(windowContainer.Window, windowContainer.Parent);
                newWindow.SetActive(active);
            }
            RefreshPopUpStack(popUpWindow);
            CallOnCompleted(popUpWindow);
        }

        private void CallOnCompleted(PopUpWindow popUpWindow)
        {
            IPopUpWindowContainer windowContainer = popUpWindow.GetIPopUpWindowContainer();
            switch (windowContainer.CurrentPopUpState)
            {
                case PopUpState.Open:
                    popUpWindow.OnCompleteOpen();
                    break;
                case PopUpState.Close:
                    popUpWindow.OnCompleteClose();
                    break;
            }
        }


        private void RefreshPopUpStack(PopUpWindow popUpWindow)
        {
            PopUpWindow[] remaining = _popUpWindowStack.Where(window => window && window != popUpWindow).Reverse().ToArray();
            _popUpWindowStack = new Stack<PopUpWindow>(remaining);
            if (popUpWindow.GetIPopUpWindowContainer().CurrentPopUpState == PopUpState.Open)
            {
                _popUpWindowStack.Push(popUpWindow);
            }
        }

        public void ChangePopUpStateWithFade(PopUpState state, PopUpWindow_Canvas popUpWindow, CanvasGroup canvasGroup, CanvasGroupFadeSettings settings)
        {
            if (!popUpWindow || !canvasGroup)
            {
                return;
            }

            if (state == PopUpState.Open &&
                GameOverWindow.IsGameOverFlowActive &&
                popUpWindow is not GameOverWindow)
            {
                return;
            }

            PopUpWindowContainer<Transform, GameObject> container = popUpWindow.GetPopUpWindowContainer();
            if (container.CurrentPopUpState == state)
            {
                return;
            }

            container.SetCurrentPopUpState(state);
            RefreshPopUpStack(popUpWindow);
            bool opening = state == PopUpState.Open;
            if (opening)
            {
                _fadingOutPopUps.Remove(popUpWindow);
                container.Window.SetActive(true);
                popUpWindow.OnBeginOpen();
            }
            else
            {
                _fadingOutPopUps.Add(popUpWindow);
                popUpWindow.OnBeginClose();
            }

            ChangeCanvasGroupState(state, canvasGroup, settings, () =>
            {
                _fadingOutPopUps.Remove(popUpWindow);
                if (!popUpWindow || container.CurrentPopUpState != state)
                {
                    return;
                }
                if (!opening)
                {
                    container.Window.SetActive(false);
                }
                CallOnCompleted(popUpWindow);
            });
        }

        public void ChangeCanvasGroupState(PopUpState state, CanvasGroup canvasGroup, CanvasGroupFadeSettings settings, Action onCompleted = null)
        {
            if (!canvasGroup)
            {
                return;
            }

            if (_fadeTweens.Remove(canvasGroup, out Tween previousTween))
            {
                previousTween.Kill();
            }

            bool opening = state == PopUpState.Open;
            canvasGroup.interactable = opening;
            canvasGroup.blocksRaycasts = opening;
            if (opening)
            {
                canvasGroup.gameObject.SetActive(true);
            }

            _fadeTweens[canvasGroup] = canvasGroup.DOFade(opening ? 1f : 0f, settings.Duration)
                .SetEase(settings.Ease)
                .SetUpdate(settings.UseUnscaledTime)
                .SetLink(canvasGroup.gameObject, LinkBehaviour.KillOnDestroy)
                .OnComplete(() =>
                {
                    _fadeTweens.Remove(canvasGroup);
                    if (!canvasGroup)
                    {
                        return;
                    }
                    if (!opening)
                    {
                        canvasGroup.gameObject.SetActive(false);
                    }
                    onCompleted?.Invoke();
                });
        }

        private void OnDestroy()
        {
            if (_isCancelInputConnected && InputService.PlayerIA != null)
            {
                InputService.PlayerIA.Global.Cancel.performed -= OnCancelInputPerformed;
                _isCancelInputConnected = false;
            }

            foreach (Tween tween in _fadeTweens.Values)
            {
                tween.Kill();
            }
            _fadeTweens.Clear();
            _fadingOutPopUps.Clear();
            _isClosingAllPopUps = false;

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public T FindPopUpWindow<T>(PopUpWindow[] popUpWindows) where T : PopUpWindow
        {
            for (int i = 0; i < popUpWindows.Length; i++)
            {
                Type typeToCompare = popUpWindows[i].GetType();
                if (typeToCompare == typeof(T))
                {
                    return (T)popUpWindows[i];
                }
            }
            return null;
        }
    }
}
