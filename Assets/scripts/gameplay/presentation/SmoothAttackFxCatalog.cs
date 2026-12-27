using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public enum SmoothAttackFxMotion { Flutter, Spin, Pulse, Slash, Bolt, Tumble }

    // Artwork and relative visual phase only. No combat state, timers or event callbacks.
    public sealed class SmoothAttackFxCatalog : ScriptableObject
    {
        public string UnitId, DisplayName, Motif;
        public Sprite Flight, Impact, Moon, MoonImpact, Beam, Strand, Tip, Dust, Shadow;
        public Sprite SpeedGum, ShieldGum, DamageGum, SpecialFlight, SpecialImpact, DashFlame, DashCore;
        public Rect FlightVisible, ImpactVisible, MoonVisible, MoonImpactVisible, BeamVisible;
        public Rect StrandVisible, TipVisible, DustVisible, ShadowVisible;
        public Rect SpeedGumVisible, ShieldGumVisible, DamageGumVisible, SpecialFlightVisible, SpecialImpactVisible, DashFlameVisible, DashCoreVisible;
        public SmoothAttackFxMotion Motion;
        [Range(0,30)] public float FlutterDegrees=8;
        [Range(0,6)] public float FlightCycles=2;
        [Range(0,.1f)] public float Pulse=.025f;
        [Range(.2f,1)] public float ImpactStartScale=.68f;
        [Range(0,45)] public float ImpactTwist=12;

        public static readonly string[] UnitIds={
            "rosie","antidota","gochan","cael","guarda-veterano","arboreo","flo","alboguera","palista","alveyr","zephalontropo",
            "korran","golem-tectonico","la-minera","protectora-del-mausoleo","serya","legionario","dagata","canonero-del-orvek","drayven","titanica","jabalinero",
            "anuik","bugaloo","popow","sepora","tauris","kazuru","atori","blotan","bugui","atong","aky",
            "hymay","jazar","kayon","stein","trimol","tsu","tokoro","suki","pokrak","martio","maestro-de-las-mareas","miko"};
        public static bool Supports(string id)=>Array.IndexOf(UnitIds,id)>=0;
        public static bool IsFlight(string layer)=>layer=="flight"||layer=="mars"||layer=="moon";
        public Sprite Resolve(string action,string layer,out Rect visible)
        {
            visible=ImpactVisible;
            if(action=="special"&&layer=="impact"&&SpecialImpact!=null){visible=SpecialImpactVisible;return SpecialImpact;}
            if(layer=="moon"&&Moon!=null){visible=MoonVisible;return Moon;}
            if(layer=="moonImpact"&&MoonImpact!=null){visible=MoonImpactVisible;return MoonImpact;}
            if(IsFlight(layer))
            {
                if(action=="special"&&SpecialFlight!=null){visible=SpecialFlightVisible;return SpecialFlight;}
                visible=FlightVisible;return Flight;
            }
            switch(layer)
            {
                case "dashFlame":visible=DashFlameVisible;return DashFlame;
                case "dashCore":visible=DashCoreVisible;return DashCore;
                case "beam":visible=BeamVisible;return Beam;
                case "strand":visible=StrandVisible;return Strand;
                case "tip":visible=TipVisible;return Tip;
                case "dust":visible=DustVisible;return Dust;
                case "shadow":visible=ShadowVisible;return Shadow;
                case "speed":visible=SpeedGumVisible;return SpeedGum;
                case "shield":visible=ShieldGumVisible;return ShieldGum;
                case "damage":visible=DamageGumVisible;return DamageGum;
                default:return Impact;
            }
        }
        public void Sample(string layer,float progress,out Vector2 scale,out float rotation,out float opacity)
        {
            float p=Mathf.Clamp01(progress),wave=Mathf.Sin(p*Mathf.PI*2*FlightCycles);
            rotation=0;opacity=1;scale=Vector2.one;
            if(IsFlight(layer))
            {
                switch(Motion)
                {
                    case SmoothAttackFxMotion.Flutter:rotation=FlutterDegrees*wave;scale=new Vector2(1+Pulse*wave,1-Pulse*wave);break;
                    case SmoothAttackFxMotion.Spin:rotation=p*360;break;
                    case SmoothAttackFxMotion.Tumble:rotation=p*220;break;
                    case SmoothAttackFxMotion.Pulse:scale=new Vector2(1+Pulse*wave,1-Pulse*wave);break;
                    case SmoothAttackFxMotion.Bolt:rotation=wave*FlutterDegrees*.12f;break;
                    case SmoothAttackFxMotion.Slash:rotation=Mathf.Lerp(-FlutterDegrees,FlutterDegrees,p);break;
                }
                scale/=Mathf.Max(1,Mathf.Max(scale.x,scale.y));
                return;
            }
            float opening=Mathf.SmoothStep(0,1,Mathf.Clamp01(p/.28f));
            float size=Mathf.Lerp(ImpactStartScale,1,opening);
            scale=Vector2.one*size;
            rotation=ImpactTwist*Mathf.Sin(p*Mathf.PI);
            opacity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.42f,1,p));
        }
    }
}
