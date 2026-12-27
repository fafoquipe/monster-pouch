using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class OnlinePerspectivePlayTests
{
    LocalGameUI ui;
    EronyaMapTestAccount account;
    [UnitySetUp] public IEnumerator Setup()
    {
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.Match.Menu();}account?.Dispose();account=null;yield return null;
    }
    void Start(BoardSide side)
    {
        ui.CloseModal();ui.Match.Menu();
        Assert.IsTrue(ui.Match.StartOnlineMatch(side,"popow",new[]{"tsu"},"bugaloo",new[]{"aky"},921,
            CardTableTheme.MapId(CardTableTheme.Current),CardTableTheme.MapId(CardTableTheme.Current)));
    }
    void Combat()
    {
        ui.Match.SetReady(true);ui.Match.SetOpponentReady(true);
        Assert.IsTrue(ui.Match.RevealOpponent(new PreparationCommand[0],ui.Match.Round));
        Assert.IsTrue(ui.Match.StartOnlineCombat(ui.Match.Round));
    }
    Button Button(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name==name);
    void Touch(Button button)
    {
        Canvas.ForceUpdateCanvases();
        var rect=(RectTransform)button.transform;
        var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))};
        Assert.That(pointer.position.x,Is.InRange(0,Screen.width));Assert.That(pointer.position.y,Is.InRange(0,Screen.height));
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
        Assert.IsNotEmpty(hits,"The button must be reachable by a real screen touch.");
        Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),"Another layer covers "+button.name+
            "; hits="+string.Join(",",hits.Select(h=>h.gameObject.name))+"; button="+pointer.position);
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.pointerClickHandler);
    }
    void AssertVitals()
    {
        Canvas.ForceUpdateCanvases();
        foreach(var actor in ui.Match.Actors.Values)
        {
            var bar=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Single(b=>b.name=="health-"+actor.UnitId);
            var mesh=bar.canvasRenderer.GetMesh();
            try
            {
                var colors=mesh.colors;
                if(actor.Side==ui.Match.LocalSide)
                    Assert.IsTrue(colors.Any(c=>c.g>.6f&&c.r<.4f&&c.b>.8f),"Own unit must have a cyan bar: "+actor.UnitId);
                else
                    Assert.IsTrue(colors.Any(c=>c.r>.8f&&c.g<.4f&&c.b<.4f),"Enemy must have a distinguishable muted red bar: "+actor.UnitId);
            }
            finally{Object.Destroy(mesh);}
        }
    }
    [UnityTest] public IEnumerator BothPerspectivesShowOwnDamageAndCyanAllies()
    {
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            Start(side);yield return null;yield return null;AssertVitals();
            Combat();yield return null;yield return null;AssertVitals();
            var expected=new List<string>();int incoming=0;
            System.Action<BattleUnit,BattleUnit,int> record=(source,target,amount)=>
            {
                if(amount<=0)return;
                if(source.Side==side&&target.Side!=side)expected.Add(amount.ToString());
                else if(source.Side!=side&&target.Side==side)incoming++;
            };
            ui.Match.Impacted+=record;
            try
            {
                // Both attacks resolve on the actual simulation; no mocked hit values.
                for(int tick=0;tick<600&&(expected.Count==0||incoming==0);tick++)ui.Match.Advance(.05f);
                Assert.Greater(expected.Count,0);Assert.Greater(incoming,0);
                string beforeDamage=DamageState();
                // Real simulation impacts above; advance the presentation buffer explicitly.
                // A coroutine can resume before LateUpdate has consumed its final frame.
                typeof(CombatDamageNumbers).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(ui.GetComponent<CombatDamageNumbers>(),new object[]{.18f});
                var labels=ui.CanvasRoot.GetComponentsInChildren<Text>().Where(t=>t.name.StartsWith("damage-number-")).Select(t=>t.text).ToArray();
                Assert.AreEqual(expected.Sum(x=>long.Parse(x)),labels.Sum(x=>long.Parse(x)),"Only damage dealt by the local player's team is displayed: "+side+"; before="+beforeDamage+"; after="+DamageState());
                Assert.That(labels.Length,Is.InRange(1,expected.Count),"Multiple impacts may share one target's label.");
                Assert.AreEqual(labels.Length,ui.GetComponent<CombatDamageNumbers>().ActiveNumberCount);
                var sizing=ui.GetComponent<CombatDamageNumbers>().Settings;
                foreach(var label in ui.CanvasRoot.GetComponentsInChildren<Text>().Where(t=>t.name.StartsWith("damage-number-")))
                    Assert.That(label.fontSize*label.rectTransform.localScale.x,Is.InRange(sizing.MinimumSize-.001f,sizing.MaximumSize+.001f));
            }
            finally{ui.Match.Impacted-=record;}
        }
    }
    [UnityTest] public IEnumerator AuthoritativeDraftConfirmationAndCombatKeepBothSeatFacings()
    {
        var m=ui.Match;
        const string session="0123456789abcdef0123456789abcdef";
        Bo5Loadout Team(string id)=>new Bo5Loadout{Monster=id,Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted};
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            ui.CloseModal();m.Menu();
            using(var replay=new Bo5MatchReplay(m.Config,417,Team("bugaloo"),Team("popow"),session,
                EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","opaque-epoch"))
            {
                Bo5PreparationView Draft()
                {
                    var next=replay.CreatePreparationView(new Bo5RoundInput{InputId="fixture",Round=1,PreparationTicks=0});
                    (side==BoardSide.Blue?next.Blue:next.Red).AddCombatCoins(100);
                    return next;
                }
                Assert.IsTrue(m.InstallAuthorityPreparation(Draft(),0,0,417,side,session,"classic","classic"));
                m.SetAuthorityAvailability(false,true,0);
                var hero=m.Player.Monster;
                var actor=m.Actors[hero];
                var view=actor.GetComponent<UnitPresentation>();
                Assert.AreEqual(UnitFacing.North,view.Facing,"Initial local seat: "+side);
                void Queued(PreparationCommand command){}
                m.AuthorityCommandProposed+=Queued;
                try
                {
                    var target=m.Board.GetCell(0,side==BoardSide.Blue?8:1);
                    Assert.IsTrue(m.Place(hero,target));
                    var pending=ui.transform.Find("Pending placement "+hero.Definition.Id);
                    Assert.NotNull(pending,"A move must show the pending figure before its confirmation.");
                    Assert.AreEqual(UnitFacing.North,pending.GetComponent<UnitPresentation>().Facing);
                    Assert.AreEqual(UnitFacing.North,view.Facing,"Confirmed body while awaiting server reply.");
                    // Server confirmations must be independent snapshots, never aliases of the live seat.
                    var draft=Draft();
                    var seat=side==BoardSide.Blue?draft.Blue:draft.Red;
                    Assert.IsTrue(seat.TrySetLocation(hero.Definition.Id,UnitLocation.Field,target.Coordinates,out var reason),reason);
                    Assert.IsTrue(m.RefreshAuthorityDraft(draft,side,session,417));m.SetAuthorityCommandPending(false);
                    Assert.AreSame(actor,m.Actors[hero]);Assert.AreEqual(target.Coordinates,actor.CurrentCell.Coordinates);
                    Assert.AreEqual(UnitFacing.North,view.Facing,"Confirmed move: "+side);

                    int upgrade=Enumerable.Range(0,3).First(i=>m.Player.CanUpgradeMonster(i));
                    Assert.IsTrue(m.UpgradeMonster(upgrade));
                    Assert.AreEqual(UnitFacing.North,view.Facing,"Awaiting upgrade confirmation.");
                    Assert.IsTrue(seat.TryUpgradeMonster(upgrade,out reason),reason);
                    Assert.IsTrue(m.RefreshAuthorityDraft(draft,side,session,417));m.SetAuthorityCommandPending(false);
                    Assert.AreSame(actor,m.Actors[hero]);
                    yield return null; // Use the actual presentation frame in the PlayMode assembly.
                    Assert.AreEqual(UnitFacing.North,view.Facing,"Confirmed upgrade and reset generation: "+side);

                    m.SetAuthorityJournalSealed(true);
                    Assert.AreEqual(UnitFacing.North,view.Facing,"Ready confirmation: "+side);
                    // The final canonical projection/recovery may replace actors instead of refreshing them.
                    Assert.IsTrue(m.InstallAuthorityPreparation(draft,0,0,417,side,session,"classic","classic"));
                    Assert.AreEqual(UnitFacing.North,m.Actors[m.Player.Monster].GetComponent<UnitPresentation>().Facing);
                    Assert.IsTrue(m.StartAuthorityCombat(1));
                    foreach(var combatActor in m.Actors.Values)
                        Assert.AreEqual(combatActor.Side==side?UnitFacing.North:UnitFacing.South,
                            combatActor.GetComponent<UnitPresentation>().Facing,
                            "Combat initial pose before any real attack or movement: "+side+" / "+combatActor.UnitId);
                }
                finally{m.AuthorityCommandProposed-=Queued;}
                // Combat clocks are not advanced: subsequent attacks/movement own their legitimate directions.
                yield return null;
            }
        }
    }


    IEnumerator AssertOnlinePauseUnavailable()
    {
        float deadline=Time.realtimeSinceStartup+30f;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>(true).Any(b=>b.name=="Battle pause"),
            "Online preparation, combat and results must not create a pause button.");
        var modal=typeof(LocalGameUI).GetField("activeModal",BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.IsNull(modal.GetValue(ui));
        typeof(LocalGameUI).GetMethod("ShowPause",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null);
        Assert.IsNull(modal.GetValue(ui),"ShowPause must reject indirect online calls.");
        var keyboard=InputSystem.AddDevice<Keyboard>();
        try
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;
            Assert.IsNull(modal.GetValue(ui),"Escape must not open online pause options.");
            Assert.IsFalse(ui.Match.Paused);Assert.AreEqual(1,Time.timeScale);
        }
        finally { InputSystem.RemoveDevice(keyboard); }
    }
    string DamageState()
    {
        var numbers=ui.GetComponent<CombatDamageNumbers>();
        var pending=(System.Collections.IList)typeof(CombatDamageNumbers).GetField("active",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(numbers);
        string bursts=string.Join(";",pending.Cast<object>().Select(hit=>{
            var type=hit.GetType();
            var burst=(DamageNumberBurst)type.GetField("Burst").GetValue(hit);
            var target=(BattleUnit)type.GetField("Target").GetValue(hit);
            return $"amount={burst.Amount},age={burst.Age},visible={burst.Visible},expired={burst.Expired},targetActive={target?.isActiveAndEnabled},underground={target?.IsUnderground}";
        }));
        return $"phase={ui.Match.Phase},paused={ui.Match.Paused},enabled={numbers.isActiveAndEnabled},delta={Time.deltaTime},pending={pending.Count},bursts=[{bursts}]";
    }
    [UnityTest] public IEnumerator OnlineNeverOffersPauseDuringPreparationCombatOrResults()
    {
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            Start(side);yield return null;yield return null;
            Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
            yield return AssertOnlinePauseUnavailable();
            Combat();yield return null;yield return null;
            Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
            yield return AssertOnlinePauseUnavailable();
            float remaining=ui.Match.Remaining;ui.Match.Advance(.2f);
            Assert.Less(ui.Match.Remaining,remaining,"Online simulation must keep advancing.");
            foreach(var actor in ui.Match.Actors.Values.Where(a=>a.Side==ui.Match.RivalSide))actor.ApplyDamage(actor.CurrentHealth);
            ui.Match.Advance(.2f);yield return null;
            Assert.AreEqual(MatchPhase.RoundResult,ui.Match.Phase);
            yield return AssertOnlinePauseUnavailable();
        }
    }
    [UnityTest] public IEnumerator BotMatchStillPausesAndResumes()
    {
        Assert.IsTrue(ui.Match.StartMatch("popow",new[]{"tsu"},922));
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        // Scene entry and its canvas rebuild finish on rendered frames. Wait for
        // the real raycast, keeping the same acceptance as the subsequent touch.
        deadline=Time.realtimeSinceStartup+5;
        bool clickable=false;
        while(!clickable&&Time.realtimeSinceStartup<deadline)
        {
            yield return null;Canvas.ForceUpdateCanvases();
            var pause=Button("Battle pause");var rect=(RectTransform)pause.transform;
            var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            clickable=hits.Count>0&&hits[0].gameObject.GetComponentInParent<Button>()==pause;
        }
        Touch(Button("Battle pause"));Assert.IsTrue(ui.Match.Paused);Assert.AreEqual(0,Time.timeScale);
        float remaining=ui.Match.Remaining;ui.Match.Advance(2);Assert.AreEqual(remaining,ui.Match.Remaining);
        yield return null;Touch(Button("CONTINUAR"));Assert.IsFalse(ui.Match.Paused);Assert.AreEqual(1,Time.timeScale);
    }
}
