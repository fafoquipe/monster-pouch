using System;
using System.Linq;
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

// Uses production artwork and sizing in an isolated scene; never spawns a match or edits assets.
public sealed class CharacterAssetPreview : IDisposable
{
    Scene scene; GameObject root; Camera camera; RenderTexture image; Sprite tile; Material material;
    Canvas canvas; ProjectileVisualPlayback flight; RectTransform flightRoot; UnitPresentation summon;
    CharacterDefinition character; Object source; ProjectileVisualSlot variant; string effect; bool summonMode;
    LineRenderer[] rays; float age,scale=float.NaN; UnitFacing facing;
    Vector2 cell;
    public UnitPresentation Summon=>summon;
    public bool HasCharacterBody=>!summonMode&&root!=null&&root.GetComponentsInChildren<UnitPresentation>(true).Length>0;
    public float VisibleProjectilePixels=>flight==null?0:flight.Layers[flight.Head].rectTransform.sizeDelta.magnitude;
    public string Error {get;private set;}
    public static string SummonName(CharacterDefinition c,bool es)=>c.Id=="arboreo"?(es?"Árbol":"Tree"):
        c.Id=="anuik"?(es?"Clon":"Clone"):c.Id=="flo"?(es?"Flor en maceta":"Potted flower"):
        c.Id=="kayon"?(es?"Muñeco de madera":"Wooden doll"):(es?"Barril tóxico":"Toxic barrel");
    public static UnitArt SummonArt(CharacterDefinition c)
    {
        var catalog=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt");
        switch(c.Id)
        {
            case "anuik":return c.Visuals;
            case "arboreo":return catalog.Get(BrolReworkDefinition.Tree);
            case "kayon":return catalog.Get("dummy");
            case "jazar":return catalog.Get("toxic-barrel");
            case "flo":
                var bloom=Resources.LoadAll<Sprite>("MonsterPouch/Effects/Floral/flo-healing-bloom-v1").FirstOrDefault();
                if(bloom==null)throw new InvalidOperationException("Missing potted flower artwork.");
                return new UnitArt{Id="flower",Portrait=bloom,WorldWidth=.4f,ReferencePixelWidth=bloom.rect.width,
                    IdleDirections=Enumerable.Repeat(bloom,8).ToArray(),AttackDirections=Enumerable.Repeat(bloom,8).ToArray()};
            default:throw new InvalidOperationException("This character has no summon artwork.");
        }
    }
    GameObject Child(string name,params Type[] components)
    {
        var go=new GameObject(name,components){hideFlags=HideFlags.HideAndDontSave};
        SceneManager.MoveGameObjectToScene(go,scene);go.transform.SetParent(root.transform,false);return go;
    }
    void Build(CharacterDefinition c,bool isSummon)
    {
        Dispose();character=c;summonMode=isSummon;scene=EditorSceneManager.NewPreviewScene();
        root=new GameObject("Isolated animation asset"){hideFlags=HideFlags.HideAndDontSave};SceneManager.MoveGameObjectToScene(root,scene);
        cell=MonsterPouchBalanceIdlePreview.BoardTileSize;
        camera=Child("Camera").AddComponent<Camera>();camera.scene=scene;camera.enabled=false;camera.orthographic=true;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.075f,.10f,.14f);camera.allowHDR=camera.allowMSAA=false;
        image=new RenderTexture(480,300,24,RenderTextureFormat.ARGB32){hideFlags=HideFlags.HideAndDontSave};image.Create();camera.targetTexture=image;
        camera.orthographicSize=Mathf.Max(Mathf.Abs(cell.y)*2.8f,Mathf.Abs(cell.x)*2.8f/1.6f);
        // Reserve fixed headroom for Brol's larger tree; the grid never zooms while sizing it.
        bool tallTree=isSummon&&c.Id=="arboreo";
        camera.transform.position=new Vector3(0,tallTree?Mathf.Abs(cell.y):0,-10);
        material=new Material(Shader.Find("Sprites/Default")){hideFlags=HideFlags.HideAndDontSave};
        tile=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),Vector2.one*.5f,Texture2D.whiteTexture.width);
        for(int y=-2;y<=(tallTree?3:2);y++)for(int x=-2;x<=2;x++)
        {
            var go=Child("Tile");go.transform.localPosition=new Vector3(x*cell.x,y*Mathf.Abs(cell.y),1);
            go.transform.localScale=new Vector3(Mathf.Abs(cell.x)*.98f,Mathf.Abs(cell.y)*.98f,1);
            var sr=go.AddComponent<SpriteRenderer>();sr.sprite=tile;sr.sharedMaterial=material;sr.sortingOrder=-30000;
            sr.color=x==0&&y==0?new Color32(99,143,125,255):((x+y)&1)==0?new Color32(55,70,80,255):new Color32(65,82,91,255);
        }
        canvas=Child("Projectile canvas",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;canvas.sortingOrder=32000;
        canvas.transform.localScale=Vector3.one*(Mathf.Abs(cell.x)/50f);
    }
    public Texture RenderProjectile(CharacterDefinition c,CharacterAnimationPanel.Slot slot,ProjectileVisualSlot value,
        UnitFacing direction,float delta,bool restart,bool travel)
    {
        try
        {
            if(root==null||character!=c||summonMode||source!=slot.Source||variant!=value||effect!=slot.Kind)
            {
                Build(c,false);source=slot.Source;variant=value;effect=slot.Kind;
                if(value!=null)
                {
                    flight=new ProjectileVisualPlayback(c,source,value);
                    flightRoot=flight.AttachTo(null);SceneManager.MoveGameObjectToScene(flightRoot.gameObject,scene);flight.AttachTo(canvas.transform);
                }
            }
            if(restart)age=0;age+=Mathf.Clamp(delta,0,.15f);facing=direction;
            float radians=(int)direction*Mathf.PI/4;var forward=new Vector2(Mathf.Sin(radians),Mathf.Cos(radians));
            if(flight!=null)
            {
                float duration=Mathf.Max(.05f,flight.Duration),t=Mathf.Repeat(age/duration,1);
                flight.Sample(value,age,t,50);
                flightRoot.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(forward.y,forward.x)*Mathf.Rad2Deg);
                var offset=flightRoot.localRotation*(Vector3)flight.Offsets[flight.Head];
                flightRoot.anchoredPosition=travel?forward*((t-.5f)*150):-(Vector2)offset;
            }
            else DrawRay(c,slot,forward);
            Canvas.ForceUpdateCanvases();camera.Render();return image;
        }
        catch(InvalidOperationException ex){Error=ex.Message;return null;}
    }
    void DrawRay(CharacterDefinition c,CharacterAnimationPanel.Slot slot,Vector2 forward)
    {
        if(rays==null)rays=Enumerable.Range(0,2).Select(i=>{
            var line=Child("Beam "+i).AddComponent<LineRenderer>();line.sharedMaterial=material;line.useWorldSpace=false;
            line.sortingOrder=32000+i;line.numCapVertices=3;return line;}).ToArray();
        bool whip=CharacterAnimationPanel.VfxProperty(c.Id,slot.Kind)=="BasicWhipWidth";
        float width=whip?c.Visuals.BasicWhipWidth:slot.Property=="Basic"?c.Visuals.BasicRayWidth:c.Visuals.AbilityRayWidth;
        float unit=Mathf.Abs(cell.x)/50;Vector2 from=-forward*55,to=forward*55;
        for(int pass=0;pass<2;pass++)
        {
            var line=rays[pass];line.positionCount=(whip?CharacterVfxGeometry.WhipSegments:CharacterVfxGeometry.Segments)+1;
            line.startWidth=line.endWidth=(whip?CharacterVfxGeometry.WhipThickness(pass,width,50):CharacterVfxGeometry.RayThickness(pass,width))*unit;
            line.startColor=line.endColor=whip?(pass==0?new Color(.28f,.09f,.045f):new Color(1,.74f,.37f)):
                (pass==0?new Color(.35f,.85f,1,.6f):new Color(.9f,1,1,.95f));
            for(int i=0;i<line.positionCount;i++)line.SetPosition(i,(whip?CharacterVfxGeometry.WhipPoint(from,to,i,1,1,false):CharacterVfxGeometry.RayPoint(from,to,i))*unit);
        }
    }
    public Texture RenderSummon(CharacterDefinition c,UnitFacing direction,float delta,bool restart)
    {
        try
        {
            float next=c.Animations?.SummonScaleFor(c.Id)??1;
            if(root==null||character!=c||!summonMode||scale!=next)
            {
                Build(c,true);scale=next;var board=Child("Board").AddComponent<BoardManager>();board.BuildBoard();
                var mapper=board.gameObject.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,cell,new Vector2(-2*cell.x,-5*cell.y));
                var actor=Child("Summon").AddComponent<SummonUnit>();actor.Initialize("preview-summon",BoardSide.Blue,new UnitStats(1,0),true);
                board.TryOccupyCell(actor,board.GetCell(2,5));summon=actor.gameObject.AddComponent<UnitPresentation>();
                summon.Configure(actor,mapper,SummonArt(c),summonScale:next);summon.SnapToCell();
            }
            if(restart)summon.RestartIdleCadence();
            float radians=(int)direction*Mathf.PI/4;summon.Face(Mathf.RoundToInt(Mathf.Sin(radians)),-Mathf.RoundToInt(Mathf.Cos(radians)));
            summon.AdvancePreview(Mathf.Clamp(delta,0,.15f));camera.Render();return image;
        }
        catch(InvalidOperationException ex){Error=ex.Message;return null;}
    }
    public void Dispose()
    {
        flight?.Dispose();flight=null;flightRoot=null;
        if(camera!=null)camera.targetTexture=null;if(root!=null)Object.DestroyImmediate(root);
        if(image!=null){image.Release();Object.DestroyImmediate(image);}if(tile!=null)Object.DestroyImmediate(tile);if(material!=null)Object.DestroyImmediate(material);
        if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);
        scene=default;root=null;summon=null;rays=null;character=null;source=null;variant=null;effect=null;age=0;scale=float.NaN;Error=null;
    }
}
