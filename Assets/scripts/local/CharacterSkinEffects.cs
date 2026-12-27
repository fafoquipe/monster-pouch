using System;
using System.Collections;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    public static class CharacterSkinEffects
    {
        static Material spriteMaterial;
        // Same authored unlit material as character bodies; default URP sprites require scene lights.
        // A shared resource avoids per-effect material instances and keeps every prop visible.
        internal static Material SpriteMaterial => spriteMaterial != null ? spriteMaterial :
            (spriteMaterial = Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial"));
        static readonly string[] effectNames={"gift-closed","gift-flight","gift-open","gift-confetti",
            "dragon-death","dragon-defeat","santa-death","santa-defeat","floru-tree-idle","floru-tree-bloom",
            "floru-death","floru-defeat","gold-spark","dragon-scale","snowflake","fir-sprig"};
        static readonly string[] brolEffectNames={"brol-tree-idle","brol-tree-twinkle","brol-death","brol-defeat"};
        // Cache names, never sprites/owners. Directions is public and mutable: refresh a changed entry.
        static readonly string[] dashDirections=new string[8];
        static readonly string[,] dashNames=new string[8,2];
        static Sprite Effect(int index)=>index>=0&&index<effectNames.Length?
            CharacterSkinArtwork.SpriteAt("MonsterPouch/CharacterSkins/effects",effectNames[index]):null;
        static Sprite Brol(int index)=>CharacterSkinArtwork.SpriteAt("MonsterPouch/CharacterSkins/brol-decorated/effects",
            brolEffectNames[Mathf.Clamp(index,0,3)]);
        static Sprite Wudo(bool defeat)=>CharacterSkinArtwork.SpriteAt("MonsterPouch/CharacterSkins/wudo-nutcracker/effects",defeat?"wudo-defeat":"wudo-death");
        public static Sprite ReflectionGuard(CharacterSkin skin)
            =>skin?.Id=="bugrum-santa-claus" && skin.CharacterId=="bugaloo"?Effect(0):null;
        public static Sprite ReflectedProjectile(CharacterSkin skin)
        {
            if(skin?.Id!="bugrum-santa-claus" || skin.CharacterId!="bugaloo")return null;
            var gift=Effect(1);
            // Trimmed atlas frame with a four-pixel transparent safety border.
            if(gift!=null)ProjectileVisualSizing.RegisterAuthoredBounds(gift,new Rect(4f/214,4f/168,206f/214,160f/168));
            return gift;
        }
        public static Sprite Prop(CharacterSkin skin,int phase)
        {
            if(skin?.Id=="floru-christmas-tree")return Effect(8+Mathf.Clamp(phase,0,1));
            if(skin?.Id=="brol-decorated")return Brol(Mathf.Clamp(phase,0,1));
            if(skin?.Id=="wudo-nutcracker")return CharacterSkinArtwork.SummonPose(skin,UnitFacing.South,phase<=0?"idle":"breath");
            return null;
        }
        public static Sprite DragonDash(UnitFacing facing,float progress)
        {
            if((int)facing<0||(int)facing>7)return null;
            int phase=Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(progress)*4),0,3)%2;
            int direction=(int)facing;string name=CharacterSkinArtwork.Directions[direction];
            if(dashNames[direction,0]==null||!string.Equals(dashDirections[direction],name,StringComparison.Ordinal))
            {
                dashDirections[direction]=name;
                dashNames[direction,0]=name+"-dash-0";dashNames[direction,1]=name+"-dash-1";
            }
            return CharacterSkinArtwork.SpriteAt("MonsterPouch/CharacterSkins/pombu-dragon/dash",
                dashNames[direction,phase]);
        }
        public static Sprite Death(CharacterSkin skin)
        {
            switch(skin?.Id){case "pombu-dragon":return Effect(4);case "bugrum-santa-claus":return Effect(6);
                case "floru-christmas-tree":return Effect(10);case "brol-decorated":return Brol(2);case "wudo-nutcracker":return Wudo(false);default:return null;}
        }
        public static Sprite Defeat(CharacterSkin skin)
        {
            switch(skin?.Id){case "pombu-dragon":return Effect(5);case "bugrum-santa-claus":return Effect(7);
                case "floru-christmas-tree":return Effect(11);case "brol-decorated":return Brol(3);case "wudo-nutcracker":return Wudo(true);default:return null;}
        }
        static SpriteRenderer Renderer(string name,Transform parent,Sprite sprite,Vector3 position,float width,int order)
        {
            if(sprite==null||parent==null)return null;
            var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.position=position;
            var renderer=go.AddComponent<SpriteRenderer>();renderer.sharedMaterial=SpriteMaterial;renderer.sprite=sprite;renderer.sortingOrder=order;
            float size=Mathf.Max(.001f,sprite.bounds.size.x);go.transform.localScale=Vector3.one*Mathf.Max(.001f,width)/size;
            return renderer;
        }
        static float Delta(Func<float> delta){float d=delta==null?Time.deltaTime:delta();return float.IsNaN(d)||float.IsInfinity(d)?0:Mathf.Max(0,d);}
        // Call once from the existing Died event. Does not call Die, damage, heal, destroy an actor or spawn a summon.
        public static IEnumerator PlayDeath(Transform layer,CharacterSkin skin,Vector3 ground,float width,int order,Func<float> delta,Func<bool> current)
        {return Puff(layer,Death(skin),ground,width,order,.62f,false,delta,current);}
        // Separate once-per-round presentation event; surviving losers may show this without dying.
        public static IEnumerator PlayDefeat(Transform layer,CharacterSkin skin,Vector3 ground,float width,int order,Func<float> delta,Func<bool> current)
        {return Puff(layer,Defeat(skin),ground,width,order,.85f,true,delta,current);}
        static IEnumerator Puff(Transform layer,Sprite sprite,Vector3 ground,float width,int order,float duration,bool falling,Func<float> delta,Func<bool> current)
        {
            var renderer=Renderer(falling?"skin-round-defeat":"skin-unit-death",layer,sprite,ground,width,order);if(renderer==null)yield break;
            var rest=renderer.transform.localScale;float elapsed=0;
            float end=duration + CharacterSkinKillPlayer.GroundHold + CharacterSkinKillPlayer.GroundFade;
            try
            {
                while(renderer!=null&&elapsed<end&&(current==null||current()))
                {
                    float t=Mathf.Clamp01(elapsed/duration);
                    renderer.transform.position=ground+Vector3.up*(falling?Mathf.Lerp(width*.55f,0,1-(1-t)*(1-t)):width*.15f*t);
                    renderer.transform.localScale=rest*(falling?1:Mathf.Lerp(.35f,1,t));
                    renderer.color=new Color(1,1,1,CharacterSkinKillPlayer.GroundOpacity(elapsed,duration));
                    elapsed+=Delta(delta);yield return null;
                }
            }
            finally{if(renderer!=null)UnityEngine.Object.Destroy(renderer.gameObject);}
        }
        // Pombu's existing DashStarted is his Super presentation trigger. These three gifts
        // follow its authorized polyline; they have NO colliders, target selection or impact callbacks.
        public static IEnumerator GiftVolley(Transform layer,Vector3 from,Vector3 through,Vector3 to,float duration,float width,int order,Func<float> delta,Func<bool> current)
        {
            if(layer==null||duration<=0||float.IsNaN(duration)||float.IsInfinity(duration))yield break;
            var gifts=new SpriteRenderer[3];var scales=new Vector3[3];
            for(int i=0;i<3;i++){gifts[i]=Renderer("pombu-super-gift-"+i,layer,Effect(0),from,width*.28f,order+i);if(gifts[i]!=null)scales[i]=gifts[i].transform.localScale;}
            float first=Vector3.Distance(from,through),total=first+Vector3.Distance(through,to),split=total>.001f?first/total:.5f;
            Vector3 Path(float t)=>t<=split?Vector3.Lerp(from,through,split>.001f?t/split:1):Vector3.Lerp(through,to,1-split>.001f?(t-split)/(1-split):1);
            float elapsed=0;
            var headings=new ProjectileFlightHeading[gifts.Length];
            Vector3 FlightPoint(float phase)=>Path(phase)+Vector3.up*(width*(.18f+.55f*Mathf.Sin(phase*Mathf.PI)));
            try
            {
                while(elapsed<duration&&(current==null||current()))
                {
                    // Consecutive gifts often share a frame. Reuse only within this synchronous sample;
                    // the next sample still sees atlas Clear/reload and destroyed or replaced sprites.
                    int previousFrame=-1;Sprite frameSprite=null;
                    for(int i=0;i<3;i++)
                    {
                        var gift=gifts[i];if(gift==null)continue;float start=i*.12f;
                        float t=Mathf.Clamp01((elapsed/duration-start)/(1-start));gift.enabled=elapsed/duration>=start;
                        int frame=t<.70f?1:t<.88f?2:3;
                        if(frame!=previousFrame){frameSprite=Effect(frame);previousFrame=frame;}
                        gift.sprite=frameSprite;
                        gift.transform.position=FlightPoint(t);
                        // World-space sprites and this flight share the XY plane: aligning
                        // their actual world displacement also aligns its camera projection.
                        // The flight frame trails ribbon to the left. In-hand art stays upright.
                        if(gift.enabled)
                        {
                            var tangent=headings[i].HasSample ? Vector3.zero : FlightPoint(Mathf.Min(1,t+.001f))-FlightPoint(Mathf.Max(0,t-.001f));
                            float angle=headings[i].Sample(gift.transform.position,tangent,frame==1?0:90);
                            gift.transform.rotation=Quaternion.Euler(0,0,angle);
                        }
                        gift.transform.localScale=scales[i]*(t<.88f?1:Mathf.Lerp(1,1.35f,(t-.88f)/.12f));
                        gift.color=new Color(1,1,1,t<.88f?1:1-(t-.88f)/.12f);
                    }
                    elapsed+=Delta(delta);yield return null;
                }
            }
            finally{foreach(var gift in gifts)if(gift!=null)UnityEngine.Object.Destroy(gift.gameObject);}
        }
    }
}
