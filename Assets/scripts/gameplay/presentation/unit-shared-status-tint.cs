using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        [SerializeField,Range(0,1)] float sharedEnrageMix=.60f;
        [SerializeField,Range(0,1)] float sharedImmovableMix=.72f;
        bool sharedEnrage,sharedImmovable,sharedMirror;float sharedEscalation;
        static readonly int MirrorTintId=Shader.PropertyToID("_SharedMirror");
        static readonly int PlacementLightId=Shader.PropertyToID("_PlacementLight");
        int placementLightCount;

        // A guided drag and a confirmed upgrade can illuminate the same figure.
        public void RetainPlacementLight()
        {
            if(++placementLightCount==1){sharedTintRevision++;RefreshSharedStatusMaterials(true);}
        }
        public void ReleasePlacementLight()
        {
            if(placementLightCount>0&&--placementLightCount==0){sharedTintRevision++;RefreshSharedStatusMaterials(true);}
        }
        int sharedTintRevision,sharedTintLateRevision=-1,sharedTintLateFrame=-1;
        sealed class StatusMaterialState {public Material Original,Variant;public MaterialPropertyBlock Block=new MaterialPropertyBlock();}
        readonly Dictionary<Renderer,StatusMaterialState> statusMaterialStates=new Dictionary<Renderer,StatusMaterialState>();
        static readonly Dictionary<Material,Material> statusMaterialVariants=new Dictionary<Material,Material>();
        static readonly int EnrageTintId=Shader.PropertyToID("_SharedEnrage"),GuardTintId=Shader.PropertyToID("_SharedGuard"),ScaleTintId=Shader.PropertyToID("_SharedScale");
        public static int SharedStatusMaterialCount=>statusMaterialVariants.Count;

        static Color SharedHueMix(Color source,Color hue,float amount)
        {
            float peak=Mathf.Max(source.r,Mathf.Max(source.g,source.b));
            Color result=Color.Lerp(source,hue*peak,amount);
            float after=Mathf.Max(result.r,Mathf.Max(result.g,result.b));
            result*=peak/Mathf.Max(.00001f,after);
            float beforeLum=source.r*.2126f+source.g*.7152f+source.b*.0722f;
            float afterLum=result.r*.2126f+result.g*.7152f+result.b*.0722f;
            if(afterLum>beforeLum)result*=beforeLum/Mathf.Max(.00001f,afterLum);
            else result=Color.Lerp(result,new Color(peak,peak,peak),Mathf.Clamp01((beforeLum-afterLum)/Mathf.Max(.00001f,peak-afterLum)));
            result.a=source.a;return result;
        }
        // CPU oracle for the same per-texel RGB palette operation used by the shaders.
        public static Color SharedStatusColor(Color source,bool enrage,bool immovable,float enrageMix=.60f,float immovableMix=.72f,float escalation=0)
        {
            if(immovable)return SharedHueMix(source,new Color(1,.67f,.055f),immovableMix);
            Color result=enrage?SharedHueMix(source,new Color(.20f,.025f,1),enrageMix):source;
            return escalation>0?SharedHueMix(result,new Color(1,.67f,.055f),.60f*Mathf.Clamp01(escalation)):result;
        }
        static Material StatusMaterial(Material original)
        {
            if(original==null)return null;
            if(statusMaterialVariants.TryGetValue(original,out var cached)&&cached!=null)return cached;
            string name=original.shader.name;
            string path=name=="MonsterPouch/Anuik Contour"?"SharedStatusAnuik":name=="MonsterPouch/Registered pose interpolation"?"SharedStatusPose":
                name=="Sprites/Default"||original==sharedSpriteMaterial?"SharedStatusSprite":null;
            if(path==null)return null; // Preserve an unknown actor shader intact.
            var shader=Resources.Load<Shader>("MonsterPouch/"+path);if(shader==null||!shader.isSupported)return null;
            var material=new Material(shader){name=original.name+" shared status palette",hideFlags=HideFlags.HideAndDontSave};
            material.CopyPropertiesFromMaterial(original);material.renderQueue=original.renderQueue;
            material.enableInstancing=original.enableInstancing;statusMaterialVariants[original]=material;return material;
        }
        bool CanShowSharedTint=>unit!=null&&unit.IsAlive&&!unit.IsUnderground&&!dead&&!reviving;
        void ApplyStatusMaterial(Renderer renderer,bool visible)
        {
            if(renderer==null)return;
            float enrage=visible&&sharedEnrage?sharedEnrageMix:0,guard=visible&&sharedImmovable?sharedImmovableMix:0,escalation=visible?sharedEscalation*.60f:0;
            bool mirror=sharedMirror&&visible;
            bool lit=placementLightCount>0&&visible;
            bool active=enrage>0||guard>0||escalation>0||mirror||lit;
            if(!statusMaterialStates.TryGetValue(renderer,out var state))
            {
                if(!active)return;
                statusMaterialStates[renderer]=state=new StatusMaterialState{Original=renderer.sharedMaterial};
            }
            if(active)
            {
                if(renderer.sharedMaterial!=state.Variant){state.Original=renderer.sharedMaterial;state.Variant=StatusMaterial(state.Original);}
                if(state.Variant==null)return;
                if(renderer.sharedMaterial!=state.Variant)renderer.sharedMaterial=state.Variant;
            }
            else if(renderer.sharedMaterial==state.Variant)renderer.sharedMaterial=state.Original;
            renderer.GetPropertyBlock(state.Block);
            state.Block.SetFloat(EnrageTintId,enrage);state.Block.SetFloat(GuardTintId,guard);state.Block.SetFloat(ScaleTintId,escalation);
            state.Block.SetFloat(MirrorTintId,mirror?.94f:0);
            state.Block.SetFloat(PlacementLightId,lit?1:0);
            renderer.SetPropertyBlock(state.Block);
        }
        void RefreshSharedStatusMaterials(bool late)
        {
            if(late&&sharedTintLateFrame==Time.frameCount&&sharedTintLateRevision==sharedTintRevision)return;
            bool eligible=CanShowSharedTint;
            ApplyStatusMaterial(body,eligible);ApplyStatusMaterial(torso,eligible);
            ApplyStatusMaterial(leftFoot,eligible);ApplyStatusMaterial(rightFoot,eligible);
            ApplyStatusMaterial(hammerJaw,eligible);ApplyStatusMaterial(hammerNeck,eligible);
            // Late reconciliation preserves the pose owner's UVs, textures and blend block.
            if(late)ApplyStatusMaterial(smoothPoseRenderer,eligible);
            if(late){sharedTintLateFrame=Time.frameCount;sharedTintLateRevision=sharedTintRevision;}
        }
        Color ApplySharedStatusTint(Color source){RefreshSharedStatusMaterials(false);return source;}
        public void SetSharedEnrage(bool active)
        {if(sharedEnrage!=active){sharedEnrage=active;sharedTintRevision++;}RefreshSharedStatusMaterials(true);}
        public void SetSharedImmovable(bool active)
        {if(sharedImmovable!=active){sharedImmovable=active;sharedTintRevision++;}RefreshSharedStatusMaterials(true);}
        public void SetSharedMirror(bool active)
        {if(sharedMirror!=active){sharedMirror=active;sharedTintRevision++;}RefreshSharedStatusMaterials(true);}
        public void SetSharedEscalation(float envelope)
        {envelope=Mathf.Clamp01(envelope);if(!Mathf.Approximately(sharedEscalation,envelope)){sharedEscalation=envelope;sharedTintRevision++;}RefreshSharedStatusMaterials(true);}
    }
}
