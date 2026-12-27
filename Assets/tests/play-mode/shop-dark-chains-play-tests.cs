using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class ShopDarkChainsPlayTests
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}
        .Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    readonly string[] keys={"monster-pouch.language","monster-pouch.player-name",CardTableTheme.PreferenceKey,CardTableTheme.LobbyPreferenceKey,
        "monster-pouch.progress.v1","monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps","monster-pouch.volume","monster-pouch.music-volume"};
    string directory,identity;string[] oldDirectories,saved;bool[] existed;bool spanish;
    MatchConfig catalogue;LocalGameUI ui;InteractionCaptureGameView view;
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchShopDarkQA",Guid.NewGuid().ToString("N"));
        oldDirectories=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,Path.Combine(directory,"store-"+i));
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();spanish=GameText.Spanish;
        // Audio preferences are floats; preserve their actual storage type.
        effects=PlayerPrefs.GetFloat("monster-pouch.volume");music=PlayerPrefs.GetFloat("monster-pouch.music-volume");
        foreach(string key in keys)PlayerPrefs.DeleteKey(key);
        GameText.SetLanguage(true);
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        var store=new LocalGuestProfileStore(Path.Combine(directory,"store-0"));identity=store.OpenOrCreate(false).ProfileId;
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
    }
    float effects,music;
    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if(ui!=null){ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);ui=null;}
            yield return null;
        }
        finally
        {
            view?.RestoreSelection();
            for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,oldDirectories[i]);
            GameText.SetLanguage(spanish);
            for(int i=0;i<keys.Length;i++)if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);
            if(existed[8])PlayerPrefs.SetFloat(keys[8],effects);if(existed[9])PlayerPrefs.SetFloat(keys[9],music);
            PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(identity));PlayerPrefs.DeleteKey("monster-pouch.lobby.mode."+identity);PlayerPrefs.Save();
            if(catalogue!=null)Object.Destroy(catalogue);
            string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchShopDarkQA"))+Path.DirectorySeparatorChar;
            Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
        if(view!=null)yield return view.WaitForRestoration();
    }
    [TestCase(0,300,4)] [TestCase(74,300,4)] [TestCase(75,300,3)]
    [TestCase(150,300,2)] [TestCase(225,300,1)] [TestCase(299,300,1)]
    [TestCase(300,300,0)] [TestCase(599,600,1)] [TestCase(600,600,0)]
    [TestCase(0,0,0)] [TestCase(1499,1500,1)] [TestCase(1500,1500,0)]
    public void ChainsDisappearOnePerTrancheButNeverUnlockEarly(long trophies,int unlock,int expected)
    {Assert.AreEqual(expected,ShopMachineChainGraphic.Remaining(trophies,unlock));}
    [UnityTest] public IEnumerator ShopAt540x960(){yield return InspectShop(540,960);}
    [UnityTest] public IEnumerator ShopAt1080x2400(){yield return InspectShop(1080,2400);}
    object Call(string method,params object[] args)=>typeof(LocalGameUI).GetMethod(method,Flags).Invoke(ui,args);
    RectTransform Rect(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r=>r.name==name&&r.gameObject.activeInHierarchy);
    Button Button(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b=>b.name==name&&b.gameObject.activeInHierarchy);
    Text[] Texts(Transform root)=>root.GetComponentsInChildren<Text>().Where(t=>t.gameObject.activeInHierarchy).ToArray();
    IEnumerator InspectShop(int width,int height)
    {
        foreach(var previous in Object.FindObjectsByType<LocalGameUI>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {previous.gameObject.SetActive(false);Object.Destroy(previous.gameObject);}
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.Menu();ui.CloseModal();Call("UpdateLayout");
        typeof(LocalGameUI).GetField("menuPage",Flags).SetValue(ui,"shop");
        typeof(LocalGameUI).GetField("menuTab",Flags).SetValue(ui,0);
        ui.RenderPage();yield return Settle();
        Assert.IsNotNull(Rect("Menu background"));
        var shade=Rect("Brief scenery shade").GetComponent<Image>();Assert.That(shade.color.a,Is.InRange(.3f,.6f));
        Assert.IsNotNull(Rect("Painted lobby artwork").GetComponent<Image>().sprite);
        var title=Rect("Shop title");var corners=new Vector3[4];title.GetWorldCorners(corners);
        var canvas=title.GetComponentInParent<Canvas>();var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        float topGap=Screen.safeArea.yMax-RectTransformUtility.WorldToScreenPoint(camera,corners[2]).y;
        Assert.That(topGap,Is.InRange(0f,50f*canvas.scaleFactor),"Shop header follows the safe top on tall screens.");
        for(int i=0;i<3;i++)Assert.IsTrue(Button("Shop tab "+i).interactable);
        var chains=ui.CanvasRoot.GetComponentsInChildren<ShopMachineChainGraphic>();
        Assert.GreaterOrEqual(chains.Length,4);Assert.IsTrue(chains.All(c=>c.ChainCount==4));
        Assert.AreEqual(chains.Length,chains.Select(c=>c.Layout).Distinct().Count(),"Each locked machine has a distinct weave.");
        var visibleMesh=chains.First().canvasRenderer.GetMesh();Assert.IsNotNull(visibleMesh);Assert.Greater(visibleMesh.vertexCount,0);
        foreach(var chain in chains)
        {
            Assert.IsFalse(chain.raycastTarget);
            AssertNoPermanentRequirement(chain.transform.parent.parent);
        }
        var machineCatalogue=(GuestShopCatalogue)Call("LoadShopCatalogue");
        foreach(var machineOffer in machineCatalogue.Offers.Where(o=>o.Kind==GuestShopOfferKind.FactionMachine))
        {
            var card=Rect("Shop offer "+machineOffer.Id);
            Assert.IsFalse(Texts(card).Any(t=>t.name.StartsWith("Shop price ")),"Card prices belong in details only.");
            Assert.IsTrue(Texts(card).All(t=>t.text=="COMPRAR"||t.text=="COMPLETA"||t.name.StartsWith("Shop machine cycle ")));
            var cycle=card.GetComponentsInChildren<Text>().SingleOrDefault(t=>t.name.StartsWith("Shop machine cycle "));
            if(cycle!=null)
            {
                Assert.LessOrEqual(cycle.fontSize,14);
                Assert.Greater(((RectTransform)cycle.transform.parent).anchoredPosition.x,card.rect.width/2);
            }
        }
        var unlockedMachine=machineCatalogue.Offers.First(o=>o.Kind==GuestShopOfferKind.FactionMachine&&o.RequiredTrophies==0);
        Call("ShowShopOffer",unlockedMachine.Id);yield return Settle();
        Assert.IsNotNull(Button("Shop buy EarthAndSun"));Assert.IsNotNull(Button("Shop buy Saturn"));
        Assert.IsTrue(Texts(Rect("Shop confirmation "+unlockedMachine.Id)).Any(t=>t.name.StartsWith("Shop price ")));
        ui.CloseModal();
        yield return Capture("machines");
        var locked=ui.CanvasRoot.GetComponentsInChildren<Button>().First(b=>b.name=="Shop locked machine tap");
        Tap(locked);yield return new WaitForSecondsRealtime(.2f);
        var toast=Rect("Shop unlock toast");Assert.IsTrue(Texts(toast).Single().text.StartsWith("Se desbloquea a "));
        Assert.Greater(toast.GetComponent<CanvasGroup>().alpha,.99f);Assert.IsFalse(toast.GetComponent<CanvasGroup>().blocksRaycasts);
        yield return Capture("locked-toast-es");
        // A screenshot can take longer than the toast lifetime on a busy editor.
        // Observe a fresh interaction frame by frame instead of adding capture time to a fixed delay.
        Tap(locked);toast=Rect("Shop unlock toast");
        bool reachedFull=false,faded=false;deadline=Time.realtimeSinceStartup+5;
        while(toast!=null&&Time.realtimeSinceStartup<deadline)
        {
            float alpha=toast.GetComponent<CanvasGroup>().alpha;
            if(alpha>=.99f)reachedFull=true;
            if(reachedFull&&alpha>0&&alpha<.99f)faded=true;
            yield return null;
        }
        Assert.IsTrue(faded,"The requirement fades away after it is fully visible.");
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Shop unlock toast"));
        GameText.SetLanguage(false);Call("ShowShopUnlockToast",300);yield return new WaitForSecondsRealtime(.2f);
        Assert.AreEqual("Unlocks at 300 trophies",Texts(Rect("Shop unlock toast")).Single().text);
        yield return new WaitForSecondsRealtime(2);GameText.SetLanguage(true);
        Button("Shop tab 1").onClick.Invoke();yield return Settle();
        Assert.IsEmpty(ui.CanvasRoot.GetComponentsInChildren<ShopMachineChainGraphic>());
        foreach(var id in new[]{"aquarion","geothar","volkanar","aireola"})
        {
            var images=Rect("Shop offer case-"+id).GetComponentsInChildren<Image>();
            var sprite=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+id);
            Assert.AreEqual((Color)new Color32(99,108,120,255),images.Single(i=>i.sprite==sprite).color);
        }
        yield return Capture("cases");
        var config=(GuestShopCatalogue)Call("LoadShopCatalogue");
        var offer=config.Offers.First(o=>o.Kind==GuestShopOfferKind.FactionCase&&o.RequiredTrophies==0);
        Call("ShowShopOffer",offer.Id);yield return Settle();
        var modal=Rect("Shop confirmation "+offer.Id);
        foreach(string payment in new[]{"Earth","Sun","Saturn"})Assert.IsNotNull(Button("Shop buy "+payment));
        Assert.IsFalse(modal.GetComponentsInChildren<Button>().Any(b=>b.name=="Shop buy EarthAndSun"));
        yield return Capture("case-three-payments");ui.CloseModal();
        Call("ShowShopOdds","faction-naturalis");yield return Settle();
        // Economy document replaced the old four-card/3-Saturn table. Check
        // the active amounts and their nominal/effective odds in the rendered rows.
        var oddsContent=Rect("Shop odds rows content");
        var profileStore=new LocalGuestProfileStore(Path.Combine(directory,"store-0"));
        var quote=profileStore.PreviewShop(ui.Match.Config,config,"faction-naturalis",(GuestPouchRoomConfiguration)Call("PouchRoomConfiguration"));
        Assert.AreEqual(GuestShopStatus.Ready,quote.Status);
        var saturnAmounts=Texts(oddsContent).Where(t=>t.name=="Shop price Saturncoins").ToArray();
        CollectionAssert.AreEquivalent(quote.Offer.EconomyTable.SaturnAmounts.Select(a=>a.ToString(System.Globalization.CultureInfo.InvariantCulture)),saturnAmounts.Select(t=>t.text));
        foreach(var amountText in saturnAmounts)
        {
            long amount=long.Parse(amountText.text,System.Globalization.CultureInfo.InvariantCulture);
            decimal nominal=quote.NominalOdds.Where(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==PermanentCurrency.Saturncoins&&r.Amount==amount).Sum(r=>r.Percentage);
            decimal effective=quote.Odds.Where(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==PermanentCurrency.Saturncoins&&r.Amount==amount).Sum(r=>r.Percentage);
            string expected=nominal.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture)+"% / "+effective.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture)+"%";
            var sameRow=Texts(oddsContent).Where(t=>t!=amountText&&Mathf.Abs(t.rectTransform.anchoredPosition.y-amountText.rectTransform.anchoredPosition.y)<.01f).ToArray();
            Assert.IsTrue(sameRow.Any(t=>t.text==expected),"Missing odds next to Saturn amount "+amount);
        }
        Assert.That(quote.NominalOdds.Sum(r=>r.Percentage),Is.EqualTo(100m).Within(.00001m));
        Assert.That(quote.Odds.Sum(r=>r.Percentage),Is.EqualTo(100m).Within(.00001m));
        yield return Capture("machine-saturn-odds");ui.CloseModal();
        Button("Shop tab 2").onClick.Invoke();yield return Settle();
        Assert.IsNotNull(Rect("Shop Saturn real money"));yield return Capture("resources");
    }
    void Tap(Button button)
    {
        Canvas.ForceUpdateCanvases();var rect=button.GetComponent<RectTransform>();
        var canvas=rect.GetComponentInParent<Canvas>();var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        var data=new PointerEventData(EventSystem.current){pointerId=79,button=PointerEventData.InputButton.Left,
            position=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);Assert.IsNotEmpty(hits);
        var actual=hits.Select(h=>h.gameObject.GetComponentInParent<Button>()).FirstOrDefault(b=>b!=null);
        Assert.AreEqual(button,actual,"The locked machine is a live touch target.");
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerClickHandler);
    }
    void AssertNoPermanentRequirement(Transform root)
    {
        foreach(var text in Texts(root))
        {
            Assert.IsFalse(text.text.IndexOf("trofeo",StringComparison.OrdinalIgnoreCase)>=0,text.text);
            Assert.IsFalse(text.text.IndexOf("troph",StringComparison.OrdinalIgnoreCase)>=0,text.text);
            Assert.IsFalse(text.text.Contains("🏆"),text.text);
        }
    }
    IEnumerator Settle()
    {
        yield return new WaitForSecondsRealtime(.4f);float deadline=Time.realtimeSinceStartup+5;
        while(ui.CanvasRoot.GetComponentsInChildren<LobbyModalFrost>().Any(f=>f.GetComponent<CanvasGroup>().alpha<.99f)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<LobbyModalFrost>().All(f=>f.GetComponent<CanvasGroup>().alpha>=.99f));
        Canvas.ForceUpdateCanvases();yield return null;yield return null;
    }
    IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_SHOP_DARK_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","shop-dark-chains");
        folder=Path.Combine(folder,Path.GetFileName(directory));Directory.CreateDirectory(folder);string path=Path.Combine(folder,name+"-"+Screen.width+"x"+Screen.height+".png");
        Canvas.ForceUpdateCanvases();ScreenCapture.CaptureScreenshot(path);
        float deadline=Time.realtimeSinceStartup+8;while(!File.Exists(path)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(File.Exists(path),path);
    }
}
