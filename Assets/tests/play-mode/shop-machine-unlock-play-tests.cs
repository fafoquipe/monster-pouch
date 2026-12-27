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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class ShopMachineUnlockStateTests
{
    static ShopMachineUnlockEntry Entry(string id, bool unlocked) => new ShopMachineUnlockEntry { Id=id, Unlocked=unlocked };
    [Test] public void NewProfileQueuesOnlyTheThresholdCrossing()
    {
        var state=new ShopMachineUnlockState();
        state.Observe(new[]{Entry("initial",true),Entry("next",false)});
        Assert.IsFalse(state.TryConsume("initial")); Assert.IsFalse(state.TryConsume("next"));
        state.Observe(new[]{Entry("initial",true),Entry("next",true)});
        Assert.IsTrue(state.TryConsume("next")); Assert.IsFalse(state.TryConsume("next"));
    }
    [Test] public void ExistingAccountMigratesWithoutPlayingEveryUnlockedMachine()
    {
        var state=new ShopMachineUnlockState();
        state.Observe(new[]{Entry("a",true),Entry("b",true),Entry("c",false)});
        CollectionAssert.IsEmpty(state.Pending);
        Assert.IsFalse(state.TryConsume("a")); Assert.IsFalse(state.TryConsume("b"));
        state.Observe(new[]{Entry("c",true)}); Assert.IsTrue(state.TryConsume("c"));
    }
    [Test] public void RebuildAndReentryDoNotConsumeOrQueueTwice()
    {
        var state=new ShopMachineUnlockState();
        state.Observe(new[]{Entry("a",false)}); state.Observe(new[]{Entry("a",true)});
        state.Observe(new[]{Entry("a",true)}); Assert.AreEqual(1,state.Pending.Count);
        Assert.IsTrue(state.TryConsume("a"));
        state.Observe(new[]{Entry("a",true)}); Assert.IsFalse(state.TryConsume("a"));
    }
    [Test] public void RestartBeforeEntryKeepsPendingAndCloseOrSkipAfterStartKeepsConsumed()
    {
        var state=new ShopMachineUnlockState();
        state.Observe(new[]{Entry("a",false)}); state.Observe(new[]{Entry("a",true)});
        state=JsonUtility.FromJson<ShopMachineUnlockState>(JsonUtility.ToJson(state));
        Assert.IsTrue(state.TryConsume("a"));
        state=JsonUtility.FromJson<ShopMachineUnlockState>(JsonUtility.ToJson(state));
        state.Observe(new[]{Entry("a",true)}); Assert.IsFalse(state.TryConsume("a"));
    }
    [Test] public void ProfileSwitchKeepsIndependentPendingAndPresentationHistory()
    {
        var a=new ShopMachineUnlockState(); var b=new ShopMachineUnlockState();
        a.Observe(new[]{Entry("a",false)}); b.Observe(new[]{Entry("a",false)});
        a.Observe(new[]{Entry("a",true)}); Assert.IsTrue(a.TryConsume("a"));
        Assert.IsFalse(b.TryConsume("a")); b.Observe(new[]{Entry("a",true)});
        Assert.IsTrue(b.TryConsume("a")); Assert.IsFalse(a.TryConsume("a"));
        Assert.AreNotEqual(ShopMachineUnlockState.PreferenceKey("profile-a"),ShopMachineUnlockState.PreferenceKey("profile-b"));
    }
}

