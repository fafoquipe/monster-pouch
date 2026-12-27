using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        OwnedUnit heldOffer;
        SpriteRenderer landingTile, landingFigure;
        PlacementDragLight dragLight;
        Sprite placementGlow,placementRibbon;
        static readonly Vector2 HeldSize=new Vector2(77,90);
        Rect heldVisible;
        UnitArt heldPlacementArt;
        float landingFigureScale,landingBaseline;
        Vector2 landingCellSize;

        CharacterSkin PlacementSkin(string id)
        {
            if(Match==null)return null;
            if(Match.IsOnline||Match.OnlineAdmissionPrepared)
                return online?.PresentationCharacterSkin(Match.LocalSide,id);
            return CharacterSkinRuntime.Selection?.Selected(id);
        }
        UnitArt BattleBriefArt(string id,UnitArt source)
            =>CharacterSkinArtwork.ResolveMenu(source,PlacementSkin(id));
        UnitArt PlacementArt(OwnedUnit unit)
        {
            var source=art?.Get(unit.Definition.Id);
            var skin=PlacementSkin(unit.Definition.Id);
            if(Match!=null && Match.Actors.TryGetValue(unit,out var actor) && actor!=null &&
                actor.GetComponent<CharacterSkinBinding>() is CharacterSkinBinding binding)
                skin=binding.Skin;
            return CharacterSkinArtwork.Resolve(source,skin);
        }
        static Sprite PlacementPortrait(UnitArt source)
            =>CharacterSkinArtwork.Preview(CharacterSkinArtwork.Variant(source))??source?.Portrait;

        PlacementDragLight NewPlacementLight(string label)
        {
            var root=Panel(effects,label,new Rect(0,0,540,960),Color.clear,false);
            var light=root.gameObject.AddComponent<PlacementDragLight>();
            if(placementGlow==null)placementGlow=PlacementDragLight.MakeGlow();
            bool burst=label=="Field upgrade light";
            if(!burst&&placementRibbon==null)placementRibbon=PlacementDragLight.MakeRibbon();
            light.Configure(placementGlow,burst?placementGlow:placementRibbon,burst);
            return light;
        }

        void CreatePlacementDrag(OwnedUnit owned)
        {
            dragLight=NewPlacementLight("Placement guide");
            dragGhost=Panel(effects,"Dragged Whelp",new Rect(),Color.clear,false);
            var unitArt=heldPlacementArt=PlacementArt(owned);
            var front=CharacterSkinArtwork.Preview(CharacterSkinArtwork.Variant(unitArt))??
                PlayableMenuIdle.FigureSprite(owned.Definition.Id,unitArt)??unitArt?.Portrait;
            heldVisible=HeldSilhouette(owned.Definition.Id,front);
            if(front!=null)Image(dragGhost,front,new Rect(0,0,77,90));
            else Portrait(dragGhost,owned.Definition.Id,new Rect(0,0,77,90));
            if(boardSelectionSurfaceSprite==null)
                boardSelectionSurfaceSprite=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);
            landingTile=CreateBoardSelectionSurface("Placement cell light",new Color(1,.83f,.28f,.32f));
            landingTile.sortingOrder=30;
            var figure=new GameObject("Placement hologram");
            figure.transform.SetParent(transform,false);
            landingFigure=figure.AddComponent<SpriteRenderer>();
            landingFigure.sharedMaterial=landingTile.sharedMaterial;
            landingFigure.color=new Color(.80f,.90f,1,.49f);
        }

        static Rect HeldSilhouette(string id,Sprite sprite)
        {
            if(sprite==null)return new Rect(Vector2.zero,HeldSize);
            if(!UnitVisibleGeometry.TryBounds(id,sprite,out var bounds))bounds=sprite.bounds;
            float fit=Mathf.Min(HeldSize.x/sprite.rect.width,HeldSize.y/sprite.rect.height);
            Vector2 pad=(HeldSize-sprite.rect.size*fit)*.5f;
            Vector2 center=sprite.pivot+(Vector2)bounds.center*sprite.pixelsPerUnit;
            center.y=sprite.rect.height-center.y;
            Vector2 size=(Vector2)bounds.size*(sprite.pixelsPerUnit*fit);
            return new Rect(pad+center*fit-size*.5f,size);
        }

        Vector2 HeldTop(Vector2 pointer)=>new Vector2(
            Mathf.Clamp(pointer.x-HeldSize.x*.5f,0,Mathf.Max(0,CanvasRoot.rect.width-HeldSize.x)),
            Mathf.Max(0,pointer.y-HeldSize.y-12));

        internal Vector2? HeldCenterAtRelease(Vector2 screen)=>dragGhost!=null?
            HeldTop(ToCanvas(screen))+heldVisible.center:(Vector2?)null;

        Rect ProjectBody(Vector3 bottom,Vector3 top)
        {
            Vector2 feet=WorldToPortrait(bottom),head=WorldToPortrait(top),center=(feet+head)*.5f;
            float height=Mathf.Abs(feet.y-head.y);
            return new Rect(center.x,center.y-height*.5f,0,height);
        }

        UnitPresentation FieldView(OwnedUnit unit)
        {
            return Match.Actors.TryGetValue(unit,out var actor)&&actor!=null&&visuals.TryGetValue(actor,out var view)?view:null;
        }

        Rect FieldBody(OwnedUnit unit,Vector2 fallback)
        {
            var view=FieldView(unit);
            if(view!=null)
            {
                if(view.TryGetPresentationAnchors(out var a)&&a.HasCalibratedBodyReference)
                    return ProjectBody(a.FootPivotWorldPosition,a.HeadWorldPosition);
                if(view.Renderer!=null)
                {
                    var b=view.Renderer.bounds;
                    return ProjectBody(b.center-Vector3.up*b.extents.y,b.center+Vector3.up*b.extents.y);
                }
            }
            return new Rect(fallback.x,fallback.y,0,0);
        }

        Rect HologramBody(string id,Vector2 fallback)
        {
            var sprite=landingFigure.sprite;
            if(!landingFigure.enabled||sprite==null)return new Rect(fallback.x,fallback.y,0,0);
            if(!UnitVisibleGeometry.TryBounds(id,sprite,UnitFacing.North,out var b))b=sprite.bounds;
            var center=b.center;
            if(landingFigure.flipX)center.x=-center.x;
            var axis=Vector3.up*b.extents.y;
            return ProjectBody(landingFigure.transform.TransformPoint(center-axis),landingFigure.transform.TransformPoint(center+axis));
        }

        void PosePlacementDrag(OwnedUnit owned,Vector2 pointer,bool affordable)
        {
            var top=HeldTop(pointer);
            SetRect(dragGhost,new Rect(top,HeldSize));
            bool valid=affordable && rangeDragCell!=null;
            bool upgrade=valid && rangeDragUnit!=owned && rangeDragUnit.Location==UnitLocation.Field;
            landingTile.enabled=valid;
            if(!valid||upgrade||heldPlacementArt==null)landingFigure.enabled=false;
            if(dragLight.gameObject.activeSelf!=valid)dragLight.gameObject.SetActive(valid);
            if(!valid)return;
            dragLight.Illuminate(upgrade?FieldView(rangeDragUnit):null);

            var world=Match.Mapper.GetWorldPosition(rangeDragCell);
            var size=Match.Mapper.CellSize;
            landingTile.transform.position=world;
            landingTile.transform.localScale=new Vector3(Mathf.Abs(size.x)*.94f,Mathf.Abs(size.y)*.94f,1);
            var unitArt=heldPlacementArt;
            if(!upgrade && unitArt!=null)
            {
                landingFigure.sprite=unitArt.Idle(UnitFacing.North);
                landingFigure.flipX=unitArt.Animation(UnitFacing.North)?.FlipX??false;
                if(landingFigureScale<=0 || landingCellSize!=Match.Mapper.CellSize)
                {
                    landingCellSize=Match.Mapper.CellSize;
                    landingFigureScale=UnitPresentation.BoardFigureScale(unitArt,Match.Mapper,out landingBaseline);
                }
                landingFigure.transform.localScale=Vector3.one*landingFigureScale;
                landingFigure.transform.position=world+Vector3.up*landingBaseline;
                landingFigure.sortingOrder=UnitPresentation.BodySortingOrder(world.y);
                landingFigure.enabled=landingFigure.sprite!=null;
            }
            var cellCenter=WorldToPortrait(world);
            var body=upgrade?FieldBody(rangeDragUnit,cellCenter):HologramBody(owned.Definition.Id,cellCenter);
            dragLight.SetGuide(top+heldVisible.center,body.center,heldVisible.height,body.height);
        }

        void ClearPlacementDrag()
        {
            if(dragGhost!=null){dragGhost.gameObject.SetActive(false);Destroy(dragGhost.gameObject);}
            if(dragLight!=null){dragLight.gameObject.SetActive(false);Destroy(dragLight.gameObject);}
            if(landingTile!=null){landingTile.enabled=false;Destroy(landingTile.gameObject);}
            if(landingFigure!=null){landingFigure.enabled=false;Destroy(landingFigure.gameObject);}
            landingFigureScale=0;heldPlacementArt=null;dragGhost=null;dragLight=null;landingTile=null;landingFigure=null;heldOffer=null;
        }

        static int EquippedTrickMask(OwnedUnit unit)
        {
            int mask=0;
            if(unit!=null)for(int i=0;i<unit.Tricks.Length;i++)if(unit.Tricks[i])mask|=1<<i;
            return mask;
        }

        static Sprite NewTrickArtwork(OwnedUnit unit,int before)
        {
            int gained=EquippedTrickMask(unit)&~before;
            for(int i=0;i<unit.Tricks.Length;i++)
            {
                if((gained&(1<<i))==0)continue;
                var trick=unit.Definition.Tricks[i];
                if(trick!=null)return AbilityArtwork.Get(trick.EffectId??trick.Id);
            }
            return null;
        }

        IEnumerator FieldUpgradeLight(Vector2 from,OwnedUnit target,Sprite trick)
            => FieldUpgradeLightWithClock(from,target,trick,()=>Time.unscaledDeltaTime);

        IEnumerator FieldUpgradeLightWithClock(Vector2 from,OwnedUnit target,Sprite trick,System.Func<float> visualDelta)
        {
            var player=Match.Player;
            int round=Match.Round;
            var light=NewPlacementLight("Field upgrade light");
            Image icon=null;
            LobbyCharacterSkillGraphic frame=null;
            CanvasGroup iconGroup=null;
            if(trick!=null)
            {
                var plate=Panel(light.transform,"Applied trick frame",new Rect(),Color.clear,false);
                frame=plate.gameObject.AddComponent<LobbyCharacterSkillGraphic>();
                frame.raycastTarget=false;frame.enabled=false;
                // The description frame draws its own mesh colors; fade the whole
                // group so its relief and the original artwork disappear together.
                iconGroup=plate.gameObject.AddComponent<CanvasGroup>();
                iconGroup.blocksRaycasts=false;iconGroup.interactable=false;
                icon=ExchangeImage(plate,"Applied trick icon",trick,false);
                icon.preserveAspect=true;
                var shadow=icon.gameObject.AddComponent<Shadow>();
                shadow.effectColor=new Color(0,0,0,.20f);shadow.effectDistance=new Vector2(0,-.5f);
                var outline=icon.gameObject.AddComponent<Outline>();
                outline.effectColor=new Color(.025f,.035f,.05f,.20f);outline.effectDistance=Vector2.one*.4f;
                icon.enabled=false;
            }
            const float travel=.31f,flash=.50f,iconDuration=.55f;
            try
            {
                float elapsed=0;
                while(isActiveAndEnabled && elapsed<travel+(icon!=null?iconDuration:flash) && Match.Player==player && Match.Phase==MatchPhase.Preparation &&
                      Match.Round==round && player.Owns(target) && target.Location==UnitLocation.Field)
                {
                    var end=UpgradeStarDestination(target,from);
                    light.SetUpgrade(from,end,Mathf.Clamp01(elapsed/travel),Mathf.Clamp01((elapsed-travel)/flash));
                    light.Illuminate(elapsed>=travel && elapsed<travel+flash*.72f?FieldView(target):null);
                    if(icon!=null&&elapsed>=travel)
                    {
                        float age=elapsed-travel;
                        float size=Mathf.Lerp(36,44,Mathf.SmoothStep(0,1,age/.09f));
                        var point=end;
                        if(Match.Actors.TryGetValue(target,out var actor)&&visuals.TryGetValue(actor,out var view)&&view!=null)
                            point=WorldToPortrait(view.VitalsHeadWorldPosition);
                        const float inset=5;
                        SetRect(frame.rectTransform,new Rect(point.x-size*.5f-inset,point.y-size-5-inset,size+2*inset,size+2*inset));
                        SetRect(icon.rectTransform,new Rect(inset,inset,size,size));
                        iconGroup.alpha=Mathf.Clamp01((iconDuration-age)/.13f);
                        frame.enabled=true;icon.enabled=true;
                    }
                    yield return null;
                    // A slow frame must not skip the whole growth or fade of the receipt.
                    // Only this short presentation slows down; match time is independent.
                    if(!Match.Paused)elapsed+=Mathf.Clamp(visualDelta(),0,.05f);
                }
            }
            finally { if(light!=null){light.Illuminate(null);Destroy(light.gameObject);} }
        }
    }

    public sealed class PlacementDragLight : MonoBehaviour
    {
        UnitPresentation recipient;
        public void Illuminate(UnitPresentation target)
        {
            if(recipient==target)return;
            if(recipient!=null)recipient.ReleasePlacementLight();
            recipient=target;
            if(recipient!=null)recipient.RetainPlacementLight();
        }
        void OnDisable()=>Illuminate(null);

        readonly Image[] wisps=new Image[6];
        Image trail,core,hotSpot;
        bool burst;
        Vector2 start,end;
        static readonly Color Golden=new Color(1,.72f,.18f);
        static readonly Color WhiteGold=new Color(1,.98f,.78f);

        internal static Sprite MakeGlow()
        {
            const int n=64;
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,false){name="Placement soft light",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float u=(2f*x+1)/n-1,v=(2f*y+1)/n-1;
                float r=u*u+v*v;
                float fade=Mathf.Clamp01(1-r);
                pixels[y*n+x]=new Color(1,1,1,fade*fade);
            }
            texture.SetPixels32(pixels);texture.Apply(false,true);
            return Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }

        internal static Sprite MakeRibbon()
        {
            const int width=128,height=48;
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false)
                {name="Tapered placement guide",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[width*height];
            for(int x=0;x<width;x++)
            {
                // Local +X always points from the held figure to the landing cell.
                float t=(float)x/(width-1);
                float cap=Mathf.SmoothStep(0,1,t/.05f)*Mathf.SmoothStep(0,1,(1-t)/.045f);
                for(int y=0;y<height;y++)
                {
                    float v=2f*y/(height-1)-1;
                    float edge=Mathf.Clamp01(1-v*v);
                    pixels[y*width+x]=new Color(1,1,1,edge*edge*cap);
                }
            }
            texture.SetPixels32(pixels);texture.Apply(false,true);
            return Sprite.Create(texture,new Rect(0,0,width,height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }

        PlacementRibbonWidth outerTaper,coreTaper;
        float outerWidth,coreWidth;
        public void Configure(Sprite glow,Sprite ribbon,bool isBurst)
        {
            burst=isBurst;
            trail=Layer("Gold mist",ribbon);
            for(int i=0;i<wisps.Length;i++)wisps[i]=Layer("Wisp "+i,glow);
            core=Layer("Cream light",ribbon);
            if(burst)hotSpot=Layer("Warm white center",glow);
            else
            {
                outerTaper=trail.gameObject.AddComponent<PlacementRibbonWidth>();
                coreTaper=core.gameObject.AddComponent<PlacementRibbonWidth>();
            }
        }
        Image Layer(string label,Sprite glow)
        {
            var go=new GameObject(label,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            var r=(RectTransform)go.transform;
            r.SetParent(transform,false);
            r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(.5f,.5f);
            var image=go.GetComponent<Image>();image.raycastTarget=false;image.sprite=glow;
            return image;
        }
        static void Pose(Image image,Vector2 point,float w,float h,Color color,float opacity,float angle=0)
        {
            var rect=image.rectTransform;
            rect.anchoredPosition=new Vector2(point.x,-point.y);
            rect.sizeDelta=new Vector2(w,h);
            rect.localRotation=Quaternion.Euler(0,0,angle);
            color.a=Mathf.Clamp01(opacity);image.color=color;
        }
        static void Ribbon(Image image,Vector2 from,Vector2 to,float width,Color color,float opacity)
        {
            var delta=to-from;
            float angle=Mathf.Atan2(-delta.y,delta.x)*Mathf.Rad2Deg;
            Pose(image,(from+to)*.5f,delta.magnitude,width,color,opacity,angle);
        }
        public void SetGuide(Vector2 from,Vector2 to,float heldHeight,float receivingHeight)
        {
            outerWidth=Mathf.Max(2,heldHeight*.5f);
            float receivingWidth=Mathf.Max(1,receivingHeight*.5f);
            outerTaper.SetRatio(receivingWidth/outerWidth);
            coreWidth=outerWidth*.55f;
            coreTaper.SetRatio(Mathf.Min(.7f,receivingWidth*.22f/coreWidth));
            start=from;end=to;DrawGuide();
        }
        int lastGuideFrame=-1;
        void LateUpdate(){if(!burst&&core!=null&&lastGuideFrame!=Time.frameCount)DrawGuide();}
        void DrawGuide()
        {
            lastGuideFrame=Time.frameCount;
            Ribbon(trail,start,end,outerWidth,Golden,.76f);
            Ribbon(core,start,end,coreWidth,WhiteGold,.94f);
            float time=Time.unscaledTime;
            for(int i=0;i<wisps.Length;i++)
            {
                float t=Mathf.Repeat(time*1.12f+i/(float)wisps.Length,1);
                var p=Vector2.Lerp(start,end,t);
                p.y-=Mathf.Sin(t*Mathf.PI)*Mathf.Sin(time*2.5f+i)*2.5f;
                float size=Mathf.Lerp(11,2.8f,t);
                Pose(wisps[i],p,size,size,WhiteGold,Mathf.Sin(t*Mathf.PI)*.86f);
            }
        }
        public void SetUpgrade(Vector2 from,Vector2 to,float flight,float smoke)
        {
            float t=Mathf.SmoothStep(0,1,flight);
            var head=Vector2.Lerp(from,to,t)-Vector2.up*(Mathf.Sin(Mathf.PI*t)*12);
            if(flight<1)
            {
                Ribbon(trail,Vector2.Lerp(from,head,.55f),head,21,Golden,.9f);
                for(int i=0;i<wisps.Length;i++)
                {
                    float k=(i+1f)/(wisps.Length+1);
                    var at=Vector2.Lerp(Vector2.Lerp(from,head,.52f),head,k);
                    float size=5+10*k;Pose(wisps[i],at,size,size,Golden,.18f+.52f*k);
                }
                Pose(core,head,24,25,WhiteGold,1);
                Pose(hotSpot,head,12,13,new Color(1,1,.94f),.95f);
                return;
            }
            float rise=Mathf.SmoothStep(0,1,Mathf.Clamp01(smoke/.16f));
            float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,1f,smoke));
            var center=to-Vector2.up*(4*smoke);
            float halo=Mathf.Lerp(63,108,Mathf.Sqrt(smoke));
            Pose(trail,center,halo,halo*.90f,Golden,fade);
            for(int i=0;i<wisps.Length;i++)
            {
                float a=(i+.27f)*2*Mathf.PI/wisps.Length;
                var d=new Vector2(Mathf.Cos(a),Mathf.Sin(a)*.74f);
                var at=center+d*(6+24*Mathf.SmoothStep(0,1,smoke))-Vector2.up*(9*smoke*smoke);
                float size=29+18*rise+7*smoke;
                Pose(wisps[i],at,size,size*(.9f+.09f*(i%3)),Color.Lerp(Golden,WhiteGold,.32f*(i%3)),(.51f+.31f*rise)*fade);
            }
            Pose(core,center,36+22*rise,38+22*rise,WhiteGold,fade);
            Pose(hotSpot,center,20+12*rise,22+13*rise,new Color(1,1,.95f),fade);
        }
    }

    public sealed class PlacementRibbonWidth : BaseMeshEffect
    {
        float endRatio=1;
        public void SetRatio(float ratio)
        {
            if(Mathf.Approximately(ratio,endRatio))return;
            endRatio=ratio;
            graphic.SetVerticesDirty();
        }
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive())return;
            var vertex=new UIVertex();
            for(int i=0;i<mesh.currentVertCount;i++)
            {
                mesh.PopulateUIVertex(ref vertex,i);
                if(vertex.position.x>0)vertex.position.y*=endRatio;
                mesh.SetUIVertex(vertex,i);
            }
        }
    }
}
