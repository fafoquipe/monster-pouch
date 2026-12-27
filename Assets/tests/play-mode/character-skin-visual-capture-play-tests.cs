using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Visual evidence of imported art in the actual gallery. No account or wallet mutations.
public sealed class CharacterSkinVisualCapturePlayTests
{
    sealed class Owner:ICharacterSkinOwnership
    {
        public string ProfileId=>"skin-visual-only-qa";
        public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);
        public bool OwnsEntitlement(string id)=>CharacterSkinCatalog.All.Any(s=>s.Entitlement==id);
    }
    sealed class Preferences:ICharacterSkinPreferences
    {
        readonly Dictionary<string,string> values=new Dictionary<string,string>();
        public string Read(string key)=>values.TryGetValue(key,out var v)?v:"";
        public void Write(string key,string value)=>values[key]=value;
    }
    EronyaMapTestAccount account;InteractionCaptureGameView view;LocalGameUI ui;bool spanish;
    IEnumerator Begin(int width,int height)
    {
        spanish=GameText.Spanish;GameText.SetLanguage(true);account=new EronyaMapTestAccount(0);
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.ConfigureCharacterSkinCommerce(cancel=>Task.FromResult<ICharacterSkinCommerceBinding>(null),new Preferences());
        CharacterSkinRuntime.Bind(new Owner(),new Preferences());
        ui.NavigateMenu(1);yield return new WaitForSecondsRealtime(.5f);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}yield return null;
        CharacterSkinRuntime.Clear();account?.Dispose();GameText.SetLanguage(spanish);
        if(view!=null){view.RestoreSelection();yield return view.WaitForRestoration();}
    }
    IEnumerator Capture(CharacterSkin skin,string suffix)
    {
        Assert.IsTrue(CharacterSkinArtwork.Complete(skin));Assert.IsTrue(CharacterSkinRuntime.Select(skin.CharacterId,skin.Id));
        ui.OpenLobbyCharacterDetails(skin.CharacterId);yield return null;
        var shortcut=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="character-skins-open-gallery");
        Assert.NotNull(shortcut.GetComponentInChildren<CharacterSkinHangerGraphic>());
        Assert.IsTrue(shortcut.GetComponentsInChildren<Text>().All(t=>string.IsNullOrEmpty(t.text)));
        if(skin.Id=="wudo-nutcracker")
        {
            string snapFolder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");Assert.IsNotEmpty(snapFolder);Directory.CreateDirectory(snapFolder);
            string snap=Path.Combine(snapFolder,"skin-hanger-button-"+suffix+".png");
            Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;ScreenCapture.CaptureScreenshot(snap);
            for(int i=0;i<90;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(snap)&&new FileInfo(snap).Length>64)break;}
            Assert.IsTrue(File.Exists(snap)&&new FileInfo(snap).Length>64);TestContext.WriteLine(snap);
        }
        shortcut.onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
        var rack=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Character skin rack "+skin.CharacterId);
        Assert.IsNull(rack.Find("Large skin preview"),"The gallery contains only its collection cards.");
        var original=rack.Find("Skin thumbnail base/Thumbnail artwork").GetComponent<Image>();
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/"+skin.CharacterId),original.sprite);Assert.IsTrue(original.enabled);
        var costume=rack.Find("Skin thumbnail "+skin.Id+"/Thumbnail artwork").GetComponent<Image>();
        Assert.AreSame(CharacterSkinArtwork.Icon(skin),costume.sprite);Assert.IsTrue(costume.enabled);
        Assert.AreEqual("EN USO",rack.Find("Skin thumbnail "+skin.Id+"/Skin equipped state").GetComponent<Text>().text);
        var viewport=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Character skins viewport");
        var scroll=viewport.GetComponent<MenuCollectionScroll>();scroll.StopMovement();scroll.verticalNormalizedPosition=1;
        var corners=new Vector3[4];rack.Find("Skin thumbnail base").GetComponent<RectTransform>().GetWorldCorners(corners);
        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(viewport,RectTransformUtility.WorldToScreenPoint(null,corners[0])+Vector2.one));
        Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(viewport,RectTransformUtility.WorldToScreenPoint(null,corners[2])-Vector2.one));
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");Assert.IsNotEmpty(folder);Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"skin-gallery-"+skin.Id+"-"+suffix+".png");
        view.RepaintForCapture();yield return null;ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64);TestContext.WriteLine(path);
        scroll.StopMovement();scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();
        path=Path.Combine(folder,"skin-gallery-"+skin.Id+"-"+suffix+"-bottom.png");
        view.RepaintForCapture();yield return null;ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64);TestContext.WriteLine(path);
    }
    [UnityTest] public IEnumerator FiveImportedVariantsRemainCompleteInTheActualGallery()
    {yield return Begin(540,960);foreach(var skin in CharacterSkinCatalog.All)yield return Capture(skin,"540");}
    [UnityTest] public IEnumerator WudoSkinAndBaseFitTheNarrowActualGallery()
    {yield return Begin(320,568);yield return Capture(CharacterSkinCatalog.Find("wudo-nutcracker"),"320");}
}