// Isolated native fixture; root runs this together with its Unity test batch.
public sealed class ShopMachineUnlockPlayTests
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}
        .Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    readonly string[] keys={"monster-pouch.language","monster-pouch.player-name",CardTableTheme.PreferenceKey,CardTableTheme.LobbyPreferenceKey,
        "monster-pouch.progress.v1","monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps"};
    string root,identity; string[] previous,saved; bool[] existed; bool spanish;
    bool hadEffects,hadMusic; float effects,music;
    MatchConfig catalogue; LocalGameUI ui; InteractionCaptureGameView view;
    string Guest=>Path.Combine(root,"Guest");
    LocalGuestProfileStore Store=>new LocalGuestProfileStore(Guest);
    [SetUp] public void Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"MonsterPouchShopUnlockQA",Guid.NewGuid().ToString("N"));
        Assert.IsTrue(Overrides.All(p=>p!=null)); previous=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        Overrides[0].SetValue(null,Guest); Overrides[1].SetValue(null,Path.Combine(root,"Progress")); Overrides[2].SetValue(null,Path.Combine(root,"Decks"));
        saved=keys.Select(PlayerPrefs.GetString).ToArray(); existed=keys.Select(PlayerPrefs.HasKey).ToArray(); spanish=GameText.Spanish;
        hadEffects=PlayerPrefs.HasKey("monster-pouch.volume"); effects=PlayerPrefs.GetFloat("monster-pouch.volume");
        hadMusic=PlayerPrefs.HasKey("monster-pouch.music-volume"); music=PlayerPrefs.GetFloat("monster-pouch.music-volume");
        foreach(string key in keys)PlayerPrefs.DeleteKey(key); GameText.SetLanguage(true);
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        identity=Store.OpenOrCreate(false).ProfileId;
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,Store.ChooseStarter(catalogue,"cael"));
    }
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
            for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,previous[i]);
            PlayerPrefs.DeleteKey(ShopMachineUnlockState.PreferenceKey(identity));
            PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(identity)); PlayerPrefs.DeleteKey("monster-pouch.lobby.mode."+identity);
            GameText.SetLanguage(spanish);
            for(int i=0;i<keys.Length;i++)if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);
            if(hadEffects)PlayerPrefs.SetFloat("monster-pouch.volume",effects);else PlayerPrefs.DeleteKey("monster-pouch.volume");
            if(hadMusic)PlayerPrefs.SetFloat("monster-pouch.music-volume",music);else PlayerPrefs.DeleteKey("monster-pouch.music-volume");
            PlayerPrefs.Save(); if(catalogue!=null)Object.Destroy(catalogue);
        }
        if(view!=null)yield return view.WaitForRestoration();
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchShopUnlockQA"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(root).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(root))Directory.Delete(root,true);
    }
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Flags).Invoke(ui,args);
    void EnterShop()
    {
        typeof(LocalGameUI).GetField("menuPage",Flags).SetValue(ui,"shop");
        typeof(LocalGameUI).GetField("menuTab",Flags).SetValue(ui,0);
        typeof(LocalGameUI).GetField("shopSection",Flags).SetValue(ui,0); ui.RenderPage();
    }
    void SetTrophies(long trophies)
    {
#if !ERONYA_BOT_BETA
        // The full client cannot award online trophies. Exercise the actual
        // local policy in this fixture's temporary profile and cross the first gate.
        var store=Store;
        string primary=Path.Combine(Guest,"guest-profile.json");
        string before=File.ReadAllText(primary);
        var untrusted=store.RecordTrophyResult(new GuestTrophyResultRequest {
            MatchId=Guid.NewGuid().ToString("N"),OpponentId="unlock-fixture-opponent",SourceModeId="online",
            VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0});
        Assert.AreEqual(GuestTrophyResultStatus.Ineligible,untrusted.Status);
        Assert.AreEqual(before,File.ReadAllText(primary));
        var saved=store.Reload();
        Assert.AreEqual(identity,saved.ProfileId);
        Assert.Less(saved.HighestTrophies,trophies);
        for(int i=0;saved.HighestTrophies<trophies && i<100;i++)
        {
            var request=new GuestMatchVictoryRequest{
                ProfileId=identity,MatchId=Guid.NewGuid().ToString("N"),SourceModeId="bot",
                TrophyPolicyId=GuestTrophyLadder.BotPolicyId,PlayerWins=3,OpponentWins=1};
            Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
            Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(identity).Status);
            long prior=saved.Trophies;
            saved=store.Reload();
            Assert.AreEqual(prior+5L,saved.Trophies);
            Assert.AreEqual(request.MatchId,saved.TrophyLadder.Matches.Last().Receipt.MatchId);
        }
        Assert.AreEqual(trophies,saved.HighestTrophies);
