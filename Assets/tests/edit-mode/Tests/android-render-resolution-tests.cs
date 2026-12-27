using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;

public sealed class AndroidRenderResolutionTests
{
    [Test] public void StableSixtyFpsRetainsNativeDetail()
    {
        var budget = new RenderResolutionBudget();
        for (int i = 0; i < 1800; i++)
            Assert.IsFalse(budget.Observe(1f/60f, 1080, 2340, out _));
    }
    [Test] public void MeasuredA71PressureReducesPixelsAndPreservesPortraitGeometry()
    {
        var budget = new RenderResolutionBudget();
        Vector2Int next = default;
        bool changed = false;
        for (int i = 0; i < 140 && !changed; i++) changed = budget.Observe(.05f, 1080, 2400, out next);
        Assert.IsTrue(changed);
        Assert.AreEqual(new Vector2Int(720,1600), next);
        // 540x960 fixed composition has the same normalized width/height and
        // margins at either resolution, including the centered board and controls.
        float oldScale = Mathf.Min(1080f/540, 2400f/960);
        float newScale = Mathf.Min(next.x/540f, next.y/960f);
        Assert.AreEqual(960*oldScale/2400, 960*newScale/next.y, .0001);
        Assert.Less((long)next.x*next.y, 1080L*2400/2);
        for (int i=0;i<200;i++) Assert.IsFalse(budget.Observe(.05f,next.x,next.y,out _));
    }
    [Test] public void LoadingAndReturningFromBackgroundDoNotAccumulatePressure()
    {
        var budget = new RenderResolutionBudget();
        for (int pass=0;pass<10;pass++)
        {
            for (int i=0;i<90;i++) Assert.IsFalse(budget.Observe(.05f,1080,2400,out _));
            Assert.IsFalse(budget.Observe(2f,1080,2400,out _));
        }
        budget.Reset();
        for (int i=0;i<90;i++) Assert.IsFalse(budget.Observe(.05f,1080,2400,out _));
    }
    [Test] public void AlreadySmallScreensAreNeverUpscaledOrReducedFurther()
    {
        var budget = new RenderResolutionBudget();
        for(int i=0;i<300;i++) Assert.IsFalse(budget.Observe(.05f,540,1200,out _));
    }
}

public sealed class MobileFrameRateBudgetTests
{
    [Test] public void OnlyAnIdleLobbyDropsToThirtyAndAContactOrMatchRestoresImmediately()
    {
        var b=new MobileFrameRateBudget();
        for(int i=0;i<31;i++)Assert.False(b.MenuFrame(true,.25f));
        Assert.AreEqual(60,b.EffectiveTarget);
        Assert.True(b.MenuFrame(true,.25f));Assert.AreEqual(30,b.EffectiveTarget);
        Assert.True(b.MenuFrame(false,.01f));Assert.AreEqual(60,b.EffectiveTarget);
        for(int i=0;i<32;i++)b.MenuFrame(true,.25f);
        b.SetFocused(false);Assert.AreEqual(15,b.EffectiveTarget);
        b.SetFocused(true);Assert.AreEqual(60,b.EffectiveTarget);
        b.SetTarget(24);for(int i=0;i<32;i++)b.MenuFrame(true,.25f);
        Assert.AreEqual(24,b.EffectiveTarget);
    }
    [Test] public void ActiveInteractionKeepsSixty() { Assert.AreEqual(60, new MobileFrameRateBudget().EffectiveTarget); }
    [Test] public void FocusLossLimitsRenderingAndReturnRestoresIt()
    {
        var b = new MobileFrameRateBudget(); b.SetFocused(false); Assert.AreEqual(15, b.EffectiveTarget);
        b.SetFocused(true); Assert.AreEqual(60, b.EffectiveTarget);
    }
    [Test] public void PauseAndFocusMayResumeInEitherOrder()
    {
        var b = new MobileFrameRateBudget(); b.SetPaused(true); b.SetFocused(false);
        b.SetPaused(false); Assert.AreEqual(15, b.EffectiveTarget);
        b.SetFocused(true); Assert.AreEqual(60, b.EffectiveTarget);
        b.SetPaused(true); b.SetFocused(false); b.SetFocused(true);
        Assert.AreEqual(15, b.EffectiveTarget); b.SetPaused(false); Assert.AreEqual(60, b.EffectiveTarget);
    }
    [Test] public void TargetChangeWhileHiddenIsRestoredOnReturn()
    {
        var b = new MobileFrameRateBudget(); b.SetFocused(false); b.SetTarget(30);
        Assert.AreEqual(15, b.EffectiveTarget); b.SetFocused(true); Assert.AreEqual(30, b.EffectiveTarget);
    }
    [Test] public void BackgroundNeverRaisesAnAlreadyLowerTarget()
    {
        var b = new MobileFrameRateBudget(); b.SetTarget(10); b.SetPaused(true);
        Assert.AreEqual(10, b.EffectiveTarget);
    }
    [Test] public void UnlimitedTargetIsCappedOnlyWhileHidden()
    {
        var b = new MobileFrameRateBudget(); b.SetTarget(-1); b.SetFocused(false);
        Assert.AreEqual(15, b.EffectiveTarget); b.SetFocused(true); Assert.AreEqual(-1, b.EffectiveTarget);
    }
    [Test] public void RepeatedFocusAndPauseEventsAreIdempotent()
    {
        var b = new MobileFrameRateBudget();
        for (int i=0;i<20;i++) { b.SetFocused(false); b.SetPaused(true); Assert.AreEqual(15,b.EffectiveTarget); }
        for (int i=0;i<20;i++) { b.SetFocused(true); b.SetPaused(false); Assert.AreEqual(60,b.EffectiveTarget); }
    }
}
