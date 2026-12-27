using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class PlayableMenuIdentityTests
{
    [Test]public void MenusAndBriefUseTheFrontIllustrationWhileTheRoadAndBoardUseTheirOwnPoses()
    {
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").Where(c=>c.Visuals?.Idle(PlayableMenuIdle.Facing)!=null).ToArray();
        Assert.GreaterOrEqual(characters.Length,44);
        foreach(var character in characters)
        {
            var root=new GameObject(character.Id);var ui=new GameObject("UI",typeof(RectTransform));
            try
            {
                var definition=character.CreateRuntimeDefinition();var actor=root.AddComponent<WhelpUnit>();
                actor.Initialize(character.Id,BoardSide.Red,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));
                var view=root.AddComponent<UnitPresentation>();view.Configure(actor,null,character.Visuals);view.Face(0,1);view.AdvancePresentation(0);
                var drawing=ui.AddComponent<LobbyFrameGraphic>();drawing.rectTransform.sizeDelta=new Vector2(116,128);
                var illustration=Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/"+character.Id);
                var road=Resources.Load<Sprite>("MonsterPouch/UI/IllustratedIdles/"+character.Id);
                Assert.IsNotNull(illustration,character.Id);Assert.IsNotNull(road,character.Id);
                Assert.AreSame(road,PlayableMenuIdle.Illustration(character.Id,UnitFacing.SouthEast),character.Id);
                Assert.AreNotSame(road,illustration,character.Id);
                Assert.GreaterOrEqual(Mathf.Max(illustration.rect.width,illustration.rect.height),766,character.Id);
                Assert.AreEqual(FilterMode.Bilinear,illustration.texture.filterMode);
                Assert.IsNotNull(view.Renderer.sprite,character.Id);
                Assert.AreNotSame(illustration,view.Renderer.sprite,character.Id+" board");
                foreach(var context in new[]{LobbyArtworkContext.BattleHome,LobbyArtworkContext.Standard,LobbyArtworkContext.DeckShelf,LobbyArtworkContext.CharacterSelection})
                foreach(bool lobby in new[]{true,false})
                {
                    Assert.IsTrue(drawing.Configure(character.Id,false,context,lobby),character.Id);
                    Assert.AreSame(illustration,drawing.CurrentSprite,character.Id+" "+context);
                    Assert.AreEqual(UnitFacing.South,drawing.AppearanceFacing,character.Id);
                    Assert.IsTrue(drawing.UsesIllustratedIdle);Assert.IsFalse(drawing.HasAuthoredFrames);
                }
            }
            finally{Object.DestroyImmediate(ui);Object.DestroyImmediate(root);}
        }
    }
    [Test]public void BrolAndRosterRemainCompleteGroundedAndStableAcrossAllIdleFramesAndContexts()
    {
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").Where(c=>c.Visuals?.Idle(PlayableMenuIdle.Facing)!=null);
        foreach(var character in characters)
        {
            var go=new GameObject(character.Id,typeof(RectTransform));
            try
            {
                var drawing=go.AddComponent<LobbyFrameGraphic>();drawing.rectTransform.sizeDelta=new Vector2(116,128);
                Assert.IsTrue(drawing.Configure(character.Id,false,LobbyArtworkContext.DeckShelf,true));
                float height=drawing.BodyHeight,width=drawing.BodyWidth;var feet=drawing.FootAnchor;var clip=drawing.SourceClip;
                for(int i=0;i<100;i++)
                {
                    drawing.SamplePlayableIdle(i*.15f);var b=drawing.VisibleDrawingBounds;var r=drawing.rectTransform.rect;
                    Assert.AreSame(clip,drawing.SourceClip,"Idle cannot replace/re-fit the source between frames.");
                    Assert.AreEqual(height,drawing.BodyHeight);Assert.AreEqual(width,drawing.BodyWidth);
                    Assert.AreEqual(feet,drawing.FootAnchor);Assert.That(b.yMin,Is.EqualTo(feet.y).Within(.001f),character.Id+" floats");
                    var sprite=drawing.CurrentSprite;var sourceFeet=MenuFigureRegistration.SourceFeet(character.Id,sprite.bounds);
                    float feetFraction=(sourceFeet.x-sprite.bounds.min.x)/sprite.bounds.size.x;
                    Assert.That(b.xMin+b.width*feetFraction,Is.EqualTo(drawing.FootAnchor.x).Within(.001f),"Equipment may overhang; the feet remain centred.");
                    Assert.LessOrEqual(b.yMax,r.yMax+.001f,character.Id+" head cropped");
                }
            }
            finally{Object.DestroyImmediate(go);}
        }
        Assert.AreEqual(102,CharacterMenuFigureLayout.ShelfFrame(216,true).yMax);
        Assert.AreEqual(100,CharacterMenuFigureLayout.ShelfFrame(116,false,true).yMax);
        Assert.AreEqual(98,CharacterMenuFigureLayout.ShelfFrame(145,false,false).yMax);
    }
}
