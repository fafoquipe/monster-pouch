using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Uses the existing isolated real-scene/account fixture. Invokes the actual
// presentation coroutine, without changing purchases, progression or save data.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator OwnAppliedTrickFrameCapture540x960()=>CaptureOwnAppliedTrickFrame(540,960);
    [UnityTest] public IEnumerator OwnAppliedTrickFrameCapture1080x2400()=>CaptureOwnAppliedTrickFrame(1080,2400);
    [UnityTest] public IEnumerator OwnAppliedTrickFrameSurvivesSlowFrames()=>CaptureOwnAppliedTrickFrame(540,960,()=>.25f,"-slow-frames");

    IEnumerator PrepareOwnAppliedTrick(int width,int height)
    {
        var preview=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize").Invoke(null,new object[]{width+"x"+height});
        for(int i=0;i<120&&(Screen.width!=width||Screen.height!=height);i++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori"},741));
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive||!ui.BriefReady)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);Assert.IsTrue(ui.BriefReady);
    }

    IEnumerator OwnAppliedTrickRoutine(Sprite sprite,Func<float> visualDelta=null)
    {
        var target=ui.Match.Player.Monster;
        if(visualDelta!=null)
            return (IEnumerator)typeof(LocalGameUI).GetMethod("FieldUpgradeLightWithClock",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(ui,new object[]{new Vector2(270,760),target,sprite,visualDelta});
        return (IEnumerator)typeof(LocalGameUI).GetMethod("FieldUpgradeLight",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(ui,new object[]{new Vector2(270,760),target,sprite});
    }
    Sprite OwnAppliedTrickSprite()
    {
        var trick=ui.Match.Player.Monster.Definition.Tricks.First(t=>t!=null);
        var sprite=AbilityArtwork.Get(trick.EffectId??trick.Id);Assert.IsNotNull(sprite);return sprite;
    }
    LobbyCharacterSkillGraphic OwnAppliedFrame()=>ui.CanvasRoot.GetComponentsInChildren<LobbyCharacterSkillGraphic>(true)
        .SingleOrDefault(g=>g.name=="Applied trick frame");

    IEnumerator CaptureOwnAppliedTrickFrame(int width,int height,Func<float> visualDelta=null,string suffix="")
    {
        yield return PrepareOwnAppliedTrick(width,height);
        var routine=OwnAppliedTrickRoutine(OwnAppliedTrickSprite(),visualDelta);
        bool captured=false,paused=false,faded=false;int visibleFrames=0,fadeFrames=0;
        float deadline=Time.realtimeSinceStartup+30;
        float remaining=ui.Match.Remaining;
        try
        {
            while(routine.MoveNext())
            {
                Assert.Less(Time.realtimeSinceStartup,deadline);
                var frame=OwnAppliedFrame();Assert.IsNotNull(frame);
                var icon=frame.GetComponentsInChildren<Image>(true).Single(i=>i.name=="Applied trick icon");
                if(icon.enabled)
                {
                    visibleFrames++;
                    var group=frame.GetComponent<CanvasGroup>();Assert.IsNotNull(group);
                    Assert.IsTrue(frame.enabled);Assert.IsFalse(frame.raycastTarget);Assert.IsFalse(icon.raycastTarget);
                    Assert.IsFalse(group.blocksRaycasts);Assert.IsFalse(group.interactable);
                    Assert.IsTrue(icon.preserveAspect);Assert.AreEqual(Color.white,icon.color);
                    Assert.IsTrue(frame.Border);Assert.IsFalse(frame.Round);Assert.IsFalse(frame.Selected);
                    float size=icon.rectTransform.rect.width;
                    Assert.That(size,Is.InRange(36,44));Assert.AreEqual(size,icon.rectTransform.rect.height);
                    Assert.AreEqual(new Vector2(size+10,size+10),frame.rectTransform.sizeDelta);
                    Assert.AreEqual(new Vector2(5,-5),icon.rectTransform.anchoredPosition);
                    if(size>=43.99f&&group.alpha>.99f&&!captured)
                    {
                        ui.Match.Pause(true);paused=true;
                        yield return new WaitForEndOfFrame();
                        Canvas.ForceUpdateCanvases();SaveOwnAppliedTrickCapture(width+"x"+height+suffix);
                        var position=frame.rectTransform.anchoredPosition;
                        for(int i=0;i<3;i++){Assert.IsTrue(routine.MoveNext());yield return null;}
                        Assert.AreEqual(position,frame.rectTransform.anchoredPosition);Assert.AreEqual(1,group.alpha,.001f);
                        ui.Match.Pause(false);paused=false;captured=true;
                    }
                    if(group.alpha>.01f&&group.alpha<.95f){faded=true;fadeFrames++;}
                }
                yield return null;
            }
        }
        finally{if(paused)ui.Match.Pause(false);(routine as IDisposable)?.Dispose();}
        yield return null;
        Assert.IsTrue(captured,"The real coroutine must expose the full-size opaque frame for capture.");
        Assert.IsTrue(faded,"The real coroutine must render an intermediate fade before cleanup.");
        if(visualDelta!=null)
        {
            Assert.GreaterOrEqual(visibleFrames,10,"A 250 ms input frame cannot skip the receipt's visible stages.");
            Assert.GreaterOrEqual(fadeFrames,2,"Slow frames retain at least two intermediate fade samples.");
        }
        Assert.AreEqual(remaining,ui.Match.Remaining,"The receipt never advances the preparation clock.");
        Assert.IsNull(OwnAppliedFrame());
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<PlacementDragLight>(true).Any(l=>l.name=="Field upgrade light"));
    }

    [UnityTest] public IEnumerator OwnAppliedTrickFrameCleansUpAfterPhaseChangeAndDisposal()
    {
        yield return PrepareOwnAppliedTrick(540,960);
        var routine=OwnAppliedTrickRoutine(OwnAppliedTrickSprite());
        try
        {
            Assert.IsTrue(routine.MoveNext());Assert.IsNotNull(OwnAppliedFrame());
            ui.Match.Menu();Assert.IsFalse(routine.MoveNext());
        }
        finally{(routine as IDisposable)?.Dispose();}
        yield return null;Assert.IsNull(OwnAppliedFrame());
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori"},742));
        routine=OwnAppliedTrickRoutine(OwnAppliedTrickSprite());
        try{Assert.IsTrue(routine.MoveNext());Assert.IsNotNull(OwnAppliedFrame());}
        finally{(routine as IDisposable)?.Dispose();}
        yield return null;Assert.IsNull(OwnAppliedFrame());
    }

    static void SaveOwnAppliedTrickCapture(string resolution)
    {
        string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","applied-trick-frame");
        Directory.CreateDirectory(folder);var capture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,"own-applied-trick-"+resolution+".png"),capture.EncodeToPNG());}
        finally{UnityEngine.Object.DestroyImmediate(capture);}
    }
}
