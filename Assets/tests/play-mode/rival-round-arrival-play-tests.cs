using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class RivalRoundArrivalPlayTests
{
    LocalGameUI ui;
    EronyaMapTestAccount account;
    static readonly MethodInfo advance=typeof(UnitPresentation).GetMethod("AdvanceArrivalLanding",BindingFlags.Instance|BindingFlags.NonPublic);
    [UnitySetUp] public IEnumerator Load()
    {
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.Match.Pause(false);ui.Match.Menu();ui.RenderPage();ui.Match.enabled=true;}
        account?.Dispose();account=null;yield return null;
    }
    [UnityTest] public IEnumerator BotUsesOneOrderedArrivalWithoutRepeatingTheLocalTeam()=>Run(false,BoardSide.Blue);
    [UnityTest] public IEnumerator OnlineBlueUsesOneOrderedArrivalWithoutClockChanges()=>Run(true,BoardSide.Blue);
    [UnityTest] public IEnumerator OnlineRedUsesOneOrderedArrivalWithoutClockChanges()=>Run(true,BoardSide.Red);
    IEnumerator Run(bool online,BoardSide side)
    {
        var match=ui.Match;match.Menu();
        Assert.IsTrue(online?match.StartOnlineMatch(side,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},741):
            match.StartMatch("bugaloo",new[]{"atori"},741));
        ui.RenderPage();
        // Wait for preparation placement landings, so none can be mistaken for a combat replay.
        foreach(var actor in match.Actors.Values)actor.GetComponent<UnitPresentation>()?.CancelArrivalLanding();
        if(online)
        {
            match.SetReady(true);match.SetOpponentReady(true);
            Assert.IsTrue(match.RevealOpponent(System.Array.Empty<PreparationCommand>(),match.Round));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));
        }
        else match.Ready();
        ui.EnsureRoundArrivalsScheduled();Assert.AreEqual(MatchPhase.Combat,match.Phase);
        string digest=online?match.OnlineDigest():null;float remaining=match.Remaining,elapsed=match.Simulation.Elapsed;
        var rivals=match.Actors.Values.Where(a=>a.Side==match.RivalSide&&!a.IsCombatSummon)
            .OrderBy(a=>side==BoardSide.Blue?a.CurrentCell.Y:-a.CurrentCell.Y)
            .ThenBy(a=>side==BoardSide.Blue?a.CurrentCell.X:-a.CurrentCell.X).ToArray();
        Assert.IsNotEmpty(rivals);Assert.IsTrue(ui.AreRoundArrivalsInProgress);
        foreach(var ally in match.Actors.Values.Where(a=>a.Side==match.LocalSide))
            Assert.IsFalse(ally.GetComponent<UnitPresentation>().IsArrivalInProgress,"Combat cannot repeat allied placement arrivals.");
        for(int i=0;i<rivals.Length;i++)
        {
            var view=rivals[i].GetComponent<UnitPresentation>();Assert.IsTrue(view.IsArrivalInProgress);
            float delay=(float)typeof(UnitPresentation).GetField("arrivalDelay",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view);
            Assert.That(delay,Is.EqualTo(i*.05f).Within(.00001f));
            Assert.AreEqual(i>0,view.IsWaitingForArrival);
            if(i>0)Assert.IsTrue(view.Renderer.forceRenderingOff);
        }
        var first=rivals[0].GetComponent<UnitPresentation>();advance.Invoke(first,new object[]{.1f});
        float age=(float)typeof(UnitPresentation).GetField("arrivalElapsed",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(first);
        ui.RenderPage();match.Reject("QA repaint");ui.EnsureRoundArrivalsScheduled();
        Assert.AreEqual(age,typeof(UnitPresentation).GetField("arrivalElapsed",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(first));
        if(!online)
        {
            match.Pause(true);foreach(var actor in rivals)advance.Invoke(actor.GetComponent<UnitPresentation>(),new object[]{10f});
            Assert.IsTrue(ui.AreRoundArrivalsInProgress);match.Pause(false);
        } // Online deliberately cannot pause the other player's match.
        foreach(var actor in match.Actors.Values)advance.Invoke(actor.GetComponent<UnitPresentation>(),new object[]{5f});
        Assert.IsFalse(ui.AreRoundArrivalsInProgress);ui.EnsureRoundArrivalsScheduled();Assert.IsFalse(ui.AreRoundArrivalsInProgress);
        Assert.AreEqual(remaining,match.Remaining);Assert.AreEqual(elapsed,match.Simulation.Elapsed);
        if(online)Assert.AreEqual(digest,match.OnlineDigest());
        yield return null;
    }
}
