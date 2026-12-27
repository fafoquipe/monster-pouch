using System;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Visual-only tail: enter during the last fifth of the native fall and crossfade
    // against the fading body. Only physical props stay on the ground after landing.
    [DefaultExecutionOrder(32000)]
    public sealed class CharacterSkinKillPlayer : MonoBehaviour
    {
        public const float PostDefeatDuration = .7f; // Rising blue soul.
        public const float GroundSettle = .35f, GroundHold = 1.1f, GroundFade = .30f;
        public const float GroundDuration = GroundSettle + GroundHold + GroundFade;

        internal static float GroundOpacity(float elapsed, float landing) =>
            1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - landing - GroundHold) / GroundFade));
        BattleUnit victim;
        UnitPresentation view;
        Func<bool> current;
        CharacterSkinKillKind kind;
        int generation;
        float width;
        float hatsWidth=.70f,hatsLift=.34f,soulWidth=.48f,soulRise=.68f,fadeStart=.66f;
        Vector3 ground,flameScale;
        SpriteRenderer prop;
        bool initialized,started,released,ownDeath;

        public static CharacterSkinKillPlayer Play(Transform layer,CharacterSkinKillKind kind,
            BattleUnit victim,UnitPresentation view,float cellWidth,Func<bool> current)
        {
            if(layer==null||victim==null||view==null||kind==CharacterSkinKillKind.None||
                float.IsNaN(cellWidth)||float.IsInfinity(cellWidth)||cellWidth<=0)return null;
            Sprite sprite=kind==CharacterSkinKillKind.NutcrackerHats?
                CharacterSkinArtwork.SpriteAt("MonsterPouch/CharacterSkins/wudo-nutcracker/effects","wudo-death"):
                CharacterSkinArtwork.SpriteAt("MonsterPouch/CharacterSkins/KillEffects/blue-soul","blue-soul");
            if(sprite==null)return null;
            return Create(layer,kind,victim,view,cellWidth,current,sprite,false);
        }
        public static CharacterSkinKillPlayer PlayOwnDeath(Transform layer,CharacterSkin skin,
            BattleUnit victim,UnitPresentation view,float width,Func<bool> current)
        {
            return Create(layer,CharacterSkinKillKind.None,victim,view,width,current,CharacterSkinEffects.Death(skin),true);
        }
        static CharacterSkinKillPlayer Create(Transform layer,CharacterSkinKillKind kind,
            BattleUnit victim,UnitPresentation view,float cellWidth,Func<bool> current,Sprite sprite,bool ownDeath)
        {
            if(layer==null||victim==null||view==null||sprite==null||float.IsNaN(cellWidth)||float.IsInfinity(cellWidth)||cellWidth<=0)return null;
            // Both event paths can observe the same death. Keep one prop; an attributed
            // Wudo/Pombu kill takes precedence over the victim's own skin decoration.
            foreach(var existing in layer.GetComponentsInChildren<CharacterSkinKillPlayer>(true))
            {
                if(existing.released||existing.victim!=victim||existing.generation!=victim.CombatResetVersion)continue;
                if(!existing.ownDeath||ownDeath)return existing;
                existing.Cancel();
            }
            var go=new GameObject(ownDeath?"skin-own-death":"skin-kill-"+kind);go.transform.SetParent(layer,false);
            var player=go.AddComponent<CharacterSkinKillPlayer>();
            player.ReadStyle(Resources.Load<CharacterSkinKillSettings>("MonsterPouch/CharacterSkins/KillEffects/Style"));
            player.victim=victim;player.view=view;player.current=current;player.kind=kind;
            player.generation=victim.CombatResetVersion;player.width=cellWidth;player.ownDeath=ownDeath;
            var visual=new GameObject("victim-kill-prop");visual.transform.SetParent(go.transform,false);
            player.prop=visual.AddComponent<SpriteRenderer>();
            player.prop.sharedMaterial=CharacterSkinEffects.SpriteMaterial;player.prop.sprite=sprite;player.prop.sortingOrder=181;
            player.flameScale=Vector3.one*(cellWidth*(ownDeath?1:kind==CharacterSkinKillKind.BlueSoul?player.soulWidth:player.hatsWidth)/Mathf.Max(.001f,sprite.bounds.size.x));
            player.prop.transform.localScale=player.flameScale;player.prop.enabled=false;player.initialized=true;
            return player;
        }
        static float Safe(float value,float fallback,float min,float max)=>float.IsNaN(value)||float.IsInfinity(value)?fallback:Mathf.Clamp(value,min,max);
        void ReadStyle(CharacterSkinKillSettings style)
        {
            if(style==null)return;
            hatsWidth=Safe(style.HatsWidthTiles,.70f,.2f,1.2f);hatsLift=Safe(style.HatsLiftTiles,.34f,0,1);
            soulWidth=Safe(style.SoulWidthTiles,.48f,.15f,1);soulRise=Safe(style.SoulRiseTiles,.68f,.1f,1.5f);
            fadeStart=Safe(style.FadeStart,.66f,.4f,.95f);
        }
        void LateUpdate()
        {
            if(!initialized||released)return;
            if(victim==null||view==null||!victim.gameObject.activeInHierarchy||victim.IsAlive||victim.IsReviving||
                victim.CombatResetVersion!=generation||current!=null&&!current()){Cancel();return;}
            // The native death clock includes lethal push, pauses and the end-of-round tail.
            if(!view.CosmeticFallEffectReady)return;
            float elapsed=view.CosmeticFallEffectElapsed;
            bool grounded = ownDeath || kind == CharacterSkinKillKind.NutcrackerHats;
            if(elapsed >= (grounded ? GroundDuration : PostDefeatDuration)){Cancel();return;}
            if(!started){started=true;ground=view.VisibleGroundWorldPosition;}
            Sample(elapsed, grounded);
        }
        void Sample(float elapsed, bool grounded)
        {
            float t = Mathf.Clamp01(elapsed / (grounded ? GroundSettle : PostDefeatDuration));
            prop.enabled=true;
            if(ownDeath)
            {
                prop.transform.position=ground+Vector3.up*(width*.08f*Mathf.SmoothStep(0,1,t));
                prop.transform.localScale=flameScale*Mathf.Lerp(.35f,1,Mathf.SmoothStep(0,1,t));
            }
            else if(kind==CharacterSkinKillKind.NutcrackerHats)
            {
                prop.transform.position=ground+Vector3.up*(width*(.08f+hatsLift*2f*t*(1f-t)));
                prop.transform.localScale=flameScale*Mathf.Lerp(.38f,1.05f,Mathf.SmoothStep(0,1,t));
                prop.transform.localRotation=Quaternion.Euler(0,0,Mathf.Sin(t*Mathf.PI)*9);
            }
            else
            {
                prop.transform.position=ground+new Vector3(Mathf.Sin(t*Mathf.PI*2)*width*.035f,width*(.15f+soulRise*t),0);
                prop.transform.localScale=Vector3.Scale(flameScale,new Vector3(1+.075f*Mathf.Sin(t*18),Mathf.Lerp(.25f,1.08f,Mathf.Clamp01(t/.48f)),1));
            }
            float reveal=view.Renderer!=null&&view.Renderer.enabled?1-Mathf.Clamp01(view.Renderer.color.a):1;
            float opacity = grounded ? GroundOpacity(elapsed, GroundSettle) :
                1f - Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - fadeStart) / (1 - fadeStart)));
            prop.color=new Color(1,1,1,reveal*Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/(PostDefeatDuration*.12f)))*opacity);
        }
        public void Cancel()
        {
            Release();
            if(Application.isPlaying)Destroy(gameObject);else DestroyImmediate(gameObject);
        }
        void Release()
        {
            if(released)return;released=true;
            if(prop!=null)prop.enabled=false;
            current=null;
        }
        void OnDisable()=>Release();
        void OnDestroy()=>Release();
    }
}
