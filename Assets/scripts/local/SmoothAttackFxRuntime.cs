using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public static class SmoothAttackFxRuntime
    {
        // Bounded cache: 44 small catalogs reference six shared atlases, never 44 large textures.
        // Deliberately retain these while playing to avoid texture unload/reload on every hit.
        static readonly Dictionary<string,SmoothAttackFxCatalog> catalogs=new Dictionary<string,SmoothAttackFxCatalog>(StringComparer.Ordinal);
        public static int CachedUnitCount=>catalogs.Count;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()=>catalogs.Clear();
        public static SmoothAttackFxCatalog Catalog(string unit)
        {
            if(!SmoothAttackFxCatalog.Supports(unit))return null;
            if(catalogs.TryGetValue(unit,out var result))return result;
            result=Resources.Load<SmoothAttackFxCatalog>("MonsterPouch/SmoothAttackFxV2/"+unit);
            catalogs[unit]=result;
            if(result==null)Debug.LogError("Missing smooth attack art: "+unit);
            else
            {
                foreach(string layer in new[]{"flight","impact","moon","moonImpact","beam","strand","tip","dust","shadow","speed","shield","damage","dashFlame","dashCore"})
                {var sprite=result.Resolve("attack",layer,out var rect);if(sprite!=null)ProjectileVisualSizing.RegisterAuthoredBounds(sprite,rect);}
                var special=result.Resolve("special","flight",out var bounds);
                if(special!=null)ProjectileVisualSizing.RegisterAuthoredBounds(special,bounds);
                var specialImpact=result.Resolve("special","impact",out var impactBounds);
                if(specialImpact!=null)ProjectileVisualSizing.RegisterAuthoredBounds(specialImpact,impactBounds);
            }
            return result;
        }
        public static Sprite Sprite(string unit,string layer="flight",string action="attack")
        {var art=Catalog(unit);return art==null?null:art.Resolve(action,layer,out _);}

        // Fit every opaque corner inside a known legacy footprint, even after rotation.
        public static Vector2 SizeWithinRadius(string unit,string layer,float radius)
        {
            var art=Catalog(unit);if(art==null)return Vector2.zero;
            var sprite=art.Resolve("attack",layer,out var visible);if(sprite==null)return Vector2.zero;
            float x=Mathf.Max(Mathf.Abs(visible.x-.5f),Mathf.Abs(visible.xMax-.5f))*sprite.rect.width;
            float y=Mathf.Max(Mathf.Abs(visible.y-.5f),Mathf.Abs(visible.yMax-.5f))*sprite.rect.height;
            return sprite.rect.size*(Mathf.Max(0,radius)/Mathf.Max(.001f,Mathf.Sqrt(x*x+y*y)));
        }

        public static float LegacyHammerRadius(float phase)
        {
            float t=Mathf.Clamp01(phase),radius=30.5f; // authored cracks: 29 + half 3px stroke
            if(t<1/1.7f)radius=Mathf.Max(radius,10+35*t+Mathf.Sqrt(3*3+1.5f*1.5f));
            for(int i=0;i<12;i++)
            {
                float angle=i*Mathf.PI*2/12;
                var position=new Vector2(Mathf.Cos(angle)*t*33,Mathf.Sin(angle)*t*15+Mathf.Sin(t*Mathf.PI)*(10+i%3*5));
                float side=i%2==0?5:3;
                radius=Mathf.Max(radius,position.magnitude+side*.7071068f);
            }
            return radius;
        }

        public static bool ApplyBound(Image image,string unit,string action,string layer,Vector3 direction,float progress,ProjectileVisualSlot slot=null,BattleUnit source=null,Color? auraTint=null,float? auraProgress=null)
        {
            var art=Catalog(unit);
            var sprite=art==null?null:art.Resolve(action,layer,out _);
            if(image==null||sprite==null)
            {
                // Known actors must never silently show an old pixel fallback after a broken import.
                if(image!=null&&SmoothAttackFxCatalog.Supports(unit))image.enabled=false;
                return false;
            }
            art.Resolve(action,layer,out var visible);
            var binding=image.GetComponent<SmoothAttackFxBinding>();
            if(binding==null)binding=image.gameObject.AddComponent<SmoothAttackFxBinding>();
            var native=binding.Capture(image);
            Vector2 fitted=native.Sprite!=null?ProjectileVisualGeometry.Fit(native.Size,native.Sprite.rect.size,native.Preserve):native.Size;
            ProjectileVisualSizing.TryVisibleRect(slot,native.Sprite,out var oldVisible);
            if(oldVisible.width<=0||oldVisible.height<=0)oldVisible=new Rect(0,0,1,1);
            if(visible.width<=0||visible.height<=0)visible=new Rect(0,0,1,1);
            float extent=Mathf.Max(fitted.x*oldVisible.width*Mathf.Abs(native.Scale.x),fitted.y*oldVisible.height*Mathf.Abs(native.Scale.y));
            // Keep the simulation owner's configured opaque maximum size, including zero/hide overrides.
            // Preserve the new material's aspect; a flower never becomes the shape of an old orb.
            float pixelExtent=Mathf.Max(sprite.rect.width*visible.width,sprite.rect.height*visible.height);
            Vector2 size=sprite.rect.size*(extent/Mathf.Max(.001f,pixelExtent));
            art.Sample(layer,progress,out var scale,out var twist,out var opacity);
            bool flight=SmoothAttackFxCatalog.IsFlight(layer);
            if(flight)
            {
                // The producer owns posture, spin and squash. A zero angle is
                // intentional upright art, not a missing direction to infer.
                scale=new Vector2(native.Scale.x,native.Scale.y);
                twist=0;
                if(native.Sprite==sprite)size=fitted;
                float animatedExtent=Mathf.Max(size.x*visible.width*Mathf.Abs(scale.x),size.y*visible.height*Mathf.Abs(scale.y));
                if(animatedExtent>.000001f)size*=extent/animatedExtent;
            }
            float heading=flight?native.Rotation.eulerAngles.z:0;
            image.sprite=sprite;image.preserveAspect=false;
            image.rectTransform.sizeDelta=size;
            image.rectTransform.localRotation=Quaternion.Euler(0,0,heading+twist);
            image.rectTransform.localScale=new Vector3(scale.x,scale.y,1);
            image.color=new Color(1,1,1,native.Color.a*opacity);
            binding.Mark(image);
            if(flight)AttackSpeedAuraBinding.Sample(image,source,direction,auraProgress??progress,extent,auraTint);
            else AttackSpeedAuraBinding.Clear(image);
            return true;
        }

        // Dedicated continuous surfaces retain their original endpoints, thickness and clock.
        public static void Segment(Image image,string unit,string layer)
        {
            var sprite=Sprite(unit,layer);
            if(image==null)return;
            if(sprite==null){image.enabled=false;return;}
            image.sprite=sprite;image.preserveAspect=false;image.color=Color.white;
            var art=Catalog(unit);art.Resolve("attack",layer,out var visible);
            if(visible.height>0&&visible.width>0)
                image.rectTransform.sizeDelta=new Vector2(image.rectTransform.sizeDelta.x/visible.width,image.rectTransform.sizeDelta.y/visible.height);
        }
    }
}
