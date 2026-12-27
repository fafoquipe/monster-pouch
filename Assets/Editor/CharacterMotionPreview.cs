using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Panel and native QA render this same isolated scene, body, projectile and VFX.
public sealed class CharacterMotionPreview:IDisposable
{
    Scene scene;Camera camera;GameObject root;RenderTexture image;Sprite tile;
    UnitPresentation figure;BattleUnit actor;CharacterDefinition character;UnitFacing facing;
    string action;CharacterActionAnimation profile;float age;Vector3 forward;
    ProjectileVisualPlayback projectile;ProjectileVisualSlot projectileSlot;RectTransform projectileRoot;Canvas projectileCanvas;
    readonly List<LineRenderer> rays=new List<LineRenderer>();
    readonly MinraEarthMoundMesh earth=new MinraEarthMoundMesh();
    Mesh earthMesh;MeshRenderer earthRenderer;Material earthMaterial;Vector3[] earthVertices;
    float lastEarthWidth=float.NaN,lastEarthSize=float.NaN,lastEarthClock=float.NaN;int lastEarthCount=-1;
    bool earthVisible;
    readonly Dictionary<Renderer,bool> hiddenBody=new Dictionary<Renderer,bool>();Material vfxMaterial;
    const float TileHeight = 1.05f;
    readonly List<SpriteRenderer> previewSprites = new List<SpriteRenderer>();
    Bounds framing;
    float lastSize = float.NaN;
    public float Duration{get;private set;}
    public float Progress=>Duration<=0?0:Mathf.Clamp01(age/Duration);
    public float ContactProgress{get;private set;}=.5f;
    public CharacterVfxKind VfxKind{get;private set;}
    public int VisibleVfxElements{get;private set;}
    public bool CharacterVisible {get {if(figure!=null)foreach(var r in figure.GetComponentsInChildren<SpriteRenderer>(true))if(r.enabled&&r.sprite!=null&&r.color.a>.001f)return true;return false;}}
    public string CurrentAction=>action;
    public MonsterPouch.Gameplay.Presentation.UnitPresentation Presentation=>figure;
    public const string Idle="idle",Move="move",Defeat="defeat",Basic="basic";
    const float PixelToWorld=UnitPresentation.ReferenceTileWidth/50f;

    public Texture Render(CharacterDefinition value,UnitFacing direction,string kind,CharacterActionAnimation settings,
        float delta,bool restart,ProjectileVisualPlayback flight=null,ProjectileVisualSlot flightSlot=null)
    {
        if (!Advance(value, direction, kind, settings, delta, restart, flight, flightSlot)) return null;
        camera.Render();
        return image;
    }

