using System;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class LobbyViewRefreshTests
{
    static LobbyFrameClip Asymmetric()=>new LobbyFrameClip{idleBounds=new[]{0f,0f,300f,400f},idleAnchor=new[]{100f,0f}};
    [Test] public void BodyAxisStaysSeparateFromAsymmetricPropBounds()
    {
        var clip=Asymmetric();Assert.AreEqual(new Vector2(100,0),LobbyViewLayout.SourceAnchor(clip));
        Assert.AreNotEqual(150,LobbyViewLayout.SourceAnchor(clip).x);
    }
    [Test] public void FitLeavesRoomForTheLongerSideOfAnAsymmetricDrawing()
        =>Assert.That(LobbyViewLayout.FitScale(new Rect(0,0,200,240),Asymmetric(),1),Is.EqualTo(.47f).Within(.0001f));
    [TestCase(.9f)] [TestCase(1f)] [TestCase(1.25f)]
    public void AuthoredContextScaleAppliesExactlyOnce(float percent)
    {
        float baseline=LobbyViewLayout.FitScale(new Rect(0,0,200,240),Asymmetric(),1);
        Assert.That(LobbyViewLayout.FitScale(new Rect(0,0,200,240),Asymmetric(),percent),Is.EqualTo(baseline*percent).Within(.0001f));
    }
    [Test] public void FloatingBodyCenterAndFootSupportHaveDistinctTargets()
    {
        var box=new Rect(10,20,200,240);
        Assert.AreEqual(new Vector2(110,140),LobbyViewLayout.TargetAnchor(box,true));
        Assert.AreEqual(new Vector2(110,20),LobbyViewLayout.TargetAnchor(box,false));
        var clip=Asymmetric();clip.idleFloating=true;clip.idleAnchor=new[]{100f,200f};
        Assert.That(LobbyViewLayout.FitScale(box,clip,1),Is.EqualTo(.47f).Within(.0001f));
    }
    [Test] public void MissingOptionalAnchorHasAStableBoundsFallback()
    {
        var clip=Asymmetric();clip.idleAnchor=null;
        Assert.AreEqual(new Vector2(150,0),LobbyViewLayout.SourceAnchor(clip));
    }
    [Test] public void All45MenuFiguresUseCurrentArtworkInEveryContext()
    {
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");Assert.AreEqual(45,characters.Length);
        var go=new GameObject("Current menu acceptance",typeof(RectTransform),typeof(CanvasRenderer));
        try
        {
            var graphic=go.AddComponent<LobbyFrameGraphic>();graphic.rectTransform.sizeDelta=new Vector2(200,230);
            foreach(var character in characters)
            foreach(LobbyArtworkContext context in Enum.GetValues(typeof(LobbyArtworkContext)))
            {
                Assert.IsTrue(graphic.Configure(character.Id,true,context,true),character.Id);
                Assert.AreSame(PlayableMenuIdle.FigureSprite(character.Id,character.Visuals),graphic.CurrentSprite,character.Id);
                Assert.IsFalse(graphic.UsesLobbyView);Assert.IsFalse(graphic.HasAuthoredFrames);
                Assert.Greater(graphic.BodyHeight,0);Assert.Greater(graphic.BodyWidth,0);
                Assert.That(graphic.BodyHeight,Is.LessThanOrEqualTo(230),character.Id);
                Assert.AreEqual(character.Id,graphic.UnitId);
            }
            Assert.IsFalse(graphic.Configure("__removed_character__",true,LobbyArtworkContext.BattleHome,true));
            Assert.IsNull(graphic.CurrentSprite,"An invalid ID must clear the previous figure.");Assert.IsNull(graphic.UnitId);
        }
        finally{Object.DestroyImmediate(go);}
    }
    [Test] public void ReconfigurationKeepsCurrentSpriteAndAnchorsWithoutLegacyAtlases()
    {
        var go=new GameObject("Current reconfiguration",typeof(RectTransform),typeof(CanvasRenderer));
        try
        {
            var graphic=go.AddComponent<LobbyFrameGraphic>();
            foreach(string id in new[]{"tauris","aky","anuik"})
            {
                Assert.IsTrue(graphic.Configure(id));var sprite=graphic.CurrentSprite;var anchor=graphic.IdleSourceAnchor;
                foreach(bool authored in new[]{false,true})foreach(bool legacyFlag in new[]{false,true})
                {
                    Assert.IsTrue(graphic.Configure(id,authored,LobbyArtworkContext.Standard,legacyFlag));
                    Assert.AreSame(sprite,graphic.CurrentSprite);Assert.AreEqual(anchor,graphic.IdleSourceAnchor);
                    Assert.IsFalse(graphic.UsesLobbyView);Assert.IsFalse(graphic.HasAuthoredFrames);Assert.IsTrue(graphic.IsAtRest);
                }
            }
        }
        finally{Object.DestroyImmediate(go);}
    }
}
