using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // The native drawing index follows the action clock and never dispatches combat events.
    public static class NativeEightFrameAnimation
    {
        public static bool Complete(Sprite[] frames)
        {
            if(frames==null||frames.Length!=8)return false;
            foreach(var sprite in frames)if(sprite==null)return false;
            return true;
        }
        static float Progress(float value)=>float.IsNaN(value)||float.IsInfinity(value)?0:Mathf.Clamp01(value);
        public static int ActionFrame(float preparation,float recovery,bool released,float adjustment=0f)
        {
            if(released)
            {
                float phaseAfterRelease=Progress(recovery);
                if(phaseAfterRelease<.25f-.035f*adjustment)return 4;
                return Mathf.Clamp(4+Mathf.FloorToInt(phaseAfterRelease*4),5,7);
            }
            float phase=Progress(preparation);
            if(phase>=.75f+.035f*adjustment)return 3;
            return Mathf.Min(2,Mathf.FloorToInt(phase*4));
        }
        public static int SequenceFrame(float progress)=>Mathf.Min(7,Mathf.FloorToInt(Progress(progress)*8));
        public static float TimingAdjustment(string id)
        {
            switch(id)
            {
                case "la-minera": case "dagata": case "palista": return 1f;
                case "bugaloo": case "cael": case "popow": case "rosie":
                case "serya": case "stein": return .7f;
                case "hymay": case "sepora": case "suki": case "tsu":
                case "jabalinero": case "zephalontropo": return .35f;
                default: return 0f;
            }
        }
        // Move part of the contact hold into the return. Even at full adjustment the
        // last drawing settles within the original action, before the next move or hit.
        public static float FollowThrough(float elapsedSinceRelease,float hold,float recovery,float adjustment=0f)
        {
            hold=Mathf.Max(0,hold);
            float held=hold*Mathf.Lerp(.82f,.44f,adjustment);
            float duration=Mathf.Lerp(recovery*.93f,recovery+hold*.56f,adjustment);
            return Mathf.Clamp01((elapsedSinceRelease-held)/Mathf.Max(.0001f,duration));
        }
        public static bool HasSuper(string id)
        {
            switch(id)
            {
                case "alboguera":case "dagata":case "jabalinero":case "la-minera":case "legionario":case "aky":
                case "atong":case "bugui":case "blotan":case "martio":case "trimol":case "tsu":case "miko":return false;
                default:return true;
            }
        }
    }

    public sealed partial class UnitPresentation
    {
        bool nativeActionRendered;
        float AttackTimingAdjustment=>NativeEightFrameAnimation.TimingAdjustment(art?.Id);
        bool HasVaultSuper=>NativeEightFrameAnimation.HasSuper(art?.Id??animationOwner?.Id);
        static bool IsInventedSuperEffect(string effect)
            =>effect=="dagata-doble-ascua"||effect=="jabalinero-red-de-cienaga"||effect=="martio-orbits";
        Sprite[] NativeActionFrames(UnitDirectionalAnimation clip,bool basic,CharacterActionAnimation profile=null)
        {
            // Newly delivered Visuals are authoritative over older editor overrides.
            var frames=basic?clip?.Attack:clip?.Special;
            return NativeEightFrameAnimation.Complete(frames)?frames:
                NativeEightFrameAnimation.Complete(profile?.Frames(facing))?profile.Frames(facing):null;
        }
        // Signed fraction of one cell at contact. Throws carry the body with the hand,
        // barrels recoil, and a defensive cast or an actual dash keeps its own motion.
        float ContactTravel(bool basic)
        {
            switch (art.Id)
            {
                case "korran": case "golem-tectonico": return basic ? .15f : .09f;
                case "popow": case "titanica": return basic ? .15f : 0f;
                case "atori": case "tokoro": return basic ? .11f : .18f;
                case "tauris": return basic ? .13f : .17f;
                case "atong": return .16f;
                case "dagata": case "legionario": case "la-minera": return .12f;
                case "aky": return .11f;
                case "drayven": return basic ? .11f : .06f;
                case "cael": case "hymay": return basic ? .10f : .14f;
                case "palista": return .075f;
                case "arboreo": return basic ? .065f : .035f;
                case "alveyr": case "bugaloo": case "suki": case "pokrak":
                case "serya": return basic ? .10f : 0f;
                case "kazuru": return basic ? .055f : 0f;
                case "blotan": return .085f;
                case "flo": return basic ? .09f : .04f;
                case "canonero-del-orvek": case "zephalontropo": return basic ? -.105f : -.14f;
                case "jazar": return basic ? -.065f : .105f;
                case "stein": return basic ? -.07f : -.10f;
                case "sepora": return basic ? -.055f : 0f;
                case "jabalinero": case "trimol": return .115f;
                case "kayon": case "anuik": return basic ? .065f : 0f;
                case "antidota": case "gochan": case "rosie": return basic ? .065f : .09f;
                case "maestro-de-las-mareas": return basic ? .065f : .105f;
                case "guarda-veterano": return basic ? .065f : .045f;
                case "protectora-del-mausoleo": return basic ? .06f : 0f;
                case "alboguera": return .045f;
                case "martio": case "tsu": case "bugui": return .06f;
                default: return 0f;
            }
        }

        void AccentNativeAttack(bool basic,float preparation,float recovery,bool released,float secondsSinceRelease)
        {
            float travel=ContactTravel(basic);
            if(travel==0f)return;
            // A single transfer of weight, with no alternating feet or extra action clock.
            // The recoil starts at emission, including when the release drawing is held.
            float coil=Mathf.SmoothStep(0,1,Mathf.Clamp01(preparation/.65f));
            float fraction;
            if(travel<0)
            {
                float kickDuration=Mathf.Lerp(.045f,.038f,AttackTimingAdjustment);
                float kick=Mathf.SmoothStep(0,1,Mathf.Clamp01(secondsSinceRelease/kickDuration));
                fraction=released ? Mathf.Lerp(-.20f,1f,kick)*(1-Mathf.SmoothStep(0,1,recovery)) : -.20f*coil;
            }
            else
            {
                float start=.66f+.045f*AttackTimingAdjustment;
                float thrust=Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,1f,preparation));
                fraction=released ? 1-Mathf.SmoothStep(0,1,recovery) : Mathf.Lerp(-.16f*coil,1f,thrust);
            }
            float angle=(int)facing*Mathf.PI/4;
            var cell=mapper!=null?mapper.CellSize:Vector2.one*ReferenceTileWidth;
            var direction=new Vector3(Mathf.Sin(angle)*Mathf.Abs(cell.x),Mathf.Cos(angle)*Mathf.Abs(cell.y),0);
            visualRoot.localPosition+=direction*(fraction*travel);
        }

        bool ShowNativeAction(UnitDirectionalAnimation clip,bool basic,float preparation,float recovery,bool released,CharacterActionAnimation profile=null,float secondsSinceRelease=0)
        {
            clip=clip??emptyAnimationClip;
            var frames=NativeActionFrames(clip,basic,profile);if(frames==null)return false;
            AccentNativeAttack(basic,preparation,recovery,released,secondsSinceRelease);
            if(profile!=null)
            {
                preparation=BodyPhase(profile,preparation,profile.PreparationSpeed,basic);
                recovery=BodyPhase(profile,recovery,profile.RecoverySpeed,basic);
            }
            int drawing=NativeEightFrameAnimation.ActionFrame(preparation,recovery,released,AttackTimingAdjustment);
            ShowFrame(frames[drawing],clip);
            if(basic)SampleAttackMotion(frames,drawing,preparation,recovery,released);
            // Profile refs follow Visuals.FlipX; Special refs have their own absolute flip.
            if(!basic&&ReferenceEquals(frames,clip?.Special))body.flipX=clip.SpecialFlipX;
            nativeActionRendered=true;
            return true;
        }
        bool IsNativeDrawing()
        {
            var clip=art?.Animation(facing);if(clip==null||body==null)return false;
            return NativeDrawing(clip.Idle)||NativeDrawing(clip.Move)||NativeDrawing(clip.HopLeft)||NativeDrawing(clip.HopRight)||
                NativeDrawing(clip.OpeningJump)||NativeDrawing(clip.Tunnel)||NativeDrawing(clip.Attack)||NativeDrawing(clip.Special)||
                NativeDrawing(clip.Death)||NativeDrawing(clip.Revive)||NativeDrawing(authoredReaction?.Frames(facing))||
                NativeDrawing(animationProfiles?.Basic?.Frames(facing))||NativeDrawing(authoredMain?.Frames(facing));
        }
        bool NativeDrawing(Sprite[] frames)
        {
            if(!NativeEightFrameAnimation.Complete(frames))return false;
            foreach(var sprite in frames)if(sprite==body.sprite)return true;
            return false;
        }
    }
}
