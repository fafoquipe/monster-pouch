using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using TouchPhase=UnityEngine.InputSystem.TouchPhase;

// Real detail/ScrollRect/Button/raycast path, with disposable QA profile and
// explicit fake cosmetic ownership. Does not grant purchases to any real account.
public sealed class CharacterSkinRackPlayTests
{
    sealed class Owner:ICharacterSkinOwnership
    {
        public string ProfileId{get;}="skin-rack-qa-"+Guid.NewGuid().ToString("N");
        public readonly HashSet<string> Owned=new HashSet<string>();
        public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);
        public bool OwnsEntitlement(string id)=>Owned.Contains(id);
    }
    sealed class Preferences:ICharacterSkinPreferences
    {
        readonly Dictionary<string,string> values=new Dictionary<string,string>();
        public string Read(string key)=>values.TryGetValue(key,out var value)?value:"";
        public void Write(string key,string value)=>values[key]=value;
    }
    EronyaMapTestAccount account;InteractionCaptureGameView view;LocalGameUI ui;Owner owner;Preferences preferences;
    InputSettings originalSettings,settings;Touchscreen touch;bool spanish;
    readonly List<InputDevice> disabled=new List<InputDevice>();
    IEnumerator Begin(int width=540,int height=960)
    {
        spanish=GameText.Spanish;GameText.SetLanguage(true);account=new EronyaMapTestAccount(0,botWin:true);
        originalSettings=InputSystem.settings;settings=Object.Instantiate(originalSettings);settings.hideFlags=HideFlags.HideAndDontSave;
        settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings=settings;view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.ConfigureCharacterSkinCommerce(cancel=>Task.FromResult<ICharacterSkinCommerceBinding>(null),new Preferences());
        owner=new Owner();preferences=new Preferences();CharacterSkinRuntime.Bind(owner,preferences);
        ui.NavigateMenu(1);yield return Settle();
        foreach(var device in InputSystem.devices.ToArray())if(device.enabled){disabled.Add(device);InputSystem.DisableDevice(device);}
        touch=InputSystem.AddDevice<Touchscreen>("EronyaSkinRackQA");touch.MakeCurrent();yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(touch!=null&&touch.added)InputSystem.RemoveDevice(touch);
        if(ui!=null){ui.CloseModal();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}yield return null;
        CharacterSkinRuntime.Clear();account?.Dispose();GameText.SetLanguage(spanish);
        if(originalSettings!=null)InputSystem.settings=originalSettings;
        if(settings!=null)Object.Destroy(settings);
        foreach(var device in disabled)if(device.added)InputSystem.EnableDevice(device);disabled.Clear();
        if(view!=null){view.RestoreSelection();yield return view.WaitForRestoration();}
    }
    IEnumerator Settle(){yield return new WaitForSecondsRealtime(.45f);yield return null;Canvas.ForceUpdateCanvases();}
    IEnumerator Frame(Vector2 point,TouchPhase phase)
    {InputSystem.QueueStateEvent(touch,new TouchState{touchId=1,position=point,phase=phase});yield return null;yield return null;}
    Vector2 Center(RectTransform rect)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    RectTransform Rack(string id)=>Find("Character skin rack "+id);
    Button Action(RectTransform rack)=>rack.Find("character-skin-action").GetComponent<Button>();
    string State(Transform tile)=>tile.Find("Skin equipped state").GetComponent<Text>().text;
    MenuCollectionScroll Gallery=>Find("Character skins viewport").GetComponent<MenuCollectionScroll>();
    void AssertFullyVisible(RectTransform rect,RectTransform viewport)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(viewport,RectTransformUtility.WorldToScreenPoint(null,corners[0])+Vector2.one),rect.name+" lower edge");
        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(viewport,RectTransformUtility.WorldToScreenPoint(null,corners[2])-Vector2.one),rect.name+" upper edge");
    }
    IEnumerator AssertRenderedArtworkCentered(Image art,string label)
    {
        Assert.NotNull(art.sprite,label);Reveal((RectTransform)art.transform.parent);yield return null;Canvas.ForceUpdateCanvases();
        var mesh=art.canvasRenderer.GetMesh();Assert.NotNull(mesh,label);Assert.GreaterOrEqual(mesh.vertexCount,4,label);
        // Inspect the rendered quad, rather than echoing the Image's pivot/anchoredPosition settings.
        var points=mesh.vertices.Select(v=>RectTransformUtility.WorldToScreenPoint(null,art.transform.TransformPoint(v))).ToArray();
        var min=new Vector2(points.Min(p=>p.x),points.Min(p=>p.y));var max=new Vector2(points.Max(p=>p.x),points.Max(p=>p.y));
        var center=Center(art.rectTransform);const float halfPixel=.5f;
        Assert.That((min.x+max.x)*.5f,Is.EqualTo(center.x).Within(halfPixel),label+" rendered horizontal center");
        Assert.That((min.y+max.y)*.5f,Is.EqualTo(center.y).Within(halfPixel),label+" rendered vertical center");
        Assert.Greater(max.x-min.x,0,label);Assert.Greater(max.y-min.y,0,label);
        Assert.That((max.x-min.x)/(max.y-min.y),Is.EqualTo(art.sprite.rect.width/art.sprite.rect.height).Within(.001f),label+" original aspect ratio");
        var corners=new Vector3[4];art.rectTransform.GetWorldCorners(corners);
        var lower=RectTransformUtility.WorldToScreenPoint(null,corners[0]);var upper=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
        Assert.GreaterOrEqual(min.x,lower.x-halfPixel,label);Assert.GreaterOrEqual(min.y,lower.y-halfPixel,label);
        Assert.LessOrEqual(max.x,upper.x+halfPixel,label);Assert.LessOrEqual(max.y,upper.y+halfPixel,label);
    }
    void Reveal(RectTransform target)
    {
        var scroll=target.GetComponentInParent<MenuCollectionScroll>();if(scroll==null)return;
        Canvas.ForceUpdateCanvases();var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.content,target);
        float offset=scroll.content.anchoredPosition.y,top=-bounds.max.y,bottom=-bounds.min.y;
        if(top<offset)offset=top;else if(bottom>offset+scroll.viewport.rect.height)offset=bottom-scroll.viewport.rect.height;
        scroll.StopMovement();scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
        Canvas.ForceUpdateCanvases();
    }
    IEnumerator Tap(Button button)
    {
        Reveal((RectTransform)button.transform);Canvas.ForceUpdateCanvases();var point=Center((RectTransform)button.transform);
        var data=new PointerEventData(EventSystem.current){position=point};var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);
        Assert.IsNotEmpty(hits,button.name);Assert.AreSame(button.gameObject,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject));
        yield return Frame(point,TouchPhase.Began);yield return Frame(point,TouchPhase.Ended);yield return null;
    }
    void CheckDetailEnvelope(string id)
    {
        Canvas.ForceUpdateCanvases();
        var stage=Find("Lobby figure stage");var art=stage.GetComponentInChildren<LobbyFrameGraphic>();
        Assert.IsNotNull(art,id);
        var bounds=art.VisibleDrawingBounds;
        float x1=stage.InverseTransformPoint(art.rectTransform.TransformPoint(new Vector3(bounds.xMin,bounds.yMin,0))).x;
        float x2=stage.InverseTransformPoint(art.rectTransform.TransformPoint(new Vector3(bounds.xMax,bounds.yMax,0))).x;
        Assert.Greater(bounds.width,0,id);
        Assert.GreaterOrEqual(x1,stage.rect.xMin-.5f,id+" left edge");
        Assert.LessOrEqual(x2,stage.rect.xMax+.5f,id+" right edge");
    }
    [UnityTest] public IEnumerator BattleSheetKeepsTheActorsFrozenPortrait()
    {
        yield return Begin();
        var skin=CharacterSkinCatalog.Find("floru-christmas-tree");owner.Owned.Add(skin.Entitlement);
        Assert.IsTrue(CharacterSkinRuntime.Select("flo",skin.Id));
        Assert.IsTrue(ui.Match.StartMatch("cael",new[]{"flo"}));ui.Match.Player.AddCombatCoins(30);
        int slot=Array.FindIndex(ui.Match.Player.Offers.ToArray(),o=>o!=null&&o.UnitId=="flo");Assert.GreaterOrEqual(slot,0);
        Assert.IsTrue(ui.Match.BuyAndPlace(slot,ui.Match.Player.Offers[slot].Token,ui.Match.Board.GetCell(0,9)));
        var unit=ui.Match.Player.Owned["flo"];
        var binding=ui.Match.Actors[unit].GetComponent<CharacterSkinBinding>();
        Assert.NotNull(binding);Assert.AreSame(skin,binding.Skin);
        var costume=CharacterSkinArtwork.Icon(skin);Assert.NotNull(costume);
        var original=CharacterCombatPortraits.Get("flo")??CharacterUiArtwork.Portrait("flo");
        Assert.NotNull(original);Assert.AreNotSame(original,costume);
        // Changing a preference cannot replace a live actor's frozen costume or leak it to a rival.
        Assert.IsTrue(CharacterSkinRuntime.Select("flo",""));
        ui.ShowInspection(unit,false);yield return Settle();
        Assert.IsTrue(Find("Base ability").GetComponentsInChildren<Image>().Any(i=>i.sprite==costume));
        ui.CloseModal();yield return null;
        binding.Bind(null);Assert.IsTrue(CharacterSkinRuntime.Select("flo",skin.Id));
        ui.ShowInspection(unit,true);yield return Settle();
        var portraits=Find("Base ability").GetComponentsInChildren<Image>();
        Assert.IsTrue(portraits.Any(i=>i.sprite==original));Assert.IsFalse(portraits.Any(i=>i.sprite==costume));
        ui.CloseModal();ui.Match.Menu();
    }
    [UnityTest] public IEnumerator TallPhoneShowsEntireBrolAndActionBeforeScrolling()
    {
        yield return Begin(360,800);owner.Owned.Add("skin:brol-decorated");
        yield return OpenRack("arboreo");
        AssertFullyVisible((RectTransform)Action(Rack("arboreo")).transform,Gallery.viewport);
        yield return Tap(Rack("arboreo").Find("Skin thumbnail brol-decorated").GetComponent<Button>());
        yield return Tap(Action(Rack("arboreo")));yield return Settle();
        Assert.AreEqual("brol-decorated",CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        yield return Capture("tall-brol-gallery");
        yield return Tap(Find("character-skins-back").GetComponent<Button>());yield return Settle();
        CheckDetailEnvelope("arboreo");
        yield return Capture("tall-brol-dressed");
    }
    IEnumerator OpenRack(string id)
    {
        ui.OpenLobbyCharacterDetails(id);yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Character skin rack "+id),"The detail contains the hanger button.");
        CheckDetailEnvelope(id);
        var shortcut=Find("character-skins-open-gallery");
        Assert.AreEqual(new Vector2(187,54),shortcut.rect.size,"The original touch area is preserved.");
        var hanger=shortcut.GetComponentInChildren<CharacterSkinHangerGraphic>();Assert.NotNull(hanger);Assert.IsTrue(hanger.enabled);Assert.IsFalse(hanger.raycastTarget);
        Assert.IsTrue(shortcut.GetComponentsInChildren<Text>().All(t=>string.IsNullOrEmpty(t.text)),"The hanger replaces SKINS/ASPECTOS text.");
        yield return Tap(shortcut.GetComponent<Button>());yield return null;Canvas.ForceUpdateCanvases();
        Assert.NotNull(Find("Character skins"));Assert.NotNull(Find("character-skins-back"));
        Assert.AreSame(Find("Character skins"),Find("character-skins-back").parent,"Back remains outside the gallery scroll.");
        Assert.IsTrue(Gallery.vertical);Assert.IsFalse(Gallery.horizontal);
        Assert.IsNull(Find("Character skins").GetComponent<LobbyModalFrost>());
        Assert.IsFalse(Rack(id).GetComponentsInChildren<CharacterSkinRackGraphic>().Any());
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Large skin preview"||r.name=="Lobby figure stage"));
    }
    [UnityTest] public IEnumerator EveryCharacterDetailKeepsBaseAndOnlyFiveHaveExtraThumbnails()
    {
        yield return Begin();int count=0,variants=0;
        foreach(string id in ui.Match.Config.Units.Select(u=>u.Id))
        {
            yield return OpenRack(id);var rack=Rack(id);
            var tiles=rack.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Skin thumbnail ")).ToArray();
            bool variant=CharacterSkinCatalog.ForCharacter(id)!=null;Assert.AreEqual(variant?2:1,tiles.Length,id);
            var original=tiles.Single(b=>b.name=="Skin thumbnail base");
            Assert.AreEqual("EN USO",State(original.transform),id);
            Assert.AreEqual(1,tiles.Count(b=>State(b.transform)=="EN USO"));
            Assert.AreEqual("BASE",original.transform.Find("Skin option name").GetComponent<Text>().text);
            var image=original.transform.Find("Thumbnail artwork").GetComponent<Image>();
            Assert.NotNull(image.sprite,id);Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/"+id),image.sprite,id);
            yield return AssertRenderedArtworkCentered(image,id+" BASE");
            if(variant)yield return AssertRenderedArtworkCentered(tiles.Single(b=>b!=original).transform.Find("Thumbnail artwork").GetComponent<Image>(),id+" skin");
            count++;if(variant)variants++;
        }
        Assert.AreEqual(45,count);Assert.AreEqual(5,variants);
    }
    [UnityTest] public IEnumerator BaseOnlyGalleryFitsNarrowScreenAndUsesActualShortcutTouch()
    {
        yield return Begin(320,568);yield return OpenRack("anuik");
        Assert.AreEqual(1,Rack("anuik").GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Skin thumbnail ")));
        Assert.IsFalse(Action(Rack("anuik")).interactable);
        AssertFullyVisible((RectTransform)Action(Rack("anuik")).transform,Gallery.viewport);yield return Capture("skin-gallery-base-320");
    }
    [UnityTest] public IEnumerator PreviewNeverEquipsAndBaseRemainsAfterEquippingVariant()
    {
        yield return Begin(393,852);owner.Owned.Add("skin:brol-decorated");yield return OpenRack("arboreo");
        var rackPosition=Rack("arboreo").position;
        yield return Tap(Rack("arboreo").Find("Skin thumbnail brol-decorated").GetComponent<Button>());
        Assert.AreEqual(rackPosition,Rack("arboreo").position,"Changing preview must not shift the rack or its touch targets.");
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo"),"Looking at a skin cannot equip it.");
        Assert.AreEqual("EN USO",State(Rack("arboreo").Find("Skin thumbnail base")));
        yield return Tap(Action(Rack("arboreo")));Assert.AreEqual("brol-decorated",CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        Assert.NotNull(Rack("arboreo").Find("Skin thumbnail base"));
        Assert.AreEqual("EN USO",State(Rack("arboreo").Find("Skin thumbnail brol-decorated")));
        yield return Tap(Rack("arboreo").Find("Skin thumbnail base").GetComponent<Button>());
        Assert.AreEqual("brol-decorated",CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        yield return Tap(Action(Rack("arboreo")));Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo"));
        Assert.AreEqual("EN USO",State(Rack("arboreo").Find("Skin thumbnail base")));
    }
    [UnityTest] public IEnumerator HorizontalDragOverBuyWaitsForReleaseAndNeverRequestsPurchase()
    {
        yield return Begin();int purchases=0;ui.CanPurchaseCharacterSkin=_=>true;ui.RequestCharacterSkinPurchase=(_,done)=>{purchases++;done();};
        yield return OpenRack("kayon");yield return Tap(Rack("kayon").Find("Skin thumbnail wudo-nutcracker").GetComponent<Button>());
        var action=Action(Rack("kayon"));Reveal((RectTransform)action.transform);Assert.IsTrue(action.interactable);Assert.IsTrue(ui.CanSwipeMenu);
        int origin=ui.MenuTab;var start=Center((RectTransform)action.transform);
        float pixelWidth=ui.CanvasRoot.rect.width*ui.CanvasRoot.lossyScale.x;var end=start+Vector2.right*(pixelWidth*.42f);
        yield return Frame(start,TouchPhase.Began);yield return Frame(end,TouchPhase.Moved);yield return new WaitForSecondsRealtime(.4f);
        Assert.AreEqual(origin,ui.MenuTab);Assert.AreEqual(0,purchases);Assert.IsNull(CharacterSkinRuntime.Selection.Selected("kayon"));
        yield return Frame(end,TouchPhase.Ended);yield return Settle();Assert.AreEqual(origin-1,ui.MenuTab,"The detail must navigate only after release.");Assert.AreEqual(0,purchases,"A swipe must not request a purchase.");
    }
    [UnityTest] public IEnumerator GalleryScrollsVerticallyWithoutBuyingOrEquippingAndBackRestoresTheSameAbility()
    {
        yield return Begin(320,568);int purchases=0;ui.CanPurchaseCharacterSkin=_=>true;ui.RequestCharacterSkinPurchase=(_,done)=>{purchases++;done();};
        ui.OpenLobbyCharacterDetails("kayon",0);yield return null;
        string title=Find("Lobby selected skill name").GetComponent<Text>().text;
        yield return Tap(Find("character-skins-open-gallery").GetComponent<Button>());
        yield return Tap(Rack("kayon").Find("Skin thumbnail wudo-nutcracker").GetComponent<Button>());
        Gallery.StopMovement();Gallery.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();
        Assert.Greater(Gallery.content.rect.height,Gallery.viewport.rect.height,"The two cards and action are reached by vertical scroll.");
        var action=Action(Rack("kayon"));Assert.IsTrue(action.interactable);int tab=ui.MenuTab;
        AssertFullyVisible((RectTransform)action.transform,Gallery.viewport);
        float before=Gallery.content.anchoredPosition.y;var start=Center((RectTransform)action.transform);var end=start+Vector2.down*90;
        yield return Frame(start,TouchPhase.Began);
        // The threshold-crossing event starts ScrollRect's drag at its current point. Continue moving after it.
        float thresholdStep=Mathf.Max(1,EventSystem.current.pixelDragThreshold)+1;
        yield return Frame(start+Vector2.down*thresholdStep,TouchPhase.Moved);yield return Frame(end,TouchPhase.Moved);
        Assert.Less(Gallery.content.anchoredPosition.y,before,"The held vertical gesture must move the gallery before release.");
        Assert.AreEqual(tab,ui.MenuTab);Assert.AreEqual(0,purchases);Assert.IsNull(CharacterSkinRuntime.Selection.Selected("kayon"));
        yield return Frame(end,TouchPhase.Ended);yield return Settle();
        Assert.Less(Gallery.content.anchoredPosition.y,before);Assert.AreEqual(tab,ui.MenuTab);Assert.AreEqual(0,purchases);
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected("kayon"));
        yield return Tap(Find("character-skins-back").GetComponent<Button>());
        Assert.NotNull(Find("Character details"));Assert.AreEqual(title,Find("Lobby selected skill name").GetComponent<Text>().text);
        Assert.NotNull(Find("character-skins-open-gallery"));Assert.AreEqual(0,purchases);
    }
    [UnityTest] public IEnumerator CancelledHorizontalGestureKeepsGalleryAndNeverBuys()
    {
        yield return Begin(393,852);int purchases=0;ui.CanPurchaseCharacterSkin=_=>true;ui.RequestCharacterSkinPurchase=(_,done)=>{purchases++;done();};
        yield return OpenRack("kayon");yield return Tap(Rack("kayon").Find("Skin thumbnail wudo-nutcracker").GetComponent<Button>());
        var action=Action(Rack("kayon"));Reveal((RectTransform)action.transform);int tab=ui.MenuTab;
        var start=Center((RectTransform)action.transform);float width=ui.CanvasRoot.rect.width*ui.CanvasRoot.lossyScale.x;
        var end=start+Vector2.right*(width*.40f);
        yield return Frame(start,TouchPhase.Began);yield return Frame(end,TouchPhase.Moved);yield return Frame(end,TouchPhase.Canceled);yield return Settle();
        Assert.AreEqual(tab,ui.MenuTab);Assert.NotNull(Find("Character skins"));Assert.AreEqual(0,purchases);
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected("kayon"));yield return Capture("skin-gallery-tall-393");
    }
    IEnumerator Capture(string label)
    {
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");Assert.IsNotEmpty(directory);
        Directory.CreateDirectory(directory);string path=Path.Combine(directory,label+".png");
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64);TestContext.WriteLine(path);
    }
}
