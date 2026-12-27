using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterMotionFigureGraphic:MaskableGraphic
    {
        CharacterMotionSet motion;CharacterDefinition character;CharacterActionAnimation profile;
        UnitArt presentationArt;CharacterAnimationSet presentationAnimations;
        uint idleSeed;
        float clock,actionClock;CharacterMotionAction action=CharacterMotionAction.Idle;Sprite frame,reference;
        public string CharacterId=>character?.Id??motion?.Id;
        public string CurrentPose{get;private set;}
        public Sprite CurrentSprite=>frame;
        public override Texture mainTexture=>frame!=null?frame.texture:Texture2D.whiteTexture;
        public bool Configure(string id)
        {
            character=CharacterUiArtwork.GetCharacter(id);idleSeed=CharacterIdleCadence.Seed(id,GetInstanceID());
            presentationArt=CharacterSkinArtwork.ResolveSelected(character?.Visuals);
            presentationAnimations=CharacterSkinArtwork.Animations(character?.Animations,CharacterSkinArtwork.Variant(presentationArt));
            bool directional=presentationArt?.PreferDirectionalClips==true;
            motion=directional?null:CharacterMotionCatalog.Load(id);
            reference=directional?presentationArt.Idle(PlayableMenuIdle.Facing):motion?.Sprite("idle",PlayableMenuIdle.Facing);
            if(reference==null)return false;
            clock=actionClock=0;action=CharacterMotionAction.Idle;profile=null;
            raycastTarget=false;Sample();return true;
        }
        public void Play(int index,string effectId)
        {
            action=index==-2?CharacterMotionAction.Basic:CharacterMotionAction.Main;actionClock=0;
            profile=presentationAnimations?.Resolve(character,effectId??(index==-2?"basic":null),index==-2);Sample();
        }
        void Update(){clock+=Time.unscaledDeltaTime;actionClock+=Time.unscaledDeltaTime;Sample();}
        void Sample()
        {
            bool directional=presentationArt?.PreferDirectionalClips==true;
            if(!directional&&motion==null)return;float duration=profile?.Duration(.95f)??.95f;
            var idle=CharacterIdleCadence.Sample(presentationArt,clock,idleSeed);
            var fallback=directional?presentationArt.Idle(PlayableMenuIdle.Facing):motion.Sprite("idle",PlayableMenuIdle.Facing);
            float gap=CharacterIdleCadence.Sample(presentationArt,0,idleSeed).Pause;
            float elapsed=Mathf.Repeat(actionClock,duration+gap);bool acting=action!=CharacterMotionAction.Idle&&elapsed<duration;
            var active=acting?action:CharacterMotionAction.Idle;float progress=elapsed/Mathf.Max(.01f,duration);
            Sprite next;var frames=profile?.Frames(PlayableMenuIdle.Facing);
            reference=fallback;
            if(acting&&frames?.Length>0){next=CharacterActionAnimation.Sample(frames,progress);CurrentPose="authored";}
            else if(directional)
            {
                var clip=presentationArt.Animation(PlayableMenuIdle.Facing);
                var poses=acting?(active==CharacterMotionAction.Basic?clip?.Attack:clip?.Special):clip?.Idle;
                next=poses?.Length>0?(acting?CharacterActionAnimation.Sample(poses,progress):poses[idle.Frame(poses.Length)]):fallback;
                CurrentPose=acting?"directional-action":idle.IsGesturing?"directional-gesture":"idle";
            }
            else{motion.Sample(PlayableMenuIdle.Facing,active,progress,idle.IllustrationClock,profile,out next,out _,out string pose);CurrentPose=pose;}
            if(!acting&&CharacterSkinArtwork.IsVariant(presentationArt))next=CharacterSkinArtwork.MenuIllustration(presentationArt)??next;
            if(next==null)next=fallback;if(frame==next)return;bool changed=frame==null||frame.texture!=next.texture;frame=next;SetVerticesDirty();if(changed)SetMaterialDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();if(frame==null||reference==null)return;var r=rectTransform.rect;var b=frame.bounds;var basis=reference.bounds;
            float scale=Mathf.Min(r.width*.94f/Mathf.Max(.001f,basis.size.x),r.height*.94f/Mathf.Max(.001f,basis.size.y))*(presentationArt?.GetSelectionScale()??1);
            if(CharacterSkinArtwork.IsVariant(presentationArt))scale=CharacterSkinArtwork.MenuActionFit(presentationArt,r,presentationArt.GetSelectionScale(),frame);
            Vector2 anchor=new Vector2(r.center.x,r.yMin);var uv=DataUtility.GetOuterUV(frame);
            mesh.AddVert(anchor+new Vector2(b.min.x,b.min.y)*scale,color,new Vector2(uv.x,uv.y));
            mesh.AddVert(anchor+new Vector2(b.min.x,b.max.y)*scale,color,new Vector2(uv.x,uv.w));
            mesh.AddVert(anchor+new Vector2(b.max.x,b.max.y)*scale,color,new Vector2(uv.z,uv.w));
            mesh.AddVert(anchor+new Vector2(b.max.x,b.min.y)*scale,color,new Vector2(uv.z,uv.y));
            mesh.AddTriangle(0,1,2);mesh.AddTriangle(2,3,0);
        }
    }
}