    internal bool Advance(CharacterDefinition value, UnitFacing direction, string kind, CharacterActionAnimation settings,
        float delta, bool restart, ProjectileVisualPlayback flight=null, ProjectileVisualSlot flightSlot=null)
    {
        if(value==null||value.Visuals==null)return false;
        if(root==null||character!=value)Build(value);
        if(restart||kind!=action||facing!=direction||(kind!=Idle&&age>=Duration+.3f))StartAction(kind,direction,settings);
        RestoreBody();
        float dt=float.IsNaN(delta)||float.IsInfinity(delta)?0:Mathf.Clamp(delta,0,.15f);
        age+=dt;figure.AdvancePreview(dt);RenderFlight(flight,flightSlot);RenderVfx();
        Vector3 offset=Vector3.zero;
        if(profile!=null&&profile.ShakeAmplitude>0)
        {
            float impact=Duration*ContactProgress;
            float clock=profile.ShakeOnImpact&&age>=impact?age-impact:profile.ShakeOnAction?age:float.MaxValue;
            if(clock<profile.ShakeDuration&&profile.ShakeDuration>0)
            {
                float wave=clock*Mathf.PI*2*Mathf.Clamp(profile.ShakeFrequency,1,60);
                offset=Vector3.ClampMagnitude(new Vector3(Mathf.Sin(wave),Mathf.Sin(wave*1.37f+.5f),0)*
                    (Mathf.Clamp(profile.ShakeAmplitude,0,.06f)*(1-clock/profile.ShakeDuration)),.06f);
            }
        }
        FrameBoardAndFigure(offset);
        return true;
    }
    void FrameBoardAndFigure(Vector3 shake)
    {
        // Keep the board as the scale reference. Expand the camera only for art outside its headroom.
        float size = character.Visuals.GetInGameSizePercent(UnitPresentation.ReferenceTileWidth);
        if (lastSize != size)
        {
            lastSize = size;
            framing = new Bounds(Vector3.zero, new Vector3(5f * UnitPresentation.ReferenceTileWidth, 5f * TileHeight, 0));
        }
        figure.GetComponentsInChildren(false, previewSprites);
        foreach (var part in previewSprites)
        {
            if (!part.enabled || part.forceRenderingOff || part.sprite == null || part.color.a <= .001f) continue;
            var bounds = part.bounds;
            // Authored PNGs use different transparent margins around the same character.
            if (UnitVisibleGeometry.TryBounds(character.Id, part.sprite, facing, out var ink))
            {
                var center = ink.center;
                if (part.flipX) center.x = -center.x;
                if (part.flipY) center.y = -center.y;
                var matrix = part.transform.localToWorldMatrix;
                var x = matrix.MultiplyVector(Vector3.right * ink.extents.x);
                var y = matrix.MultiplyVector(Vector3.up * ink.extents.y);
                bounds = new Bounds(matrix.MultiplyPoint3x4(center), new Vector3(
                    2f * (Mathf.Abs(x.x) + Mathf.Abs(y.x)),
                    2f * (Mathf.Abs(x.y) + Mathf.Abs(y.y)), 0));
            }
            if (framing.Contains(new Vector3(bounds.min.x, bounds.min.y, 0)) &&
                framing.Contains(new Vector3(bounds.max.x, bounds.max.y, 0))) continue;
            // Reserve half a tile when widening so breathing and footsteps never cause continuous zoom.
            var min = new Vector3(bounds.min.x - .5f * TileHeight, bounds.min.y - .5f * TileHeight, 0);
            var max = new Vector3(bounds.max.x + .5f * TileHeight, bounds.max.y + .5f * TileHeight, 0);
            framing.Encapsulate(min);
            framing.Encapsulate(max);
        }
        if(VfxKind==CharacterVfxKind.EarthTrail&&earthRenderer!=null&&earthRenderer.enabled)
        {
            framing.Encapsulate(earthRenderer.bounds.min-Vector3.one*.15f);
            framing.Encapsulate(earthRenderer.bounds.max+Vector3.one*.15f);
        }
        float aspect = (float)image.width / image.height;
        camera.orthographicSize = Mathf.Max(framing.extents.y, framing.extents.x / aspect) + .15f;
        camera.transform.position = new Vector3(framing.center.x, framing.center.y, -10) + shake;
    }
    public Texture RenderSample(CharacterDefinition value,UnitFacing direction,string kind,CharacterActionAnimation settings,
        float normalized,ProjectileVisualPlayback flight=null,ProjectileVisualSlot slot=null)
    {
        if (!Advance(value,direction,kind,settings,0,true,flight,slot)) return null;
        float remaining=Duration*Mathf.Clamp01(normalized);
        while(remaining>.00001f)
        {
            float dt=Mathf.Min(.1f,remaining);
            Advance(value,direction,kind,settings,dt,false,flight,slot);
            remaining-=dt;
        }
        camera.Render();
        return image;
    }
    public Texture RenderContact(CharacterDefinition value,UnitFacing direction,string kind,CharacterActionAnimation settings,
        ProjectileVisualPlayback flight=null,ProjectileVisualSlot slot=null)
    {
        if (!Advance(value,direction,kind,settings,0,true,flight,slot)) return null;
        return RenderSample(value,direction,kind,settings,Mathf.Clamp01(ContactProgress+.005f),flight,slot);
    }
    void Build(CharacterDefinition value)
    {
        Dispose();scene=EditorSceneManager.NewPreviewScene();root=new GameObject("Character animation preview");
        SceneManager.MoveGameObjectToScene(root,scene);
        camera=Child("Preview camera").AddComponent<Camera>();camera.scene=scene;camera.enabled=false;
        camera.orthographic=true;lastSize=float.NaN;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.075f,.10f,.14f);camera.allowHDR=camera.allowMSAA=false;
        image=new RenderTexture(480,230,24,RenderTextureFormat.ARGB32){hideFlags=HideFlags.HideAndDontSave};image.Create();camera.targetTexture=image;
        tile=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),new Vector2(.5f,.5f),Texture2D.whiteTexture.width);
        vfxMaterial=new Material(Shader.Find("Sprites/Default")){hideFlags=HideFlags.HideAndDontSave};
        for(int y=-2;y<2;y++)for(int x=-2;x<=2;x++)
        {
            var square=Child("Tile");square.transform.localPosition=new Vector3(x*UnitPresentation.ReferenceTileWidth,y*TileHeight,1);
            square.transform.localScale=new Vector3(UnitPresentation.ReferenceTileWidth-.025f,1.02f,1);
            var sr=square.AddComponent<SpriteRenderer>();sr.sprite=tile;sr.sharedMaterial=vfxMaterial;sr.color=x==0&&y==0?new Color32(99,143,125,255):((x+y)&1)==0?new Color32(55,70,80,255):new Color32(65,82,91,255);sr.sortingOrder=-30000;
        }
        var drawing=Child(value.Id);actor=drawing.AddComponent<WhelpUnit>();var definition=value.CreateRuntimeDefinition();
        actor.Initialize(value.Id,BoardSide.Blue,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));
        figure=drawing.AddComponent<UnitPresentation>();figure.Configure(actor,null,value.Visuals,value.Animations);figure.SetAnimationProfiles(value.Animations,value);
        var canvasObject=Child("Projectile canvas",typeof(RectTransform),typeof(Canvas));projectileCanvas=canvasObject.GetComponent<Canvas>();
        projectileCanvas.renderMode=RenderMode.WorldSpace;projectileCanvas.worldCamera=camera;projectileCanvas.sortingOrder=32000;
        canvasObject.transform.localScale=Vector3.one*PixelToWorld;canvasObject.transform.localPosition=new Vector3(0,.5f,0);
        character=value;action=null;
    }
    GameObject Child(string name,params Type[] components)
    {
        var obj=new GameObject(name,components){hideFlags=HideFlags.HideAndDontSave};SceneManager.MoveGameObjectToScene(obj,scene);obj.transform.SetParent(root.transform,false);return obj;
    }
    void StartAction(string kind,UnitFacing dir,CharacterActionAnimation settings)
    {
        RestoreBody();facing=dir;action=kind;profile=settings;age=0;figure.StopPreviewAction();figure.Revive();figure.transform.localPosition=Vector3.zero;
        if(VfxKind==CharacterVfxKind.EarthTrail||CharacterVfxGeometry.Kind(character.Id,kind)==CharacterVfxKind.EarthTrail)lastSize=float.NaN;
        float radians=(int)dir*Mathf.PI/4;forward=new Vector3(Mathf.Sin(radians),Mathf.Cos(radians),0);
        figure.Face(Mathf.RoundToInt(forward.x),-Mathf.RoundToInt(forward.y));ContactProgress=.5f;
        earth.Clear();lastEarthClock=float.NaN;earthVisible=false;
        if(earthRenderer!=null)earthRenderer.enabled=false;
        if(kind==Idle){figure.RestartIdleCadence();var idle=figure.IdlePose;Duration=idle.Pause+idle.Duration;}
        else if(kind==Defeat){Duration=.9f;figure.Die();ContactProgress=.65f;}
        else if(kind==Move){Duration=Mathf.Max(.15f,character.General.MoveInterval);figure.Move(-forward*.5f,forward*.5f,Duration);ContactProgress=.9f;}
        else
        {
            bool basic=kind==Basic;var tail=BasicAttackTiming.Tail(actor);
            float fallback=basic?Mathf.Max(.15f,actor.BaseStats.AttackWindup+tail.x+tail.y):character.Visuals.GetAbilityAnimationDuration(dir);
            Duration=profile?.Duration(fallback)??fallback;
            if(basic&&profile?.HasBodyEdits(dir)!=true)
            {figure.Attack(forward*3,character.Attack?.Kind==AttackKind.Ranged,actor.BaseStats.AttackWindup);ContactProgress=Mathf.Clamp01(figure.AttackContactDelay/Duration);}
            else if(profile!=null)figure.PreviewAction(profile,kind);else figure.UseAbility(kind);
        }
        Duration=float.IsNaN(Duration)||float.IsInfinity(Duration)? .65f:Mathf.Max(.05f,Duration);
    }
    void RenderFlight(ProjectileVisualPlayback flight,ProjectileVisualSlot slot)
    {
        if(projectile!=flight)
        {
            if(projectileRoot!=null)projectileRoot.gameObject.SetActive(false);
            projectile=flight;projectileSlot=slot;projectileRoot=null;
            if(projectile!=null)
            {
                var detached=projectile.AttachTo(null);SceneManager.MoveGameObjectToScene(detached.gameObject,scene);
                projectileRoot=projectile.AttachTo(projectileCanvas.transform);
            }
        }
        projectileSlot=slot;
        if(projectileRoot==null||projectile==null)return;
        float t=Mathf.InverseLerp(.35f,.95f,Progress);bool visible=t>0&&t<1;projectileRoot.gameObject.SetActive(visible);if(!visible)return;
        // Sample applies CapturePlayback; multiplying here would apply speed twice.
        projectile.Sample(projectileSlot,t*projectile.Duration,t,50);
        var direction=new Vector2(forward.x,forward.y);projectileRoot.anchoredPosition=direction*(t*150);
        projectileRoot.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
    }
    void RestoreBody(){foreach(var pair in hiddenBody)if(pair.Key!=null)pair.Key.enabled=pair.Value;hiddenBody.Clear();}
    void RenderVfx()
    {
        VfxKind=CharacterVfxGeometry.Kind(character.Id,action);VisibleVfxElements=0;
        foreach(var ray in rays)ray.enabled=false;
        if(earthRenderer!=null)earthRenderer.enabled=false;
        if(VfxKind==CharacterVfxKind.Whip)
        {
            float launch=Mathf.Max(.05f,ContactProgress-.18f),end=Mathf.Min(.99f,ContactProgress+.2f);
            if(Progress<launch||Progress>end)return;
            float extension=Mathf.InverseLerp(launch,ContactProgress,Progress);
            bool retract=Progress>ContactProgress;
            float reach=retract?1-Mathf.Pow(Mathf.InverseLerp(ContactProgress,end,Progress),1.8f):extension;
            Vector2 from=new Vector2(0,.42f/PixelToWorld),to=from+new Vector2(forward.x,forward.y)*100;
            while(rays.Count<2)
            {
                var line=Child("Basic whip").AddComponent<LineRenderer>();line.sharedMaterial=vfxMaterial;
                line.useWorldSpace=false;line.sortingOrder=32001+rays.Count;rays.Add(line);
            }
            for(int pass=0;pass<2;pass++)
            {
                var line=rays[pass];line.enabled=true;line.positionCount=CharacterVfxGeometry.WhipSegments+1;
                line.startWidth=line.endWidth=CharacterVfxGeometry.WhipThickness(pass,character.Visuals.BasicWhipWidth,50)*PixelToWorld;
                line.startColor=line.endColor=pass==0?new Color(.28f,.09f,.045f):new Color(1,.74f,.37f);
                for(int i=0;i<line.positionCount;i++)
                {
                    var point=CharacterVfxGeometry.WhipPoint(from,to,i,reach,extension,retract)*PixelToWorld;
                    line.SetPosition(i,new Vector3(point.x,point.y,0));
                }
                VisibleVfxElements+=line.positionCount;
            }
        }
        else if(VfxKind==CharacterVfxKind.Ray)
        {
            bool visible=Progress>=Mathf.Max(.1f,ContactProgress-.15f)&&Progress<=Mathf.Min(.95f,ContactProgress+.2f);if(!visible)return;
            float width=action==Basic?character.Visuals.BasicRayWidth:character.Visuals.AbilityRayWidth;
            Vector2 from=new Vector2(0,25),to=from+new Vector2(forward.x,forward.y)*115;
            while(rays.Count<2)
            {
                var line=Child("Authored ray").AddComponent<LineRenderer>();line.sharedMaterial=vfxMaterial;line.useWorldSpace=false;line.sortingOrder=32001+rays.Count;
                line.numCapVertices=2;line.positionCount=CharacterVfxGeometry.Segments+1;rays.Add(line);
            }
            for(int pass=0;pass<rays.Count;pass++)
            {
                var line=rays[pass];line.enabled=true;line.startWidth=line.endWidth=CharacterVfxGeometry.RayThickness(pass,width)*PixelToWorld;
                line.startColor=line.endColor=pass==0?new Color(.35f,.85f,1,.6f):new Color(.9f,1,1,.95f);
                for(int i=0;i<=CharacterVfxGeometry.Segments;i++){var point=CharacterVfxGeometry.RayPoint(from,to,i)*PixelToWorld;line.SetPosition(i,new Vector3(point.x,point.y,0));}
                VisibleVfxElements+=line.positionCount;
            }
        }
        else if(VfxKind==CharacterVfxKind.EarthTrail)
        {
            figure.transform.localPosition=forward*Mathf.Lerp(-.6f,.6f,Progress);
            figure.GetComponentsInChildren(true,previewSprites);
            foreach(var renderer in previewSprites){hiddenBody[renderer]=renderer.enabled;renderer.enabled=false;}
            var trick=character.Upgrades!=null&&character.Upgrades.Length>0?character.Upgrades[0]?.Definition:null;
            int emitters=MinraEarthTrailRendering.EmitterCount(AbilityBalance.Value(trick,"dustCount",3));
            float size=MinraEarthTrailRendering.ParticleSize(AbilityBalance.Value(trick,"dustSize",1)),width=character.Visuals.EarthTrailWidth;
            RenderEarthMound(width,size,emitters);
        }
    }
    void RenderEarthMound(float width,float size,int density)
    {
        bool changed=lastEarthWidth!=width||lastEarthSize!=size||lastEarthCount!=density;
        if(changed)lastSize=float.NaN;
        // The preview keeps its own path and clock; geometry, soil colors and settling
        // come directly from the same core as the field Canvas graphic. Units here are world units.
        earth.Advance(figure.transform.position,age,UnitPresentation.ReferenceTileWidth);
        if(earthRenderer==null)
        {
            var layer=Child("Minra earth mound",typeof(MeshFilter),typeof(MeshRenderer));
            earthRenderer=layer.GetComponent<MeshRenderer>();earthRenderer.sortingOrder=32000;
            earthRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;earthRenderer.receiveShadows=false;
            earthMaterial=new Material(Shader.Find("UI/Default")){name="Minra preview earth",hideFlags=HideFlags.HideAndDontSave,mainTexture=Texture2D.whiteTexture};
            earthRenderer.sharedMaterial=earthMaterial;
            earthMesh=new Mesh{name="Minra preview earth",hideFlags=HideFlags.HideAndDontSave};earthMesh.MarkDynamic();
            layer.GetComponent<MeshFilter>().sharedMesh=earthMesh;
            earthVertices=new Vector3[earth.Vertices.Length];lastEarthClock=float.NaN;
        }
        earthRenderer.transform.position=earth.Head;
        if(changed||lastEarthClock!=earth.Clock)
        {
            earth.Build(Vector2.right,Vector2.up,UnitPresentation.ReferenceTileWidth,width,size,density);
            earthVisible=false;
            for(int i=0;i<earth.VertexCount;i++)
            {earthVertices[i]=earth.Vertices[i];if(earth.Colors[i].a>0)earthVisible=true;}
            earthMesh.Clear();
            if(earth.VertexCount>0)
            {
                earthMesh.SetVertices(earthVertices,0,earth.VertexCount);
                earthMesh.SetColors(earth.Colors,0,earth.VertexCount);
                earthMesh.SetTriangles(earth.Indices,0,earth.IndexCount,0,false);
                earthMesh.RecalculateBounds();
            }
            lastEarthClock=earth.Clock;lastEarthWidth=width;lastEarthSize=size;lastEarthCount=density;
        }
        earthRenderer.enabled=earthVisible;VisibleVfxElements=earthVisible?1:0;
    }
    public void Dispose()
    {
        RestoreBody();if(camera!=null)camera.targetTexture=null;
        if(projectileRoot!=null)projectileRoot.gameObject.SetActive(false);
        if(root!=null)Object.DestroyImmediate(root);if(image!=null){image.Release();Object.DestroyImmediate(image);}if(tile!=null)Object.DestroyImmediate(tile);if(vfxMaterial!=null)Object.DestroyImmediate(vfxMaterial);
        if(earthMesh!=null)Object.DestroyImmediate(earthMesh);if(earthMaterial!=null)Object.DestroyImmediate(earthMaterial);
        if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);
        rays.Clear();earth.Clear();earthRenderer=null;earthMesh=null;earthMaterial=null;earthVertices=null;earthVisible=false;lastEarthClock=float.NaN;
        root=null;character=null;projectile=null;projectileRoot=null;scene=default;
    }
}
