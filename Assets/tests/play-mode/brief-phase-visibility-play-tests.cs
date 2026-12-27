using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class BriefPhaseVisibilityPlayTests
{
    LocalGameUI ui;
    InteractionCaptureGameView duelViewport;
    [UnitySetUp] public IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        ui.Match.StartMatch("bugaloo",12);ui.RenderPage();
        float until=Time.realtimeSinceStartup+8;
        while((!ui.BriefReady||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<until)
            yield return null;
        Assert.IsTrue(ui.BriefReady);Assert.IsFalse(ui.MapTransitionActive);
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        yield return WaitForCaseAlpha(1);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.Match.Pause(false);ui.Match.Menu();ui.RenderPage();ui.Match.enabled=true;}
        if(duelViewport!=null)
        {
            duelViewport.RestoreSelection();
            yield return duelViewport.WaitForRestoration();
            duelViewport=null;
        }
        yield return null;
    }

    [UnityTest] public IEnumerator Qa19DuelAutoStartClearsOnlyThePreparationInspection()
    {
        var m=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        using(var replay=new Bo5MatchReplay(m.Config,417,Team("bugaloo"),Team("sepora"),session,
            EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
        {
            var view=replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
            Assert.True(m.InstallAuthorityPreparation(view,0,0,417,BoardSide.Blue,session,"classic","classic"));
            m.SetAuthorityAvailability(false,true,0);
            ui.RenderPage();yield return null;
            var inspect=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
            void Show()=>inspect.Invoke(ui,new object[]{m.Player.Monster,false,false,0,null});
            Show();yield return null;
            Assert.NotNull(Optional("Unit sheet"));
            ui.RenderPage();Assert.NotNull(Optional("Inspection shade"));
            Assert.True(m.StartAuthorityCombat(1));
            ui.RenderPage();yield return null;
            Assert.IsNull(Optional("Inspection shade"));Assert.IsNull(Optional("Unit sheet"));
            Assert.AreEqual(MatchPhase.Combat,m.Phase);
            Show();yield return null;
            ui.RenderPage();yield return null;
            Assert.NotNull(Optional("Unit sheet"),"An explicit inspection in combat stays open.");
            ui.CloseModal();
        }
    }
    [UnityTest] public IEnumerator DuelInspectionShowsHeroUpgradeThroughReceiptOrRollback()
    {
        var m=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        using(var replay=new Bo5MatchReplay(m.Config,417,Team("bugaloo"),Team("sepora"),session,
            EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
        {
            Bo5PreparationView View()
            {
                var v=replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
                v.Blue.AddCombatCoins(50);return v;
            }
            Assert.True(m.InstallAuthorityPreparation(View(),0,0,417,BoardSide.Blue,session,"classic","classic"));
            m.SetAuthorityAvailability(false,true,0);ui.RenderPage();
            yield return WaitForCaseAlpha(1);
            yield return null;yield return null;
            // Wait for a playable board, including the initial change from
            // the fixture's local arena. Input is gated throughout the iris.
            float readyBy=Time.realtimeSinceStartup+8;
            while((ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking||!ui.BriefReady)&&Time.realtimeSinceStartup<readyBy)
                yield return null;
            yield return null;
            Assert.False(ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking);
            Assert.True(ui.BriefReady);
            int sent=0;
            void Pending(PreparationCommand command){Assert.AreEqual("upgrade",command.kind);sent++;}
            m.AuthorityCommandProposed+=Pending;
            try
            {
                var player=m.Player;var hero=player.Monster;var actor=m.Actors[hero];
                var firstCase=Group("Brief contents");
                var life=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Single(x=>x.name=="health-"+actor.UnitId);
                var upgraded=typeof(UnitVitalsUI).GetField("monsterUpgraded",BindingFlags.Instance|BindingFlags.NonPublic);
                Assert.NotNull(upgraded);
                int coins=player.Coins;
                int which=Enumerable.Range(0,3).First(i=>m.CanPurchaseAbility(hero,i,out _));
                ui.Select(hero);ui.ShowInspection(hero,false);yield return null;
                Assert.AreSame(firstCase,Group("Brief contents"));
                var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(x=>x.name=="Unit sheet");
                var choice=sheet.Find("ability-"+which);
                var button=sheet.Find("ability-upgrade").GetComponent<Button>();
                choice.GetComponent<Button>().onClick.Invoke();
                for(int pass=0;pass<2;pass++)
                {
                    Assert.True(button.interactable);
                    button.onClick.Invoke();
                    button.onClick.Invoke();
                    Assert.AreEqual(pass+1,sent);
                    Assert.True(choice.Find("Equipped trick").gameObject.activeInHierarchy);
                    Assert.False(choice.Find("Moonken cost").gameObject.activeSelf);
                    Assert.False(button.interactable);
                    for(int frame=0;frame<8;frame++)yield return null;
                    Assert.True(sheet.gameObject.activeInHierarchy && life.isActiveAndEnabled);
                    Assert.True((bool)upgraded.GetValue(life));
                    Assert.False(hero.HasMonsterUpgrade);
                    Assert.AreEqual(coins,player.Coins);
                    Assert.AreSame(actor,m.Actors[hero]);
                    if(pass==0)
                    {
                        m.SetAuthorityCommandPending(false);
                        yield return null;yield return null;
                        Assert.False(choice.Find("Equipped trick").gameObject.activeSelf);
                        Assert.True(choice.Find("Moonken cost").gameObject.activeInHierarchy);
                        Assert.False((bool)upgraded.GetValue(life));
                        Assert.AreEqual(coins,player.Coins);
                    }
                    else
                    {
                        var accepted=View();
                        Assert.True(accepted.Blue.TryUpgradeMonster(which,out string reason),reason);
                        Assert.True(m.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));
                        m.SetAuthorityCommandPending(false);
                        yield return null;yield return null;
                        Assert.AreSame(hero,m.Player.Monster);
                        Assert.True(hero.Tricks[which] && (bool)upgraded.GetValue(life));
                        Assert.AreEqual(accepted.Blue.Coins,player.Coins);
                        Assert.Less(player.Coins,coins);
                        Assert.True(choice.Find("Equipped trick").gameObject.activeInHierarchy);
                        Assert.False(button.interactable);
                        Assert.True(sheet.gameObject.activeInHierarchy && life.isActiveAndEnabled);
                        Assert.AreSame(actor,m.Actors[hero]);
                    }
                }
            }
            finally{ui.CloseModal();m.AuthorityCommandProposed-=Pending;}
        }
    }

    [UnityTest] public IEnumerator DuelShowsPlacementBeforeReceiptAndNeverLandsAgainOnUpgrade()
    {
        var m=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        using(var replay=new Bo5MatchReplay(m.Config,417,Team("bugaloo"),Team("sepora"),session,
            EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
        {
            Bo5PreparationView View()
            {
                var v=replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
                v.Blue.AddCombatCoins(50);return v;
            }
            Assert.True(m.InstallAuthorityPreparation(View(),0,0,417,BoardSide.Blue,session,"classic","classic"));
            m.SetAuthorityAvailability(false,true,0);ui.RenderPage();
            yield return WaitForCaseAlpha(1);
            float limit=Time.realtimeSinceStartup+6;
            while(!ui.BriefReady&&Time.realtimeSinceStartup<limit)yield return null;
            Assert.True(ui.BriefReady);
            var cell=m.Board.GetCell(0,7);var p=m.Player;var offer=p.Offers[0];
            int coins=p.Coins;
            var elapsedField=typeof(MonsterPouch.Gameplay.Presentation.UnitPresentation).GetField("arrivalElapsed",BindingFlags.Instance|BindingFlags.NonPublic);
            var advanceLanding=typeof(MonsterPouch.Gameplay.Presentation.UnitPresentation).GetMethod("AdvanceArrivalLanding",BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.NotNull(elapsedField);Assert.NotNull(advanceLanding);
            void Pending(PreparationCommand command){}
            m.AuthorityCommandProposed+=Pending;
            try
            {
                const string prefix="Pending placement ";
                for(int pass=0;pass<2;pass++)
                {
                    Assert.True(m.BuyAndPlace(0,offer.Token,cell));
                    var pending=ui.transform.Find(prefix+offer.UnitId);
                    Assert.IsNotNull(pending,"Must be visible before the first frame or server message");
                    var preview=pending.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
                    Assert.True(preview.IsArrivalLanding,"A new placement starts exactly one immediate preview landing.");
                    Assert.Greater(preview.VisualRoot.localPosition.y,0);
                    for(int frame=0;frame<24;frame++)
                    {
                        yield return null;
                        Assert.True(pending.gameObject.activeInHierarchy);Assert.IsNull(cell.OccupiedBy);
                        Assert.AreSame(offer,p.Offers[0]);Assert.AreEqual(coins,p.Coins);
                        Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                    }
                    if(pass==0)
                    {
                        m.SetAuthorityCommandPending(false);yield return null;yield return null;
                        Assert.True(pending==null);Assert.AreSame(offer,p.Offers[0]);Assert.AreEqual(coins,p.Coins);
                    }
                    else
                    {
                        float settle=Time.realtimeSinceStartup+3;
                        while(preview.IsArrivalLanding&&Time.realtimeSinceStartup<settle)yield return null;
                        Assert.False(preview.IsArrivalLanding,"The preview must settle while awaiting a slow receipt.");
                        Assert.True(pending.gameObject.activeInHierarchy);Assert.IsNull(cell.OccupiedBy);
                        Assert.AreSame(offer,p.Offers[0]);Assert.AreEqual(coins,p.Coins);
                    }
                }
                var accepted=View();
                Assert.True(accepted.Blue.TryBuyAndPlace(0,accepted.Blue.Offers[0].Token,UnitLocation.Field,cell.Coordinates,out string reason),reason);
                Assert.True(m.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));m.SetAuthorityJournalSealed(false);m.SetAuthorityCommandPending(false);
                var troop=p.Owned[offer.UnitId];var actor=m.Actors[troop];
                var view=actor.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
                Assert.NotNull(view);Assert.False(view.IsArrivalLanding,"A slow receipt must not start a second landing.");
                Assert.False(view.IsFullyHidden);
                yield return null;yield return null;
                var stableCase=Group("Brief contents");
                var stars=typeof(UnitVitalsUI).GetField("stars",BindingFlags.Instance|BindingFlags.NonPublic);
                Assert.NotNull(stars);
                var life=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Single(x=>x.name=="health-"+actor.UnitId);
                int previousStars=troop.TrickCount;
                Assert.True(m.BuyAndPlace(1,p.Offers[1].Token,cell));
                Assert.False(view.IsArrivalLanding,"An upgrade in the same cell must stay planted before its receipt.");
                Assert.False(view.IsFullyHidden);
                Assert.False(ui.GetComponentsInChildren<MonsterPouch.Gameplay.Presentation.UnitPresentation>()
                    .Any(v=>v.name==prefix+offer.UnitId),"An upgrade must not replace the visible actor with a preview.");
                for(int frame=0;frame<6;frame++)
                {
                    yield return null;
                    Assert.AreSame(actor,m.Actors[troop]);Assert.AreSame(cell,actor.CurrentCell);
                    Assert.False(view.IsArrivalLanding);Assert.False(view.IsFullyHidden);
                    Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                }
                Assert.AreSame(stableCase,Group("Brief contents"));
                Assert.AreEqual(previousStars,troop.TrickCount);
                Assert.AreEqual(previousStars+1,(int)stars.GetValue(life));
                Assert.IsTrue(life.isActiveAndEnabled);
                Assert.True(accepted.Blue.TryBuy(1,accepted.Blue.Offers[1].Token,out reason),reason);
                Assert.True(m.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));m.SetAuthorityJournalSealed(false);m.SetAuthorityCommandPending(false);
                for(int frame=0;frame<30;frame++)
                {
                    yield return null;
                    Assert.AreSame(actor,m.Actors[troop]);Assert.AreSame(cell,actor.CurrentCell);
                    Assert.False(view.IsArrivalLanding);Assert.False(view.IsFullyHidden);
                    Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                }

                Assert.IsTrue(life.isActiveAndEnabled);
                Assert.AreEqual(troop.TrickCount,(int)stars.GetValue(life));
                Assert.AreEqual(previousStars+1,troop.TrickCount);
                var destination=m.Board.GetCell(1,7);
                Assert.IsNull(destination.OccupiedBy);
                Assert.True(m.Place(troop,destination));
                var rejected=ui.GetComponentsInChildren<MonsterPouch.Gameplay.Presentation.UnitPresentation>()
                    .Single(v=>v.name==prefix+offer.UnitId);
                Assert.True(rejected.IsArrivalLanding);Assert.True(view.IsFullyHidden);
                Assert.AreSame(cell,actor.CurrentCell);Assert.IsNull(destination.OccupiedBy);
                advanceLanding.Invoke(rejected,new object[]{.06f});
                m.SetAuthorityCommandPending(false);
                Assert.False(rejected.gameObject.activeSelf);Assert.False(view.IsFullyHidden);
                Assert.False(view.IsArrivalLanding,"A rejected move restores the original actor without a landing.");
                for(int frame=0;frame<6;frame++)
                {
                    yield return null;
                    Assert.AreSame(actor,m.Actors[troop]);Assert.AreSame(cell,actor.CurrentCell);
                    Assert.False(view.IsArrivalLanding);Assert.False(view.IsFullyHidden);
                    Assert.IsNull(destination.OccupiedBy);
                    Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                }

                Assert.True(m.Place(troop,destination));
                var moving=ui.GetComponentsInChildren<MonsterPouch.Gameplay.Presentation.UnitPresentation>()
                    .Single(v=>v.name==prefix+offer.UnitId);
                Assert.True(moving.IsArrivalLanding,"Moving to a different cell keeps the immediate landing preview.");
                Assert.Greater(moving.VisualRoot.localPosition.y,0);Assert.True(view.IsFullyHidden);
                Assert.AreSame(cell,actor.CurrentCell);Assert.IsNull(destination.OccupiedBy);
                // Receive inside the drop, before another native frame. The actor must
                // inherit this exact clock rather than flash grounded or restart at zero.
                advanceLanding.Invoke(moving,new object[]{.06f});
                float previewElapsed=(float)elapsedField.GetValue(moving);
                Assert.Greater(previewElapsed,0);
                Assert.True(accepted.Blue.TrySetLocation(offer.UnitId,UnitLocation.Field,destination.Coordinates,out reason),reason);
                Assert.True(m.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));m.SetAuthorityJournalSealed(false);m.SetAuthorityCommandPending(false);
                Assert.AreSame(actor,m.Actors[troop]);Assert.AreSame(destination,actor.CurrentCell);
                Assert.False(moving.gameObject.activeSelf);Assert.False(view.IsFullyHidden);
                Assert.True(view.IsArrivalLanding,"A fast receipt continues the remaining preview landing.");
                Assert.AreEqual(previewElapsed,(float)elapsedField.GetValue(view),.000001f,"The receipt cannot rewind the visual clock.");
                Assert.Greater(view.VisualRoot.localPosition.y,0,"No grounded flash at handover.");
                float lastElapsed=previewElapsed,finish=Time.realtimeSinceStartup+3;
                while(view.IsArrivalLanding&&Time.realtimeSinceStartup<finish)
                {
                    yield return null;
                    Assert.False(view.IsFullyHidden);Assert.AreSame(destination,actor.CurrentCell);
                    float elapsed=(float)elapsedField.GetValue(view);
                    Assert.GreaterOrEqual(elapsed,lastElapsed,"The confirmed actor cannot begin another drop.");lastElapsed=elapsed;
                    Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                }
                Assert.False(view.IsArrivalLanding,"The continued landing must finish normally.");
                for(int frame=0;frame<12;frame++)
                {
                    Assert.True(m.RefreshAuthorityDraft(accepted,BoardSide.Blue,session,417));
                    m.SetAuthorityJournalSealed(false);yield return null;
                    Assert.AreSame(actor,m.Actors[troop]);Assert.AreSame(destination,actor.CurrentCell);
                    Assert.False(view.IsArrivalLanding,"Repeated confirmed drafts cannot replay the landing.");
                    Assert.False(view.IsFullyHidden);Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                }
            }
            finally {m.AuthorityCommandProposed-=Pending;}
        }
    }
    [UnityTest] public IEnumerator DuelDraftDoesNotBlinkAcrossPendingFramesAndReconciliation()
    {
        var m=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        using(var replay=new Bo5MatchReplay(m.Config,417,Team("bugaloo"),Team("sepora"),session,
            EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
        {
            Bo5PreparationView View()=>replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
            Assert.IsTrue(m.InstallAuthorityPreparation(View(),0,0,417,BoardSide.Blue,session,"classic","classic"));
            m.SetAuthorityAvailability(false,true,0);ui.RenderPage();
            yield return WaitForCaseAlpha(1);
            float deadline=Time.realtimeSinceStartup+5;
            while((!ui.BriefReady||Group("Brief contents").alpha<.999f)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.True(ui.BriefReady);
            var original=m.Player;var actor=m.Actors[m.Player.Monster];
            int requests=0;
            void Record(PreparationCommand value){requests++;}
            m.AuthorityCommandProposed+=Record;
            try
            {
                int before=original.Rerolls;
                int sounds=0;
                void OnSound(string key){if(key=="UI_reroll")sounds++;}
                m.Sound+=OnSound;
                try
                {
                    // Slow acknowledgement, then the same receipt replayed once.
                    ui.RequestReroll(original.OfferVersion);
                    ui.RequestReroll(original.OfferVersion);
                    Assert.AreEqual(1,requests);
                    bool closing=false,opening=false,closed=false;
                    float until=Time.realtimeSinceStartup+6;
                    int afterClose=0,steps=0;
                    while(Time.realtimeSinceStartup<until && (!ui.BriefReady||!closed||steps<90))
                    {
                        yield return null;
                        steps++;
                        Assert.AreSame(original,m.Player);Assert.AreSame(actor,m.Actors[original.Monster]);
                        foreach(string part in new[]{"Shared brief","Bench drop"})
                            Assert.That(Group(part).alpha,Is.AtLeast(.999f),part+" must never vanish");
                        float open=ui.BriefOpenAmount;
                        if(open>0 && open<1){if(closed)opening=true;else closing=true;}
                        if(open>=.999f)Assert.That(Group("Brief contents").alpha,Is.AtLeast(.999f));
                        if(open<=.001f)closed=true;
                        if(!closed)continue;
                        afterClose++;
                        if(afterClose<=3)Assert.AreEqual(before,original.Rerolls);
                        if(afterClose==3||afterClose==12)
                        {
                            var draft=View();
                            Assert.True(draft.Blue.TryReroll(draft.Blue.OfferVersion,out var reason),reason);
                            Assert.True(m.RefreshAuthorityDraft(draft,BoardSide.Blue,session,417));
                            m.SetAuthorityCommandPending(false);
                            ui.RenderPage();
                        }
                    }
                    Assert.True(closing && closed && opening && ui.BriefReady,"Missing animated lid cycle");
                    Assert.AreEqual(before-1,original.Rerolls);Assert.AreEqual(1,sounds);
                    Assert.AreEqual(1,requests);Assert.GreaterOrEqual(steps,90);
                    // Rejection recovers the same cards and balance with no second sound.
                    var first=original.Offers[0];
                    ui.RequestReroll(original.OfferVersion);
                    Assert.AreEqual(2,requests);
                    m.SetAuthorityCommandPending(false);
                    until=Time.realtimeSinceStartup+4;
                    while(!ui.BriefReady && Time.realtimeSinceStartup<until)yield return null;
                    Assert.True(ui.BriefReady);Assert.AreSame(first,original.Offers[0]);
                    Assert.AreEqual(before-1,original.Rerolls);Assert.AreEqual(1,sounds);
                }
                finally{m.Sound-=OnSound;}
            }
            finally{m.AuthorityCommandProposed-=Record;}
        }
    }
    [UnityTest] public IEnumerator DuelFirstRoundTransfersInputAndFacesTheSameWayOnBothSeats()
    {
        duelViewport=new InteractionCaptureGameView();
        yield return duelViewport.Open();
        yield return null;
        ui.RenderPage();
        var m=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        using(var replay=new Bo5MatchReplay(m.Config,417,Team("bugaloo"),Team("sepora"),session,
            EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
        {
            foreach(var side in new[]{BoardSide.Red,BoardSide.Blue})
            {
                var view=replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
                view.Red.AddCombatCoins(50);view.Blue.AddCombatCoins(50);
                Assert.True(m.InstallAuthorityPreparation(view,0,0,417,side,session,"classic","classic",true));
                typeof(LocalGameUI).GetMethod("ShowAutomaticDuelSearch",flags).Invoke(ui,null);
                var loading=MatchEntryLoadingScreen.Current;
                try
                {
                    Assert.NotNull(loading);
                    Assert.NotNull(typeof(LocalGameUI).GetProperty("modal",flags).GetValue(ui));
                    Assert.True(m.CommitPreparedOnlineMatch());
                    Assert.IsNull(typeof(LocalGameUI).GetProperty("modal",flags).GetValue(ui));
                    Assert.AreSame(loading,MatchEntryLoadingScreen.Current);
                    Assert.False(loading.CanCancel);
                    m.SetAuthorityAvailability(false,true,0);
                    ui.RenderPage();loading.BeginFadeToPreparedMatch();
                    float until=Time.realtimeSinceStartup+8;
                    while((!ui.BriefReady||ui.MapTransitionActive||MatchEntryLoadingScreen.Current!=null)&&Time.realtimeSinceStartup<until)
                        yield return null;
                    Assert.IsTrue(ui.BriefReady);Assert.IsFalse(ui.MapTransitionActive);
                    var local=m.Actors[m.Player.Monster].GetComponent<UnitPresentation>();
                    Assert.AreEqual(UnitFacing.North,local.Facing,side.ToString());
                    yield return WaitForCaseAlpha(1);
                    yield return null;yield return null;
                    Canvas.ForceUpdateCanvases();
                    var slot=Optional("offer-0");Assert.NotNull(slot,"Active offer");
                    Assert.True(Group("Shared brief").blocksRaycasts);
                    Assert.True(Group("Brief contents").blocksRaycasts);
                    var pointer=new PointerEventData(EventSystem.current){position=Center(slot),pressPosition=Center(slot),pointerId=1,button=PointerEventData.InputButton.Left};
                    var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
                    Assert.IsNotEmpty(hits,side+" slot "+pointer.position+" display "+Screen.width+"x"+Screen.height+
                        " blockers "+string.Join(",",slot.GetComponentsInParent<CanvasGroup>().Select(g=>g.name+"="+g.blocksRaycasts))+
                        " graphic "+slot.GetComponent<Graphic>().raycastTarget);
                    var hit=hits[0].gameObject.GetComponentInParent<BriefOfferGesture>();
                    Assert.NotNull(hit,"First offer blocked by "+hits[0].gameObject.name);
                    hit.OnPointerDown(pointer);pointer.position=new Vector2(Screen.width*.42f,Screen.height*.47f);
                    hit.OnDrag(pointer);
                    Assert.NotNull(typeof(LocalGameUI).GetField("dragGhost",flags).GetValue(ui));
                    hit.OnEndDrag(pointer);ui.EndDragPreview();
                    void Queued(PreparationCommand action){}
                    m.AuthorityCommandProposed+=Queued;
                    try
                    {
                        var offer=m.Player.Offers[0];
                        var cell=side==BoardSide.Blue?m.Board.GetCell(0,7):m.Board.GetCell(5,0);
                        Assert.True(m.BuyAndPlace(0,offer.Token,cell));
                        var staged=ui.transform.Find("Pending placement "+offer.UnitId).GetComponent<UnitPresentation>();
                        Assert.AreEqual(UnitFacing.North,staged.Facing);
                        m.SetAuthorityCommandPending(false);
                    }
                    finally{m.AuthorityCommandProposed-=Queued;}
                }
                finally{if(loading!=null)loading.Dismiss();}
            }
        }
    }
    [UnityTest] public IEnumerator DuelRoadUsesIllustratedChaptersWithoutReadingGuestClaims()
    {
        var state=(ProgressionRoadState)typeof(LocalGameUI).GetMethod("CanonicalRoadPresentation",
            BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{60L,350L,new[]{"tsu"}});
        Assert.AreEqual(60,state.Trophies);Assert.AreEqual(350,state.ReachedTrophies);
        Assert.AreEqual(6,state.Worlds.Length);Assert.AreEqual(36,state.Rewards.Length);
        Assert.True(state.Rewards.All(r=>r.Status==RoadRewardStatus.Locked));
        var roster=state.Worlds.SelectMany(w=>w.Characters).ToArray();
        Assert.IsNotEmpty(roster);Assert.True(roster.All(v=>v.Owned==(v.Id=="tsu")));
        var road=ProgressionRoadScreen.Open(state,null,()=>{});
        try
        {
            yield return null;
            var elements=road.GetComponentsInChildren<RectTransform>(true);
            Assert.AreEqual(36,elements.Count(x=>x.name=="Step platform"));
            Assert.AreEqual(36,elements.Count(x=>x.name.StartsWith("Inspect ")));
            Assert.False(elements.Any(x=>x.name.StartsWith("Claim road")||x.name=="Open cases"));
            Assert.True(elements.Any(x=>x.name=="Choose board"));
            Assert.IsTrue(road.RoadScroll.vertical);
        }
        finally{road.Close();}
    }
    [UnityTest] public IEnumerator BothCasesLeaveCompletelyWhileCombatAnchorsStayOpaqueAndStable()
    {
        Assert.AreEqual(1,Group("Shared brief").alpha);
        Assert.AreEqual(1,Group("Bench drop").alpha);
        var mainPoint=Center(Part("Brief drop"));var bankPoint=Center(Part("Bench drop"));
        ui.ToggleBankContents();Assert.IsTrue(Part("Bank contents").gameObject.activeSelf);
        ui.Match.Ready();ui.RenderPage();
        Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        Vector3 currency=Part("Battle resources").position;
        AssertFooterLayout();
        Assert.IsNotNull(Part("Bank contents")); // Retained inside the exiting inline bank.
        Assert.IsFalse(Group("Bench drop").blocksRaycasts);
        Assert.IsFalse(Group("Shared brief").blocksRaycasts);
        Assert.IsFalse(Group("Bench drop").blocksRaycasts);
        var playerPosition=Part("Player round HUD").position;
        var enemyPosition=Part("Enemy round HUD").position;
        float until=Time.realtimeSinceStartup+5f;bool sawMotion=false;
        while(Group("Shared brief").alpha>0 && Time.realtimeSinceStartup<until)
        {
            AssertCombatAnchors(currency,playerPosition,enemyPosition);
            float alpha=Group("Shared brief").alpha;
            sawMotion|=alpha>0&&alpha<1;
            yield return null;
        }
        Assert.IsTrue(sawMotion);
        AssertCasesHidden();AssertNoCaseHits(mainPoint);AssertNoCaseHits(bankPoint);
        // Income, pause, and layout refreshes recreate the page. They must bind
        // the hidden pose before its first frame, with no closed-case flash.
        ui.RenderPage();AssertCasesHidden();AssertCombatAnchors(currency,playerPosition,enemyPosition);
        ui.Match.Pause(true);ui.RenderPage();AssertCasesHidden();
        yield return null;AssertCasesHidden();
        ui.Match.Pause(false);ui.RenderPage();AssertCasesHidden();
    }

    [UnityTest] public IEnumerator MidExitRebuildAndPausePreserveProgressAndNextRoundRestoresInteractions()
    {
        Vector3 preparationCurrency=Part("Battle resources").position;
        Vector3 preparationBank=Part("Bench drop").position;
        Vector3 preparationBrief=Part("Shared brief").position;
        ui.Match.Ready();ui.RenderPage();
        float until=Time.realtimeSinceStartup+5f;
        while(Group("Shared brief").alpha>=1 && Time.realtimeSinceStartup<until)yield return null;
        float partial=Group("Shared brief").alpha;
        Assert.That(partial,Is.GreaterThan(0).And.LessThan(1));
        ui.RenderPage();Assert.AreEqual(partial,Group("Shared brief").alpha,.0001f);
        ui.Match.Pause(true);ui.RenderPage();
        yield return new WaitForSecondsRealtime(.1f);
        Assert.AreEqual(partial,Group("Shared brief").alpha,.0001f);
        Assert.IsFalse(Group("Bench drop").interactable);
        ui.Match.Pause(false);ui.RenderPage();
        yield return WaitForCaseAlpha(0);AssertCasesHidden();
        for(int i=0;i<300&&ui.Match.Phase==MatchPhase.Combat;i++)ui.Match.Advance(1);
        Assert.AreEqual(MatchPhase.RoundResult,ui.Match.Phase);
        ui.RenderPage();AssertCasesHidden();
        ui.Match.NextRound();ui.RenderPage();
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        Assert.AreEqual(0,Group("Shared brief").alpha,"No flash on reconstruction before the return animation.");
        yield return WaitForCaseAlpha(1);
        foreach(string name in new[]{"Shared brief","Bench drop"})
        {
            Assert.IsTrue(Part(name).gameObject.activeInHierarchy);
            Assert.AreEqual(1,Group(name).alpha);Assert.IsTrue(Group(name).blocksRaycasts);
            Assert.IsTrue(Group(name).interactable);
        }
        Assert.IsTrue(ui.BriefReady);
        Assert.AreEqual(preparationCurrency,Part("Battle resources").position);
        Assert.AreEqual(preparationBank,Part("Bench drop").position);
        Assert.AreEqual(preparationBrief,Part("Shared brief").position);
        Assert.IsNotNull(Optional("Bank contents"));
        Assert.AreEqual(3,Part("Bank contents").Cast<Transform>().Count(t=>t.name.StartsWith("bank-")));
        ui.ToggleBankContents();Assert.IsNotNull(Optional("Bank contents"),"Inline slots stay available.");
        Assert.IsTrue(Part("Reroll").GetComponent<Button>().interactable);
    }

    IEnumerator WaitForCaseAlpha(float target)
    {
        float deadline=Time.realtimeSinceStartup+5f;
        while(Group("Shared brief").alpha!=target && Time.realtimeSinceStartup<deadline)yield return null;
        Assert.AreEqual(target,Group("Shared brief").alpha);
    }

    void AssertCombatAnchors(Vector3 currency,Vector3 player,Vector3 enemy)
    {
        Assert.AreEqual(currency,Part("Battle resources").position);
        Assert.AreEqual(player,Part("Player round HUD").position);
        Assert.AreEqual(enemy,Part("Enemy round HUD").position);
        foreach(string name in new[]{"Battle resources","Player round HUD","Enemy round HUD"})
        {
            var root=Part(name);Assert.IsTrue(root.gameObject.activeInHierarchy,name);
            foreach(var group in root.GetComponentsInParent<CanvasGroup>())Assert.AreEqual(1,group.alpha,.001f,name);
        }
        Assert.IsNotEmpty(Part("Player round HUD").GetComponentInChildren<Text>().text);
        Assert.IsNotEmpty(Part("Enemy round HUD").GetComponentInChildren<Text>().text);
        AssertHudMedals(ui.Match.PlayerWins,ui.Match.BotWins);
        Assert.AreEqual(ui.Match.Player.Coins.ToString(),Part("Battle resources").GetComponentInChildren<Text>().text);
    }
    void AssertCasesHidden()
    {
        foreach(string name in new[]{"Shared brief","Bench drop"})
        {
            Assert.IsFalse(Part(name).gameObject.activeSelf,name);
            Assert.AreEqual(0,Group(name).alpha);Assert.IsFalse(Group(name).blocksRaycasts);
        }
    }
    void AssertFooterLayout()
    {
        Canvas.ForceUpdateCanvases();
        Rect safe=Screen.safeArea;
        var camera=(Camera)typeof(LocalGameUI).GetField("sceneryCamera",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        float left=Mathf.Max(safe.xMin,camera.pixelRect.xMin),right=Mathf.Min(safe.xMax,camera.pixelRect.xMax);
        float scale=ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
        Rect hud=Pixels(Part("Player round HUD")),coins=Pixels(Part("Battle resources")),enemy=Pixels(Part("Enemy round HUD"));
        Assert.AreEqual(left+12*scale,hud.xMin,.6f);
        Assert.AreEqual(safe.yMin+12*scale,hud.yMin,.6f);
        Assert.AreEqual(left+12*scale,enemy.xMin,.6f);
        // Compact phones reserve only two units above the enemy identity.
        float headerInset=safe.height/scale<1080f?2f:12f;
        Assert.AreEqual(safe.yMax-headerInset*scale,enemy.yMax,.6f);
        Assert.AreEqual(right-20*scale,coins.xMax,.6f);
        Assert.AreEqual(safe.yMin+12*scale,coins.yMin,.6f);
        Assert.Less(hud.xMax,coins.xMin,"Bottom identity and currency have independent corners.");
    }
    Rect Pixels(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        var a=RectTransformUtility.WorldToScreenPoint(null,corners[0]);
        var b=RectTransformUtility.WorldToScreenPoint(null,corners[2]);
        return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
    }
    [UnityTest] public IEnumerator InlineBankDeploysQuicklyAndPauseAndRebuildKeepItsPartialPose()
    {
        ui.Match.Ready();ui.RenderPage();yield return WaitForCaseAlpha(0);
        for(int i=0;i<300&&ui.Match.Phase==MatchPhase.Combat;i++)ui.Match.Advance(1);
        Assert.AreEqual(MatchPhase.RoundResult,ui.Match.Phase);
        ui.Match.NextRound();ui.RenderPage();
        Assert.AreEqual(0,Group("Bench drop").alpha);
        float started=Time.realtimeSinceStartup;
        while(Group("Bench drop").alpha<=0&&Time.realtimeSinceStartup-started<1)yield return null;
        float partial=Group("Bench drop").alpha;
        Assert.That(partial,Is.GreaterThan(0).And.LessThan(1),"Opening must contain intermediate poses.");
        ui.Match.Pause(true);ui.RenderPage();
        Assert.AreEqual(partial,Group("Bench drop").alpha,.001f);
        yield return new WaitForSecondsRealtime(.08f);
        Assert.AreEqual(partial,Group("Bench drop").alpha,.001f);
        Assert.IsFalse(Group("Bench drop").blocksRaycasts);
        ui.Match.Pause(false);ui.RenderPage();
        float resumed=Time.realtimeSinceStartup;
        yield return WaitForCaseAlpha(1);
        Assert.Less(Time.realtimeSinceStartup-resumed,.45f,"Fast deployment should settle without a long input lock.");
        Assert.AreEqual(3,Part("Bank contents").Cast<Transform>().Count(t=>t.name.StartsWith("bank-")));
        Assert.IsTrue(Group("Bench drop").blocksRaycasts);
    }
    [UnityTest] public IEnumerator HudShowsExactlyEarnedMedalsThroughPreparationCombatAndFinalTrophy()
    {
        // A local online simulation has no verified server receipt and grants no
        // persistent rewards. Every medal still comes from a real completed round.
        ui.Match.Menu();
        Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},261126));
        ui.RenderPage();yield return WaitForCaseAlpha(1);
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);AssertHudMedals(0,0);
        int rivalWins=0;
        for(int count=0;count<ui.Match.WinsToWin;count++)
        {
            if(count==1&&ui.Match.WinsToWin>1)
            {
                yield return FinishMedalRound(ui.Match.RivalSide,count,rivalWins,false);
                rivalWins++;
                yield return ReturnToPreparation(count,rivalWins);
            }
            bool final=count+1==ui.Match.WinsToWin;
            yield return FinishMedalRound(ui.Match.LocalSide,count,rivalWins,final);
            if(!final)yield return ReturnToPreparation(count+1,rivalWins);
        }
        Assert.AreEqual(MatchPhase.MatchResult,ui.Match.Phase);AssertCasesHidden();
        var trophy=Part("Player round HUD").GetComponentsInChildren<RoundMedalGraphic>(true).Last();
        Assert.IsTrue(trophy.WonMatch);Assert.AreEqual(ui.Match.Round,trophy.RoundNumber);
        // Winning rounds are 1, 3, 4 with the shipped target, not medal slots 1, 2, 3.
        if(ui.Match.WinsToWin>1)Assert.AreEqual(3,ui.Match.WonRoundAt(ui.Match.LocalSide,1).RoundNumber);
        int finalRound=ui.Match.Round;
        ui.Match.Advance(10);ui.RenderPage();yield return null;
        Assert.AreEqual(MatchPhase.MatchResult,ui.Match.Phase);Assert.AreEqual(finalRound,ui.Match.Round);
        AssertCasesHidden();AssertHudMedals(ui.Match.WinsToWin,rivalWins);
    }
    IEnumerator FinishMedalRound(BoardSide winner,int localWins,int rivalWins,bool final)
    {
        var match=ui.Match;
        Assert.AreEqual(MatchPhase.Preparation,match.Phase);AssertHudMedals(localWins,rivalWins);
        Assert.AreEqual(localWins,match.PlayerWins);Assert.AreEqual(rivalWins,match.BotWins);
        match.Ready();match.SetOpponentReady(true);
        Assert.IsTrue(match.RevealOpponent(new PreparationCommand[0],match.Round));
        Assert.IsTrue(match.StartOnlineCombat(match.Round));
        ui.RenderPage();yield return null;
        Assert.AreEqual(MatchPhase.Combat,match.Phase);AssertHudMedals(localWins,rivalWins);
        yield return WaitForCaseAlpha(0);AssertCasesHidden();
        for(int tick=0;tick<150&&match.Phase==MatchPhase.Combat;tick++)
        {
            foreach(var actor in match.Actors.Values.Concat(match.Simulation.CombatOnlyUnits)
                .Where(actor=>actor!=null&&actor.RoundSide!=winner&&actor.IsAlive).Distinct().ToArray())
                actor.ApplyDamage(actor.CurrentHealth+999);
            match.Advance(.1f);
            yield return null;
        }
        Assert.AreEqual(winner,match.LastRoundWinner);
        Assert.AreEqual(final?MatchPhase.MatchResult:MatchPhase.RoundResult,match.Phase);
        ui.RenderPage();yield return null;
        AssertCasesHidden();AssertHudMedals(localWins,rivalWins);
        float contact=match.RoundStampStartTime+match.Config.RoundUI.StampDuration*LocalGameUI.RoundStampContactProgress;
        match.Advance(contact-.01f);ui.RenderPage();yield return null;
        AssertHudMedals(localWins,rivalWins);
        match.Advance(.02f);ui.RenderPage();yield return null;
        int expectedLocal=localWins+(winner==match.LocalSide?1:0),expectedRival=rivalWins+(winner==match.RivalSide?1:0);
        Assert.AreEqual(expectedLocal,match.PlayerWins);Assert.AreEqual(expectedRival,match.BotWins);
        AssertHudMedals(expectedLocal,expectedRival);
    }
    IEnumerator ReturnToPreparation(int localWins,int rivalWins)
    {
        Assert.IsTrue(ui.Match.NextOnlineRound(ui.Match.Round));ui.RenderPage();
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);AssertHudMedals(localWins,rivalWins);
        yield return WaitForCaseAlpha(1);
        Assert.IsTrue(Group("Shared brief").blocksRaycasts);Assert.IsTrue(Group("Bench drop").blocksRaycasts);
        AssertHudMedals(localWins,rivalWins);
    }
    void AssertHudMedals(int localWins,int rivalWins)
    {
        Canvas.ForceUpdateCanvases();
        foreach(bool local in new[]{true,false})
        {
            var hud=Part(local?"Player round HUD":"Enemy round HUD");
            Assert.IsTrue(hud.gameObject.activeInHierarchy);
            Assert.IsEmpty(hud.GetComponentsInChildren<RoundFlagIcon>(true));
            var medals=hud.GetComponentsInChildren<RoundMedalGraphic>(true);
            int expectedWins=local?localWins:rivalWins;
            var side=local?ui.Match.LocalSide:ui.Match.RivalSide;
            Assert.AreEqual(ui.Match.WinsToWin,medals.Length);
            Assert.AreEqual(ui.Match.WinsToWin,hud.GetComponentsInChildren<RoundMedalGraphic>().Length,"Empty impressions remain visible.");
            Assert.AreEqual(expectedWins,medals.Count(medal=>medal.Won));
            for(int i=0;i<medals.Length;i++)
            {
                var medal=medals[i];var won=i<expectedWins?ui.Match.WonRoundAt(side,i):null;
                if(i<expectedWins){Assert.IsNotNull(won);Assert.AreEqual(side,won.Winner);}
                Assert.IsTrue(medal.gameObject.activeInHierarchy);
                Assert.AreEqual(i<expectedWins,medal.Won);
                Assert.AreEqual(won?.RoundNumber??0,medal.RoundNumber);
                Assert.AreEqual(won?.WonMatch??false,medal.WonMatch);
                var number=medal.transform.Find("Round number").GetComponent<Text>();
                bool numbered=medal.Won&&!medal.WonMatch;
                Assert.AreEqual(numbered,number.gameObject.activeSelf);
                Assert.AreEqual(numbered?medal.RoundNumber.ToString():"",number.text,"The final trophy has no number or victory caption.");
            }
        }
    }
    void AssertNoCaseHits(Vector2 point)
    {
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
        Assert.IsFalse(hits.Any(h=>h.gameObject.transform.IsChildOf(Part("Shared brief"))||h.gameObject.transform.IsChildOf(Part("Bench drop"))));
    }
    RectTransform Optional(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true).LastOrDefault(t=>t.name==name&&t.gameObject.activeInHierarchy);
    RectTransform Part(string name)
    {
        // Find inactive case roots too, after their exit completes.
        var part=ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true).LastOrDefault(t=>t.name==name&&t.transform.root==ui.CanvasRoot.transform.root);
        Assert.IsNotNull(part,name);return part;
    }
    CanvasGroup Group(string name)=>Part(name).GetComponent<CanvasGroup>();
    Vector2 Center(RectTransform rect)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
}
