using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public enum TutorialGloveGesture { Point, Tap, DoubleTap, Drag }

    /// <summary>Decorative gesture over live UI targets. Never dispatches input or completes an action.</summary>
    public sealed class TutorialGlove : MonoBehaviour
    {
        const float FirstPress = .27f, TapDuration = .10f, DoubleInterval = .22f;
        const float Lift = FirstPress + .15f, Travel = .68f, Drop = Lift + Travel + .10f;
        const float HandSize = 100f, Hover = 9f;
        // Contact on each untrimmed sprite, measured from the lower left.
        static readonly Vector2 PointTip = new Vector2(.057815f, .897528f);
        static readonly Vector2 PressTip = new Vector2(.068182f, .853668f);
        static readonly Vector2[] Wrist =
        {
            new Vector2(1,-1), new Vector2(1,1), new Vector2(-1,1), new Vector2(-1,-1)
        };

        readonly Vector3[] corners = new Vector3[4];
        LocalGameUI owner;
        RectTransform root, target, destination, instructions;
        CanvasGroup group;
        Image hand;
        TutorialContactRing ring;
        Sprite point, press;
        TutorialGloveGesture gesture;
        float elapsed;
        bool hasTarget;

        public static TutorialGlove Create(RectTransform parent)
        {
            var go = new GameObject("Tutorial glove", typeof(RectTransform), typeof(CanvasGroup));
            var layer = (RectTransform)go.transform;
            layer.SetParent(parent, false);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            layer.offsetMin = layer.offsetMax = Vector2.zero;
            var guide = go.AddComponent<TutorialGlove>();
            guide.root = layer;
            guide.owner = parent.GetComponentInParent<LocalGameUI>();
            guide.group = go.GetComponent<CanvasGroup>();
            guide.group.alpha = 0;
            guide.group.interactable = guide.group.blocksRaycasts = false;
            guide.ring = guide.Decoration<TutorialContactRing>("Tutorial contact", 40);
            guide.hand = guide.Decoration<Image>("Tutorial hand", HandSize);
            guide.point = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/tutorial-point");
            guide.press = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/tutorial-press");
            return guide;
        }

        T Decoration<T>(string label, float size) where T : Graphic
        {
            var child = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer));
            child.transform.SetParent(root, false);
            var graphic = child.AddComponent<T>();
            graphic.rectTransform.sizeDelta = Vector2.one * size;
            graphic.raycastTarget = false;
            return graphic;
        }

        public void Show(RectTransform focus, TutorialGloveGesture action, RectTransform end = null,
            RectTransform caption = null)
        {
            instructions = caption;
            if (target == focus && gesture == action && destination == end) return;
            hasTarget = true;
            target = focus;
            gesture = action;
            destination = end;
            elapsed = 0;
            root.SetAsLastSibling();
            Present();
        }

        public void Dismiss()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void LateUpdate() => Advance(Time.unscaledDeltaTime);

        public void Advance(float seconds)
        {
            // Setup can span frames. Stay invisible until the first binding,
            // but retire a previously bound target that has since disappeared.
            if (!hasTarget) return;
            elapsed += Mathf.Max(0, seconds);
            Present();
        }

        bool Available(RectTransform item) => item != null && item.gameObject.activeInHierarchy &&
            item.IsChildOf(root.parent);

        void Present()
        {
            bool drag = gesture == TutorialGloveGesture.Drag;
            if (!Available(target) || drag && !Available(destination))
            {
                Dismiss();
                return;
            }
            if (owner != null && owner.TutorialGloveCovered(target))
            {
                group.alpha = 0;
                elapsed = 0;
                return;
            }

            Rect safe = owner != null ? owner.TutorialGloveBounds : root.rect;
            Rect source = LocalBounds(target);
            Rect avoid = instructions != null && instructions.gameObject.activeInHierarchy
                ? LocalBounds(instructions) : default;
            Vector2 end = drag ? LocalBounds(destination).center : source.center;
            int turn = ChooseWrist(source, end, safe, avoid, drag, out Vector2 start, out float scale);
            Vector2 wrist = Wrist[turn];
            bool twice = gesture == TutorialGloveGesture.DoubleTap;
            bool pointing = gesture == TutorialGloveGesture.Point;
            float period = drag ? Drop + .48f : twice ? 1.5f : 1.3f;
            float time = elapsed % period;
            float contact = time - FirstPress;
            if (twice && contact >= DoubleInterval) contact -= DoubleInterval;
            float release = drag ? time - Drop : contact - TapDuration;
            bool down = !pointing && contact >= 0 && release < 0;
            float pressure = pointing ? 0 : Mathf.SmoothStep(0, 1, (contact + .07f) / .07f) *
                (1 - Mathf.SmoothStep(0, 1, release / .10f));
            float move = drag ? Mathf.SmoothStep(0, 1, (time - Lift) / Travel) : 0;
            Vector2 tip = Vector2.Lerp(start, end, move);
            // Lift a card up beside its directions before crossing towards the board.
            if (drag && avoid.width > 0 && start.y >= avoid.yMin && start.y <= avoid.yMax &&
                (start.x < avoid.xMin || start.x > avoid.xMax) && end.y > avoid.yMax)
                tip += Vector2.Scale(end - start, new Vector2(-1, 1)) * (move * (1 - move));
            float bob = .72f + .28f * Mathf.Cos(2 * Mathf.PI * time / period);
            float hover = Hover * bob * (1 - pressure);
            // The hand lifts and fades at the drop, never demonstrating a return drag.
            group.alpha = drag ? Mathf.SmoothStep(0, 1, time / .12f) *
                (1 - Mathf.SmoothStep(0, 1, (release - .10f) / .17f)) : 1;

            Sprite pose = down && press != null ? press : point;
            hand.enabled = pose != null;
            if (hand.sprite != pose)
            {
                hand.sprite = pose;
                hand.rectTransform.pivot = pose == press ? PressTip : PointTip;
            }
            hand.rectTransform.localRotation = Quaternion.Euler(0, 0, turn * 90);
            hand.rectTransform.localScale = Vector3.one * (scale * (1 - pressure * .08f));
            hand.rectTransform.anchoredPosition = tip + wrist * (scale * hover);

            bool landing = drag && contact >= .28f;
            float wave = pointing ? time / period : (landing ? release : contact) / .28f;
            ring.rectTransform.anchoredPosition = landing ? end : start;
            ring.rectTransform.localScale = Vector3.one * Mathf.SmoothStep(.48f, 1.15f, wave);
            float alpha = (1 - Mathf.Clamp01(wave)) * (pointing ? .65f : 1);
            if (wave < 0) alpha = landing ? Mathf.SmoothStep(0, 1, move) : 0;
            ring.canvasRenderer.SetAlpha(alpha);
        }

        Rect LocalBounds(RectTransform item)
        {
            item.GetWorldCorners(corners);
            Vector2 min = root.InverseTransformPoint(corners[0]), max = min;
            for (int i = 1; i < 4; i++)
            {
                Vector2 corner = root.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        // Pick one orientation for the entire drag, keeping the fingertip on the live
        // endpoints. Wide action buttons leave their central lettering exposed.
        static int ChooseWrist(Rect source, Vector2 end, Rect safe, Rect avoid, bool drag,
            out Vector2 start, out float scale)
        {
            start = source.center;
            int best = 0;
            float bestRoom = float.NegativeInfinity;
            float inset = !drag && source.width > source.height * 1.6f ? source.width * .33f : 0;
            // Prefer pointing from above taller cards to leave the price below them visible.
            int first = source.height > source.width && source.height > 80 ? 1 : 0;
            for (int n = 0; n < Wrist.Length; n++)
            {
                int i = (first + n) % Wrist.Length;
                Vector2 candidate = source.center + Vector2.right * (Wrist[i].x * inset);
                float room = Reach(candidate, Wrist[i], safe, avoid);
                if (drag) room = Mathf.Min(room, Reach(end, Wrist[i], safe, avoid));
                if (room <= bestRoom) continue;
                bestRoom = room;
                best = i;
                start = candidate;
                if (room >= HandSize + Hover) break;
            }
            scale = Mathf.Clamp(bestRoom / (HandSize + Hover), .62f, 1);
            return best;
        }

        static float Reach(Vector2 tip, Vector2 wrist, Rect safe, Rect avoid)
        {
            Vector2 edge = safe.size * .5f + Vector2.Scale(safe.center - tip, wrist);
            float room = Mathf.Min(edge.x, edge.y);
            if (avoid.width <= 0 || avoid.height <= 0) return room;
            Vector2 text = Vector2.Scale(avoid.center - tip, wrist);
            Vector2 half = avoid.size * .5f;
            if (text.x + half.x < -6 || text.y + half.y < -6) return room;
            return Mathf.Min(room, Mathf.Max(text.x - half.x, text.y - half.y) - 4);
        }
    }

    // Built once at its native radius. Only alpha and transform change as the wave expands.
    sealed class TutorialContactRing : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            const int steps = 40;
            Color32 edge = new Color32(26, 42, 87, 190), light = new Color32(255, 222, 108, 255);
            for (int i = 0; i < steps; i++)
            {
                float angle = i * (2 * Mathf.PI / steps);
                Vector2 radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(radial * 20, edge, Vector2.zero);
                mesh.AddVert(radial * 19, light, Vector2.zero);
                mesh.AddVert(radial * 17, light, Vector2.zero);
                mesh.AddVert(radial * 16, edge, Vector2.zero);
                int a = i * 4, b = ((i + 1) % steps) * 4;
                for (int j = 0; j < 3; j++, a++, b++)
                {
                    mesh.AddTriangle(a, a + 1, b);
                    mesh.AddTriangle(b, a + 1, b + 1);
                }
            }
        }
    }
}
