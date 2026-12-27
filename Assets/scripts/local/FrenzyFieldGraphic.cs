using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        FrenzyFieldGraphic frenzyField;
        [SerializeField] public bool FrenzyScreenBorderEnabled=true;
        FrenzyScreenBorder frenzyScreenBorder;
        CardTableArena frenzyArena;

        void UpdateFrenzyPresentation()
        {
            var simulation = Match.Simulation;
            var state = simulation != null ? simulation.Frenzy : default;
            bool active = Match.Phase == MatchPhase.Combat && state.IsActive;
            bool decisive = Match.Phase == MatchPhase.Combat && simulation != null &&
                FrenzyFieldGraphic.IsDecisiveScore(Match.PlayerWins, Match.BotWins, Match.WinsToWin);
            bool showField = active || decisive;
            if(active&&FrenzyScreenBorderEnabled&&frenzyScreenBorder==null)
                frenzyScreenBorder=FrenzyScreenBorder.Create(transform);
            if(frenzyScreenBorder!=null)frenzyScreenBorder.Present(active&&FrenzyScreenBorderEnabled,simulation?.PresentationElapsed??0);
            if (frenzyArena == null && Match.Mapper != null) frenzyArena = Match.Mapper.GetComponent<CardTableArena>();
            var scenery = frenzyArena != null ? frenzyArena.GetComponent<NationArenaScenery>() : null;
            if (!showField)
            {
                if (scenery != null) scenery.SetFrenzyHeat(0);
                if (frenzyField != null && frenzyField.isActiveAndEnabled) frenzyField.gameObject.SetActive(false);
                return;
            }

            float age = Mathf.Clamp(state.ElapsedSeconds + (simulation.PresentationElapsed - simulation.Elapsed), 0, state.DurationSeconds);
            if (frenzyArena == null) return;
            if (frenzyField == null)
            {
                // Above the painted board (18) and below the fighters. Camera movement,
                // portrait framing and overlapping silhouettes then compose like other board art.
                var obj = new GameObject("Frenzy field", typeof(RectTransform), typeof(Canvas), typeof(FrenzyFieldGraphic));
                obj.transform.SetParent(transform, false);
                var surface = obj.GetComponent<Canvas>();
                surface.renderMode = RenderMode.WorldSpace;
                surface.worldCamera = GameCamera;
                surface.sortingOrder = 20;
                frenzyField = obj.GetComponent<FrenzyFieldGraphic>();
                frenzyField.raycastTarget = false;
            }
            if (!frenzyField.gameObject.activeSelf) frenzyField.gameObject.SetActive(true);
            var map = renderedArenaStyle ?? DisplayedArenaStyle;
            if (decisive)
            {
                float lead = Mathf.Max(0, simulation.Elapsed + simulation.TimeUntilTimeout - state.DurationSeconds);
                frenzyField.PresentDecisive(frenzyArena.BoardWorldBounds, map, simulation.PresentationElapsed,
                    age, state.DurationSeconds, active, lead);
            }
            else frenzyField.Present(frenzyArena.BoardWorldBounds, map, age, state.DurationSeconds);
            if (scenery != null) scenery.SetFrenzyHeat(frenzyField.CellHeat);
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FrenzyFieldGraphic : MaskableGraphic
    {
        [SerializeField, Range(.15f, 1.5f)] float entranceSeconds = .65f;
        [SerializeField, Range(12, 32)] int moteLimit = 24;
        [SerializeField, Range(.004f, .012f)] float dormantCrackWidth = .008f;
        [SerializeField, Range(.025f, .06f)] float frenzyGlowWidth = .05f;
        Rect field;
        float age, duration = 15, strength, progression, particleTime;
        bool ambient;
        TableStyle style;

        public static bool IsDecisiveScore(int playerWins, int rivalWins, int winsToWin) =>
            winsToWin > 0 && playerWins == winsToWin - 1 && rivalWins == winsToWin - 1;

        public void Present(Rect worldBounds, TableStyle map, float seconds, float durationSeconds = 15)
        {
            seconds = Mathf.Max(0, seconds); durationSeconds = Mathf.Max(.01f, durationSeconds);
            float enter = Mathf.SmoothStep(0, 1, Mathf.Clamp01(seconds / Mathf.Max(.01f, entranceSeconds)));
            SetPresentation(worldBounds, map, seconds, durationSeconds, false, enter,
                Mathf.Clamp01(seconds / durationSeconds), seconds + .175f * seconds * seconds / durationSeconds);
        }

        // The decisive round shares one visual clock across the real frenzy boundary.
        // Strength, density and integrated particle speed have matching values on both sides.
        public void PresentDecisive(Rect worldBounds, TableStyle map, float roundSeconds,
            float frenzySeconds, float durationSeconds, bool frenzyActive, float leadSeconds)
        {
            roundSeconds = Mathf.Max(0, roundSeconds); frenzySeconds = Mathf.Max(0, frenzySeconds);
            durationSeconds = Mathf.Max(.01f, durationSeconds); leadSeconds = Mathf.Max(.01f, leadSeconds);
            float lead = Mathf.Clamp01(roundSeconds / leadSeconds);
            float progress = frenzyActive ? .25f + .75f * Mathf.Clamp01(frenzySeconds / durationSeconds) : .25f * lead;
            float exposure = frenzyActive ? (frenzySeconds <= 0 ? .34f : Mathf.Lerp(.34f, 1, Mathf.SmoothStep(0, 1,
                Mathf.Clamp01(frenzySeconds / Mathf.Max(.01f, entranceSeconds))))) :
                (lead >= 1 ? .34f : Mathf.Lerp(.18f, .34f, Mathf.SmoothStep(0, 1, lead)));
            float clock = roundSeconds <= leadSeconds ? roundSeconds + .10f * roundSeconds * roundSeconds / leadSeconds :
                leadSeconds * 1.10f + (roundSeconds - leadSeconds) * 1.20f +
                .175f * (roundSeconds - leadSeconds) * (roundSeconds - leadSeconds) / durationSeconds;
            SetPresentation(worldBounds, map, roundSeconds, durationSeconds, false, exposure, progress, clock);
        }

        public float CellHeat => !ambient && style == TableStyle.Volkanar ? strength * (.42f + .58f * progression) : 0;

        // Define the hot endpoint in the artwork colour space. The scenery caches its
        // linear equivalent when needed and interpolates only the playable-cell mesh.
        public static Color EmberCellTint(Color source, float intensity)
        {
            intensity = Mathf.Clamp01(intensity);
            if (intensity <= 0) return source;
            var ember = new Color(Mathf.Min(1, source.r * 1.30f + .24f), source.g * .48f, source.b * .30f, source.a);
            if (intensity >= 1) return ember;
            var result = Color.Lerp(source, ember, intensity);
            result.a = source.a;
            return result;
        }

        // The scenery owns this static baseline. It disappears with its arena root.
        public void PresentAmbient(Rect worldBounds) => SetPresentation(worldBounds, TableStyle.Volkanar, 0, 15, true, 0, 0, 0);

        void SetPresentation(Rect worldBounds, TableStyle map, float seconds, float durationSeconds, bool isAmbient,
            float exposure, float progress, float animationClock)
        {
            var center = worldBounds.center;
            rectTransform.position = new Vector3(center.x, center.y, 0);
            var size = (Vector2)rectTransform.InverseTransformVector(worldBounds.size);
            var bounds = new Rect(-size * .5f, size);
            seconds = Mathf.Max(0, seconds);
            durationSeconds = Mathf.Max(.01f, durationSeconds);
            if (field == bounds && style == map && age == seconds && duration == durationSeconds && ambient == isAmbient &&
                strength == exposure && progression == progress && particleTime == animationClock) return;
            field = bounds;
            rectTransform.sizeDelta = size + Vector2.one * (size.x / BoardManager.Width);
            style = map;
            age = seconds;
            duration = durationSeconds;
            ambient = isAmbient;
            strength = exposure; progression = progress; particleTime = animationClock;
            SetVerticesDirty();
        }

        // Presentation depends only on simulation age: pausing, replaying or resetting
        // the round cannot leave wall-clock particles or delayed gameplay events behind.
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (field.width <= 0 || field.height <= 0) return;
            float unit = Mathf.Min(field.width / BoardManager.Width, field.height / BoardManager.Height);
            if (ambient) { DrawCracks(mesh, unit, 0, true); return; }
            float enter = strength;
            float progress = progression;
            float pulse = .86f + .14f * Mathf.Sin(age * (4.5f + progress * 2));
            Color hue = MoteColor(style, 0);
            var bright = Color.Lerp(hue, Color.white, .28f); bright.a = .78f * pulse * enter;
            var soft = hue; soft.a = (.22f + .12f * progress) * pulse * enter;
            var clear = new Color(hue.r, hue.g, hue.b, 0);
            Ring(mesh, field, unit * .20f, unit * .035f, clear, soft);
            Ring(mesh, field, unit * .035f, 0, soft, bright);
            Ring(mesh, field, 0, -unit * .018f, bright, bright);
            Ring(mesh, field, -unit * .018f, -unit * .085f, bright, clear);
            if (style == TableStyle.Volkanar) DrawCracks(mesh, unit, enter * (.48f + .52f * progress), false);
            for (int i = 0; i < Mathf.Clamp(moteLimit, 12, 32); i++)
            {
                float reveal = i < 12 ? 1 : Mathf.Clamp01((progress - (i - 12) / 22f) * 6);
                if (reveal > 0) DrawMote(mesh, i, unit, enter * reveal);
            }
        }

        // All cracks remain inside a narrow corridor around the existing 6x10 seams.
        // The same deterministic polyline is used by dormant and active presentations.
        void DrawCracks(VertexHelper mesh, float unit, float intensity, bool baseline)
        {
            for (int column = 1; column < BoardManager.Width; column++)
                Crack(mesh, new Vector2(field.xMin + column * field.width / BoardManager.Width, field.yMin),
                    Vector2.up * field.height, unit, column * 17, intensity, baseline);
            for (int row = 1; row < BoardManager.Height; row++)
                Crack(mesh, new Vector2(field.xMin, field.yMin + row * field.height / BoardManager.Height),
                    Vector2.right * field.width, unit, row * 23 + 3, intensity, baseline);
        }

        void Crack(VertexHelper mesh, Vector2 origin, Vector2 direction, float unit, int seed, float intensity, bool baseline)
        {
            int count = Mathf.CeilToInt(direction.magnitude / unit * 3);
            Vector2 normal = new Vector2(direction.y, -direction.x).normalized;
            Vector2 previous = origin;
            for (int step = 1; step <= count; step++)
            {
                float t = step / (float)count;
                float jag = step == count ? 0 : Mathf.Sin(step * 8.31f + seed) * .008f;
                Vector2 point = origin + direction * t + normal * (jag * unit);
                float wave = .5f + .5f * Mathf.Sin(t * 19 - age * 5.5f + seed);
                float heat = intensity * (.42f + .58f * wave * wave);
                Color glow = new Color(1, .22f + .25f * heat, .035f,
                    baseline ? .13f : .38f * heat);
                Color core = new Color(1, baseline ? .35f : .54f + .30f * heat, .13f,
                    baseline ? .48f : .88f * heat);
                Stroke(mesh, previous, point, unit * (baseline ? .022f : Mathf.Lerp(.025f, frenzyGlowWidth, intensity)), glow);
                Stroke(mesh, previous, point, unit * (baseline ? dormantCrackWidth : dormantCrackWidth + .006f * intensity), core);
                previous = point;
            }
        }

        static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            if (tint.a <= 0 || (b - a).sqrMagnitude < .0000001f) return;
            var offset = new Vector2(b.y - a.y, a.x - b.x).normalized * (width * .5f);
            int i = mesh.currentVertCount;
            mesh.AddVert(a - offset, tint, Vector2.zero); mesh.AddVert(a + offset, tint, Vector2.zero);
            mesh.AddVert(b + offset, tint, Vector2.zero); mesh.AddVert(b - offset, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2); mesh.AddTriangle(i, i + 2, i + 3);
        }

        static void Ripple(VertexHelper mesh, Vector2 point, float radius, Color tint)
        {
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * .2f, b = (i + 1) * Mathf.PI * .2f;
                Stroke(mesh, point + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * .45f) * radius,
                    point + new Vector2(Mathf.Cos(b), Mathf.Sin(b) * .45f) * radius, radius * .12f, tint);
            }
        }

        void DrawMote(VertexHelper mesh, int index, float unit, float opacity)
        {
            float progress = Mathf.Clamp01(age / duration);
            // Accelerate continuously without a cycle jump when the intensity grows.
            float cycle = particleTime / (1.8f + .13f * (index % 5)) + index * .618034f;
            float life = Mathf.Repeat(cycle, 1);
            float lane = Mathf.Repeat(index * .377f + Mathf.Floor(cycle) * .193f, 1);
            bool left = (index & 1) == 0;
            float edge = left ? field.xMin : field.xMax;
            var foot = new Vector2(edge + (left ? 1 : -1) * unit * .045f,
                Mathf.Lerp(field.yMin + unit * .22f, field.yMax - unit * .70f, lane));
            float fall = Mathf.Min(1, life / .76f);
            float contact = Mathf.Clamp01((life - .76f) / .24f);
            float sway = Mathf.Sin((1 - fall) * Mathf.PI * 2 + index) * (1 - fall) * unit * .12f;
            var point = foot + new Vector2(sway, (1 - fall * fall) * unit * .70f);
            point.x = left ? Mathf.Min(point.x, edge + unit * .13f) : Mathf.Max(point.x, edge - unit * .13f);
            Vector2 axis = new Vector2(Mathf.Sin(index + fall * 4), .80f).normalized;
            Vector2 across = new Vector2(axis.y, -axis.x);
            Color hue = MoteColor(style, index);
            hue.a = opacity * Mathf.Clamp01(life * 12) * (1 - contact);
            float length = unit * (1 - contact);
            switch (style)
            {
                case TableStyle.Naturalis:
                    hue = Color.Lerp(hue, new Color(1, .43f, .12f, hue.a), contact * 2);
                    Leaf(mesh, point, axis * length * .125f, across * length * .055f, hue);
                    if (contact > 0)
                    {
                        var ash = new Color(1, .74f, .34f, Mathf.Sin(Mathf.PI * contact) * opacity);
                        Diamond(mesh, foot + across * contact * unit * .036f, axis * unit * .029f, across * unit * .019f, ash);
                    }
                    break;
                case TableStyle.Aquarion:
                    // Bubbles rise from the channel; the collapsing rim reads as water, not fire.
                    point.y = foot.y + life * unit * .55f;
                    hue.a = opacity * Mathf.Sin(Mathf.PI * life) * .82f;
                    Ripple(mesh, point, unit * (.045f + life * .055f), hue);
                    if (life < .25f) { hue.a *= 1 - life * 4; Ripple(mesh, foot, unit * (.06f + life * .25f), hue); }
                    break;
                case TableStyle.Aireola:
                    // Thin feather and two curved wind streaks, confined to the rails.
                    Leaf(mesh, point, axis * length * .13f, across * length * .027f, hue);
                    Stroke(mesh, point - axis * unit * .11f - across * unit * .035f,
                        point - axis * unit * .14f + across * unit * .010f, unit * .009f, hue);
                    break;
                case TableStyle.Geothar:
                    point.y = foot.y + Mathf.Sin(life * Mathf.PI) * unit * .18f;
                    Diamond(mesh, point, axis * length * .067f, across * length * .059f, hue);
                    hue.a *= .42f;
                    Ripple(mesh, foot, unit * (.025f + life * .09f), hue);
                    break;
                case TableStyle.Volkanar:
                    point.y = foot.y + life * unit * (.35f + progress * .25f);
                    hue.a = opacity * Mathf.Sin(Mathf.PI * life) * .9f;
                    Diamond(mesh, point, Vector2.up * length * .074f, Vector2.right * length * .026f, hue);
                    break;
                case TableStyle.CampoReal:
                    Leaf(mesh, point, axis * length * .09f, across * length * .045f, hue);
                    break;
                case TableStyle.GrandCasaHotel:
                    Ripple(mesh, point, unit * (.035f + life * .025f), hue);
                    Diamond(mesh, point, axis * length * .038f, across * length * .038f, hue);
                    break;
                case TableStyle.CasinoNight:
                    Diamond(mesh, point, axis * length * .09f, across * length * .025f, hue);
                    Diamond(mesh, point, across * length * .075f, axis * length * .020f, hue);
                    break;
                default:
                    Diamond(mesh, point, axis * length * .078f, across * length * .044f, hue);
                    break;
            }
        }

        static Color MoteColor(TableStyle map, int index)
        {
            switch (map)
            {
                case TableStyle.Naturalis: return (index%3)==0 ? new Color32(223,175,72,255) : new Color32(159,185,79,255);
                case TableStyle.Aquarion: return new Color32(127,225,232,255);
                case TableStyle.Aireola: return new Color32(214,225,255,255);
                case TableStyle.Geothar: return new Color32(213,163,105,255);
                case TableStyle.Volkanar: return new Color32(255,126,57,255);
                case TableStyle.CampoReal: return new Color32(244,203,121,255);
                case TableStyle.GrandCasaHotel: return new Color32(116,206,184,255);
                case TableStyle.CasinoNight: return new Color32(228,146,213,255);
                default: return new Color32(250,201,113,255);
            }
        }

        static void Leaf(VertexHelper mesh, Vector2 point, Vector2 axis, Vector2 cross, Color tint)
        {
            int i = mesh.currentVertCount;
            var tip = point+axis;
            var stem = point-axis;
            var rib = point+cross*.19f;
            var light = Color.Lerp(tint,new Color(1,.89f,.61f,tint.a),.37f);
            var shade = new Color(tint.r*.69f,tint.g*.73f,tint.b*.68f,tint.a);
            mesh.AddVert(tip,light,Vector2.zero);
            mesh.AddVert(point+cross+axis*.11f,tint,Vector2.zero);
            mesh.AddVert(stem,tint,Vector2.zero);
            mesh.AddVert(point-cross-axis*.13f,shade,Vector2.zero);
            mesh.AddVert(rib,light,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+4); mesh.AddTriangle(i+1,i+2,i+4);
            mesh.AddTriangle(i+2,i+3,i+4); mesh.AddTriangle(i+3,i,i+4);
        }


        static void Ring(VertexHelper mesh,Rect rect,float outer,float inner,Color a,Color b)
        {
            int start=mesh.currentVertCount;
            for(int i=0;i<4;i++)
            {
                bool right=i==1||i==2,top=i>=2;
                mesh.AddVert(new Vector2(right?rect.xMax+outer:rect.xMin-outer,top?rect.yMax+outer:rect.yMin-outer),a,Vector2.zero);
                mesh.AddVert(new Vector2(right?rect.xMax+inner:rect.xMin-inner,top?rect.yMax+inner:rect.yMin-inner),b,Vector2.zero);
            }
            for(int i=0;i<4;i++)
            {
                int k=start+i*2,n=start+((i+1)%4)*2;
                mesh.AddTriangle(k,k+1,n);mesh.AddTriangle(n,k+1,n+1);
            }
        }

        static void Diamond(VertexHelper mesh,Vector2 center,Vector2 axis,Vector2 cross,Color tint)
        {
            int i=mesh.currentVertCount;
            mesh.AddVert(center+axis,tint,Vector2.zero);
            mesh.AddVert(center+cross,tint,Vector2.zero);
            mesh.AddVert(center-axis,tint,Vector2.zero);
            mesh.AddVert(center-cross,tint,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
        }
    }
}