#else
        // Synthetic verified receipts stay inside the temporary account; use the existing API.
        for(int i=0;Store.Reload().HighestTrophies<trophies&&i<100;i++)
        {
            var result=Store.RecordTrophyResult(new GuestTrophyResultRequest {
                MatchId=Guid.NewGuid().ToString("N"),OpponentId="unlock-fixture-opponent",SourceModeId="online",
                VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0});
            Assert.AreEqual(GuestTrophyResultStatus.Applied,result.Status);
        }
#endif
        Assert.GreaterOrEqual(Store.Reload().HighestTrophies,trophies);
    }
    [UnityTest] public IEnumerator ThresholdFirstEntryRebuildAndCloseNeverReplayOrChangeWallet()
    {
        view=new InteractionCaptureGameView(); yield return view.Open(1080,2400);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);ui.Match.Menu();ui.CloseModal();Call("UpdateLayout");
        Assert.IsTrue(PlayerPrefs.HasKey(ShopMachineUnlockState.PreferenceKey(identity)),
            "Initial lobby must establish a baseline before any shop visit or earned threshold.");
        var config=(GuestShopCatalogue)Call("LoadShopCatalogue");
        var offer=config.Offers.Where(o=>o.Kind==GuestShopOfferKind.FactionMachine&&o.RequiredTrophies>0).OrderBy(o=>o.RequiredTrophies).First();
        SetTrophies(offer.RequiredTrophies);
        string wallet=File.ReadAllText(Path.Combine(Guest,"guest-profile.json"));
        EnterShop();yield return null;
        var cabinet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r=>r.name=="Shop machine art "+offer.WorldId);
        var presentation=cabinet.GetComponent<ShopMachineUnlockPresentation>();
        Assert.IsNotNull(presentation);deadline=Time.realtimeSinceStartup+3;
        while(!presentation.IsPlaying&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(presentation.IsPlaying);
        var state=JsonUtility.FromJson<ShopMachineUnlockState>(PlayerPrefs.GetString(ShopMachineUnlockState.PreferenceKey(identity)));
        Assert.IsTrue(state.Presented.Contains(offer.Id)); Assert.IsFalse(state.Pending.Contains(offer.Id));
        // OnDisable settles the component; reactivate only the procedural mesh for phase sampling.
        // Natural uninterrupted timing is covered separately below.
        var sampledChain=cabinet.GetComponentInChildren<ShopMachineChainGraphic>();
        presentation.enabled=false;sampledChain.gameObject.SetActive(true);
        typeof(ShopMachineUnlockPresentation).GetMethod("Apply",Flags).Invoke(presentation,new object[]{0f});
        Assert.Less(cabinet.GetComponent<Image>().color.r,1f,"First frame starts dim and warms to white.");
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b=>b.name=="Shop inspect "+offer.Id).interactable);
        yield return Capture("unlock-start");
        typeof(ShopMachineUnlockPresentation).GetMethod("Apply",Flags).Invoke(presentation,new object[]{.30f});
        Assert.Greater(cabinet.GetComponentInChildren<ShopMachineChainGraphic>().BreakProgress,0f);
        yield return Capture("unlock-break");
        typeof(ShopMachineUnlockPresentation).GetMethod("Apply",Flags).Invoke(presentation,new object[]{.68f});
        Assert.Greater(cabinet.GetComponentInChildren<ShopMachineChainGraphic>().FallProgress,0f);
        Assert.Greater(cabinet.GetComponent<Image>().color.r,99f/255f);
        yield return Capture("unlock-fall-and-light");
        // A rebuild interrupts the purely visual sequence; consumed state must remain consumed.
        ui.RenderPage();yield return null;
        cabinet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r=>r.name=="Shop machine art "+offer.WorldId);
        Assert.AreEqual(Color.white,cabinet.GetComponent<Image>().color);
        Assert.IsEmpty(cabinet.GetComponentsInChildren<ShopMachineChainGraphic>());
        typeof(LocalGameUI).GetField("menuPage",Flags).SetValue(ui,"home");ui.RenderPage();yield return null;
        EnterShop();yield return null;
        Assert.IsFalse(JsonUtility.FromJson<ShopMachineUnlockState>(PlayerPrefs.GetString(ShopMachineUnlockState.PreferenceKey(identity))).TryConsume(offer.Id));
        Assert.AreEqual(wallet,File.ReadAllText(Path.Combine(Guest,"guest-profile.json")),"Presentation never writes economy or progression.");
        yield return Capture("unlock-reentry");
    }
    [UnityTest] public IEnumerator PresentationCompletesAtTimeScaleZeroAndSkipSettlesWithoutGameplay()
    {
        var host=new GameObject("Isolated shop unlock presentation",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
        float previousScale=Time.timeScale;
        try
        {
            var chainObject=new GameObject("Isolated falling chains",typeof(RectTransform),typeof(CanvasRenderer));
            chainObject.transform.SetParent(host.transform,false);
            var graphic=chainObject.AddComponent<ShopMachineChainGraphic>();graphic.Configure("aquarion",1);
            var presentation=host.AddComponent<ShopMachineUnlockPresentation>();
            Time.timeScale=0;presentation.Play(host.GetComponent<Image>(),graphic,()=>true);
            float deadline=Time.realtimeSinceStartup+3;
            while(presentation.IsPlaying&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsFalse(presentation.IsPlaying); Assert.AreEqual(Color.white,host.GetComponent<Image>().color);
            Assert.IsFalse(chainObject.activeSelf);
            chainObject.SetActive(true);presentation.Play(host.GetComponent<Image>(),graphic,()=>true);presentation.Skip();
            Assert.IsFalse(presentation.IsPlaying);Assert.AreEqual(Color.white,host.GetComponent<Image>().color);
            chainObject.SetActive(true);presentation.Play(host.GetComponent<Image>(),graphic,()=>false);yield return null;
            Assert.IsFalse(presentation.IsPlaying,"A profile change interrupts and settles the old cabinet.");
        }
        finally{Time.timeScale=previousScale;Object.Destroy(host);}
        yield return null;
    }
    [UnityTest] public IEnumerator OffscreenMachineWaitsForVisibilityAndCancellingBeforeStartDoesNotConsume()
    {
        var viewportObject=new GameObject("Isolated unlock viewport",typeof(RectTransform));
        try
        {
            var viewport=viewportObject.GetComponent<RectTransform>();viewport.sizeDelta=new Vector2(100,100);
            var host=new GameObject("Offscreen cabinet",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            var cabinet=host.GetComponent<RectTransform>();cabinet.SetParent(viewport,false);
            cabinet.sizeDelta=new Vector2(100,100);cabinet.anchoredPosition=new Vector2(0,-200);
            var chainObject=new GameObject("Waiting chains",typeof(RectTransform),typeof(CanvasRenderer));
            chainObject.transform.SetParent(cabinet,false);
            var graphic=chainObject.AddComponent<ShopMachineChainGraphic>();graphic.Configure("aireola",1);
            var presentation=host.AddComponent<ShopMachineUnlockPresentation>();int consumed=0;
            presentation.WaitUntilVisible(host.GetComponent<Image>(),graphic,()=>true,()=>{consumed++;return true;},viewport);
            yield return null;yield return null;
            Assert.AreEqual(0,consumed);Assert.IsFalse(presentation.IsPlaying);
            presentation.enabled=false;Assert.AreEqual(0,consumed,"Closing an unseen candidate preserves its pending receipt.");
            presentation.enabled=true;chainObject.SetActive(true);
            presentation.WaitUntilVisible(host.GetComponent<Image>(),graphic,()=>true,()=>{consumed++;return true;},viewport);
            cabinet.anchoredPosition=Vector2.zero;
            float deadline=Time.realtimeSinceStartup+2;
            while(!presentation.IsPlaying&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(presentation.IsPlaying);Assert.AreEqual(1,consumed);
            yield return null;Assert.AreEqual(1,consumed);
        }
        finally{Object.Destroy(viewportObject);}
        yield return null;
    }
    IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_SHOP_UNLOCK_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","shop-machine-unlock");
        folder=Path.Combine(folder,Path.GetFileName(root));Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,name+"-"+Screen.width+"x"+Screen.height+".png");
        Canvas.ForceUpdateCanvases();ScreenCapture.CaptureScreenshot(path);
        float deadline=Time.realtimeSinceStartup+8;while(!File.Exists(path)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(File.Exists(path),path);
    }
}
