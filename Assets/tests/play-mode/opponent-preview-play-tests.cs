using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class OpponentPreviewPlayTests
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}
        .Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    LocalGameUI ui;string directory;string[] previous;InteractionCaptureGameView capture;GameObject peerRoot;
    [UnitySetUp] public IEnumerator Setup()
    {
        foreach(var old in Object.FindObjectsByType<LocalGameUI>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {old.gameObject.SetActive(false);Object.Destroy(old.gameObject);}
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchPreparationPrivacy",Guid.NewGuid().ToString("N"));
        previous=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,Path.Combine(directory,"store-"+i));
        new LocalGuestProfileStore(Path.Combine(directory,"store-0")).OpenOrCreate(true);
        capture=new InteractionCaptureGameView();yield return capture.Open(540,960);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.Match.Menu();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}
        if(peerRoot!=null)Object.Destroy(peerRoot);yield return null;
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,previous[i]);
        if(capture!=null){capture.RestoreSelection();yield return capture.WaitForRestoration();}
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchPreparationPrivacy"))+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(directory);Assert.IsTrue(path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(path))Directory.Delete(path,true);
    }
    OpponentEchoView[] Figures()=>ui.CanvasRoot.GetComponentsInChildren<OpponentEchoView>();
    static List<PreparationShadowPosition> Positions(MatchController match)
    {var result=new List<PreparationShadowPosition>();match.CollectPreparationShadows(match.RivalSide,result);return result;}
    MatchController Peer()
    {
        peerRoot=new GameObject("private-opponent");
        var board=peerRoot.AddComponent<BoardManager>();var mapper=peerRoot.AddComponent<BoardWorldMapper>();
        mapper.Configure(board,peerRoot.transform,new Vector2(.6f,.4f),Vector2.zero);
        var peer=peerRoot.AddComponent<MatchController>();peer.enabled=false;peer.Configure(ui.Match.Config,board,mapper);
        Assert.IsTrue(peer.StartOnlineMatch(ui.Match.RivalSide,"anuik",new[]{"kayon"},"bugaloo",new[]{"stein"},1971));
        return peer;
    }
    static void Reveal(MatchController a,MatchController b)
    {
        Assert.IsTrue(a.SetReady(true));Assert.IsTrue(b.SetReady(true));a.SetOpponentReady();b.SetOpponentReady();
        Assert.IsTrue(a.RevealOpponent(b.PreparationCommands,a.Round));Assert.IsTrue(b.RevealOpponent(a.PreparationCommands,b.Round));
    }
    static void Begin(MatchController a,MatchController b)
    {Reveal(a,b);Assert.IsTrue(a.StartOnlineCombat(a.Round));Assert.IsTrue(b.StartOnlineCombat(b.Round));}
    static void Next(MatchController match)
    {
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);
        Assert.IsTrue(match.NextOnlineRound(match.Round));
    }
    IEnumerator Settled()
    {
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+30;int clear=0;
        while(clear<3&&Time.realtimeSinceStartup<deadline)
        {clear=ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking||ui.AreRoundArrivalsInProgress||Figures().Any(f=>f.Figure.IsArrivalInProgress)?0:clear+1;yield return null;}
        Assert.AreEqual(3,clear,"Board transition must finish before presentation assertions.");
    }
    void AssertDetachedHistory(Vector2Int expected)
    {
        var figure=Figures().Single();Assert.AreEqual(expected,figure.SnapshotPosition);
        Assert.IsNull(figure.Figure.GetComponent<BattleUnit>());
        Assert.AreEqual(UnitFacing.South,typeof(UnitPresentation).GetField("facing",Private).GetValue(figure.Figure),"Preparation rivals always face the viewer.");
        Assert.IsTrue(figure.Figure.Renderer.enabled&&!figure.Figure.Renderer.forceRenderingOff);
        Assert.IsTrue(figure.Renderer.enabled&&!figure.Renderer.forceRenderingOff);
        Assert.That(Vector3.Distance(figure.FootPosition,ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(expected.x,expected.y))),Is.LessThan(1e-4f));
        var hit=typeof(LocalGameUI).GetMethod("HitUnit",Private);
        var args=new object[]{(Vector2)ui.GameCamera.WorldToScreenPoint(figure.FootPosition),false};
        Assert.IsNull(hit.Invoke(ui,args),"Historical figures must not select a live enemy.");
    }
    [UnityTest] public IEnumerator BothOnlineSidesHideCurrentPlacementAndKeepHistoryAcrossTapsRevealAndStart()
    {
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            Assert.IsTrue(ui.Match.StartOnlineMatch(side,"bugaloo",new[]{"stein"},"anuik",new[]{"kayon"},1971));
            var peer=Peer();yield return Settled();
            var initial=ui.Match.InitialOpponent;Assert.NotNull(initial);
            AssertDetachedHistory(initial.Position);Assert.AreEqual(1,Positions(ui.Match).Count);
            ui.Select(ui.Match.Player.Monster);yield return null;
            Assert.AreEqual(initial.Position,ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true)?.TargetCell,
                "First-round range prediction uses only the public hero default.");
            Begin(ui.Match,peer);yield return Settled();
            var original=peer.Player.Monster.Deployment;
            Next(ui.Match);Next(peer);yield return Settled();AssertDetachedHistory(original);
            var view=Figures().Single();var body=view.Figure;int bodyId=body.GetInstanceID();
            for(int tap=0;tap<5;tap++)
            {
                ui.Select(ui.Match.Player.Monster);yield return null;
                Assert.AreSame(view,Figures().Single());Assert.AreEqual(bodyId,Figures().Single().Figure.GetInstanceID());
                AssertDetachedHistory(original);
                Assert.AreEqual(original,ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true).TargetCell,
                    "Preparation targeting may use only the historical formation.");
            }
            var changed=peer.Config.FormationCells(peer.Player.Monster.Definition,peer.LocalSide)
                .First(p=>p!=original&&!peer.Player.Owned.Values.Any(o=>o.Location==UnitLocation.Field&&o.Deployment==p));
            Assert.IsTrue(peer.Place(peer.Player.Monster.Definition.Id,peer.Board.GetCell(changed.x,changed.y)));
            AssertDetachedHistory(original);
            Reveal(ui.Match,peer);ui.RenderPage();yield return null;
            Assert.AreEqual(changed,ui.Match.Bot.Monster.Deployment);
            Assert.IsFalse(ui.Match.Actors.Values.Any(a=>a.Side==ui.Match.RivalSide));
            Assert.AreSame(view,Figures().Single());AssertDetachedHistory(original);
            Assert.AreEqual(original,ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true).TargetCell,
                "An early reveal must not move the preparation target line.");
            Assert.IsTrue(ui.Match.StartOnlineCombat(ui.Match.Round));Assert.IsTrue(peer.StartOnlineCombat(peer.Round));
            yield return Settled();
            var actor=ui.Match.Actors[ui.Match.Bot.Monster];var live=actor.GetComponent<UnitPresentation>();
            Assert.AreEqual(changed,actor.CurrentCell.Coordinates);
            Assert.IsFalse(live.Renderer.forceRenderingOff);Assert.IsTrue(Figures().Any(f=>f.Figure==live));
            Assert.IsFalse(Figures().Any(f=>f.Figure==body),"Combat must release the old historical body.");

            // Even an accidental retained rival actor/summon must stay hidden in preparation.
            typeof(MatchController).GetProperty("Round").SetValue(ui.Match,ui.Match.Round+1);
            typeof(MatchController).GetProperty("Phase").SetValue(ui.Match,MatchPhase.Preparation);
            ui.RenderPage();yield return null;AssertDetachedHistory(changed);
            Assert.IsTrue(live.Renderer.forceRenderingOff);Assert.IsTrue(live.ContactShadowRenderer.forceRenderingOff);
            for(int tap=0;tap<3;tap++){ui.RenderPage();Assert.IsTrue(live.Renderer.forceRenderingOff);yield return null;}
            var forged=new[]{new PreparationShadowPosition{Token=81,X=changed.x,Y=changed.y,FigureId="stein"}};
            Assert.IsFalse(ui.Match.ApplyOpponentPreparationShadows(ui.Match.Round,99,forged));
            AssertDetachedHistory(changed);
            ui.Match.Menu();yield return null;Assert.IsEmpty(Figures());
            Object.Destroy(peerRoot);peerRoot=null;yield return null;
        }
    }
    void AssertBotHistory()
    {
        var match=ui.Match;var figures=Figures();var history=match.PreviousOpponent;
        Assert.AreEqual(history.Count,figures.Length);
        CollectionAssert.AreEquivalent(history.Select(e=>e.Position),figures.Select(v=>v.SnapshotPosition));
        foreach(var view in figures)
        {
            Assert.IsNull(view.Figure.GetComponent<BattleUnit>(),"Preparation uses detached history, never private bot actors.");
            Assert.AreEqual(UnitFacing.South,typeof(UnitPresentation).GetField("facing",Private).GetValue(view.Figure));
            Assert.IsTrue(view.Figure.Renderer.enabled&&!view.Figure.Renderer.forceRenderingOff);
            Assert.That(Vector3.Distance(view.FootPosition,match.Mapper.GetWorldPosition(match.Board.GetCell(view.SnapshotPosition.x,view.SnapshotPosition.y))),Is.LessThan(1e-4f));
            var args=new object[]{(Vector2)ui.GameCamera.WorldToScreenPoint(view.FootPosition),false};
            Assert.IsNull(typeof(LocalGameUI).GetMethod("HitUnit",Private).Invoke(ui,args));
        }
    }
    [UnityTest] public IEnumerator OwnTrickBoughtFromDetailsShowsLargeIconOnlyWhenApplied()
    {
        var match=ui.Match;Assert.IsTrue(match.StartMatch("bugaloo",new[]{"atori"},741));
        match.Player.AddCombatCoins(100);yield return Settled();
        var hero=match.Player.Monster;
        typeof(LocalGameUI).GetMethod("ShowAbilityCard",Private).Invoke(ui,new object[]{hero,false,false,0,null});
        yield return null;
        var purchase=ui.CanvasRoot.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b=>b.name=="ability-upgrade");
        Assert.IsTrue(purchase.interactable);purchase.onClick.Invoke();
        Assert.IsTrue(hero.Tricks[0]);ui.CloseModal();
        float deadline=Time.realtimeSinceStartup+2;
        UnityEngine.UI.Image applied=null;
        while(Time.realtimeSinceStartup<deadline)
        {
            applied=ui.CanvasRoot.GetComponentsInChildren<UnityEngine.UI.Image>().FirstOrDefault(i=>i.name=="Applied trick icon"&&i.enabled);
            if(applied!=null)break;yield return null;
        }
        Assert.NotNull(applied,"A successful purchase from details must retain immediate own-unit feedback.");
        Assert.That(applied.rectTransform.rect.width,Is.InRange(36f,44f));
        yield return SavePrivacyCapture("own-trick-applied");
        yield return new WaitForSecondsRealtime(.7f);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<UnityEngine.UI.Image>().Any(i=>i.name=="Applied trick icon"));
    }
    IEnumerator SavePrivacyCapture(string name)
    {
        yield return new WaitForEndOfFrame();
        string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../Logs/local-validation/rival-privacy-20261125"));
        Directory.CreateDirectory(folder);
        var image=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());}
        finally{Object.Destroy(image);}
    }
    [UnityTest] public IEnumerator BotShowsOnlyPreviousDeploymentUntilBattleAndNeverLeaksThroughSelection()
    {
        var match=ui.Match;match.StartMatch("anuik",new[]{"stein"},1971);yield return Settled();
        var initial=match.InitialOpponent;Assert.NotNull(initial);
        AssertDetachedHistory(initial.Position);Assert.AreEqual(1,Positions(match).Count);
        ui.Select(match.Player.Monster);yield return null;yield return null;
        Assert.AreEqual(initial.Position,ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true)?.TargetCell);
        yield return SavePrivacyCapture("bot-round-1-private");
        match.Ready();yield return Settled();
        var deployment=match.PreviousOpponent.Select(e=>e.Position).ToArray();Assert.IsNotEmpty(deployment);
        Assert.IsTrue(Figures().All(v=>v.Figure.GetComponent<BattleUnit>()!=null));
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);match.NextRound();
        yield return Settled();AssertBotHistory();
        var ids=Figures().Select(v=>v.Figure.GetInstanceID()).ToArray();
        var hidden=match.Config.FormationCells(match.Bot.Monster.Definition,match.RivalSide)
            .First(p=>!deployment.Contains(p)&&!match.Bot.Owned.Values.Any(o=>o.Location==UnitLocation.Field&&o.Deployment==p));
        // Isolate privacy from position locks caused by random bot upgrades.
        typeof(OwnedUnit).GetProperty("UpgradePurchasedRound").SetValue(match.Bot.Monster,match.Round);
        Assert.IsTrue(match.Bot.TrySetLocation(match.Bot.Monster.Definition.Id,UnitLocation.Field,hidden,out _));
        for(int i=0;i<3;i++)
        {
            ui.Select(match.Player.Monster);ui.RenderPage();yield return null;yield return null;
            AssertBotHistory();CollectionAssert.AreEqual(ids,Figures().Select(v=>v.Figure.GetInstanceID()));
            var target=ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true)?.TargetCell;
            Assert.IsTrue(!target.HasValue||deployment.Contains(target.Value));
        }
        yield return SavePrivacyCapture("bot-round-2-previous-formation");
        match.Ready();yield return Settled();
        var live=match.Actors[match.Bot.Monster].GetComponent<UnitPresentation>();
        Assert.AreEqual(hidden,match.Actors[match.Bot.Monster].CurrentCell.Coordinates);
        Assert.IsTrue(Figures().Any(v=>v.Figure==live));Assert.IsFalse(live.Renderer.forceRenderingOff);
        yield return SavePrivacyCapture("bot-round-2-revealed");
        // Retained live actors must also be hidden, even without the usual controller rebuild.
        typeof(MatchController).GetProperty("Round").SetValue(match,match.Round+1);
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.Preparation);
        ui.RenderPage();yield return null;AssertBotHistory();
        Assert.IsTrue(live.Renderer.forceRenderingOff);Assert.IsTrue(live.ContactShadowRenderer.forceRenderingOff);
        match.Menu();yield return null;Assert.IsEmpty(Figures());
    }

}
