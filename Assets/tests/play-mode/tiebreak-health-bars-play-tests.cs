using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class TiebreakHealthBarsPlayTests
{
    LocalGameUI ui;MatchController match;EronyaMapTestAccount account;InteractionCaptureGameView view;
    static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly MethodInfo SetHealth=typeof(BattleUnit).GetMethod("SetPreciseCombatHealth",Private);
    static readonly MethodInfo GrowHealth=typeof(UnitStats).GetMethod("AddMaxHealth",Private);
    [UnitySetUp]public IEnumerator LoadNormalGameView()
    {
        account=new EronyaMapTestAccount(0);view=new InteractionCaptureGameView();yield return view.Open();
        var layout=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        layout.GetMethod("Resize").Invoke(null,new object[]{"393x852"});
        for(int i=0;i<120&&(Screen.width!=393||Screen.height!=852);i++)yield return null;
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);match=ui.Match;match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
    }
    [UnityTearDown]public IEnumerator Restore()
    {
        if(match!=null)match.Menu();if(ui!=null){ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}yield return null;
        account?.Dispose();if(view!=null){view.RestoreSelection();yield return view.WaitForRestoration();}
    }
    IEnumerator BeginQuietRealBattle(BoardSide local,bool largeRoster=false,bool final=false)
    {
        if(final)match.Config.RoundUI.maxRoundsToWin=1;
        var team=largeRoster?GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Where(id=>match.Config.Get(id)?.IsMonster==false).Take(MatchConfig.MaxFieldWhelps).ToArray():new[]{"golem-tectonico"};
        Assert.IsTrue(match.StartOnlineMatch(local,"alveyr",team,"cael",team,891123,"naturalis","aquarion"));
        if(largeRoster)
        {
            // Fixture-only preparation budget, followed by native purchases,
            // placement, scene actor creation and the real reveal/combat path.
            match.Player.AddCombatCoins(100000);
            typeof(PouchState).GetProperty("Rerolls").SetValue(match.Player,100);
            for(int attempt=0;attempt<100&&team.Any(id=>!match.Player.Owned.ContainsKey(id));attempt++)
            {
                int slot=Enumerable.Range(0,match.Player.Offers.Count).Where(i=>match.Player.Offers[i]!=null&&!match.Player.Owned.ContainsKey(match.Player.Offers[i].UnitId)).DefaultIfEmpty(-1).First();
                if(slot<0){Assert.IsTrue(match.Reroll(match.Player.OfferVersion));continue;}
                var cell=match.Board.GetAllCells().First(c=>!c.IsBlocked&&c.OccupiedBy==null&&match.Config.IsDeploymentLegal(local,c.Coordinates));
                Assert.IsTrue(match.BuyAndPlace(slot,match.Player.Offers[slot].Token,cell));
            }
            Assert.IsTrue(team.All(id=>match.Player.Owned.ContainsKey(id)));Assert.AreEqual(6,match.Actors.Values.Count(a=>a.Side==local));
            var remote=match.Bot;
            remote.AddCombatCoins(100000);
            for (int i=0;i<2;i++)
            {
                int offer=Enumerable.Range(0,remote.Offers.Count).First(k=>remote.Offers[k]!=null&&!remote.Owned.ContainsKey(remote.Offers[k].UnitId));
                var tile=match.Board.GetAllCells().First(c=>!c.IsBlocked && match.Config.IsDeploymentLegal(remote.Side,c.Coordinates) &&
                    !remote.Owned.Values.Any(u=>u.Location==UnitLocation.Field && u.Deployment==c.Coordinates));
                Assert.IsTrue(remote.TryBuyAndPlace(offer,remote.Offers[offer].Token,UnitLocation.Field,tile.Coordinates,out var reason),reason);
            }
        }
        match.SetReady(true);match.SetOpponentReady(true);Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(),match.Round));
        Assert.IsTrue(match.StartOnlineCombat(match.Round));yield return null;
        // Only this battle's instance stats change. Both teams retain actual roster identities,
        // unit art, native HUD, score capture, timeout and result presentation paths.
        foreach(var actor in match.Actors.Values)
        {
            var original=match.Config.Get(actor.BaseStats.DefinitionId);Assert.IsNotNull(original);
            var fixture=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(original));
            fixture.MaxHealth=actor.Side==BoardSide.Blue?200:100;fixture.Damage=0;fixture.AttackRange=100;
            fixture.AttackInterval=fixture.AttackWindup=fixture.MoveInterval=1000;
            fixture.EnergyMax=fixture.EnergyPerAttack=fixture.EnergyOnDamage=fixture.EnergyPerSecond=0;
            fixture.BaseAbility=fixture.PassiveAbility=null;fixture.Tricks=new TrickDefinition[3];fixture.Effects=new CharacterEffectProfiles();
            actor.Initialize(actor.UnitId,actor.Side,UnitStats.FromDefinition(fixture,new OwnedUnit(fixture)));
        }
        match.Simulation.Begin(match.Actors.Values.ToArray());Assert.IsTrue(match.Simulation.UsesEronyaCombat);
        yield return null;yield return null;
        // Online maps can differ between the two players. Capture after the reveal
        // finishes, with the same HUD visibility a player has during combat.
        float deadline = Time.realtimeSinceStartup + 30;
        while (ui.MapTransitionActive && Time.realtimeSinceStartup < deadline)
        {
            var gate=ui.CanvasRoot.GetComponent<CanvasGroup>();
            Assert.IsNotNull(gate);Assert.IsFalse(gate.interactable);Assert.IsFalse(gate.blocksRaycasts,"Online map transitions must reject UI pointer actions.");
            yield return null;
        }
        Assert.IsFalse(ui.MapTransitionActive);
    }
    BattleUnit Actor(BoardSide side)=>match.Actors.Values.Single(a=>a.Side==side);
    void AdvanceQuietBattleToResult()
    {
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        // Advance one native combat tick per call, below the online catch-up
        // budget. The timeout bounds this loop; a stuck controller still fails.
        int remainingTicks=Mathf.CeilToInt(match.Simulation.TimeUntilTimeout/CombatSimulation.TickDuration)+1;
        for(int tick=0;tick<remainingTicks&&match.Phase==MatchPhase.Combat;tick++)
            match.Advance(CombatSimulation.TickDuration);
        Assert.That(match.Phase,Is.EqualTo(MatchPhase.RoundResult).Or.EqualTo(MatchPhase.MatchResult));
        Assert.AreEqual(0,match.RoundResultElapsed,"Combat must stop at the result phase barrier.");
    }
    void AdvanceResultToCompletion()
    {
        Assert.That(match.Phase,Is.EqualTo(MatchPhase.RoundResult).Or.EqualTo(MatchPhase.MatchResult));
        int finalTick=Bo5MatchReplay.TransitionTicks(match.RoundTransitionDuration);
        for(int tick=match.OnlinePhaseTicks;tick<finalTick;tick++)match.Advance(Bo5MatchReplay.StepSeconds);
        Assert.AreEqual(finalTick,match.OnlinePhaseTicks);
        Assert.AreEqual(match.RoundTransitionDuration,match.RoundResultElapsed,
            "The live clock must reach the real final threshold, including fractional durations.");
    }
    RoundHealthBarArtwork Bar(BoardSide side)=>ui.CanvasRoot.GetComponentsInChildren<RoundHealthBarArtwork>().Single(b=>b.name==side+" health track");
    Text Total(BoardSide side)=>ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>t.name==side+" health total");
    static float ExpectedFill(CombatSimulation sim,BoardSide side)
    {
        var blue=sim.EronyaBlueScore;var red=sim.EronyaRedScore;
        decimal a=blue.InitialHealth>0?blue.Health/blue.InitialHealth:0;
        decimal b=red.InitialHealth>0?red.Health/red.InitialHealth:0;
        decimal maximum=Math.Max(a,b);
        return maximum>0?(float)((side==BoardSide.Blue?a:b)/maximum):0;
    }
    void CheckScoreBars()
    {
        var sim=match.Simulation;Assert.IsTrue(sim.EronyaRoundCompared);Assert.IsTrue(match.UsesHealthTiebreaker);
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            var score=side==BoardSide.Blue?sim.EronyaBlueScore:sim.EronyaRedScore;var bar=Bar(side);
            Assert.AreEqual(side==match.LocalSide,bar.IsLocal);
            Assert.AreEqual(EronyaRoundPresentation.HealthTotal(score.Health),Total(side).text);
            Assert.AreEqual(ExpectedFill(sim,side),bar.Fill.fillAmount,.000001f);
            Assert.IsFalse(float.IsNaN(bar.Fill.fillAmount));Assert.That(bar.Fill.fillAmount,Is.InRange(0f,1f));
            var corners=new Vector3[4];((RectTransform)bar.transform).GetWorldCorners(corners);
            Assert.GreaterOrEqual(corners[0].x,-1);Assert.LessOrEqual(corners[2].x,Screen.width+1);
            Assert.GreaterOrEqual(corners[0].y,-1);Assert.LessOrEqual(corners[2].y,Screen.height+1);
            Assert.Greater(Total(side).cachedTextGenerator.vertexCount,0,"The score must render inside the bar");
        }
    }
    IEnumerator ShowComparison()
    {
        Assert.That(match.Phase,Is.EqualTo(MatchPhase.RoundResult).Or.EqualTo(MatchPhase.MatchResult));
        var group=ui.CanvasRoot.GetComponentsInChildren<CanvasGroup>().Single(g=>g.name=="Eronya normalized comparison");
        Assert.AreEqual(0,group.alpha);Assert.AreEqual(0,ui.RoundTransitionAlpha);
        AssertTiebreakBoard();
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RoundHealthOrb>().All(o=>o.color.a==0));
        yield return Capture("banner-"+match.LocalSide);
        yield return SeekResultPresentation(match.RoundHealthStartTime+RoundHealthOrbSchedule.BarFadeDuration*.5f);
        Assert.That(group.alpha,Is.EqualTo(.5f).Within(.0001f));
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})Assert.AreEqual(0,Bar(side).Fill.fillAmount);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.name.StartsWith("damage-number")));
        foreach(var actor in match.Actors.Values.Where(a=>a.IsAlive&&!a.IsUnderground&&!a.IsReviving))
            Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Any(v=>v.name=="health-"+actor.UnitId),"Unit vitals must survive the timeout.");
        CollectionAssert.AreEquivalent(new[]{"Blue health total","Red health total"},group.GetComponentsInChildren<Text>().Select(t=>t.name));
        var orbs=group.GetComponentsInChildren<RoundHealthOrb>().OrderBy(o=>o.LaunchTime).ToArray();
        Assert.AreEqual(match.Simulation.HealthSummary.Contributions.Count,orbs.Length);
        for(int i=0;i<orbs.Length;i++)
        {
            AssertOriginAtBodyCenter(orbs[i]);
            if(i==0)Assert.AreEqual(.4f,orbs[i].LaunchTime,.00001f);
            else Assert.AreEqual(.4f,orbs[i].LaunchTime-orbs[i-1].LaunchTime,.00001f);
        }
        if(orbs.Length>0)
        {
            yield return null;SeekOrbDeparture(orbs[0]);yield return new WaitForEndOfFrame();
            Assert.Greater(orbs[0].color.a,.99f);Assert.IsTrue(orbs.Skip(1).All(o=>o.color.a==0));
            var expected=ui.GameCamera.WorldToScreenPoint(BodyCenter(orbs[0].SourceUnit));
            Assert.Less(Vector2.Distance(expected,RectTransformUtility.WorldToScreenPoint(null,orbs[0].rectTransform.position)),1f);
        }
        float duration=match.RoundHealthDuration;
        float middle=RoundHealthOrbSchedule.BarFadeDuration+(duration-RoundHealthOrbSchedule.BarFadeDuration-RoundHealthOrbSchedule.FinalHoldDuration)*.5f;
        yield return SeekResultPresentation(match.RoundHealthStartTime+middle);
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            var score=side==BoardSide.Blue?match.Simulation.EronyaBlueScore:match.Simulation.EronyaRedScore;
            Assert.AreEqual(ExpectedFill(match.Simulation,side)*.5f,Bar(side).Fill.fillAmount,.0001f);
            decimal shown=decimal.Parse(Total(side).text,CultureInfo.InvariantCulture);
            Assert.That((float)shown,Is.EqualTo((float)score.Health*.5f).Within(.51f));
        }
        Assert.AreEqual(0,ui.RoundTransitionAlpha);yield return Capture("counting-"+match.LocalSide);
        yield return SeekResultPresentation(match.RoundHealthStartTime+duration-.1f);
        Assert.IsTrue(orbs.All(o=>o.color.a==0));Assert.AreEqual(0,ui.RoundTransitionAlpha);
        yield return SeekResultPresentation(match.RoundHealthStartTime+duration+.05f);
        Assert.AreEqual(match.Phase==MatchPhase.MatchResult?0:1,group.alpha,
            "Final score cards replace the comparison; intermediate round cards keep it visible.");
        CheckScoreBars();
    }
    [UnityTest] public IEnumerator OfflineRoundMutationWaitsForCoverageAndMenuCancelsOldCallback()
    {
        Assert.IsTrue(match.StartMatch("alveyr",new[]{"golem-tectonico"},localMap:"naturalis"));
        ui.RenderPage();float deadline=Time.realtimeSinceStartup+8;
        while(ui.MapTransitionActive&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(ui.MapTransitionActive);
        // Isolate the presentation handshake with real round actors and board.
        // Combat outcome/scoring is covered separately by the timeout tests.
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);
        ui.RenderPage();var oldActors=match.Actors.Values.ToArray();int oldRound=match.Round;
        match.enabled=true;match.NextRound();
        Assert.IsTrue(ui.MapTransitionActive);Assert.AreEqual(oldRound,match.Round);
        var iris=ui.GetComponentsInChildren<MapIrisTransition>(true).Single();
        var curtain=iris.GetComponentInChildren<IrisCurtain>();
        bool swapped=false;int swapFrame=-1;deadline=Time.realtimeSinceStartup+8;
        while(ui.MapTransitionActive&&Time.realtimeSinceStartup<deadline)
        {
            Assert.IsFalse(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable,"No UI actions while transitioning.");
            Assert.IsFalse(ui.CanvasRoot.GetComponent<CanvasGroup>().blocksRaycasts);
            if(match.Round==oldRound)CollectionAssert.AreEquivalent(oldActors,match.Actors.Values);
            else
            {
                Assert.AreEqual(oldRound+1,match.Round);
                if(!swapped){Assert.AreEqual(0,curtain.Radius);swapFrame=Time.frameCount;swapped=true;}
                if(curtain.Radius>0)Assert.Greater(Time.frameCount,swapFrame);
            }
            yield return null;
        }
        Assert.IsFalse(ui.MapTransitionActive);Assert.IsTrue(swapped);yield return null;
        // The new round's announcement retains the input gate after the iris.
        // Wait for that actual handshake, without advancing preparation by hand.
        deadline=Time.realtimeSinceStartup+RoundAnnouncement.Duration+1;
        while(match.RoundIntroductionPending&&Time.realtimeSinceStartup<deadline)
        {
            Assert.IsFalse(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
            Assert.IsFalse(ui.CanvasRoot.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.AreEqual(40,match.Remaining);
            yield return null;
        }
        Assert.IsFalse(match.RoundIntroductionPending);yield return null;
        Assert.IsTrue(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
        Assert.IsTrue(ui.CanvasRoot.GetComponent<CanvasGroup>().blocksRaycasts);
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);
        ui.RenderPage();match.NextRound();Assert.IsTrue(ui.MapTransitionActive);match.Menu();
        yield return new WaitForSecondsRealtime(2);
        Assert.AreEqual(MatchPhase.Menu,match.Phase,"The covered continuation must not start an abandoned round.");
        match.enabled=false;
    }
    CanvasGroup ComparisonGroup()=>ui.CanvasRoot.GetComponentsInChildren<CanvasGroup>().Single(g=>g.name=="Eronya normalized comparison");
    void AssertTiebreakBoard()
    {
        var board=ui.CanvasRoot.GetComponentsInChildren<TiebreakBannerArtwork>().Single();
        var image=board.GetComponent<Image>();
        Assert.IsNotNull(image.sprite,"The new tiebreak board must be installed as a real resource.");
        Assert.AreSame(Resources.Load<Sprite>(TiebreakBannerArtwork.ResourcePath),image.sprite);
        Assert.IsTrue(image.enabled);Assert.IsTrue(image.preserveAspect);Assert.IsFalse(image.raycastTarget);
        var caption=board.GetComponentsInChildren<Text>().Single();
        Assert.AreEqual(GameText.Tiebreaker,caption.text);Assert.IsFalse(caption.supportRichText);
        Canvas.ForceUpdateCanvases();
        var corners=new Vector3[4];((RectTransform)board.transform).GetWorldCorners(corners);
        Assert.GreaterOrEqual(corners[0].x,-1);Assert.LessOrEqual(corners[2].x,Screen.width+1);
        Assert.GreaterOrEqual(corners[0].y,-1);Assert.LessOrEqual(corners[2].y,Screen.height+1);
        Assert.Greater(caption.cachedTextGenerator.vertexCount,0,"The localized caption must render on the board.");
    }
    // A launch freezes the origin in LateUpdate. Observe that same rendered
    // frame, before the next idle pose can change the body's visible bounds.
    void SeekOrbDeparture(RoundHealthOrb orb)
    {
        typeof(MatchController).GetProperty("RoundResultElapsed").SetValue(match,match.RoundHealthStartTime+orb.LaunchTime+.00001f);
    }
    IEnumerator SeekResultPresentation(float elapsed)
    {
        // The controller is disabled in this visual fixture. Seek presentation only;
        // this cannot step combat, grant rewards or add between-round economy ticks.
        typeof(MatchController).GetProperty("RoundResultElapsed").SetValue(match,elapsed);
        yield return null;yield return null;Canvas.ForceUpdateCanvases();
    }
    void ProjectReceiptIcons(bool victory)
    {
        // Read-only native widget projection, with no transport, receipt commit or save.
        var receipt=new OnlineServerResult{users=new[]{"ugs:Blue","ugs:Red"},awards=new[]{new OnlineServerAward{
            userId="ugs:Blue",outcome=victory?"victory":"defeat",delta=victory?30:-5,
            earthkensDelta=victory?20:0,sunkensDelta=victory?20:0}}};
        var root=(RectTransform)typeof(LocalGameUI).GetField("finalMatchRewardRoot",Private).GetValue(ui);
        var slots=(RectTransform[])typeof(LocalGameUI).GetField("finalMatchRewardSlots",Private).GetValue(ui);
        var amounts=(Text[])typeof(LocalGameUI).GetField("finalMatchRewardAmounts",Private).GetValue(ui);
        typeof(LocalGameUI).GetMethod("UpdateMatchRewardIcons",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{root,slots,amounts,MatchRewardSummary.FromAuthoritative(receipt,0)});
    }
    void AssertFinalResultLayers(bool victory)
    {
        var comparison=ComparisonGroup();Assert.AreEqual(0,comparison.alpha);
        Assert.IsFalse(comparison.interactable);Assert.IsFalse(comparison.blocksRaycasts);
        Assert.AreEqual(1,ui.RoundTransitionAlpha,.0001f);Assert.IsTrue(ui.RoundFinalActionsVisible);
        var rewards=ui.CanvasRoot.GetComponentsInChildren<CanvasGroup>().Single(g=>g.name=="Match reward breakdown");
        Assert.AreEqual(1,rewards.alpha,.0001f);
        Assert.AreEqual(comparison.transform.parent,rewards.transform.parent,"Only the comparison layer may be hidden.");
        Assert.IsFalse(rewards.transform.IsChildOf(comparison.transform));
        var slots=rewards.GetComponentsInChildren<RectTransform>().Where(t=>t.parent==rewards.transform&&t.name.StartsWith("Match reward ")).ToArray();
        Assert.AreEqual(victory?3:1,slots.Length);
        foreach(var slot in slots)
            Assert.IsTrue(slot.GetComponentsInChildren<Image>().Any(i=>i.sprite!=null&&i.color.a>0),"Each granted reward keeps its visible icon.");
        var amounts=rewards.GetComponentsInChildren<Text>().Select(t=>t.text).ToArray();
        CollectionAssert.AreEquivalent(victory?new[]{"+30","+20","+20"}:new[]{"-5"},amounts);
        var winner=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name==(victory?"Local round card":"Enemy round card"));
        Assert.AreEqual(match.WinsToWin,winner.GetComponentsInChildren<RoundFlagIcon>().Count(f=>f.Won));
        Assert.IsTrue(winner.GetComponentsInChildren<Text>().Any(t=>t.text==GameText.Resolve("WINNER")));
        var confetti=ui.CanvasRoot.GetComponentsInChildren<CanvasGroup>().SingleOrDefault(g=>g.name=="Victory confetti");
        if(victory)
        {
            Assert.IsNotNull(confetti);Assert.Greater(confetti.alpha,0);Assert.IsFalse(confetti.blocksRaycasts);
            Assert.AreEqual(comparison.transform.parent,confetti.transform.parent);
        }
        else Assert.IsNull(confetti);
        Assert.IsTrue(ui.GameCamera.isActiveAndEnabled);Assert.IsTrue(match.Actors.Values.All(a=>a.gameObject.activeInHierarchy));
    }
    [UnityTest]public IEnumerator FinalTiebreakYieldsOnlyItsBarsToScoreAndRewardIconsForVictoryAndDefeat()
    {
        foreach(var local in new[]{BoardSide.Blue,BoardSide.Red})
        {
            bool victory=local==BoardSide.Blue;
            yield return BeginQuietRealBattle(local,final:true);
            SetHealth.Invoke(Actor(BoardSide.Red),new object[]{37.5m});
            AdvanceQuietBattleToResult();
            yield return null;yield return null;
            Assert.AreEqual(MatchPhase.MatchResult,match.Phase);Assert.IsTrue(match.UsesHealthTiebreaker);
            var snapshot=match.Simulation.HealthSummary;var blue=match.Simulation.EronyaBlueScore;var red=match.Simulation.EronyaRedScore;
            yield return SeekResultPresentation(match.RoundCardsStartTime-.01f);
            Assert.AreEqual(1,ComparisonGroup().alpha);Assert.AreEqual(0,ui.RoundTransitionAlpha);
            Assert.IsTrue(ComparisonGroup().GetComponentsInChildren<RoundHealthOrb>().All(o=>o.color.a==0));CheckScoreBars();
            yield return Capture("final-comparison-before-score-"+local);
            yield return SeekResultPresentation(match.RoundCardsStartTime);
            Assert.AreEqual(0,ComparisonGroup().alpha,"Bars retire at the score entrance, after the complete health animation.");
            yield return SeekResultPresentation(match.RoundCardsStartTime+.01f);
            Assert.AreEqual(0,ComparisonGroup().alpha);Assert.Greater(ui.RoundTransitionAlpha,0);
            float finalPose=match.RoundStampStartTime+match.Config.RoundUI.StampDuration+match.Config.RoundUI.AfterStampDelay+.3f;
            yield return SeekResultPresentation(finalPose);ProjectReceiptIcons(victory);yield return null;yield return null;Canvas.ForceUpdateCanvases();
            AssertFinalResultLayers(victory);CheckScoreBars();
            Assert.AreSame(snapshot,match.Simulation.HealthSummary);Assert.AreEqual(blue,match.Simulation.EronyaBlueScore);Assert.AreEqual(red,match.Simulation.EronyaRedScore);
            yield return Capture("final-score-rewards-no-bars-"+local);
            ui.RenderPage();yield return null;yield return null;ProjectReceiptIcons(victory);yield return null;yield return null;Canvas.ForceUpdateCanvases();
            AssertFinalResultLayers(victory);Assert.AreEqual(finalPose,match.RoundResultElapsed);
            match.Menu();yield return null;yield return null;
        }
    }
    [UnityTest]public IEnumerator RoundCardsKeepProfilesSeparateFromHeroesForEitherSeat()
    {
        foreach(var local in new[]{BoardSide.Blue,BoardSide.Red})
        {
            yield return BeginQuietRealBattle(local);
            typeof(LocalGameUI).GetField("battleProfileAvatarId",Private).SetValue(ui,"miko");
            var render=typeof(LocalGameUI).GetMethod("RenderRoundCard",Private);
            foreach(var side in new[]{match.LocalSide,match.RivalSide})
            {
                var card=(RectTransform)render.Invoke(ui,new object[]{ui.CanvasRoot,side,"Mariposa de Invierno",2,0f});
                Canvas.ForceUpdateCanvases();
                var portrait=card.GetComponentsInChildren<PlayerAvatarGraphic>().Single();
                Assert.AreEqual(side==local?"miko":LobbyAvatarSelection.DefaultId,portrait.CharacterId);
                Assert.IsNull(portrait.AppearanceSkinId);Assert.IsFalse(portrait.raycastTarget);
                Assert.IsEmpty(card.GetComponentsInChildren<Button>());
                Assert.AreEqual(2,card.GetComponentsInChildren<RoundFlagIcon>().Count(f=>f.Won));
                var flags=card.GetComponentsInChildren<RoundFlagIcon>();
                Assert.AreEqual(3,flags.Length);
                Assert.GreaterOrEqual(flags[0].rectTransform.rect.width,55);
                for(int i=1;i<flags.Length;i++)Assert.Greater(flags[i].rectTransform.anchoredPosition.x-
                    flags[i-1].rectTransform.anchoredPosition.x,flags[i].rectTransform.rect.width);
                foreach(var flag in flags)
                {
                    Assert.AreEqual(8,flag.canvasRenderer.GetMesh().vertexCount);
                }
                Object.Destroy(card.gameObject);yield return null;
            }
            match.Menu();yield return null;yield return null;
        }
    }
    [UnityTest]public IEnumerator SixtySecondFightStartsFrenzyAtFiftyAndAdjudicatesOnlyAtSixty()
    {
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            yield return BeginQuietRealBattle(side);
            Assert.AreEqual(60f,match.Remaining,.0001f);
            Assert.AreEqual(10f,match.Simulation.Frenzy.DurationSeconds,.0001f);
            Assert.IsFalse(match.Simulation.Frenzy.IsActive);
            for(int i=1;i<=600;i++)
            {
                match.Advance(CombatSimulation.TickDuration);
                if(i==600)break;
                Assert.AreEqual(MatchPhase.Combat,match.Phase,"early result at "+i);
                Assert.AreEqual((600-i)*.1f,match.Remaining,.001f,"remaining "+i);
                Assert.AreEqual(i>=500,match.Simulation.Frenzy.IsActive,"frenzy "+i);
                if(i==499||i==500||i==599){yield return null;yield return null;}
            }
            Assert.AreEqual(0f,match.Remaining,.0001f);
            Assert.That(match.Phase,Is.EqualTo(MatchPhase.RoundResult).Or.EqualTo(MatchPhase.MatchResult));
            Assert.IsTrue(match.Simulation.EronyaRoundTimedOut);Assert.IsFalse(match.Simulation.Frenzy.IsActive);
            yield return null;yield return null;AssertTiebreakBoard();
            match.Menu();yield return null;yield return null;
        }
    }
    [UnityTest]public IEnumerator ResultCardsPreserveLiteralPlayerNamesAndOmitOnlyDuplicateRoles()
    {
        bool previousLanguage=GameText.Spanish;
        yield return BeginQuietRealBattle(BoardSide.Blue);
        var render=typeof(LocalGameUI).GetMethod("RenderRoundCard",Private);Assert.IsNotNull(render);
        try
        {
            foreach(bool spanish in new[]{false,true})foreach(var side in new[]{match.LocalSide,match.RivalSide})
            foreach(string displayName in new[]{"Rival","RIVAL","Opponent","OPPONENT","YOU","TÚ","Invitado","<b>Rival</b>"})
            {
                GameText.SetLanguage(spanish);
                var card=(RectTransform)render.Invoke(ui,new object[]{ui.CanvasRoot,side,displayName,
                    0,0f});
                string role=GameText.Resolve(side==match.LocalSide?"YOU":"OPPONENT");
                bool duplicate=string.Equals(displayName.Trim(),role,StringComparison.OrdinalIgnoreCase);
                var texts=card.GetComponentsInChildren<Text>();
                Assert.AreEqual(duplicate?1:2,texts.Length);
                var name=texts.Single(t=>t.name=="Result player name");
                Assert.AreEqual(displayName,name.text,"Player names are literal in both languages.");
                Assert.IsFalse(name.supportRichText);
                if(!duplicate)Assert.AreEqual(1,texts.Count(t=>t!=name&&t.text==role));
                Object.Destroy(card.gameObject);yield return null;
            }
        }
        finally{GameText.SetLanguage(previousLanguage);}
    }
    [UnityTest] public IEnumerator FinalOutcomeIsLocalizedAndOffersOnlyReturn()
    {
        bool originalLanguage=GameText.Spanish;
        try
        {
            foreach(bool es in new[]{true,false})foreach(bool localWins in new[]{true,false})
            {
                GameText.SetLanguage(es);
                yield return BeginQuietRealBattle(localWins?BoardSide.Blue:BoardSide.Red,final:true);
                SetHealth.Invoke(Actor(BoardSide.Red),new object[]{37.5m});
                AdvanceQuietBattleToResult();
                yield return null;yield return null;
                Assert.AreEqual(MatchPhase.MatchResult,match.Phase);
                string expected=localWins?(es?"VICTORIA":"VICTORY"):(es?"DERROTA":"DEFEAT");
                var texts=ui.CanvasRoot.GetComponentsInChildren<Text>(true);
                Assert.IsTrue(texts.Any(t=>t.text==expected));
                Assert.IsFalse(texts.Any(t=>t.text=="YOU LOSE"||t.text=="VICTORYYY"));
                var actions=ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true).Single(t=>t.name=="Match actions");
                Assert.AreEqual(1,actions.GetComponentsInChildren<Button>(true).Length);
                Assert.IsTrue(actions.GetComponentsInChildren<Text>(true).Any(t=>t.text==(es?"VOLVER":"BACK")));
                match.Menu();yield return null;yield return null;
            }
        }
        finally{GameText.SetLanguage(originalLanguage);}
    }
    static Vector3 BodyCenter(BattleUnit unit)
    {
        var view=unit.GetComponent<UnitPresentation>();return view.TryVisibleWorldBounds(out var bounds)?bounds.center:view.Renderer.bounds.center;
    }
    void AssertOriginAtBodyCenter(RoundHealthOrb orb)
    {
        var expected=ui.GameCamera.WorldToScreenPoint(BodyCenter(orb.SourceUnit));
        var root=(RectTransform)orb.transform.parent;var local=new Vector3(orb.Origin.x,orb.Origin.y,0);
        Assert.Less(Vector2.Distance(expected,RectTransformUtility.WorldToScreenPoint(null,root.TransformPoint(local))),1f);
    }
    [UnityTest]public IEnumerator FractionalHudAndBothTeamsBarsFollowTheRealTimeoutForEitherLocalSide()
    {
        foreach(var local in new[]{BoardSide.Blue,BoardSide.Red})
        {
            yield return BeginQuietRealBattle(local);
            SetHealth.Invoke(Actor(BoardSide.Blue),new object[]{100.125m});SetHealth.Invoke(Actor(BoardSide.Red),new object[]{37.5m});
            yield return null;yield return null;Canvas.ForceUpdateCanvases();
            foreach(var actor in match.Actors.Values)
            {
                var hud=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Single(v=>v.name=="health-"+actor.UnitId);
                Assert.AreEqual((float)(actor.PreciseHealth/actor.BaseStats.MaxHealth),hud.HealthFraction,.000001f);
            }
            yield return Capture("fractional-before-"+local);
            AdvanceQuietBattleToResult();yield return null;yield return null;
            Assert.IsTrue(match.Simulation.EronyaRoundTimedOut);Assert.AreEqual(BoardSide.Blue,match.LastRoundWinner);
            Assert.AreEqual(100.125m,match.Simulation.EronyaBlueScore.Health);Assert.AreEqual(37.5m,match.Simulation.EronyaRedScore.Health);
            yield return ShowComparison();CheckScoreBars();
            Assert.AreEqual("100",Total(BoardSide.Blue).text);Assert.AreEqual("38",Total(BoardSide.Red).text);
            yield return Capture("fractional-tiebreak-"+local);
            match.Menu();yield return null;yield return null;
        }
    }
    [UnityTest]public IEnumerator HealthAboveStartingTotalShowsItsTotalWithoutBarOrTextOverflow()
    {
        yield return BeginQuietRealBattle(BoardSide.Blue);
        var blue=Actor(BoardSide.Blue);GrowHealth.Invoke(blue.BaseStats,new object[]{200});blue.Heal(200);
        Assert.AreEqual(400m,blue.PreciseHealth);Assert.AreEqual(400,blue.BaseStats.MaxHealth);
        yield return Capture("overflow-before");
        AdvanceQuietBattleToResult();yield return null;yield return ShowComparison();CheckScoreBars();
        Assert.AreEqual("400",Total(BoardSide.Blue).text);Assert.AreEqual(1,Bar(BoardSide.Blue).Fill.fillAmount);
        yield return Capture("overflow-tiebreak");
    }
    [UnityTest]public IEnumerator SimultaneousDefeatUsesActualTokenResolutionAndKeepsZeroHealthBarsFinite()
    {
        yield return BeginQuietRealBattle(BoardSide.Red);
        yield return Capture("simultaneous-before");
        foreach(var actor in match.Actors.Values)actor.ApplyDamage(actor.CurrentHealth);
        match.Advance(.1f);yield return null;yield return null;
        Assert.IsTrue(match.Simulation.EronyaRoundCompared);Assert.IsFalse(match.Simulation.EronyaRoundTimedOut);
        Assert.AreEqual(EronyaRoundCriterion.Token,match.Simulation.EronyaRoundCriterion);Assert.AreEqual(match.Simulation.EronyaTiebreakSide,match.LastRoundWinner);
        yield return ShowComparison();CheckScoreBars();
        Assert.AreEqual("0",Total(BoardSide.Blue).text);Assert.AreEqual("0",Total(BoardSide.Red).text);
        yield return Capture("simultaneous-tiebreak");
    }
    [UnityTest]public IEnumerator OneTeamEliminatedFinishesNormallyWithoutATiebreak()
    {
        yield return BeginQuietRealBattle(BoardSide.Blue);
        Actor(BoardSide.Red).ApplyDamage(Actor(BoardSide.Red).CurrentHealth);match.Advance(.1f);yield return null;yield return null;
        Assert.IsFalse(match.Simulation.EronyaRoundTimedOut);Assert.IsFalse(match.UsesHealthTiebreaker);
        Assert.AreEqual(BoardSide.Blue,match.LastRoundWinner);
        Assert.AreEqual(1,match.Simulation.HealthSummary.Contributions.Count);
        Assert.IsEmpty(ui.CanvasRoot.GetComponentsInChildren<RoundHealthOrb>());
    }
    [UnityTest]public IEnumerator LargeRealRosterLaunchesOneGlobalOrbEveryPointFourSecondsBeforeFinalActions()
    {
        yield return BeginQuietRealBattle(BoardSide.Red,true,true);
        // Deliberately shorten only this fixture's configured duration. The
        // controller must extend it through every native living contributor.
        match.Config.RoundUI.healthComparisonDuration=.1f;
        SetHealth.Invoke(match.Actors.Values.First(a=>a.Side==BoardSide.Blue),new object[]{50m});
        AdvanceQuietBattleToResult();yield return null;yield return null;
        Assert.AreEqual(MatchPhase.MatchResult,match.Phase);
        var group=ui.CanvasRoot.GetComponentsInChildren<CanvasGroup>().Single(g=>g.name=="Eronya normalized comparison");
        var orbs=group.GetComponentsInChildren<RoundHealthOrb>().OrderBy(o=>o.LaunchTime).ToArray();
        Assert.AreEqual(9,orbs.Length);Assert.AreEqual(0,group.alpha);
        AssertTiebreakBoard();
        Assert.IsFalse(ui.RoundFinalActionsVisible);
        yield return SeekResultPresentation(match.RoundHealthStartTime+RoundHealthOrbSchedule.BarFadeDuration*.5f);
        Assert.AreEqual(.5f,group.alpha,.0001f);
        for(int i=0;i<orbs.Length;i++)
        {
            yield return null;SeekOrbDeparture(orbs[i]);yield return new WaitForEndOfFrame();
            if(i>0)Assert.AreEqual(.4f,orbs[i].LaunchTime-orbs[i-1].LaunchTime,.00001f);
            AssertOriginAtBodyCenter(orbs[i]);Assert.Greater(orbs[i].color.a,.99f);
            var expected=ui.GameCamera.WorldToScreenPoint(BodyCenter(orbs[i].SourceUnit));
            Assert.Less(Vector2.Distance(expected,RectTransformUtility.WorldToScreenPoint(null,orbs[i].rectTransform.position)),1f);
            Assert.IsTrue(orbs.Skip(i+1).All(o=>o.color.a==0),"Only one character departs at each global slot.");
            // Read the bars after Update consumes this same frozen time. Orb departure was sampled above in LateUpdate.
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.Greater(Bar(BoardSide.Blue).Fill.fillAmount,0);Assert.Greater(Bar(BoardSide.Red).Fill.fillAmount,0);
            Assert.IsFalse(ui.RoundFinalActionsVisible);Assert.AreEqual(0,ui.RoundTransitionAlpha);
        }
        Assert.Greater(match.RoundHealthDuration,match.Config.RoundUI.HealthDuration);
        Assert.GreaterOrEqual(match.RoundCardsStartTime,match.RoundHealthStartTime+orbs.Last().LaunchTime+RoundHealthOrbSchedule.FlightDuration+RoundHealthOrbSchedule.FinalHoldDuration-.00001f);
        yield return SeekResultPresentation(match.RoundHealthStartTime+match.RoundHealthDuration-.1f);CheckScoreBars();
        Assert.IsTrue(orbs.All(o=>o.color.a==0));Assert.IsFalse(ui.RoundFinalActionsVisible);
        yield return Capture("large-final-comparison");
        AdvanceResultToCompletion();yield return null;yield return null;
        Assert.AreEqual(MatchPhase.MatchResult,match.Phase);Assert.IsTrue(ui.RoundFinalActionsVisible);
    }
    [UnityTest]public IEnumerator EveryOrbUsesItsLiveBodyAndActualParentForBothLocalPerspectives()
    {
        foreach(var local in new[]{BoardSide.Blue,BoardSide.Red})
        {
            yield return BeginQuietRealBattle(local,true);
            AdvanceQuietBattleToResult();yield return null;yield return null;
            var orbs=ui.CanvasRoot.GetComponentsInChildren<RoundHealthOrb>().OrderBy(o=>o.LaunchTime).ToArray();
            Assert.AreEqual(9,orbs.Length);
            CollectionAssert.AreEquivalent(match.Simulation.HealthSummary.Contributions.Select(c=>c.Unit),orbs.Select(o=>o.SourceUnit));
            var container=(RectTransform)orbs[0].transform.parent;
            // A real nested/scaled parent with a noncentral pivot exposes any
            // accidental CanvasRoot/top-left coordinate assumption.
            container.pivot=new Vector2(.17f,.83f);
            container.localScale=new Vector3(.87f,.91f,1);
            container.anchoredPosition+=new Vector2(31,-47);
            yield return SeekResultPresentation(match.RoundHealthStartTime+RoundHealthOrbSchedule.FirstOrbDelay-.001f);
            Assert.IsTrue(orbs.All(o=>o.color.a==0),"No emission before the initial 0.4 second delay.");
            for(int i=0;i<orbs.Length;i++)
            {
                yield return null;
                // Move the actual source after the result snapshot, immediately
                // before emission. Creation-time origin sampling must fail this.
                var actor=orbs[i].SourceUnit;
                Vector2 previous=ui.GameCamera.WorldToScreenPoint(BodyCenter(actor));
                actor.transform.position+=new Vector3(.13f,.27f,0);
                Vector2 expected=ui.GameCamera.WorldToScreenPoint(BodyCenter(actor));
                Assert.Greater(Vector2.Distance(previous,expected),2);
                SeekOrbDeparture(orbs[i]);yield return new WaitForEndOfFrame();
                AssertOriginAtBodyCenter(orbs[i]);
                Assert.Greater(orbs[i].color.a,.99f);
                Vector2 actual=RectTransformUtility.WorldToScreenPoint(null,orbs[i].rectTransform.TransformPoint(orbs[i].rectTransform.rect.center));
                Assert.Less(Vector2.Distance(expected,actual),1f,"Rendered orb center must match its actual source on screen: "+actor.UnitId+" local="+local);
                Assert.IsTrue(orbs.Skip(i+1).All(o=>o.color.a==0));
                Assert.AreEqual(0,ui.RoundTransitionAlpha);
                Vector2 frozen=orbs[i].Origin;
                actor.transform.position+=Vector3.up*.2f;
                yield return null;yield return null;
                Assert.AreEqual(frozen,orbs[i].Origin,"A launched orb keeps its sampled origin.");
            }
            match.Menu();yield return null;yield return null;
        }
    }
    IEnumerator Capture(string name)
    {
        string output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","tiebreak-health-bars");Directory.CreateDirectory(output);
        // Unity does not send end-of-frame capture events to headless PlayMode tests.
        // The same score, timing and visibility assertions still run in both modes.
        if (!Application.isBatchMode)
        {
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG()); }
            finally { Object.DestroyImmediate(image); }
        }
        var sim=match.Simulation;
        string stats="phase="+match.Phase+" local="+match.LocalSide+" compared="+sim.EronyaRoundCompared+" timedOut="+sim.EronyaRoundTimedOut+" criterion="+sim.EronyaRoundCriterion+" winner="+match.LastRoundWinner+"\n"+
            string.Join("\n",match.Actors.Values.Select(a=>a.UnitId+" side="+a.Side+" HP="+a.PreciseHealth.ToString(CultureInfo.InvariantCulture)+" max="+a.BaseStats.MaxHealth));
        File.WriteAllText(Path.Combine(output,name+".txt"),stats);
    }
}
