using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Animate the artwork inside the button so a held touch keeps its original target.
    public sealed class MatchHudButton : Button
    {
        RectTransform face;
        Vector2 rest;
        float depth;
        float targetDepth;

        internal void BindFace(RectTransform surface)
        {
            face = surface;
            rest = surface.anchoredPosition;
            targetGraphic = surface.GetComponent<Image>();
            var tint = colors;
            tint.highlightedColor = Color.white;
            tint.selectedColor = Color.white;
            tint.pressedColor = new Color(.88f, .90f, .93f);
            colors = tint;
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            targetDepth = state == SelectionState.Pressed ? 1f : 0f;
            if (instant && face != null) ApplyDepth(targetDepth);
        }

        void LateUpdate()
        {
            if (face == null || depth == targetDepth) return;
            ApplyDepth(Mathf.MoveTowards(depth, targetDepth, Time.unscaledDeltaTime * 14f));
        }

        void ApplyDepth(float value)
        {
            depth = value;
            face.anchoredPosition = rest + Vector2.down * (2.5f * depth);
            face.localScale = new Vector3(1f - .035f * depth, 1f - .07f * depth, 1f);
        }
    }

    public sealed partial class LocalGameUI
    {
        RectTransform HudPlate(Transform parent, string name, Rect bounds, Color tint, float cornerRadius = 12f)
        {
            var rect = Panel(parent, name, bounds, tint, false);
            var image = rect.GetComponent<Image>();
            image.sprite = FactionCardContour.RoundedSprite();
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 12f / cornerRadius;
            return rect;
        }

        MatchHudButton MatchButton(Transform parent, string name, Rect bounds, Rect artwork,
            Color tint, Color shadow, UnityEngine.Events.UnityAction action, out RectTransform face)
        {
            var hit = HitArea(parent, name, bounds);
            var button = hit.gameObject.AddComponent<MatchHudButton>();
            var foot = artwork;
            foot.y += 3f;
            HudPlate(hit, "Lower edge", foot, shadow);
            face = HudPlate(hit, "Button face", artwork, tint);
            face.pivot = Vector2.one * .5f;
            face.anchoredPosition = new Vector2(artwork.center.x, -artwork.center.y);
            button.BindFace(face);
            button.onClick.AddListener(action);
            return button;
        }
    }
}
