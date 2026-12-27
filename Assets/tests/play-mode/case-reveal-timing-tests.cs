using System;
using System.Collections;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class CaseRevealTimingTests
{
    GameObject root;
    CaseOpeningController Create(Func<bool> commit,Action reveal,int taps)
    {
        root=new GameObject("Case timing test",typeof(RectTransform),typeof(Canvas));
        var art=new GameObject("Art",typeof(RectTransform)).AddComponent<CasePouchGraphic>();
        art.transform.SetParent(root.transform,false);art.Configure(null);
        var button=root.AddComponent<Button>();var flow=root.AddComponent<CaseOpeningController>();
        flow.Configure(art,null,button,commit,reveal,requiredTaps:taps);return flow;
    }
    static IEnumerator WaitForReveal(Func<int> count)
    {
        float deadline=Time.realtimeSinceStartup+6;
        while(count()==0&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.AreEqual(1,count(),"The continuous three-stage presentation must finish.");
    }
    [TearDown] public void Cleanup(){if(root!=null)UnityEngine.Object.DestroyImmediate(root);}
    [UnityTest] public IEnumerator ClosedCaseWaitsForInputWithoutLetters()
    {
        int commits=0;var flow=Create(()=>{commits++;return true;},()=>{},3);
        yield return new WaitForSecondsRealtime(1);
        Assert.AreEqual(0,flow.TapCount);Assert.AreEqual(0,flow.OpenAmount);Assert.AreEqual(0,commits);
        Assert.IsEmpty(root.GetComponentsInChildren<Text>());
    }
    [UnityTest] public IEnumerator TutorialOneTapCommitsOnceAndRevealsAfterPreparation()
    {
        int commits=0,reveals=0;var flow=Create(()=>{commits++;return true;},()=>reveals++,1);
        flow.Tap();flow.Tap();Assert.AreEqual(1,commits);Assert.AreEqual(0,reveals);
        yield return new WaitForSecondsRealtime(.4f);Assert.AreEqual(0,reveals);
        yield return WaitForReveal(()=>reveals);Assert.AreEqual(1,reveals);
        flow.Tap();yield return null;Assert.AreEqual(1,commits);Assert.AreEqual(1,reveals);
    }
    [UnityTest] public IEnumerator ConfirmedCaseHopsSettlesAndRevealsJustOnce()
    {
        int grants=0,reveals=0;
        var flow=Create(()=>{grants++;return true;},()=>reveals++,1);
        var rect=root.GetComponentInChildren<CasePouchGraphic>().rectTransform;
        var rest=rect.anchoredPosition;
        float highest=0,lowest=0;
        flow.Tap();float limit=Time.realtimeSinceStartup+9;
        while(reveals==0&&Time.realtimeSinceStartup<limit)
        {
            flow.Tap();yield return null;
            highest=Mathf.Max(highest,rect.anchoredPosition.y-rest.y);
            lowest=Mathf.Min(lowest,rect.anchoredPosition.y-rest.y);
            Assert.AreEqual(Vector3.one,rect.localScale);
        }
        Assert.Greater(highest,2);Assert.Less(lowest,-.15f);
        Assert.AreEqual(rest,rect.anchoredPosition);
        Assert.AreEqual(1,grants);Assert.AreEqual(1,reveals);
    }
    [UnityTest] public IEnumerator StandardCaseOnlyCommitsOnThirdTap()
    {
        int commits=0;var flow=Create(()=>{commits++;return true;},()=>{},3);
        flow.Tap();yield return null;flow.Tap();Assert.AreEqual(0,commits);
        yield return null;flow.Tap();Assert.AreEqual(1,commits);Assert.AreEqual(3,flow.TapCount);
    }
    [UnityTest] public IEnumerator FailedSaveCanRetryWithoutRevealingOrConsumingTap()
    {
        int attempts=0,reveals=0;var flow=Create(()=>++attempts>1,()=>reveals++,1);
        flow.Tap();Assert.IsFalse(flow.Committed);Assert.AreEqual(0,flow.TapCount);
        yield return new WaitForSecondsRealtime(.8f);Assert.AreEqual(0,reveals);
        flow.Tap();Assert.IsTrue(flow.Committed);yield return WaitForReveal(()=>reveals);
        Assert.AreEqual(2,attempts);Assert.AreEqual(1,reveals);
    }
    [UnityTest] public IEnumerator DestroyingCommittedPresentationCannotAwardOrRevealAgain()
    {
        int commits=0,reveals=0;var flow=Create(()=>{commits++;return true;},()=>reveals++,1);
        flow.Tap();UnityEngine.Object.Destroy(root);yield return new WaitForSecondsRealtime(.85f);
        Assert.AreEqual(1,commits);Assert.AreEqual(0,reveals);
    }
}
