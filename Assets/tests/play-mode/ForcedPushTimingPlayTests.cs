using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class ForcedPushTimingPlayTests
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    InteractionCaptureGameView capture;
    EronyaMapTestAccount account;
    LocalGameUI ui;
    [UnitySetUp] public IEnumerator Setup()
    {
        capture=new InteractionCaptureGameView();yield return capture.Open();account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        Assert.IsTrue(ui.Match.StartMatch("cael",new[]{"atong","flo"}));ui.Match.Ready();
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        foreach(var actor in ui.Match.Actors.Values)typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
        ui.Match.Pause(true);yield return null;yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.Match.Pause(false);ui.Match.Menu();}
        account?.Dispose();capture.RestoreSelection();yield return capture.WaitForRestoration();
    }
    object Call(string method,params object[] values)
    {
        var info=typeof(CombatSimulation).GetMethod(method,Private);Assert.NotNull(info,method);
        var ps=info.GetParameters();var args=new object[ps.Length];
        for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:ps[i].DefaultValue;
        return info.Invoke(ui.Match.Simulation,args);
    }
    object Clock(BattleUnit unit)=>Call("Clock",unit);
    [UnityTest] public IEnumerator RealMatchPushMovesObliquelyForAuthoredTimeAndFreezesWithCore()
    {
        var all=ui.Match.Actors.Values.ToArray();var board=ui.Match.Board;
        foreach(var unit in all)board.ReleaseUnit(unit);
        for(int i=0;i<all.Length;i++)Assert.IsTrue(board.TryOccupyCell(all[i],i%6,9-i/6));
        var target=ui.Match.Actors[ui.Match.Player.Monster];var source=all.First(a=>a.Side!=target.Side);
        Assert.IsTrue(board.TryRepositionUnit(source,board.GetCell(4,6)));
        Assert.IsTrue(board.TryRepositionUnit(target,board.GetCell(2,5)));
        foreach(var unit in all)unit.GetComponent<UnitPresentation>().SnapToCell();
        yield return null;yield return null;
        var view=target.GetComponent<UnitPresentation>();
        var from=target.CurrentCell;var start=ui.Match.Mapper.GetWorldPosition(from);
        CombatDisplacementSnapshot snapshot=default;int events=0;
        ui.Match.Simulation.Displaced+=value=>{if(value.Unit==target){snapshot=value;events++;}};
        Call("ApplyRulePayload",Clock(source),Clock(target),new EffectPayload{Effect=RuleEffectId.Push,Amount=1,DurationSeconds=.6f},"native-push-fixture");
        Assert.AreEqual(1,events);Assert.AreEqual(CombatDisplacementKind.ForcedPush,snapshot.Kind);
        Assert.AreEqual(6,snapshot.EndTick-snapshot.StartTick);Assert.IsFalse(snapshot.IsAuthoritativeInstant);
        Assert.AreNotEqual(from.X,snapshot.To.X);Assert.AreNotEqual(from.Y,snapshot.To.Y);
        Assert.IsTrue(target.IsBeingPushed);Assert.IsFalse(target.IsFlying);Assert.IsTrue(view.IsPresentingDisplacement);
        var end=ui.Match.Mapper.GetWorldPosition(snapshot.To);
        yield return Capture("push-0");
        ui.Match.Simulation.Step(.15f);yield return null;yield return null;
        Assert.IsTrue(view.TryGetPresentationAnchors(out var anchors));
        Assert.That(Vector3.Distance(Vector3.Lerp(start,end,.25f),anchors.GroundWorldPosition),Is.LessThan(.02f));
        yield return Capture("push-25");
        var frozen=anchors.GroundWorldPosition;
        yield return new WaitForSecondsRealtime(.2f);
        Assert.IsTrue(view.TryGetPresentationAnchors(out anchors));
        Assert.That(Vector3.Distance(frozen,anchors.GroundWorldPosition),Is.LessThan(.001f));
        // A rooted recipient must finish the externally imposed displacement.
        Call("ApplyRulePayload",Clock(source),Clock(target),new EffectPayload{Effect=RuleEffectId.RootVines,DurationSeconds=2},"native-push-root");
        ui.Match.Simulation.Step(.15f);yield return null;yield return null;
        Assert.IsTrue(view.IsPresentingDisplacement);Assert.IsTrue(target.IsRooted);
        Assert.IsTrue(view.TryGetPresentationAnchors(out anchors));
        Assert.That(Vector3.Distance(Vector3.Lerp(start,end,.5f),anchors.GroundWorldPosition),Is.LessThan(.02f));
        yield return Capture("push-50");
        ui.Match.Simulation.Step(.15f);yield return null;yield return null;yield return Capture("push-75");
        ui.Match.Simulation.Step(.15f);yield return null;yield return null;
        Assert.IsFalse(target.IsBeingPushed);Assert.IsFalse(view.IsPresentingDisplacement);
        Assert.IsTrue(view.TryGetPresentationAnchors(out anchors));
        Assert.That(Vector3.Distance(end,anchors.GroundWorldPosition),Is.LessThan(.001f));
        Assert.AreEqual(1,events);yield return Capture("push-100");
    }
    [UnityTest] public IEnumerator RealMatchPullAttractsObliquelyOnItsOwnAuthoredClock()
    {
        var all=ui.Match.Actors.Values.ToArray();var board=ui.Match.Board;
        foreach(var unit in all)board.ReleaseUnit(unit);
        for(int i=0;i<all.Length;i++)Assert.IsTrue(board.TryOccupyCell(all[i],i%6,9-i/6));
        var target=ui.Match.Actors[ui.Match.Player.Monster];var source=all.First(a=>a.Side!=target.Side);
        Assert.IsTrue(board.TryRepositionUnit(source,board.GetCell(4,6)));
        Assert.IsTrue(board.TryRepositionUnit(target,board.GetCell(2,5)));
        foreach(var unit in all)unit.GetComponent<UnitPresentation>().SnapToCell();
        yield return null;yield return null;
        var start=ui.Match.Mapper.GetWorldPosition(target.CurrentCell);
        var obstacle=board.GetCell(3,5);
        obstacle.GetType().GetMethod("TrySetBlocked",Private).Invoke(obstacle,new object[]{true});
        var destination=(MonsterPouch.Gameplay.Board.BoardCell)Call("ResolvePullDestination",target.CurrentCell,source.CurrentCell);
        Assert.AreSame(board.GetCell(3,6),destination,"Pull crosses the intervening blocked tile.");
        var end=ui.Match.Mapper.GetWorldPosition(destination);var view=target.GetComponent<UnitPresentation>();
        Assert.IsTrue((bool)Call("StartHookPullWithTiming",Clock(source),Clock(target),destination,.8f,0f));
        Assert.IsTrue(target.IsBeingPulled);Assert.IsFalse(target.IsFlying);Assert.IsTrue(view.IsBeingPulled);
        Assert.That(target.PullDuration,Is.EqualTo(.8f).Within(.001f));yield return Capture("pull-0");
        ui.Match.Simulation.Step(.2f);yield return null;yield return null;
        Assert.That(Vector3.Distance(Vector3.Lerp(start,end,.25f),view.transform.position),Is.LessThan(.02f));
        yield return Capture("pull-25");var frozen=view.transform.position;
        yield return new WaitForSecondsRealtime(.2f);Assert.That(Vector3.Distance(frozen,view.transform.position),Is.LessThan(.001f));
        ui.Match.Simulation.Step(.2f);yield return null;yield return null;yield return Capture("pull-50");
        ui.Match.Simulation.Step(.2f);yield return null;yield return null;yield return Capture("pull-75");
        ui.Match.Simulation.Step(.2f);yield return null;yield return null;
        Assert.IsFalse(target.IsBeingPulled);Assert.IsFalse(view.IsBeingPulled);
        Assert.That(Vector3.Distance(end,view.transform.position),Is.LessThan(.001f));yield return Capture("pull-100");
        Assert.IsTrue(board.TryRepositionUnit(target,board.GetCell(2,5)));view.SnapToCell();
        Assert.IsTrue((bool)Call("StartHookPullWithTiming",Clock(source),Clock(target),destination,0f,0f));
        Assert.IsFalse(target.IsBeingPulled);Assert.IsFalse(view.IsMoving);
        Assert.That(Vector3.Distance(end,view.transform.position),Is.LessThan(.001f),"Zero-duration pull must also arrive instantly in the real view.");
    }

    [UnityTest] public IEnumerator SummonSizeUsesEachOwnerAndLeavesHealthAndOccupiedTilesUnchanged()
    {
        var owners=ui.Match.Actors.Where(p=>!p.Value.IsCombatSummon)
            .GroupBy(p=>p.Key.Definition.Id).Select(g=>g.First()).Take(2).ToArray();
        Assert.AreEqual(2,owners.Length);
        // The combat config intentionally strips authoring assets; visuals retain the source catalog.
        var catalog=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        var definitions=owners.Select(p=>catalog.Characters.Single(c=>c.Id==p.Key.Definition.Id)).ToArray();
        var saved=definitions.Select(c=>c.Animations.SummonSizePercent).ToArray();
        var cells=ui.Match.Board.GetAllCells().Where(c=>!c.IsBlocked&&c.OccupiedBy==null&&c.ReservedBy==null).Take(2).ToArray();
        var views=new UnitPresentation[2];
        try
        {
            for(int i=0;i<2;i++)
            {
                definitions[i].Animations.SummonSizePercent=i==0?70:140;
                string bodyBefore=JsonUtility.ToJson(owners[i].Value.BaseStats);
                Vector3 ownerSize=owners[i].Value.GetComponent<UnitPresentation>().VisualRoot.localScale;
                // Use the production summon event, owner lookup and LocalGameUI.CreateVisual path.
                var clock=Call("SpawnBrolTree",Clock(owners[i].Value),cells[i],40,false);
                Assert.NotNull(clock);
                var summoned=(BattleUnit)clock.GetType().GetField("Unit").GetValue(clock);
                views[i]=summoned.GetComponent<UnitPresentation>();Assert.NotNull(views[i]);
                Assert.AreEqual(definitions[i].Id,ui.Match.Simulation.SummonerCharacterId(summoned));
                Assert.AreSame(cells[i],summoned.CurrentCell);Assert.AreSame(summoned,cells[i].OccupiedBy);
                Assert.AreEqual(40,summoned.CurrentHealth);Assert.AreEqual(Vector3.one,summoned.transform.localScale);
                Assert.AreEqual(bodyBefore,JsonUtility.ToJson(owners[i].Value.BaseStats));
                Assert.AreEqual(ownerSize,owners[i].Value.GetComponent<UnitPresentation>().VisualRoot.localScale);
            }
            float small=(float)typeof(UnitPresentation).GetField("baseScale",Private).GetValue(views[0]);
            float large=(float)typeof(UnitPresentation).GetField("baseScale",Private).GetValue(views[1]);
            Assert.That(large/small,Is.EqualTo(2).Within(.0001f));
            var a=views[0].transform.Find("ground-shadow");var b=views[1].transform.Find("ground-shadow");
            Assert.GreaterOrEqual(b.localScale.x,a.localScale.x);
            Assert.LessOrEqual(b.GetComponent<SpriteRenderer>().bounds.size.x,Mathf.Abs(ui.Match.Mapper.CellSize.x)*.9f+.001f,
                "Contact shadows keep the existing one-cell safety limit even when the body grows.");
            for(int i=0;i<2;i++)
            {
                var cell=ui.Match.Board.GetAllCells().First(c=>!c.IsBlocked&&c.OccupiedBy==null&&c.ReservedBy==null);
                Call("Spawn",Clock(owners[i].Value),cell,"flower");
                var flower=(BattleUnit)cell.OccupiedBy;Assert.NotNull(flower);
                views[i]=flower.GetComponent<UnitPresentation>();
                Assert.NotNull(views[i].Renderer.sprite,"The effect handler supplies the actual potted flower.");
                Assert.AreEqual(25,flower.CurrentHealth);
            }
            small=(float)typeof(UnitPresentation).GetField("baseScale",Private).GetValue(views[0]);
            large=(float)typeof(UnitPresentation).GetField("baseScale",Private).GetValue(views[1]);
            Assert.That(large/small,Is.EqualTo(2).Within(.0001f),"Flower artwork replacement must preserve the owner's size.");
            yield return Capture("summon-70-140");
        }
        finally {for(int i=0;i<definitions.Length;i++)definitions[i].Animations.SummonSizePercent=saved[i];}
    }

    static IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        const string dir="Logs/local-validation/forced-push-20261118";Directory.CreateDirectory(dir);
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG());}
        finally{Object.Destroy(texture);}
    }
}
