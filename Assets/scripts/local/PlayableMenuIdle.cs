using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Interface figures keep their illustrated pose and the character's breathing cadence.
    public sealed class PlayableMenuIdle
    {
        public const UnitFacing Facing=UnitFacing.South;
        readonly UnitArt art;
        readonly CharacterMotionSet motion;
        readonly Sprite[] directional;
        readonly uint seed;
        readonly float menuSize;
        readonly bool registeredCostume;
        readonly Bounds canonicalIllustration,canonicalBody,costumeBody;
        public bool UsesBodyRegistration=>registeredCostume;
        public Sprite Reference {get;}
        public bool IsIllustrated {get;}
        internal bool MatchesIllustration(UnitArt source,string id)
            =>source!=null&&ReferenceEquals(art,source)&&IsIllustrated&&Reference!=null&&art.Id==id;
        public Bounds ReferenceBounds {get;}
        public Vector2 SourceFeet {get;}
        public float Width {get;private set;}
        public float Height {get;private set;}
        public string Id=>art.Id;
        public static Sprite Illustration(string id,UnitFacing facing=Facing)
        {
            if(string.IsNullOrEmpty(id))return null;
            if(facing==UnitFacing.SouthEast)return Resources.Load<Sprite>("MonsterPouch/UI/IllustratedIdles/"+id);
            return facing==Facing?Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/"+id):null;
        }
        public static Sprite FigureSprite(string id,UnitArt art,UnitFacing facing=Facing)=>Illustration(id,facing)??art?.Idle(facing);
        public PlayableMenuIdle(UnitArt value):this(value,true){}
        internal PlayableMenuIdle(UnitArt value,bool useMenuSelection)
        {
            if(useMenuSelection)value=CharacterSkinArtwork.ResolveMenuSelected(value);
            art=value;seed=CharacterIdleCadence.Seed(value?.Id);menuSize=MenuFigureRegistration.Size(value?.Id);
            var illustration=CharacterSkinArtwork.MenuIllustration(value);
            if(illustration!=null)
            {
                IsIllustrated=true;Reference=illustration;
                if(CharacterSkinBodyRegistration.TryMenu(CharacterSkinArtwork.Variant(value),out var canonical,out var originalBody,out var ownBody,out var feet))
                {
                    registeredCostume=true;canonicalIllustration=canonical.bounds;canonicalBody=originalBody;costumeBody=ownBody;
                    SourceFeet=feet;
                    ReferenceBounds=new Bounds(new Vector3(ownBody.center.x,(feet.y+ownBody.max.y)*.5f,0),new Vector3(ownBody.size.x,ownBody.max.y-feet.y,0));
                    Width=2*Mathf.Max(SourceFeet.x-ownBody.min.x,ownBody.max.x-SourceFeet.x);Height=ownBody.size.y;
                }
                else
                {
                    var bounds=illustration.bounds;
                    SourceFeet=MenuFigureRegistration.SourceFeet(value.Id,bounds);
                    // Anchor the visible sole, not the transparent border of an illustration.
                    bounds.SetMinMax(new Vector3(bounds.min.x,SourceFeet.y,bounds.min.z),bounds.max);
                    ReferenceBounds=bounds;
                    Width=2*Mathf.Max(SourceFeet.x-ReferenceBounds.min.x,ReferenceBounds.max.x-SourceFeet.x);Height=ReferenceBounds.size.y*1.015f;
                }
                return;
            }
            var illustrated=value?.PreferDirectionalClips==true?null:CharacterMotionCatalog.Load(value?.Id);
            // Combat requires a reference idle in this direction before it can
            // substitute any illustrated pose. Partial sets keep directional art.
            motion=illustrated?.Sprite("idle",Facing)!=null?illustrated:null;
            directional=value?.Animation(Facing)?.Idle;
            Reference=motion?.Sprite("idle",Facing)??value?.Idle(Facing);
            if(Reference==null)return;
            ReferenceBounds=Visible(Reference);
            SourceFeet=new Vector2(ReferenceBounds.center.x,ReferenceBounds.min.y);
            Include(Reference);
            if(motion!=null){Include(motion.Sprite("breath",Facing));}
            else if(directional!=null)foreach(var sprite in directional)Include(sprite);
            if(motion==null&&(directional==null||directional.Length<=1))Height*=1.015f;
        }
        Bounds Visible(Sprite sprite)=>UnitVisibleGeometry.TryBounds(Id,sprite,Facing,out var bounds)?bounds:sprite.bounds;
        void Include(Sprite sprite)
        {
            if(sprite==null)return;var b=Visible(sprite);
            Width=Mathf.Max(Width,2*Mathf.Max(Mathf.Abs(b.min.x-ReferenceBounds.center.x),Mathf.Abs(b.max.x-ReferenceBounds.center.x)));
            Height=Mathf.Max(Height,b.size.y);
        }
        public float Fit(Rect box,float contextScale)
        {
            if(registeredCostume)
            {
                // Reproduce the unchanged base illustration's fit, then map only its
                // anatomical body onto the costume. Accessories may extend beyond it.
                float inherited=box.height/Mathf.Max(.001f,canonicalIllustration.size.y*1.015f);
                float desired=Mathf.Min(inherited*.94f,inherited*.86f*Mathf.Max(.01f,contextScale)*menuSize);
                return desired*canonicalBody.size.y/Mathf.Max(.001f,costumeBody.size.y);
            }
            float fit=IsIllustrated?box.height/Mathf.Max(.001f,Height):
                Mathf.Min(box.width/Mathf.Max(.001f,Width),box.height/Mathf.Max(.001f,Height));
            // The body height sets menu scale. Wide equipment does not shrink its owner;
            // card masks clip any overhang. Designer percentages still apply once.
            float requested=fit*.86f*Mathf.Max(.01f,contextScale)*menuSize;
            return Mathf.Min(fit*.94f,requested);
        }
        public void Sample(float elapsed,out Sprite sprite,out bool mirror,out Bounds visible)
        {
            if(IsIllustrated)
            {
                sprite=Reference;mirror=false;visible=ReferenceBounds;return;
            }
            var cadence=CharacterIdleCadence.Sample(art,elapsed,seed);sprite=null;mirror=false;
            if(motion!=null)motion.Sample(Facing,CharacterMotionAction.Idle,0,cadence.IllustrationClock,null,out sprite,out mirror,out _);
            if(sprite==null)
            {
                sprite=directional?.Length>0?directional[cadence.Frame(directional.Length)]:Reference;
                mirror=art?.Animation(Facing)?.FlipX??false;
            }
            sprite=sprite??Reference;visible=Visible(sprite);
        }
        public Vector2 RestScale(float elapsed)
        {
            if(motion!=null||!registeredCostume&&directional?.Length>1)return Vector2.one;
            var rest=CharacterIdleCadence.Sample(art,elapsed,seed);
            float breath=rest.Envelope*.012f*rest.Amount;
            return new Vector2(1-breath*.4f,1+breath);
        }
        public LobbyFrameClip ReferenceClip()
        {
            var r=Reference.rect;var p=Reference.pivot;float units=Reference.pixelsPerUnit;var b=ReferenceBounds;
            return new LobbyFrameClip{id=Id,idleSprite=Reference,idleRect=new[]{r.x,r.y,r.width,r.height},
                idleBounds=new[]{p.x+b.min.x*units,p.y+b.min.y*units,b.size.x*units,b.size.y*units},
                idleAnchor=new[]{p.x+b.center.x*units,p.y+b.min.y*units},frames=System.Array.Empty<LobbyFramePose>()};
        }
    }
}
