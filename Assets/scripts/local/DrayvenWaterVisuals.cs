using System;
using UnityEngine;

namespace MonsterPouch.Local
{
    // One eight-frame water sheet, kept once per session. Pure visual sampling.
    public static class DrayvenWaterVisuals
    {
        static Sprite[] flight,impact;
        static readonly Rect[] flightBounds={new Rect(.2657658f,.2905405f,.5472973f,.4121622f),new Rect(.2076749f,.2905405f,.6117381f,.4099099f),new Rect(.1373874f,.2905405f,.6869369f,.4121622f),new Rect(.0564334f,.2905405f,.778781f,.4121622f)};
        static readonly Rect[] impactBounds={new Rect(.1689189f,.1580135f,.6576577f,.4740406f),new Rect(.1467269f,.1580135f,.7065463f,.6862302f),new Rect(.1171171f,.1557562f,.7545045f,.6139955f),new Rect(.1128668f,.1647856f,.758465f,.48307f)};
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){flight=impact=null;}
        public static bool Available
        {
            get
            {
                if(flight==null)
                {
                    var sprites=Resources.LoadAll<Sprite>("MonsterPouch/Eronya/Aquarion/VFX/drayven-water-v3");
                    flight=new Sprite[4];impact=new Sprite[4];
                    for(int i=0;i<4;i++)
                    {
                        string f="drayven-flight-0"+i,h="drayven-impact-0"+i;
                        flight[i]=Array.Find(sprites,s=>s.name==f);impact[i]=Array.Find(sprites,s=>s.name==h);
                        if(flight[i]!=null)ProjectileVisualSizing.RegisterAuthoredBounds(flight[i],flightBounds[i]);
                        if(impact[i]!=null)ProjectileVisualSizing.RegisterAuthoredBounds(impact[i],impactBounds[i]);
                    }
                    if(Array.Exists(flight,s=>s==null)||Array.Exists(impact,s=>s==null))Debug.LogError("Import all eight Drayven water v3 slices before visual acceptance.");
                }
                for(int i=0;i<4;i++)if(flight[i]==null||impact[i]==null)return false;
                return true;
            }
        }
        public static ProjectileVisualPose Sample(bool contact,float seconds,float cellPixels,float cellWidth,float angle=0)
        {
            if(!Available)return new ProjectileVisualPose(null,Vector2.zero);
            float phase=Mathf.Clamp01(seconds/.38f);
            int index=contact?Mathf.Min(3,Mathf.FloorToInt(phase*4)):Mathf.FloorToInt(Mathf.Max(0,seconds)*12)%4;
            var sprite=(contact?impact:flight)[index];var bounds=(contact?impactBounds:flightBounds)[index];
            float major=Mathf.Max(sprite.rect.width*bounds.width,sprite.rect.height*bounds.height);
            var size=sprite.rect.size*(Mathf.Max(0,cellPixels*cellWidth)/Mathf.Max(.001f,major));
            return new ProjectileVisualPose(sprite,size,true){Rotation=angle,Offset=ProjectileFlightRendering.CenterOffset(bounds,size,angle),
                Color=new Color(1,1,1,contact?1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,1,phase)):1)};
        }
    }
}
