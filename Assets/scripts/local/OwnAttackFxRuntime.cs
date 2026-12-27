using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Called by existing owners. Optional source adds one soft UI aura, never combat events.
    public static class OwnAttackFxRuntime
    {
        sealed class Entry { public EightDirectionAttackFxLibrary Library; public int Users; }
        static readonly Dictionary<string,Entry> loaded=new Dictionary<string,Entry>(StringComparer.Ordinal);
        static readonly HashSet<string> absent=new HashSet<string>(StringComparer.Ordinal);
        public static int LoadedActionCount=>loaded.Count;
        public sealed class Lease : IDisposable
        {
            internal string Key; internal EightDirectionAttackFxLibrary Library;
            public EightDirectionAttackFxClip Clip(string layer)=>Library?.Get(Unit,Action,layer);
            public string Unit,Action;
            public Sprite[] DirectionFrames(string layer,Vector3 direction)
            {
                var clip=Clip(layer);if(clip?.Frames==null||clip.Frames.Length!=64)return null;
                int facing=Facing(direction);var result=new Sprite[8];Array.Copy(clip.Frames,facing*8,result,0,8);return result;
            }
            public void Dispose()
            {
                if(Key==null)return;
                string released=Key;Key=null;Library=null;
                if(!loaded.TryGetValue(released,out var entry)||--entry.Users>0)return;
                loaded.Remove(released);
                var textures=new HashSet<Texture>();var sprites=new HashSet<Sprite>();
                foreach(var clip in entry.Library.Clips)foreach(var sprite in clip.Frames)
                    if(sprite!=null){sprites.Add(sprite);textures.Add(sprite.texture);}
                // Every imported action owns distinct sheets. No global library pins all 44.
                foreach(var sprite in sprites)Resources.UnloadAsset(sprite);
                foreach(var texture in textures)Resources.UnloadAsset(texture);
                Resources.UnloadAsset(entry.Library);
            }
        }
        public static Lease Acquire(string unit,string action)
        {
            if(unit=="blotan"&&action!="attack")return null;
            string key=unit+"/"+action;
            if(absent.Contains(key))return null;
            if(!loaded.TryGetValue(key,out var entry))
            {
                var library=Resources.Load<EightDirectionAttackFxLibrary>("MonsterPouch/OwnAttackFx/"+key);
                if(library==null){absent.Add(key);return null;}
                entry=new Entry{Library=library};loaded.Add(key,entry);
            }
            entry.Users++;
            return new Lease{Key=key,Library=entry.Library,Unit=unit,Action=action};
        }
        public static int Facing(Vector3 direction)
        {
            if(direction.sqrMagnitude<.000001f)return 2;
            int index=Mathf.RoundToInt((90-Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg)/45);
            return (index%8+8)%8;
        }
        // Replaces one existing Image's artwork. Producer keeps authoritative position,
        // trajectory, visual slot size, lifespan and contact receipt.
        public static bool Apply(Image image,Lease lease,string layer,Vector3 direction,float progress,ProjectileVisualSlot slot=null)
        {
            var clip=lease?.Clip(layer);
            var sprite=clip?.Sample(Facing(direction),Mathf.Clamp(progress,0,.999999f));
            if(image==null||sprite==null)return false;
            var binding=image.GetComponent<OwnAttackFxBinding>();if(binding==null)binding=image.gameObject.AddComponent<OwnAttackFxBinding>();
            var native=binding.CaptureNative(image);var old=native.Sprite;
            Vector2 fitted=old!=null?ProjectileVisualGeometry.Fit(native.Size,old.rect.size,native.Preserve):native.Size;
            ProjectileVisualSizing.TryVisibleRect(slot,old,out var visible);
            if(visible.width<=0||visible.height<=0)visible=new Rect(0,0,1,1);
            var scale=native.Scale;
            float current=Mathf.Max(fitted.x*visible.width*Mathf.Abs(scale.x),fitted.y*visible.height*Mathf.Abs(scale.y));
            int index=Facing(direction)*8+Mathf.Min(7,Mathf.FloorToInt(Mathf.Clamp(progress,0,.999999f)*8));
            var next=clip.VisibleRects!=null&&clip.VisibleRects.Length==64?clip.VisibleRects[index]:new Rect(0,0,.5f,.5f);
            float oldRotation=native.Rotation.eulerAngles.z;
            image.sprite=sprite;image.preserveAspect=false;
            float baked=clip.Directional?90-Facing(direction)*45:0;
            bool flight=layer=="flight"||layer=="mars"||layer=="moon";
            if(flight)
            {
                // Keep independent opaque axes: Alvora's wide note must not become a round orb.
                var extent=new Vector2(fitted.x*visible.width*Mathf.Abs(scale.x),fitted.y*visible.height*Mathf.Abs(scale.y));
                float c=Mathf.Abs(Mathf.Cos(baked*Mathf.Deg2Rad)),s=Mathf.Abs(Mathf.Sin(baked*Mathf.Deg2Rad));
                var oriented=new Vector2(c*extent.x+s*extent.y,s*extent.x+c*extent.y);
                image.rectTransform.sizeDelta=new Vector2(oriented.x/Mathf.Max(.001f,next.width),oriented.y/Mathf.Max(.001f,next.height));
            }
            else image.rectTransform.sizeDelta=Vector2.one*current/Mathf.Max(.001f,Mathf.Max(next.width,next.height));
            image.rectTransform.localRotation=Quaternion.Euler(0,0,flight?oldRotation-baked:0);
            image.rectTransform.localScale=Vector3.one;
            binding.MarkOwn(image);
            return true;
        }
        // Native flight calibration only. Producers reset their poses each sample;
        // CaptureNative also makes repeated calls on the same sample idempotent.
        // Wudo's coin has its authored trail on +X. Aniku's reversal is deliberate.
        public static float OriginalFlightScale(string unit)=>unit=="anuik"?1.30f:1f;
        public static void CorrectOriginalFlight(Image image,string unit,Vector3 direction)
        {
            if(image==null||(unit!="anuik"&&unit!="kayon"))return;
            var binding=image.GetComponent<OwnAttackFxBinding>();
            if(binding==null)binding=image.gameObject.AddComponent<OwnAttackFxBinding>();
            var native=binding.CaptureNative(image);
            float angle=native.Rotation.eulerAngles.z;
            if(direction.sqrMagnitude>.000001f&&!float.IsNaN(direction.x)&&!float.IsNaN(direction.y)
                &&!float.IsInfinity(direction.x)&&!float.IsInfinity(direction.y))
                angle=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;
            image.rectTransform.localRotation=Quaternion.Euler(0,0,angle+180f);
            image.rectTransform.sizeDelta=native.Size*OriginalFlightScale(unit);
            binding.MarkOwn(image);
        }

        public static bool UsesOriginalProjectile(string unit,string layer)=>
            unit!="antidota"&&SmoothAttackFxCatalog.IsFlight(layer);

        public static bool ApplyBound(Image image,string unit,string action,string layer,Vector3 direction,float progress,ProjectileVisualSlot slot=null,BattleUnit source=null,Color? auraTint=null,float? auraProgress=null)
        {
            if(image==null)return false;
            // Keep the producers' original artwork and the special healing daisy.
            // Only Nidra's basic still uses the replacement. Contacts are independent.
            if(UsesOriginalProjectile(unit,layer)||unit=="antidota" && action=="special" && layer=="flight")
            {
                CorrectOriginalFlight(image,unit,direction);
                // Keep the pre-existing speed-aura footprint independent of the art enlargement.
                var nativeSize=image.rectTransform.sizeDelta/OriginalFlightScale(unit);
                var fitted=image.sprite!=null?ProjectileVisualGeometry.Fit(nativeSize,image.sprite.rect.size,image.preserveAspect):nativeSize;
                if(!ProjectileVisualSizing.TryVisibleRect(slot,image.sprite,out var bounds)||bounds.width<=0||bounds.height<=0)bounds=new Rect(0,0,1,1);
                var nativeScale=image.rectTransform.localScale;
                float extent=Mathf.Max(Mathf.Abs(fitted.x*nativeScale.x)*bounds.width,Mathf.Abs(fitted.y*nativeScale.y)*bounds.height);
                AttackSpeedAuraBinding.Sample(image,source,direction,auraProgress??progress,extent,auraTint);
                return false;
            }
            if(SmoothAttackFxCatalog.Supports(unit))return SmoothAttackFxRuntime.ApplyBound(image,unit,action,layer,direction,progress,slot,source,auraTint,auraProgress);
            var binding=image.GetComponent<OwnAttackFxBinding>();
            if(binding==null){if(absent.Contains(unit+"/"+action))return false;binding=image.gameObject.AddComponent<OwnAttackFxBinding>();}
            var lease=binding.Resolve(unit,action);
            if(lease==null)return false;
            string resolved=lease.Clip(layer)!=null?layer:layer=="impact"&&lease.Clip("activation")!=null?"activation":null;
            return resolved!=null&&Apply(image,lease,resolved,direction,progress,slot);
        }
    }
}
