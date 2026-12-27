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
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class PropagationHandPlayTests
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    InteractionCaptureGameView capture;
    EronyaMapTestAccount account;
    LocalGameUI ui;
    CombatStatusEffects fx;
    [UnitySetUp] public IEnumerator Setup()
    {
        capture=new InteractionCaptureGameView();yield return capture.Open();
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        Assert.IsTrue(ui.Match.StartMatch("cael",new[]{"atong","flo"}));ui.Match.Ready();
        float limit=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<limit)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        foreach(var actor in ui.Match.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
        ui.Match.Pause(true);fx=ui.GetComponent<CombatStatusEffects>();Assert.NotNull(fx);
        yield return null;yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.Match.Pause(false);ui.Match.Menu();}
        account?.Dispose();capture.RestoreSelection();yield return capture.WaitForRestoration();
    }
    object Call(string name,params object[] args)=>typeof(CombatStatusEffects).GetMethod(name,Private).Invoke(fx,args);
    void Notify(BattleUnit unit)
    {
        var core=ui.Match.Simulation;
        var clock=typeof(CombatSimulation).GetMethod("Clock",Private).Invoke(core,new object[]{unit});
        // Both Cael and Serya send this resolved notification to the actual UI subscriber.
        typeof(CombatSimulation).GetMethod("NotifyEffectVisual",Private).Invoke(core,new[]{clock,"spread"});
    }
    object[] Active(BattleUnit actor)=>((IEnumerable)typeof(CombatStatusEffects).GetField("active",Private).GetValue(fx))
        .Cast<object>().Where(e=>(string)e.GetType().GetField("Kind").GetValue(e)=="notice:spread"&&
            (BattleUnit)e.GetType().GetField("Actor").GetValue(e)==actor).ToArray();
    static T Read<T>(object effect,string field)=>(T)effect.GetType().GetField(field).GetValue(effect);
    void Sample(object effect,float age)
    {effect.GetType().GetField("Age").SetValue(effect,age);Call("Draw",effect);}

    [UnityTest] public IEnumerator ResolvedPropagationUsesApprovedHandOnRecipientWithDepthPauseAndRetirement()
    {
        var target=ui.Match.Actors[ui.Match.Player.Monster];
        var nearer=ui.Match.Actors.Values.First(a=>a.Side!=target.Side);
        var view=target.GetComponent<UnitPresentation>();var front=nearer.GetComponent<UnitPresentation>();
        target.transform.position=ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(2,4));
        nearer.transform.position=target.transform.position+new Vector3(1.8f,-.7f,0);
        yield return null;yield return null;
        Notify(target);var effect=Active(target).Single();
        Assert.That(Read<float>(effect,"Duration"),Is.EqualTo(1.1f).Within(.001f));
        Assert.IsTrue(Read<bool>(effect,"Follow"));
        Assert.IsFalse(Read<RectTransform>(effect,"Root").GetComponentsInChildren<UnityEngine.UI.Image>().Any(i=>i.enabled),
            "The hand must not draw on the global UI above every character.");
        var hand=Read<SpriteRenderer>(effect,"WorldFront");Assert.NotNull(hand);
        Assert.AreSame(view.FigureDepth,hand.transform.parent);
        Assert.AreSame(view.FigureDepth.GetComponent<SortingGroup>(),hand.GetComponentInParent<SortingGroup>());
        Assert.Greater(front.FigureDepth.GetComponent<SortingGroup>().sortingOrder,view.FigureDepth.GetComponent<SortingGroup>().sortingOrder);
        Assert.Greater(hand.sortingOrder,view.Renderer.sortingOrder);
        foreach(float age in new[]{.12f,.30f,.55f,.85f,1.07f})
        {
            Sample(effect,age);
            Assert.IsTrue(hand.enabled);Assert.AreSame(SharedCombatSequence.Frame("spread",age,1.1f,false),hand.sprite);
            Assert.AreEqual(new Vector2(156,312),hand.sprite.rect.size);
            Assert.IsTrue(view.TryGetPresentationAnchors(out var anchors));
            var box=SharedCombatSequence.Layout("spread");
            float scale=anchors.ReferenceBodyWorldSize.y/(4*SharedCombatSequence.ReferenceBodyPixels);
            Assert.That(hand.bounds.size.x,Is.EqualTo(156*scale).Within(.01f));
            var expected=anchors.FootPivotWorldPosition+new Vector3(box.left+box.width*.5f-192,300-box.top-box.height*.5f,0)*scale;
            Assert.Less(Vector2.Distance(expected,hand.transform.position),.005f);
            yield return Capture("hand-"+Mathf.RoundToInt(age*100));
        }
        Sample(effect,.38f);var frozen=hand.sprite;
        yield return new WaitForSecondsRealtime(.12f);Assert.AreSame(frozen,hand.sprite);
        nearer.transform.position=target.transform.position+new Vector3(.42f,-.7f,0);
        yield return null;yield return null;yield return Capture("hand-foreground-occlusion");
        Notify(target);Assert.AreSame(effect,Active(target).Single());
        Assert.That(Read<float>(effect,"Age"),Is.EqualTo(.38f).Within(.001f),"Repeated chains must not hide the hand's ascent by restarting its first frame.");
        var before=hand.transform.position;target.transform.position+=Vector3.right*.3f;
        yield return null;yield return null;Sample(effect,.38f);
        Assert.That(hand.transform.position.x-before.x,Is.EqualTo(.3f).Within(.02f));
        int created=fx.CreatedEffectCount;
        ui.Match.Pause(false);yield return new WaitForSeconds(.9f);
        Assert.Zero(Active(target).Length);Assert.IsFalse(hand.enabled);Assert.IsNull(hand.sprite);
        ui.Match.Pause(true);Notify(target);Sample(Active(target).Single(),.35f);
        Assert.AreEqual(created,fx.CreatedEffectCount,"The world hand reuses the pooled effect.");
        target.ResetForCombat();Call("LateUpdate");Assert.Zero(Active(target).Length);Assert.IsFalse(hand.enabled);
        Notify(nearer);Sample(Active(nearer).Single(),.35f);
        var rivalHand=Read<SpriteRenderer>(Active(nearer).Single(),"WorldFront");
        Assert.AreSame(front.FigureDepth,rivalHand.transform.parent);
        ui.Match.Menu();yield return null;Assert.IsFalse(rivalHand.enabled);
    }
    static IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        const string dir="Logs/local-validation/propagation-hand-20261118";Directory.CreateDirectory(dir);
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG());}
        finally{Object.Destroy(texture);}
    }
}
