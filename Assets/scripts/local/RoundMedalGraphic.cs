using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Native vector geometry, with the same soft silhouette as the existing
    // lobby controls. No bitmap atlas, glow, animation clock or game-state writes.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RoundMedalGraphic : MaskableGraphic
    {
        public int RoundNumber { get; private set; }
        public bool WonMatch { get; private set; }
        public bool Won => RoundNumber > 0;
        Text numberLabel;

        static readonly Color Ink = new Color32(65, 47, 29, 255);
        static readonly Vector2[] LeftRibbon = { new Vector2(4, 36), new Vector2(11, 36), new Vector2(19, 25), new Vector2(12, 25) };
        static readonly Vector2[] RightRibbon = { new Vector2(19, 36), new Vector2(26, 36), new Vector2(18, 25), new Vector2(11, 25) };
        static readonly Vector2[] RibbonStripe = { new Vector2(21, 36), new Vector2(23, 36), new Vector2(15, 25), new Vector2(13, 25) };
        static readonly Color32[] Materials = {
            new Color32(187, 124, 74, 255), new Color32(164, 183, 199, 255),
            new Color32(224, 170, 57, 255), new Color32(150, 94, 182, 255),
            new Color32(55, 120, 185, 255)
        };
        static readonly Vector2[] Cup = { new Vector2(5, 29), new Vector2(25, 29), new Vector2(23, 21), new Vector2(20, 17), new Vector2(15, 15), new Vector2(10, 17), new Vector2(7, 21) };

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public void Configure(Font numeralFont)
        {
            if (numberLabel == null)
            {
                var child = new GameObject("Round number", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                child.transform.SetParent(transform, false);
                numberLabel = child.GetComponent<Text>();
                var rect = numberLabel.rectTransform;
                rect.anchorMin = new Vector2(4f / 30, 3.5f / 38);
                rect.anchorMax = new Vector2(26f / 30, 28.5f / 38);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                numberLabel.alignment = TextAnchor.MiddleCenter;
                numberLabel.fontStyle = FontStyle.Normal; // Lato-Bold is already bold.
                numberLabel.color = Ink;
                numberLabel.raycastTarget = false;
                numberLabel.supportRichText = false;
                numberLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
                numberLabel.verticalOverflow = VerticalWrapMode.Truncate;
                numberLabel.resizeTextForBestFit = true;
                numberLabel.resizeTextMinSize = 8;
                numberLabel.resizeTextMaxSize = 20;
                numberLabel.fontSize = 20;
            }
            numberLabel.font = numeralFont;
            RefreshNumber();
        }

        // roundNumber == 0 is an unearned, deliberately subdued slot.
        // A decisive win becomes a trophy in ANY round, not only round five.
        public void SetMedal(int roundNumber, bool wonMatch)
        {
            roundNumber = Mathf.Max(0, roundNumber);
            wonMatch &= roundNumber > 0;
            if (RoundNumber == roundNumber && WonMatch == wonMatch) return;
            RoundNumber = roundNumber; WonMatch = wonMatch;
            RefreshNumber();
            SetVerticesDirty();
        }

        void RefreshNumber()
        {
            if (numberLabel == null) return;
            bool numbered = Won && !WonMatch;
            numberLabel.gameObject.SetActive(numbered);
            numberLabel.text = numbered ? RoundNumber.ToString(CultureInfo.InvariantCulture) : "";
            numberLabel.color = RoundNumber == 4 ? new Color32(54, 29, 70, 255) :
                RoundNumber >= 5 ? new Color32(19, 44, 74, 255) : Ink;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = GetPixelAdjustedRect();
            float scale = Mathf.Min(bounds.width / 30, bounds.height / 38);
            if (scale <= 0) return;
            Vector2 origin = bounds.center - new Vector2(15, 19) * scale;
            if (!Won)
            {
                // A single low-contrast impression avoids competing with won medals.
                Round(mesh, origin, scale, new Rect(4, 5, 22, 22), 11,
                    new Color32(20, 29, 37, 150), new Color32(33, 43, 52, 170));
                return;
            }
            if (WonMatch) DrawTrophy(mesh, origin, scale);
            else DrawMedal(mesh, origin, scale);
        }

        void DrawMedal(VertexHelper mesh, Vector2 origin, float scale)
        {
            Color metal = Materials[Mathf.Clamp(RoundNumber - 1, 0, Materials.Length - 1)];
            Color shade = Color.Lerp(metal, new Color32(22, 29, 38, 255), .67f);
            Color lit = Color.Lerp(metal, new Color32(255, 248, 226, 255), .66f);
            Polygon(mesh, origin, scale, LeftRibbon, new Color32(29, 76, 139, 255));
            Polygon(mesh, origin, scale, RightRibbon, new Color32(40, 113, 183, 255));
            Polygon(mesh, origin, scale, RibbonStripe, new Color32(100, 182, 217, 255));
            Round(mesh, origin, scale, new Rect(11, 24, 8, 6), 3, shade, lit);
            // A dark foot, lit raised rim and reverse-lit inner bevel read as a
            // small metal object instead of a flat badge. No sparkle or bloom.
            Round(mesh, origin, scale, new Rect(1, 1, 28, 28), 14, shade, shade);
            Round(mesh, origin, scale, new Rect(2, 3, 26, 26), 13, metal, lit);
            Round(mesh, origin, scale, new Rect(3.7f, 4.7f, 22.6f, 22.6f), 11.3f, lit, shade);
            Round(mesh, origin, scale, new Rect(5.2f, 6.2f, 19.6f, 19.6f), 9.8f,
                Color.Lerp(metal, lit, .18f), Color.Lerp(metal, lit, .60f));
        }

        void DrawTrophy(VertexHelper mesh, Vector2 origin, float scale)
        {
            Color bronze = new Color32(153, 103, 35, 255), gold = new Color32(237, 187, 73, 255);
            // Dark openings in the two handles keep the cup unmistakable at 30 UI units.
            Round(mesh, origin, scale, new Rect(1, 18, 10, 12), 5, Ink, bronze);
            Round(mesh, origin, scale, new Rect(19, 18, 10, 12), 5, Ink, bronze);
            Round(mesh, origin, scale, new Rect(3, 21, 6, 7), 3, bronze, gold);
            Round(mesh, origin, scale, new Rect(21, 21, 6, 7), 3, bronze, gold);
            Round(mesh, origin, scale, new Rect(4.5f, 22.5f, 3, 4), 1.5f, Ink, Ink);
            Round(mesh, origin, scale, new Rect(22.5f, 22.5f, 3, 4), 1.5f, Ink, Ink);
            Round(mesh, origin, scale, new Rect(12, 8, 6, 10), 2, bronze, gold);
            Round(mesh, origin, scale, new Rect(6, 3, 18, 6), 2, Ink, bronze);
            Round(mesh, origin, scale, new Rect(7.5f, 5, 15, 3), 1.4f, bronze, gold);
            Polygon(mesh, origin, scale, Cup, Ink);
            // Inset the same bowl, preserving its smooth silhouette and broad rim.
            Vector2 bowlCenter = new Vector2(15, 23);
            Polygon(mesh, origin + bowlCenter * scale * .13f + Vector2.up * scale * .4f,
                scale * .87f, Cup, gold);
            Round(mesh, origin, scale, new Rect(5, 28.5f, 20, 3), 1.5f, bronze,
                new Color32(248, 216, 139, 255));
            Round(mesh, origin, scale, new Rect(10.5f, 20, 2.2f, 7), 1.1f,
                new Color32(243, 202, 111, 255), new Color32(251, 223, 153, 255));
        }

        void Round(VertexHelper mesh, Vector2 origin, float scale, Rect rect, float radius, Color lower, Color upper)
        {
            var target = new Rect(origin + rect.position * scale, rect.size * scale);
            LobbyControlFace.Round(mesh, target, radius * scale, lower * color, upper * color);
        }

        void Polygon(VertexHelper mesh, Vector2 origin, float scale, Vector2[] points, Color tint)
        {
            Vector2 center = Vector2.zero;
            foreach (var point in points) center += point;
            center /= points.Length;
            int start = mesh.currentVertCount;
            Color solid = tint * color, fringe = solid; fringe.a = 0;
            mesh.AddVert(origin + center * scale, solid, Vector2.zero);
            foreach (var point in points)
            {
                mesh.AddVert(origin + point * scale, solid, Vector2.zero);
                mesh.AddVert(origin + point * scale + (point - center).normalized * .45f, fringe, Vector2.zero);
            }
            for (int i = 0; i < points.Length; i++)
            {
                int a = start + 1 + i * 2, b = start + 1 + (i + 1) % points.Length * 2;
                mesh.AddTriangle(start, a, b);
                mesh.AddTriangle(a, a + 1, b + 1); mesh.AddTriangle(a, b + 1, b);
            }
        }
    }
}
