using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Runs the shared battle HUD on the actual game view. The duel uses a local
// replay and an isolated profile, without transport or competitive rewards.
public sealed class BattleCounterHudPlayTests
{
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    Sprite moon,reroll;

    IEnumerator Load(int width,int height)
    {
        account=new EronyaMapTestAccount(0);
        view=new InteractionCaptureGameView();
        yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        float deadline=Time.realtimeSinceStartup+40;
        do{yield return null;ui=Object.FindFirstObjectByType<LocalGameUI>();}
        while((ui==null||ui.Match==null||ui.CanvasRoot==null||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline);
        Assert.NotNull(ui);Assert.NotNull(ui.Match);Assert.False(LoadingArtworkScreen.IsBlocking);
        ui.Match.enabled=false;ui.CloseModal();ui.Match.Menu();
        moon=Resources.Load<Sprite>("ui-moon-icon");
        reroll=Resources.Load<Sprite>("ui-reroll-icon");
        Assert.NotNull(moon);Assert.NotNull(reroll);
        Assert.AreSame(moon,ui.MoonIcon);Assert.AreSame(reroll,ui.RerollIcon);
        foreach(var sprite in new[]{moon,reroll})
        {
            Assert.AreEqual(FilterMode.Trilinear,sprite.texture.filterMode);
            Assert.Greater(sprite.texture.mipmapCount,1);
            Assert.LessOrEqual(sprite.texture.width,512);
            Assert.AreEqual(sprite.texture.width,sprite.texture.height);
        }
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        try
        {
            if(ui!=null&&ui.Match!=null){ui.CloseModal();ui.Match.Menu();ui.Match.enabled=true;}
        }
        finally
        {
            try{account?.Dispose();}
            finally{account=null;view?.RestoreSelection();}
        }
        if(view!=null)yield return view.WaitForRestoration();
        view=null;
    }

    IEnumerator OpenBrief()
    {
        ui.RenderPage();yield return null;
        float deadline=Time.realtimeSinceStartup+20;
        while((ui.MapTransitionActive||!ui.BriefReady||ui.Match.RoundIntroductionPending)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(ui.BriefReady);Assert.IsFalse(ui.MapTransitionActive);
        yield return new WaitForSecondsRealtime(.4f);
        Canvas.ForceUpdateCanvases();
    }

    RectTransform Part(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(x=>x.name==name);
    RectTransform[] Flights()=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Where(x=>x.name=="Sold Moonken").ToArray();
    static Rect Bounds(RectTransform item,float pulse=1)
    {
        var corners=new Vector3[4];item.GetWorldCorners(corners);
        var size=(Vector2)(corners[2]-corners[0])*pulse;
        return new Rect((Vector2)item.TransformPoint(item.rect.center)-size*.5f,size);
    }

    static void Inside(Rect rect,Rect outer)
    {
        Assert.GreaterOrEqual(rect.xMin,outer.xMin-.1f);Assert.LessOrEqual(rect.xMax,outer.xMax+.1f);
        Assert.GreaterOrEqual(rect.yMin,outer.yMin-.1f);Assert.LessOrEqual(rect.yMax,outer.yMax+.1f);
    }

    static void Number(Text text,int value)
    {
        Assert.AreEqual(value.ToString(),text.text);Assert.IsFalse(text.raycastTarget);
        Assert.IsNotNull(text.GetComponent<Outline>());
        Assert.AreEqual(1,text.cachedTextGenerator.lineCount,text.name);
        Assert.AreEqual(text.text.Length,text.cachedTextGenerator.characterCountVisible,text.name);
    }

    void CheckPreparation(float peak)
    {
        var icon=Part("Moonkens icon");var spin=Part("Reroll arrow");var hit=Part("Reroll");
        Assert.AreSame(moon,icon.GetComponent<Image>().sprite);
        Assert.AreSame(reroll,spin.GetComponent<Image>().sprite);
        Assert.Greater(icon.rect.width,64);Assert.AreEqual(icon.rect.size,spin.rect.size);
        Assert.IsFalse(icon.GetComponent<Image>().raycastTarget);Assert.IsFalse(spin.GetComponent<Image>().raycastTarget);
        Number(Part("Battle resources").GetComponentInChildren<Text>(),ui.Match.Player.Coins);
        Number(Part("Reroll count").GetComponent<Text>(),ui.Match.Player.Rerolls);
        var coin=Bounds(icon,peak);var arrow=Bounds(spin,1.16f);
        Assert.That(coin.center.y,Is.EqualTo(arrow.center.y).Within(.1f));
        Assert.Less(Vector2.Distance(Bounds(hit).center,Bounds(spin).center),.1f);
        Inside(coin,Screen.safeArea);Inside(arrow,Screen.safeArea);
        Assert.Less(Bounds(Part("Bench drop")).xMax,coin.xMin);
        Assert.Less(coin.xMax,arrow.xMin);
        float briefTop=Bounds(Part("Brief drop")).yMax;
        Assert.Greater(coin.yMin,briefTop);Assert.Greater(arrow.yMin,briefTop);
        Assert.IsTrue(hit.GetComponent<Button>().interactable);
        var offers=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>();
        Assert.IsNotEmpty(offers);
        foreach(var offer in offers)
        {
            var tag=offer.transform.Find("Offer price");
            Assert.AreSame(moon,tag.GetComponentInChildren<Image>().sprite);
            Assert.IsFalse(tag.GetComponentInChildren<Image>().raycastTarget);
            int slot=int.Parse(offer.name.Substring("offer-".Length));
            Number(tag.GetComponentInChildren<Text>(),ui.Match.Player.GetOfferCost(slot));
        }
    }

    static IEnumerator Capture(string phase)
    {
        string folder=System.Environment.GetEnvironmentVariable("MONSTER_POUCH_BATTLE_HUD_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))yield break;
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,Screen.width+"x"+Screen.height+"-"+phase+"-"+System.Guid.NewGuid().ToString("N")+".png");
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<120;i++){yield return null;if(File.Exists(path)&&new FileInfo(path).Length>24)yield break;}
        Assert.Fail("Missing screenshot "+path);
    }

    [UnityTest,Timeout(120000)] public IEnumerator CompactPhone()=>Local(540,960,1.22f);
    [UnityTest,Timeout(120000)] public IEnumerator TallPhone()=>Local(1080,2400,1.22f);
    [UnityTest,Timeout(120000)] public IEnumerator TabletWithMaximumPop()=>Local(768,1024,1.4f);

    IEnumerator Local(int width,int height,float peak)
    {
        yield return Load(width,height);
        typeof(LocalGameUI).GetField("currencyPunchScale",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(ui,peak);
        Assert.True(ui.Match.StartMatch("bugaloo",new[]{"tsu"},452,"classic","classic"),ui.Match.Notice);
        ui.Match.Player.AddCombatCoins(100);
        yield return OpenBrief();CheckPreparation(peak);
        yield return Capture("preparation");

        var arrow=Part("Reroll");var touch=new PointerEventData(EventSystem.current){position=Bounds(arrow).center};
        ExecuteEvents.Execute(arrow.gameObject,touch,ExecuteEvents.pointerDownHandler);
        Assert.Less(Part("Reroll feedback").localScale.x,1);
        ExecuteEvents.Execute(arrow.gameObject,touch,ExecuteEvents.pointerUpHandler);
        Assert.That(Part("Reroll feedback").localScale.x,Is.EqualTo(1).Within(.001f));
        int before=ui.Match.Player.Rerolls;
        arrow.GetComponent<Button>().onClick.Invoke();
        float deadline=Time.realtimeSinceStartup+6;
        do{yield return null;}while(!ui.BriefReady&&Time.realtimeSinceStartup<deadline);
        Assert.AreEqual(before-1,ui.Match.Player.Rerolls);
        yield return null;Canvas.ForceUpdateCanvases();CheckPreparation(peak);

        ui.Match.Ready();ui.RenderPage();yield return new WaitForSecondsRealtime(.5f);
        Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        var icon=Part("Moonkens icon");var pulse=Bounds(icon,peak);
        Assert.AreSame(moon,icon.GetComponent<Image>().sprite);Assert.Greater(icon.rect.width,50);
        Assert.Greater(pulse.xMin,Bounds(Part("Player round HUD")).xMax);
        Inside(pulse,Screen.safeArea);
        Number(Part("Battle resources").GetComponentInChildren<Text>(),ui.Match.Player.Coins);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Reroll"));
        yield return Capture("combat");
    }

    [UnityTest,Timeout(120000)] public IEnumerator DuelSaleRequiresConfirmedRefundAndReplayedReceiptIsSilent()
    {
        yield return Load(540,960);
        var match=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        using(var replay=new Bo5MatchReplay(match.Config,417,Team("bugaloo"),Team("sepora"),session,
            EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
        {
            Bo5PreparationView Draft()
            {
                var snapshot=replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
                var player=snapshot.Blue;player.AddCombatCoins(100);
                Assert.True(player.TryBuyAndPlace(0,player.Offers[0].Token,UnitLocation.Field,new Vector2Int(0,7),out var reason),reason);
                return snapshot;
            }
            Assert.True(match.InstallAuthorityPreparation(Draft(),0,0,417,BoardSide.Blue,session,"classic","classic"));
            match.SetAuthorityAvailability(false,true,0);
            yield return OpenBrief();CheckPreparation(1.22f);
            var sold=match.Player.Owned["tsu"];
            int balance=match.Player.Coins,refund=sold.SaleRefund,commands=0;
            Assert.Greater(refund,0);
            void Proposed(PreparationCommand c){Assert.AreEqual("sell",c.kind);commands++;}
            match.AuthorityCommandProposed+=Proposed;
            try
            {
                ui.Drop(sold,Bounds(Part("Brief drop")).center);
                Assert.AreEqual(1,commands);Assert.IsTrue(match.AuthorityCommandPending);
                yield return null;Assert.IsEmpty(Flights());
                match.SetAuthorityCommandPending(false);
                yield return null;yield return null;
                Assert.IsEmpty(Flights());Assert.AreEqual(balance,match.Player.Coins);Assert.IsTrue(match.Player.Owns(sold));

                ui.Drop(sold,Bounds(Part("Brief drop")).center);
                Assert.AreEqual(2,commands);Assert.IsEmpty(Flights());
                var accepted=Draft();Assert.True(accepted.Blue.TrySell("tsu",out var reason),reason);
                Assert.True(match.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));
                match.SetAuthorityCommandPending(false);
                yield return null;yield return null;
                var chips=Flights();Assert.IsNotEmpty(chips);
                foreach(var chip in chips)
                {
                    Assert.AreSame(moon,chip.GetComponent<Image>().sprite);
                    Assert.AreEqual(Part("Moonkens icon").rect.size,chip.rect.size);
                }
                Assert.AreEqual(balance+refund,match.Player.Coins);
                yield return new WaitForSecondsRealtime(1.1f);Assert.IsEmpty(Flights());
                Assert.True(match.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));
                match.SetAuthorityCommandPending(false);
                yield return null;yield return null;
                Assert.IsEmpty(Flights());Assert.AreEqual(balance+refund,match.Player.Coins);
                Number(Part("Battle resources").GetComponentInChildren<Text>(),balance+refund);
            }
            finally{match.AuthorityCommandProposed-=Proposed;}
        }
    }
}
