using UnityEngine;
using UnityEngine.InputSystem;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        TutorialGlove tutorialGlove;

        void ShowTutorialGlove(RectTransform target, TutorialGloveGesture gesture = TutorialGloveGesture.Tap,
            RectTransform destination = null, RectTransform instructions = null)
        {
            if (CanvasRoot == null || target == null || !target.gameObject.activeInHierarchy ||
                gesture == TutorialGloveGesture.Drag && (destination == null || !destination.gameObject.activeInHierarchy))
            {
                HideTutorialGlove();
                return;
            }

            if (tutorialGlove == null || !tutorialGlove.gameObject.activeSelf)
                tutorialGlove = TutorialGlove.Create(CanvasRoot);
            tutorialGlove.Show(target, gesture, destination, instructions);
        }

        void HideTutorialGlove()
        {
            if (tutorialGlove != null) tutorialGlove.Dismiss();
            tutorialGlove = null;
        }

        // A sheet can guide its own controls. Never point through it at the board.
        internal bool TutorialGloveCovered(RectTransform target) =>
            !isActiveAndEnabled || PlayUpdateBlocksActions || MapTransitionActive ||
            LoadingArtworkScreen.IsBlocking || MatchEntryLoadingScreen.IsBlocking ||
            modal != null && !target.IsChildOf(modal) || BoardPointerActive || dragGhost != null ||
            briefContents != null && target.IsChildOf(briefContents) && (!BriefReady || bankExpanded) ||
            Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed ||
            Mouse.current != null && Mouse.current.leftButton.isPressed;

        internal Rect TutorialGloveBounds
        {
            get
            {
                // The real tray may extend below the 540 by 960 board on tall devices.
                var safe = BattleSafePageRect();
                return new Rect(CanvasRoot.rect.xMin + safe.xMin, CanvasRoot.rect.yMax - safe.yMax,
                    safe.width, safe.height);
            }
        }
    }
}
