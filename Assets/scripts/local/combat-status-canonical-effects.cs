using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Personal HUD symbols remain in UnitStatusBadges. These quiet body animations
    // read the same core frame; they never apply, expire or arbitrate a status.
    public sealed partial class CombatStatusEffects
    {
        readonly Dictionary<BattleUnit, CombatStatusFrame> canonicalVisualFrames =
            new Dictionary<BattleUnit, CombatStatusFrame>();

        static bool IsCanonicalVisual(string id)
        {
            switch (id)
            {
                case "poison": case "armor-up": case "armor-down":
                case "damage-suppressed": case "burn":
                case "damage-reduction": case "empowered": case "attack-up": case "disarm": return true;
                default: return false; // Immunities use distinct HUD glyphs, no false control VFX.
            }
        }

        bool CanonicalVisualIsCurrent(BattleUnit actor, string id)
        {
            if (actor == null || !canonicalVisualFrames.TryGetValue(actor, out var frame) ||
                !frame.IsActive || frame.UnitResetVersion != actor.CombatResetVersion) return false;
            foreach (var state in frame.Statuses)
                if (state.Id == id && state.UnitResetVersion == frame.UnitResetVersion) return true;
            return false;
        }

        void ClearCanonicalVisuals()
        { canonicalVisualFrames.Clear(); }

        static readonly string[] LegacyVisuals = { "toxic", "slow", "root", "sleep", "shield",
            "mausoleum-shield", "stealth", "reflect", "protection", "pokrak-guard" };

        float StatusAge(Effect fx)
        {
            if (canonicalVisualFrames.TryGetValue(fx.Actor, out var frame))
                foreach (var state in frame.Statuses)
                    if (state.UnitResetVersion == frame.UnitResetVersion &&
                        (state.Id == fx.Kind || ((fx.Kind == "toxic" || fx.Kind == "slow") && state.Id == "slow")))
                        // SimulationTick also animates round-long/consumption states.
                        return Mathf.Max(0, simulation.PresentationElapsed - state.AppliedTick * CombatSimulation.TickDuration);
            return simulation == null ? 0 : simulation.PresentationElapsed;
        }

        // Called before the paused early return. Reads every frame so same-tick
        // cleanse, reset, death and winner replacement cannot leave stale effects.
        void ReconcileCanonicalVisuals()
        {
            ClearCanonicalVisuals();
            if (match != null && match.Phase == MatchPhase.Combat && simulation != null)
                foreach (var pair in match.Actors)
                {
                    var actor = pair.Value;
                    if (actor == null) continue;
                    var frame = simulation.CaptureStatusFrame(actor);
                    // HUD ownership depends on the current status, not artwork calibration.
                    if (!frame.IsActive || frame.UnitResetVersion != actor.CombatResetVersion) continue;
                    canonicalVisualFrames.Add(actor, frame);
                }
            if(simulation!=null)ReadSharedStates();
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var fx = active[i];
                if (!fx.Persistent) continue;
                // Canonical shields retain their personal HUD icon and authored
                // shields. All state generations reconcile before the pause return.
                bool duplicate = (fx.Kind == "protection" && CanonicalVisualIsCurrent(fx.Actor,"damage-reduction")) ||
                    (fx.Kind == "shield" && CanonicalVisualIsCurrent(fx.Actor,"shield"));
                if (duplicate || match == null || match.Phase != MatchPhase.Combat || fx.Actor == null ||
                    fx.ResetVersion != fx.Actor.CombatResetVersion || !HasStatus(fx.Actor,fx.Kind))
                    Release(i);
            }
            if (match == null || match.Phase != MatchPhase.Combat) return;
            foreach (var pair in canonicalVisualFrames)
                foreach (var state in pair.Value.Statuses)
                    if (state.UnitResetVersion == pair.Value.UnitResetVersion && IsCanonicalVisual(state.Id))
                        EnsureStatus(pair.Key,state.Id);
            foreach (var pair in match.Actors)
                foreach (var kind in LegacyVisuals) EnsureStatus(pair.Value,kind);
            foreach(var pair in match.Actors)
                foreach(var kind in SharedStates)EnsureStatus(pair.Value,kind);
            foreach (var fx in active)
                if (fx.Persistent)
                {
                    fx.Anchor = PersonalEffectAnchor(fx.Actor);
                    fx.Age = StatusAge(fx);
                    Draw(fx); // Same-tick cleanse, death, movement and reset work even when paused.
                }
        }

        void DrawBodyStatus(Effect fx)
        {
            fx.Floor.enabled = false; fx.Dome.enabled = false; fx.Caption.text = fx.Kind == "sleep" ? "ZZZ" : "";
            var view = fx.Actor.GetComponent<UnitPresentation>();
            Bounds body;
            if (view != null && view.TryGetPresentationAnchors(out var a) && a.HasCalibratedBodyReference &&
                a.UnitResetVersion == fx.ResetVersion)
            {
                var size = a.ReferenceBodyWorldSize;
                // Stable feet-to-head geometry excludes weapon/attack padding.
                body = new Bounds(new Vector3(a.FootPivotWorldPosition.x,
                    a.HeadWorldPosition.y-size.y*.5f,a.FootPivotWorldPosition.z),new Vector3(size.x,size.y,0));
            }
            else body = fx.Body != null ? BubbleBodyBounds(fx.Body) :
                new Bounds(fx.Anchor+Vector3.up*.5f,new Vector3(.7f,1,0));
            Vector2 center = ContactPoint(body.center);
            Vector2 corner = ContactPoint(body.max);
            Vector2 pixels = new Vector2(Mathf.Max(8,Mathf.Abs(corner.x-center.x)*2),Mathf.Max(8,Mathf.Abs(corner.y-center.y)*2));
            fx.Root.anchoredPosition = center;
            for (int i=0;i<fx.Sparks.Length;i++)
            {
                var image = fx.Sparks[i];
                var particle = StatusBodyParticles.Sample(fx.Kind,fx.Actor.UnitId,fx.ResetVersion,i,fx.Age);
                image.enabled = true;
                image.sprite = SpriteFor(particle.Sprite);
                float diameter = Mathf.Max(2,Mathf.Min(pixels.x,pixels.y)*particle.Size);
                var position=Vector2.Scale(particle.Position,pixels);
                if(fx.Kind=="toxic")position.y=Mathf.Min(position.y,pixels.y*.55f-diameter*particle.Aspect*.5f);
                image.rectTransform.anchoredPosition = position;
                image.rectTransform.sizeDelta = new Vector2(diameter,diameter*particle.Aspect);
                image.rectTransform.localScale = Vector3.one;
                image.rectTransform.localRotation = Quaternion.Euler(0,0,particle.Rotation);
                image.color = particle.Color;
            }
            fx.Caption.rectTransform.anchoredPosition = new Vector2(0,pixels.y*.5f);
            fx.Caption.color = new Color(.78f,.65f,1,.65f);
        }
    }

    public readonly struct StatusBodyParticle
    {
        public readonly Vector2 Position;
        public readonly float Size, Aspect, Rotation;
        public readonly string Sprite;
        public readonly Color Color;
        public StatusBodyParticle(Vector2 position,float size,float aspect,string sprite,Color color,float rotation=0)
        { Position=position;Size=size;Aspect=aspect;Sprite=sprite;Color=color;Rotation=rotation; }
    }

    // Stateless visual sampling: stable during pause, independent of render rate and
    // UnityEngine.Random. Unit + generation + particle + cycle choose a new origin.
    public static class StatusBodyParticles
    {
        static float Noise(string unit,int reset,int particle,int cycle,int salt)
        {
            unchecked
            {
                uint hash=2166136261;
                if(unit!=null)foreach(char c in unit)hash=(hash^c)*16777619;
                hash=(hash^(uint)reset)*16777619;hash=(hash^(uint)particle)*16777619;
                hash=(hash^(uint)cycle)*16777619;hash=(hash^(uint)salt)*16777619;
                hash^=hash>>16;hash*=0x7feb352d;hash^=hash>>15;
                return (hash&0xffffff)/16777216f;
            }
        }

        public static StatusBodyParticle Sample(string kind,string unit,int reset,int index,float coreAge)
        {
            float age=Mathf.Max(0,coreAge),clock=age/(1.1f+Noise(unit,reset,index,0,1)*.6f)+index*.173f;
            int cycle=Mathf.FloorToInt(clock);float t=clock-cycle;
            float x=Mathf.Lerp(-.42f,.42f,Noise(unit,reset,index,cycle,2));
            float y=Mathf.Lerp(-.43f,.30f,Noise(unit,reset,index,cycle,3));
            float size=Mathf.Lerp(.10f,.18f,Noise(unit,reset,index,cycle,4));
            float fade=Mathf.SmoothStep(0,1,t/.12f)*(1-Mathf.SmoothStep(.78f,1,t));
            Color color;string sprite;float aspect=1,rotation=0;
            switch(kind)
            {
                case "toxic":
                    // Pop at different heights, bounded to 5% above the head,
                    // including the radius of the expanding burst.
                    float end=Mathf.Lerp(Mathf.Max(y+.12f,.05f),.55f-size*.72f,Noise(unit,reset,index,cycle,5));
                    float rise=Mathf.Clamp01(t/.82f),pop=Mathf.InverseLerp(.82f,1,t);
                    y=Mathf.Lerp(y,end,rise);x+=Mathf.Sin(t*4+index)*.018f;
                    size*=Mathf.Lerp(.45f,1,rise)*(1+pop*.4f);
                    sprite=t<.82f?"radiation-bubble":"radiation-pop";
                    color=new Color(1,1,1,t<.82f?.9f*Mathf.SmoothStep(0,1,t/.12f):.9f*(1-pop));
                    break;
                case "burn":
                    y=Mathf.Lerp(-.48f,.32f,t);size*=1.1f;aspect=1.6f+Mathf.Sin(age*17+index)*.2f;
                    sprite="flame";color=Color.Lerp(new Color(1,.35f,.05f),new Color(1,.87f,.28f),t);color.a=fade*.78f;
                    break;
                case "poison":
                    y=Mathf.Lerp(.43f,-.48f,t);sprite="drop";aspect=1.4f;color=new Color(.33f,.95f,.08f,fade*.8f);break;
                case "regeneration":
                    y=Mathf.Lerp(-.43f,.48f,t);sprite="plus";color=new Color(.3f,1,.45f,fade*.8f);break;
                case "haste":
                    // Short violet wisps, close to the body rather than a floor ring.
                    x=(index%2==0?-1:1)*(.38f+.035f*Mathf.Sin(age*5+index));
                    y=Mathf.Lerp(-.42f,.1f,t);size=.16f;aspect=2.2f;
                    sprite="wisp";color=new Color(.72f,.27f,1,fade*.36f);break;
                case "slow":sprite="chevron";y=Mathf.Lerp(.1f,-.45f,t);color=new Color(.42f,.72f,.94f,fade*.5f);break;
                case "anti-heal":sprite="plus";rotation=45;color=new Color(.85f,.19f,.44f,fade*.55f);break;
                case "armor-up":case "damage-reduction":case "shield":
                    sprite="shield";size=.15f;color=new Color(.91f,.78f,.4f,fade*.45f);break;
                case "armor-down":sprite="shield";rotation=180;color=new Color(.94f,.45f,.28f,fade*.5f);break;
                case "damage-suppressed":sprite="chevron";y-=t*.15f;color=new Color(.64f,.46f,.76f,fade*.5f);break;
                case "empowered":sprite="star";color=new Color(1,.74f,.24f,fade*.55f);break;
                case "root":sprite="wisp";y=-.42f+index%2*.08f;aspect=1.8f;color=new Color(.4f,.75f,.2f,fade*.4f);break;
                case "sleep":sprite="wisp";color=new Color(.62f,.48f,.86f,fade*.25f);break;
                default:sprite="wisp";color=new Color(.66f,.45f,.88f,fade*.3f);break;
            }
            return new StatusBodyParticle(new Vector2(x,y),size,aspect,sprite,color,rotation);
        }
    }
}
