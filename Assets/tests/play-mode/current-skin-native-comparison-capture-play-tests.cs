using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Test-only native render evidence. Uses actual UnitPresentation, character art/
// animation configuration, mapper and UnitVitalsUI. Labels/floor/camera are QA only.
// No account, purchase, save, simulation result or product UI is changed here.
public sealed class CurrentSkinNativeComparisonCapturePlayTests
{
    const int Layer=31,Width=1080,Height=1600;
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly MethodInfo Advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden);
    sealed class Figure {public BattleUnit Actor;public OwnedUnit Owned;public UnitPresentation View;public UnitVitalsUI Hud;}
    readonly List<Figure> figures=new List<Figure>();
    readonly List<(Camera camera,bool enabled)> previousCameras=new List<(Camera,bool)>();
    readonly List<(Canvas canvas,bool enabled)> previousCanvases=new List<(Canvas,bool)>();
    readonly List<GameObject> labels=new List<GameObject>();
    GameObject root;Camera camera;Canvas canvas;BoardManager board;BoardWorldMapper mapper;
    InteractionCaptureGameView capture;Sprite floorSprite;Font font;string directory;
    [UnitySetUp] public IEnumerator Begin()
    {
        CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();UnitVisibleGeometry.Clear();
        capture=new InteractionCaptureGameView();yield return capture.Open(Width,Height);
        foreach(var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)){previousCameras.Add((c,c.enabled));c.enabled=false;}
        foreach(var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)){previousCanvases.Add((c,c.enabled));c.enabled=false;}
        root=new GameObject("QA-only native current skin comparison");
        board=root.AddComponent<BoardManager>();board.BuildBoard();mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        var cameraObject=new GameObject("QA-only comparison camera");cameraObject.transform.SetParent(root.transform,false);
        camera=cameraObject.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=6;camera.transform.position=new Vector3(2.5f,5,-10);
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.055f,.075f,.10f);camera.cullingMask=1<<Layer;
        var canvasObject=new GameObject("QA-only labels and real vitals",typeof(RectTransform),typeof(Canvas));canvasObject.transform.SetParent(root.transform,false);
        canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=30000;
        font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");Assert.NotNull(font);
        floorSprite=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,2,2),new Vector2(.5f,.5f),2);
        foreach(var cell in board.GetAllCells())
        {
            var go=new GameObject("QA-only floor cell");go.transform.SetParent(root.transform,false);go.transform.position=mapper.GetWorldPosition(cell);
            go.transform.localScale=new Vector3(.96f,.96f,1);var sr=go.AddComponent<SpriteRenderer>();sr.sprite=floorSprite;sr.sortingOrder=-100;
            sr.sharedMaterial=Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");sr.color=(cell.X+cell.Y)%2==0?new Color(.13f,.18f,.21f):new Color(.10f,.15f,.18f);
        }
        directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_SKIN_NATIVE_CAPTURES");
        if(string.IsNullOrWhiteSpace(directory))directory=Path.GetFullPath(Path.Combine("Logs","local-validation","current-skin-native-comparison-20261211"));
        Directory.CreateDirectory(directory);SetLayer(root.transform);yield return null;
    }
    [UnityTearDown] public IEnumerator End()
    {
        if(root!=null)Object.DestroyImmediate(root);if(floorSprite!=null)Object.DestroyImmediate(floorSprite);
        foreach(var entry in previousCameras)if(entry.camera!=null)entry.camera.enabled=entry.enabled;
        foreach(var entry in previousCanvases)if(entry.canvas!=null)entry.canvas.enabled=entry.enabled;
        CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();figures.Clear();labels.Clear();
        if(capture!=null){capture.RestoreSelection();yield return capture.WaitForRestoration();}
    }
    static void SetLayer(Transform t){t.gameObject.layer=Layer;foreach(Transform child in t)SetLayer(child);}
    static void Sample(Figure f,float seconds)=>Advance.Invoke(f.View,new object[]{seconds});
    Vector2 Screen(Vector3 world)=>camera.WorldToScreenPoint(world);
    void Label(string text,Vector2 point,Vector2 size,int pixels=21)
    {
        var go=new GameObject("QA-only "+text,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));go.transform.SetParent(canvas.transform,false);labels.Add(go);
        var rt=(RectTransform)go.transform;rt.anchorMin=rt.anchorMax=Vector2.zero;rt.pivot=new Vector2(.5f,.5f);rt.anchoredPosition=point;rt.sizeDelta=size;
        var label=go.GetComponent<Text>();label.text=text;label.font=font;label.fontSize=pixels;label.alignment=TextAnchor.MiddleCenter;label.color=new Color(.92f,.95f,.98f);label.raycastTarget=false;
    }
    void Header(string phase)
    {
        Label("QA NATIVA / "+phase,new Vector2(Width*.5f,Height-35),new Vector2(Width-20,44),26);
        Label("Misma configuracion, cuerpo y anclas. BASE izquierda / SKIN derecha",new Vector2(Width*.5f,Height-72),new Vector2(Width-20,30),18);
    }
    Figure Create(UnitDefinition definition,UnitArt art,CharacterAnimationSet animations,int x,int y,string name,float summonScale=1,bool summon=false)
    {
        var owned=new OwnedUnit(definition);var go=new GameObject("QA-only "+name);go.transform.SetParent(root.transform,false);
        BattleUnit actor=definition.IsMonster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>();
        actor.Initialize(name,BoardSide.Blue,UnitStats.FromDefinition(definition,owned),summon);Assert.IsTrue(board.TryOccupyCell(actor,x,y));go.transform.position=mapper.GetWorldPosition(actor.CurrentCell);
        if(!summon){actor.ApplyDamage(Mathf.Max(1,definition.MaxHealth/4));actor.AddEnergy(actor.BaseStats.EnergyMax*.5f);}
        var view=go.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(actor,mapper,art,animations,summonScale:summonScale);view.Face(0,1);
        var hudObject=new GameObject("QA real UnitVitalsUI "+name,typeof(RectTransform),typeof(CanvasRenderer),typeof(UnitVitalsUI));hudObject.transform.SetParent(canvas.transform,false);
        var hud=hudObject.GetComponent<UnitVitalsUI>();var rect=hud.rectTransform;rect.anchorMin=rect.anchorMax=Vector2.zero;rect.pivot=new Vector2(.5f,0);rect.sizeDelta=new Vector2(52,28);
        var f=new Figure{Actor=actor,Owned=owned,View=view,Hud=hud};figures.Add(f);Sample(f,0);UpdateHud(f);SetLayer(go.transform);SetLayer(hudObject.transform);return f;
    }
    void UpdateHud(Figure f)
    {
        f.Hud.Refresh(f.Actor,f.Owned,0,BoardSide.Blue);f.Hud.rectTransform.anchoredPosition=Screen(f.View.VitalsHeadWorldPosition)+new Vector2(0,3-f.Hud.BottomEdge);
    }
    void ClearFigures()
    {
        foreach(var f in figures){board.ReleaseUnit(f.Actor);Object.DestroyImmediate(f.Actor.gameObject);Object.DestroyImmediate(f.Hud.gameObject);}figures.Clear();
        foreach(var label in labels)if(label!=null)Object.DestroyImmediate(label);labels.Clear();
    }
    IEnumerator Save(string name)
    {
        foreach(var f in figures)UpdateHud(f);Canvas.ForceUpdateCanvases();SetLayer(root.transform);capture.RepaintForCapture();yield return null;yield return null;
        string path=Path.Combine(directory,name+".png");if(File.Exists(path))File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<120;i++){capture.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64,path);TestContext.WriteLine(path);
    }
    [UnityTest] public IEnumerator FiveRealBaseSkinPairsAndThreeStationaryTreePresentations()
    {
        Header("5 PAREJAS / REPOSO");int row=8;
        foreach(var skin in CharacterSkinCatalog.All)
        {
            var character=CharacterUiArtwork.GetCharacter(skin.CharacterId);Assert.NotNull(character);
            Create(character.CreateRuntimeDefinition(),character.Visuals,character.Animations,1,row,skin.CharacterId+" BASE");
            Create(character.CreateRuntimeDefinition(),CharacterSkinArtwork.Resolve(character.Visuals,skin),CharacterSkinArtwork.Animations(character.Animations,skin),4,row,skin.Id);
            Label(skin.Name(true),Screen(mapper.GetWorldPosition(board.GetCell(2,row)))+new Vector2(65,-36),new Vector2(620,30),22);row-=2;
        }
        yield return Save("01-five-pairs-idle-hud");
        foreach(var label in labels.Select(go=>go.GetComponent<Text>()))if(label.text.StartsWith("QA NATIVA /",StringComparison.Ordinal))label.text="QA NATIVA / 5 PAREJAS / CONTACTO BASICO";
        foreach(var f in figures){f.View.Attack(f.Actor.transform.position+Vector3.down,false,.2f);Sample(f,.21f);}
        yield return Save("02-five-pairs-basic-contact-hud");
        ClearFigures();camera.orthographicSize=4.5f;camera.transform.position=new Vector3(2.5f,3.8f,-10);Header("ARBOLES / ESTATICOS");
        var flower=Resources.LoadAll<Sprite>("MonsterPouch/Effects/Floral/flo-healing-bloom-v1").FirstOrDefault();Assert.NotNull(flower);
        var sourceFlower=new UnitArt{Id="flower",Portrait=flower,WorldWidth=.4f,ReferencePixelWidth=flower.rect.width,
            IdleDirections=Enumerable.Repeat(flower,8).ToArray(),AttackDirections=Enumerable.Repeat(flower,8).ToArray()};
        var flo=CharacterUiArtwork.GetCharacter("flo");var brol=CharacterUiArtwork.GetCharacter("arboreo");
        Create(new UnitDefinition{Id="flower",MaxHealth=25},CharacterSkinArtwork.Summon(sourceFlower,CharacterSkinCatalog.Find("floru-christmas-tree")),null,0,2,"Floru tree",flo.Animations.SummonScaleFor("flo"),true);
        Create(BrolReworkDefinition.TreeDefinition(40),BrolTreeArtwork.Art,null,2,2,"Brol normal tree",brol.Animations.SummonScaleFor("arboreo"),true);
        Create(BrolReworkDefinition.TreeDefinition(40),CharacterSkinArtwork.Summon(BrolTreeArtwork.Art,CharacterSkinCatalog.Find("brol-decorated")),null,4,2,"Brol decorated tree",brol.Animations.SummonScaleFor("arboreo"),true);
        string[] names={"Floru / Navidad / 25 PV","Brol / Normal / 40 PV","Brol / Decorado / 40 PV"};
        for(int i=0;i<figures.Count;i++)Label(names[i],Screen(figures[i].Actor.transform.position)+new Vector2(0,-44),new Vector2(340,40),19);
        yield return Save("03-trees-before");
        var scale=figures.Select(f=>f.View.VisualRoot.localScale).ToArray();var point=figures.Select(f=>f.View.VisualRoot.localPosition).ToArray();var sprites=figures.Select(f=>f.View.Renderer.sprite).ToArray();
        for(int step=0;step<100;step++)for(int i=0;i<figures.Count;i++)
        {
            Sample(figures[i],.2f);Assert.AreEqual(scale[i],figures[i].View.VisualRoot.localScale);Assert.AreEqual(point[i],figures[i].View.VisualRoot.localPosition);Assert.AreSame(sprites[i],figures[i].View.Renderer.sprite);
        }
        yield return Save("04-trees-after-20s");
    }
}
