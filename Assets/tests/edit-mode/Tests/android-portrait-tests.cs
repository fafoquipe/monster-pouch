using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class AndroidPortraitTests
{
    [TestCase(360,640)][TestCase(360,800)][TestCase(393,873)][TestCase(412,915)][TestCase(800,1280)][TestCase(915,412)]
    public void BoardAndControlsFitInsideNotchAndGestureInsetsWithoutStretching(int width,int height)
    {
        var safe=new Rect(8,24,width-16,height-56);
        var view=PortraitViewport.Fit(new Vector2(width,height),safe,out float scale);
        Assert.GreaterOrEqual(view.xMin,safe.xMin-.01f);Assert.LessOrEqual(view.xMax,safe.xMax+.01f);
        Assert.GreaterOrEqual(view.yMin,safe.yMin-.01f);Assert.LessOrEqual(view.yMax,safe.yMax+.01f);
        Assert.That(view.width/view.height,Is.EqualTo(540f/960).Within(.00001));
        Assert.That(Vector2.Distance(view.center,safe.center),Is.LessThan(.001));Assert.Greater(scale,0);
    }
    [Test] public void InvalidSafeAreaFallsBackToScreenDuringAndroidWindowResize()
    {
        var view=PortraitViewport.Fit(new Vector2(360,800),new Rect(float.NaN,0,0,0),out float scale);
        Assert.That(view.width,Is.EqualTo(360).Within(.01));Assert.IsFalse(float.IsNaN(scale));
    }

    [TestCase(720, 1280, 720)]
    [TestCase(1080, 1920, 1080)]
    [TestCase(1080, 2160, 1080)]
    [TestCase(1080, 2400, 1080)]
    [TestCase(1200, 1920, 1200)]
    [TestCase(1536, 2048, 1536)]
    [TestCase(1600, 1600, 1200)]
    [TestCase(1920, 1080, 810)]
    public void ArenaKeepsTabletSurroundingsAndCapsOnlyWiderDisplays(int width, int height, int expectedWidth)
    {
        var screen = new Vector2(width, height);
        var safe = new Rect(Vector2.zero, screen);
        var arena = PortraitViewport.ArenaPixels(screen, safe);
        var board = PortraitViewport.Fit(screen, safe, out _);
        Assert.AreEqual(expectedWidth, arena.width);
        Assert.AreEqual(height, arena.height);
        Assert.AreEqual(screen * .5f, arena.center);
        Assert.LessOrEqual(arena.xMin, board.xMin);
        Assert.GreaterOrEqual(arena.xMax, board.xMax);
    }

    [Test] public void WideArenaAndBoardShareTheAsymmetricSafeAreaCenter()
    {
        var screen = new Vector2(2400, 1080);
        var safe = new Rect(136, 28, 2244, 1024);
        var arena = PortraitViewport.ArenaPixels(screen, safe);
        var board = PortraitViewport.Fit(screen, safe, out _);
        Assert.AreEqual(768, arena.width);
        Assert.AreEqual(safe.center.x, arena.center.x, .5f);
        Assert.AreEqual(board.center.x, arena.center.x, .5f);
        Assert.Greater(arena.xMin, 0);
        Assert.Less(arena.xMax, screen.x);
    }
}
