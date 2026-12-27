using System;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    [Serializable] public sealed class CharacterActionClip
    {
        public Sprite[] Frames=Array.Empty<Sprite>();
    }

    [Serializable] public sealed class CharacterActionAnimation
    {
        public CharacterActionClip[] DirectionalClips=new CharacterActionClip[8];
        [Min(.01f)] public float PlaybackSpeed=1,PreparationSpeed=1,ReleaseSpeed=1,RecoverySpeed=1;
        [Min(.01f)] public float ProjectilePlaybackSpeed=1;
        [Min(0)] public float VisualDuration;
        public bool ShakeOnAction,ShakeOnImpact;
        // False in old saves inherits suggestions; explicit off survives reload.
        public bool OverrideImpactDefaults,CrackOnImpact;
        public bool ImpactShake(bool suggested)=>ShakeOnImpact||(!OverrideImpactDefaults&&suggested);
        public bool ImpactCrack(bool suggested)=>CrackOnImpact||(!OverrideImpactDefaults&&suggested);
        [Range(0,.06f)] public float ShakeAmplitude=.015f;
        [Range(.01f,.4f)] public float ShakeDuration=.1f;
        [Range(1,60)] public float ShakeFrequency=24;
        public Sprite[] Frames(UnitFacing facing)
        {
            int i=(int)facing;
            return DirectionalClips!=null&&i>=0&&i<DirectionalClips.Length?DirectionalClips[i]?.Frames:null;
        }
        public bool HasBodyEdits(UnitFacing facing)=>Frames(facing)?.Length>0||PlaybackSpeed!=1||PreparationSpeed!=1||ReleaseSpeed!=1||RecoverySpeed!=1||VisualDuration>0;
        public static float Speed(float value)=>float.IsNaN(value)||float.IsInfinity(value)||value<=0?1:Mathf.Clamp(value,.01f,100);
        public float Phase(float progress,float rate)=>Mathf.Clamp01(Mathf.Clamp01(progress)*Speed(PlaybackSpeed)*Speed(rate));
        public float Duration(float fallback)=>float.IsNaN(VisualDuration)||float.IsInfinity(VisualDuration)||VisualDuration<=0?Mathf.Max(.01f,fallback):Mathf.Max(.01f,VisualDuration);
        public static Sprite Sample(Sprite[] frames,float progress)
        {
            if(frames==null||frames.Length==0)return null;
            int frame=Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(progress)*frames.Length),0,frames.Length-1);
            if(frames[frame]!=null)return frames[frame];
            foreach(var sprite in frames)if(sprite!=null)return sprite;
            return null;
        }
    }

    [Serializable] public sealed class CharacterAnimationSet
    {
        [Min(10)] public float SummonSizePercent=100;
        // Missing/zero fields in older assets preserve their original appearance.
        public float SummonScale=>float.IsNaN(SummonSizePercent)||float.IsInfinity(SummonSizePercent)||SummonSizePercent<=0
            ?1:Mathf.Clamp(SummonSizePercent,10,300)/100f;
        public static Vector2 SummonSizeLimits(string ownerId)=>ownerId=="arboreo"?new Vector2(220,600):new Vector2(10,300);
        public float SummonScaleFor(string ownerId)
        {
            var limits=SummonSizeLimits(ownerId);
            float value=float.IsNaN(SummonSizePercent)||float.IsInfinity(SummonSizePercent)||SummonSizePercent<=0?100:SummonSizePercent;
            return Mathf.Clamp(value,limits.x,limits.y)/100f;
        }
        public CharacterActionAnimation Basic=new CharacterActionAnimation();
        public CharacterActionAnimation Main=new CharacterActionAnimation();
        public CharacterActionAnimation Passive=new CharacterActionAnimation();
        public CharacterActionAnimation[] Tricks={new CharacterActionAnimation(),new CharacterActionAnimation(),new CharacterActionAnimation()};
        public CharacterActionAnimation Trick(int index)=>Tricks!=null&&index>=0&&index<Tricks.Length?Tricks[index]:null;
        // Source indices: Basic=0, Main=1, Passive=2, Tricks=3..5; -1 means unknown.
        // Only documented modifiers alias a source. Other actions keep their slots.
        static int TrickSource(CharacterDefinition owner,int index)
        {
            switch(owner?.Id)
            {
                // All three Tricks change the same rocket cast (count, ground or area).
                // The ground's renderer and effect settings remain on the original Trick asset.
                case "canonero-del-orvek":if(index>=0&&index<3)return 1;break;
                case "zephalontropo":if(index==1)return 1;break;
                case "jabalinero":if(index==0)return 0;break;
                case "martio":if(index==2)return 0;break;
                case "jazar":if(index==2)return 1;break;
                case "stein":if(index==0)return 1;break;
            }
            return index>=0&&index<3?index+3:-1;
        }
        public static bool TrickHasOwnBody(CharacterDefinition owner,int index)
        {
            if(index<0||index>=3)return false;
            // Split notes modify both Basic and Main: each emission retains its action.
            if(owner?.Id=="alboguera"&&index==0)return false;
            return TrickSource(owner,index)==index+3;
        }
        public static int ResolveSource(CharacterDefinition owner,string effectId,bool basic=false)
        {
            if(basic)return 0;
            if(owner==null||string.IsNullOrEmpty(effectId))return -1;
            string id=AbilityTiming.Effect(effectId);
            if(id=="visual-passive")return owner.Ability!=null||owner.General?.BaseAbility!=null?2:1;
            if(id.StartsWith("visual-trick-",StringComparison.Ordinal)&&int.TryParse(id.Substring("visual-trick-".Length),out var slot))return TrickSource(owner,slot);
            // Runtime reworks can update effect IDs while keeping old Unity asset IDs.
            if(owner.Id=="canonero-del-orvek"&&(id=="canonero-del-orvek-carga-fundida"||
                id=="canonero-del-orvek-ascuas-persistentes"||id=="canonero-del-orvek-horno-abierto"))return 1;
            if(owner.Id=="zephalontropo"&&id=="zephalontropo-carga-expandida")return 1;
            if(owner.Id=="jabalinero"&&id=="zarek-twin-javelins")return 0;
            if(owner.Id=="martio"&&id=="martio-moons")return 0;
            if(owner.Id=="jazar"&&id=="jazzy-extra-barrels")return 1;
            if(owner.Id=="stein"&&id=="stenko-more-targets")return 1;
            if(id==owner.Ability?.Definition?.EffectId||id==owner.General?.BaseAbility?.EffectId)return 1;
            if(id==owner.General?.PassiveAbility?.EffectId)return owner.Ability!=null||owner.General?.BaseAbility!=null?2:1;
            if(owner.Upgrades!=null)for(int i=0;i<owner.Upgrades.Length&&i<3;i++)
                if(id==owner.Upgrades[i]?.Definition?.EffectId)return TrickSource(owner,i);
            if(owner.General?.Tricks!=null)for(int i=0;i<owner.General.Tricks.Length&&i<3;i++)
                if(id==owner.General.Tricks[i]?.EffectId)return TrickSource(owner,i);
            // Legacy kill/revive/periodic callbacks are explicit aliases of their actual slots.
            switch(effectId)
            {
                case "tauris-kill":return TrickSource(owner,2);
                case "sepora-stealth":return TrickSource(owner,0);
                case "blotan-income":case "atong-critical":return 1;
                default:return -1;
            }
        }
        public CharacterActionAnimation Resolve(CharacterDefinition owner,string effectId,bool basic=false)
        {
            int source=ResolveSource(owner,effectId,basic);
            if(source==0)return Basic;
            if(source==1)return (effectId=="blotan-income"||effectId=="atong-critical")?Main??Passive:Main;
            if(source==2)return Passive;
            return source>=3?Trick(source-3):null;
        }
    }
    // Presentation policy only. Never infers weight from damage, radius or "explosion".
    public static class StrongImpactDefaults
    {
        // Tina's charge moves the view without adding fissures to the ice effect.
        public static bool SuggestedShake(string character,string effect,bool critical=false)
            => character=="titanica" ? effect=="tina-frost-charge" : Suggested(character,effect,critical);

        public static bool Suggested(string character,string effect,bool critical=false)
        {
            if(character=="atong")return critical;
            return character=="zephalontropo"&&effect=="zephalontropo-esfera-comprimida"
                ||character=="canonero-del-orvek"&&effect=="canonero-del-orvek-bomba-de-crater"
                ||character=="korran"&&effect=="korran-bastion-imperial"
                ||character=="golem-tectonico"&&effect=="golem-tectonico-guardia-de-piedra";
        }
        public static float Safe(float value,float fallback,float min,float max)
            =>float.IsNaN(value)||float.IsInfinity(value)?fallback:Mathf.Clamp(value,min,max);
    }

}
