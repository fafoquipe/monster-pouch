using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    public static class CharacterSkinArtwork
    {
        public static readonly string[] PoseNames={"idle","breath","basic-windup","basic-hit","main-windup","main-hit","hop","down"};
        public static readonly string[] Directions={"north","north-east","east","south-east","south","south-west","west","north-west"};
        static readonly Dictionary<string,Dictionary<string,Sprite>> atlases=new Dictionary<string,Dictionary<string,Sprite>>(StringComparer.Ordinal);
        static readonly Dictionary<string,Sprite> singleSprites=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        static readonly string[] summonPoseNames={"idle","breath","attack","down"};
        static readonly Dictionary<UnitArt,CharacterSkin> variants=new Dictionary<UnitArt,CharacterSkin>();
        static readonly Dictionary<(UnitArt,string),UnitArt> menuResolved=new Dictionary<(UnitArt,string),UnitArt>();
        static readonly HashSet<UnitArt> menuOnly=new HashSet<UnitArt>();
        static readonly Dictionary<(UnitArt,string),UnitArt> resolved=new Dictionary<(UnitArt,string),UnitArt>();
        public static Sprite SpriteAt(string path,string spriteName)
        {
            if(!atlases.TryGetValue(path,out var atlas))
            {
                atlas=new Dictionary<string,Sprite>(StringComparer.Ordinal);
                foreach(var sprite in Resources.LoadAll<Sprite>(path))if(sprite!=null)atlas[sprite.name]=sprite;
                atlases[path]=atlas;
            }
            return atlas.TryGetValue(spriteName,out var found)?found:null;
        }
        public static Sprite Pose(CharacterSkin skin,UnitFacing facing,string pose)=>skin==null||(int)facing<0||(int)facing>7||Array.IndexOf(PoseNames,pose)<0?null:
            SpriteAt(skin.ResourceRoot+"atlas",Directions[(int)facing]+"-"+pose);
        // Cache only live resource sprites. Missing/destroyed assets retry; Clear invalidates both loaders.
        static Sprite SingleSprite(string path)
        {
            if(singleSprites.TryGetValue(path,out var sprite)&&sprite!=null)return sprite;
            sprite=Resources.Load<Sprite>(path);
            if(sprite!=null)singleSprites[path]=sprite;else singleSprites.Remove(path);
            return sprite;
        }
        public static Sprite Icon(CharacterSkin skin)=>skin==null?null:SingleSprite(skin.ResourceRoot+"icon");
        public static Sprite Preview(CharacterSkin skin)=>skin==null?null:SingleSprite(skin.ResourceRoot+"preview");
        // Menu-only helpers. Do not replace the shared CharacterUiArtwork accessors: combat/rival
        // portraits also use them and must not inherit the local player's cosmetic preference.
        public static Sprite MenuIcon(string characterId,Sprite original)=>Icon(CharacterSkinRuntime.Selection?.Selected(characterId))??original;
        public static Sprite MenuPortrait(string characterId,Sprite original)=>Preview(CharacterSkinRuntime.Selection?.Selected(characterId))??original;
        public static bool IsVariant(UnitArt art)=>art!=null&&variants.ContainsKey(art);
        public static CharacterSkin Variant(UnitArt art)=>art!=null&&variants.TryGetValue(art,out var value)?value:null;
        // Menus use the same high-resolution illustration family for base and costume.
        public static Sprite MenuIllustration(UnitArt art)=>Preview(Variant(art))??PlayableMenuIdle.Illustration(art?.Id);
        public static Sprite BaseIllustration(string characterId)=>PlayableMenuIdle.Illustration(characterId)??CharacterUiArtwork.Portrait(characterId);
        public static float MenuActionFit(UnitArt art,Rect frame,float contextScale,Sprite displayed=null)
        {
            if(!IsVariant(art))return 1;
            var original=art.CosmeticSizeReference??art;
            var basis=original.Idle(UnitFacing.South);var idle=art.Idle(UnitFacing.South);
            if(basis==null||idle==null)return 1;
            var b=basis.bounds;
            float fit=Mathf.Min(frame.width*.94f/Mathf.Max(.001f,b.size.x),frame.height*.94f/Mathf.Max(.001f,b.size.y));
            var originalBody=CharacterSkinBodyRegistration.TryCombatBaseBounds(original,out var registered)?registered:b;
            var costumeBody=UnitVisibleGeometry.TryBounds(art.Id,idle,out var visible)?visible:idle.bounds;
            if(displayed!=null&&displayed==Preview(Variant(art))&&CharacterSkinBodyRegistration.TryMenu(Variant(art),out _,out _,out var menuBody,out _))costumeBody=menuBody;
            return fit*Mathf.Max(.01f,contextScale)*originalBody.size.y/Mathf.Max(.001f,costumeBody.size.y);
        }
        public static bool Complete(CharacterSkin skin)
        {
            foreach(UnitFacing facing in Enum.GetValues(typeof(UnitFacing)))foreach(var pose in PoseNames)
                if(Pose(skin,facing,pose)==null)return false;
            return Icon(skin)!=null&&Preview(skin)!=null;
        }
        public static UnitArt ResolveSelected(UnitArt source)=>Resolve(source,CharacterSkinRuntime.Selection?.Selected(source?.Id));
        // Menu cards/figures load only the current high-resolution preview. They do
        // not validate/load every combat pose or warm five atlas textures on a shelf.
        public static UnitArt ResolveMenuSelected(UnitArt source)
            =>ResolveMenu(source,CharacterSkinRuntime.Selection?.Selected(source?.Id));
        internal static UnitArt ResolveMenu(UnitArt source,CharacterSkin skin)
        {
            if(source==null||Variant(source)!=null)return source;
            if(skin?.CharacterId!=source.Id||Preview(skin)==null)return source;
            if(menuResolved.TryGetValue((source,skin.Id),out var cached))return cached;
            var art=CharacterSkinArtCopy.Copy(source);art.CosmeticSizeReference=source;
            variants[art]=skin;menuOnly.Add(art);menuResolved[(source,skin.Id)]=art;return art;
        }
        // Copy already deep-cloned these clips. Reuse that private copy before replacing its poses.
        // Retain the previous clone path as a fallback if the whole-art copy has no private clip.
        static UnitDirectionalAnimation CopiedAnimation(UnitArt source,UnitDirectionalAnimation[] copies,int index)
        {
            var original=source.Animation((UnitFacing)index);
            if(original==null)return new UnitDirectionalAnimation();
            var copy=copies!=null&&index<copies.Length?copies[index]:null;
            return copy!=null&&!ReferenceEquals(copy,original)?copy:
                JsonUtility.FromJson<UnitDirectionalAnimation>(JsonUtility.ToJson(original));
        }
        // Replace only the sprite contents of a source clip; keep its length/empty state,
        // contact frame and all authored rates/motion settings. No costume-only actions.
        static Sprite[] FramesLike(Sprite[] source,Sprite before,Sprite contact,Sprite after,int contactFrame=-1)
        {
            if(source==null)return null;
            var frames=new Sprite[source.Length];
            int at=contactFrame<0?Mathf.Max(1,source.Length/2):Mathf.Clamp(contactFrame,0,Mathf.Max(0,source.Length-1));
            for(int i=0;i<frames.Length;i++)frames[i]=i==at?contact:i<at?before:i==frames.Length-1?after:contact;
            return frames;
        }
        // No global catalog mutation; rivals must be resolved from their own verified cosmetic snapshot.
        public static UnitArt Resolve(UnitArt source,CharacterSkin skin)
        {
            if(source==null||skin==null||source.Id!=skin.CharacterId)return source;
            if(menuOnly.Contains(source))source=source.CosmeticSizeReference??source;
            if(Variant(source)?.Id==skin.Id)return source;
            if(resolved.TryGetValue((source,skin.Id),out var cached))return cached;
            if(!Complete(skin))return source;
            var art=CharacterSkinArtCopy.Copy(source);
            art.CosmeticSizeReference=source.CosmeticSizeReference??source;
            var inheritedAnimations=art.DirectionalAnimations;
            art.DirectionalAnimations=new UnitDirectionalAnimation[8];art.IdleDirections=new Sprite[8];art.AttackDirections=new Sprite[8];
            art.WalkRigs=new UnitSpriteRig[8];
            // Timings, motion kind and every size percentage remain inherited from the character.
            for(int i=0;i<8;i++)
            {
                var f=(UnitFacing)i;
                var clip=CopiedAnimation(source,inheritedAnimations,i);
                var idle=Pose(skin,f,"idle");var breath=Pose(skin,f,"breath");var hop=Pose(skin,f,"hop");
                clip.Idle=FramesLike(clip.Idle,idle,breath,idle);
                clip.Move=FramesLike(clip.Move,idle,hop,idle);
                clip.HopLeft=FramesLike(clip.HopLeft,idle,hop,idle);clip.HopRight=FramesLike(clip.HopRight,idle,hop,idle);
                clip.Attack=FramesLike(clip.Attack,Pose(skin,f,"basic-windup"),Pose(skin,f,"basic-hit"),idle,clip.AttackContactFrame);
                clip.Special=FramesLike(clip.Special,Pose(skin,f,"main-windup"),Pose(skin,f,"main-hit"),idle);
                clip.Death=FramesLike(clip.Death,Pose(skin,f,"down"),Pose(skin,f,"down"),Pose(skin,f,"down"));
                clip.Revive=FramesLike(clip.Revive,Pose(skin,f,"down"),idle,idle);
                clip.OpeningJump=FramesLike(clip.OpeningJump,idle,hop,idle);
                clip.Tunnel=FramesLike(clip.Tunnel,Pose(skin,f,"down"),hop,idle);
                clip.FlipX=clip.MoveFlipX=clip.SpecialFlipX=false;
                art.DirectionalAnimations[i]=clip;art.IdleDirections[i]=idle;art.AttackDirections[i]=Pose(skin,f,"basic-hit");
            }
            art.Portrait=art.IdleDirections[(int)UnitFacing.South];
            var sourceIdle=source.Idle(UnitFacing.South);
            art.HasCosmeticBodyReference=CharacterSkinBodyRegistration.TryCombatBaseBounds(art.CosmeticSizeReference,out var registeredBody);
            var sourceBody=art.HasCosmeticBodyReference?registeredBody:sourceIdle!=null&&UnitVisibleGeometry.TryBounds(source.Id,sourceIdle,out var originalBounds)?originalBounds:sourceIdle!=null?sourceIdle.bounds:art.Portrait.bounds;
            art.CosmeticCanonicalBodyBounds=sourceBody;
            var costumeBody=UnitVisibleGeometry.TryBounds(art.Id,art.Portrait,out var costumeBounds)?costumeBounds:art.Portrait.bounds;
            art.ReferencePixelWidth=source.ReferencePixelWidth*(art.Portrait.pixelsPerUnit/Mathf.Max(.001f,source.Portrait?.pixelsPerUnit??100f))*costumeBody.size.y/Mathf.Max(.001f,sourceBody.size.y);
            art.FootPivot=Vector2.zero;
            if(source.VitalsHeadAnchor!=Vector2.zero)
                {
                float ratio=costumeBody.size.y/Mathf.Max(.001f,sourceBody.size.y);
                art.VitalsHeadAnchor=new Vector2(source.VitalsHeadAnchor.x*ratio,
                    costumeBody.min.y+(source.VitalsHeadAnchor.y-sourceBody.min.y)*ratio);
            }
            variants[art]=skin;resolved[(source,skin.Id)]=art;return art;
        }
        // Keep the designer's durations and speeds; substitute only visual poses in the runtime copy.
        public static CharacterAnimationSet Animations(CharacterAnimationSet source,CharacterSkin skin)
        {
            if(source==null||skin==null)return source;
            var copy=JsonUtility.FromJson<CharacterAnimationSet>(JsonUtility.ToJson(source));
            void Set(CharacterActionAnimation clip,bool basic)
            {
                if(clip?.DirectionalClips==null)return;
                for(int i=0;i<clip.DirectionalClips.Length&&i<8;i++)
                {
                    var direction=clip.DirectionalClips[i];if(direction==null)continue;
                    direction.Frames=FramesLike(direction.Frames,
                        Pose(skin,(UnitFacing)i,basic?"basic-windup":"main-windup"),
                        Pose(skin,(UnitFacing)i,basic?"basic-hit":"main-hit"),Pose(skin,(UnitFacing)i,"idle"));
                }
            }
            Set(copy.Basic,true);Set(copy.Main,false);Set(copy.Passive,false);
            if(copy.Tricks!=null)foreach(var trick in copy.Tricks)Set(trick,false);
            return copy;
        }
        public static UnitArt Summon(UnitArt source,CharacterSkin owner)
        {
            bool flo=owner?.Id=="floru-christmas-tree"&&source?.Id=="flower";
            bool brol=owner?.Id=="brol-decorated"&&source?.Id==MonsterPouch.Gameplay.Match.BrolReworkDefinition.Tree;
            bool wudo=owner?.Id=="wudo-nutcracker"&&source?.Id=="dummy";
            if(!flo&&!brol&&!wudo)return source;
            if(resolved.TryGetValue((source,owner.Id),out var cached))return cached;
            if(wudo)for(int d=0;d<8;d++)foreach(string pose in summonPoseNames)
                if(SummonPose(owner,(UnitFacing)d,pose)==null)return source;
            var first=CharacterSkinEffects.Prop(owner,0);var second=CharacterSkinEffects.Prop(owner,1);if(first==null||second==null)return source;
            var art=CharacterSkinArtCopy.Copy(source);art.Portrait=first;art.ReferencePixelWidth=first.rect.width;
            if(flo||brol)art.IdleMotionAmount=0;
            var inheritedAnimations=art.DirectionalAnimations;
            art.FootPivot=Vector2.zero;
            art.IdleDirections=new Sprite[8];art.AttackDirections=new Sprite[8];art.DirectionalAnimations=new UnitDirectionalAnimation[8];art.WalkRigs=new UnitSpriteRig[8];
            for(int i=0;i<8;i++)
            {
                var idle=wudo?SummonPose(owner,(UnitFacing)i,"idle"):first;
                var breath=wudo?SummonPose(owner,(UnitFacing)i,"breath"):second;
                var attack=wudo?SummonPose(owner,(UnitFacing)i,"attack"):second;
                var down=wudo?SummonPose(owner,(UnitFacing)i,"down"):first;
                var clip=CopiedAnimation(source,inheritedAnimations,i);
                clip.Idle=flo||brol?new[]{idle}:FramesLike(clip.Idle,idle,breath,idle);
                if(wudo&&clip.Idle?.Length==0)clip.Idle=new[]{idle};
                clip.Move=FramesLike(clip.Move,idle,breath,idle);clip.HopLeft=FramesLike(clip.HopLeft,idle,breath,idle);clip.HopRight=FramesLike(clip.HopRight,idle,breath,idle);
                clip.Attack=new[]{idle,attack,idle};clip.AttackContactFrame=1;clip.Death=new[]{down};clip.Revive=new[]{down,idle};
                clip.Special=Array.Empty<Sprite>();clip.OpeningJump=clip.Tunnel=Array.Empty<Sprite>();clip.FlipX=clip.MoveFlipX=clip.SpecialFlipX=false;
                art.IdleDirections[i]=idle;art.AttackDirections[i]=attack;art.DirectionalAnimations[i]=clip;
            }
            if(source.Portrait!=null&&source.Portrait.bounds.size.y>0&&source.VitalsHeadAnchor!=Vector2.zero)
                art.VitalsHeadAnchor=source.VitalsHeadAnchor*(first.bounds.size.y/source.Portrait.bounds.size.y);
            art.AuthoredBodyMotion=true;art.PreferDirectionalClips=true;resolved[(source,owner.Id)]=art;return art;
        }
        public static Sprite SummonPose(CharacterSkin owner,UnitFacing facing,string pose)=>owner?.Id!="wudo-nutcracker"||(int)facing<0||(int)facing>7?null:
            SpriteAt(owner.ResourceRoot+"summons",Directions[(int)facing]+"-"+pose);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear(){atlases.Clear();singleSprites.Clear();variants.Clear();resolved.Clear();menuResolved.Clear();menuOnly.Clear();CharacterSkinBodyRegistration.Clear();}
    }
}
