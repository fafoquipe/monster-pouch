using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class UnitScaleContinuityTests
    {
        [Test] public void All45StandingSilhouettesFitTheCornerCellsOfBothBoardOrientations() => VerifyCorners(null);
        [Test] public void MikoFitsBothBoardOrientationsAndEveryCorner() => VerifyCorners("miko");
        void VerifyCorners(string selected)
        {
            var characters = Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");
            Assert.AreEqual(45, characters.Length);
            var catalog = Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(characters);
            if (selected != null)
            {
                characters = characters.Where(c => c.Id == selected).ToArray();
                Assert.AreEqual(1, characters.Length);
            }
            var root = new GameObject("6x10 corner geometry");
            try
            {
                var board = root.AddComponent<BoardManager>();
                board.BuildBoard();
                var mapper = root.AddComponent<BoardWorldMapper>();
                var tile = new Vector2(UnitPresentation.ReferenceTileWidth, -1.1745076f);
                mapper.Configure(board, root.transform, tile, Vector2.zero);
                foreach (var character in characters)
                {
                    var go = new GameObject(character.Id);
                    try
                    {
                        var actor = go.AddComponent<WhelpUnit>();
                        actor.Initialize(character.Id, BoardSide.Blue, UnitStats.FromDefinition(character.CreateRuntimeDefinition()));
                        var view = go.AddComponent<UnitPresentation>();
                        view.Configure(actor, mapper, catalog.Get(character.Id), character.Animations);
                        foreach (bool flipped in new[] { false, true })
                        foreach (int x in new[] { 0, BoardManager.Width - 1 })
                        foreach (int y in new[] { 0, BoardManager.Height - 1 })
                        {
                            mapper.Flipped = flipped;
                            var center = mapper.GetWorldPosition(board.GetCell(x, y));
                            go.transform.position = center;
                            for (int facing = 0; facing < 8; facing++)
                            {
                                float angle = facing * Mathf.PI / 4;
                                view.Face(Mathf.RoundToInt(Mathf.Sin(angle)), -Mathf.RoundToInt(Mathf.Cos(angle)));
                                view.AdvancePresentation(.17f);
                                Assert.IsTrue(view.TryVisibleWorldBounds(out var body), character.Id);
                                var half = new Vector3(tile.x, -tile.y) * .5f;
                                var footprint = view.ContactShadowRenderer.bounds;
                                foreach (var shape in new[] { body, footprint })
                                {
                                    Assert.That(shape.min.x, Is.GreaterThanOrEqualTo(center.x - half.x - .001f), character.Id);
                                    Assert.That(shape.max.x, Is.LessThanOrEqualTo(center.x + half.x + .001f), character.Id);
                                }
                                Assert.That(footprint.min.y, Is.GreaterThanOrEqualTo(center.y - half.y - .001f), character.Id);
                                Assert.That(footprint.max.y, Is.LessThanOrEqualTo(center.y + half.y + .001f), character.Id);
                                Assert.That(body.min.y, Is.InRange(center.y - half.y, center.y + half.y * .25f), character.Id + " feet in the cell");
                                Assert.That(body.size.y / -tile.y, Is.InRange(.45f, 1.30f), character.Id + " visible standing height in rows");
                                Assert.That(go.transform.position, Is.EqualTo(center), character.Id + " gameplay position");
                            }
                        }
                    }
                    finally { Object.DestroyImmediate(go); }
                }
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(catalog); }
        }

        [Test]
        public void BrolKeepsHisHeavyBuildWhenDamagedAndRespondsToDesignerSize()
        {
            var brol = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/arboreo/Character");
            var rosie = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/rosie/Character");
            var catalog = Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(new[] { brol, rosie });
            var art = catalog.Get(brol.Id);
            var root = new GameObject("Brol size");
            try
            {
                var definition = brol.CreateRuntimeDefinition();
                Assert.That(definition.MaxHealth, Is.EqualTo(110));
                float relativeSize = UnitPresentation.RosterFigureSizeMultiplier(art);
                Assert.That(relativeSize, Is.GreaterThan(UnitPresentation.RosterFigureSizeMultiplier(catalog.Get(rosie.Id))));
                var board = root.AddComponent<BoardManager>();
                board.BuildBoard();
                var mapper = root.AddComponent<BoardWorldMapper>();
                var cell = new Vector2(UnitPresentation.ReferenceTileWidth, -1.1745076f);
                mapper.Configure(board, root.transform, cell, Vector2.zero);
                var actor = root.AddComponent<WhelpUnit>();
                actor.Initialize("Brol", BoardSide.Blue, UnitStats.FromDefinition(definition));
                var view = root.AddComponent<UnitPresentation>();
                view.Configure(actor, mapper, art, brol.Animations);
                Assert.IsTrue(UnitVisibleGeometry.TryBounds(art.Id, art.Idle(UnitFacing.South), out var south));
                float scale = UnitPresentation.BoardFigureScale(art, mapper, out float baseline);
                Assert.That(south.size.y * scale / -cell.y, Is.InRange(1.10f, 1.25f), "standing height in rows");
                actor.ApplyDamage(35);
                Assert.That(actor.CurrentHealth, Is.LessThan(definition.MaxHealth));
                Assert.That(UnitPresentation.RosterFigureSizeMultiplier(art), Is.EqualTo(relativeSize));
                Assert.That(UnitPresentation.BoardFigureScale(art, mapper, out _), Is.EqualTo(scale));
                float unchangedGround = baseline + south.min.y * scale;
                Assert.That(unchangedGround, Is.InRange(cell.y * .5f, 0));
                art.InGameSizePercent = 5;
                float smaller = UnitPresentation.BoardFigureScale(art, mapper, out float smallBaseline);
                art.InGameSizePercent = 95;
                float larger = UnitPresentation.BoardFigureScale(art, mapper, out float largeBaseline);
                Assert.That(smaller, Is.LessThan(scale));
                Assert.That(larger, Is.GreaterThan(scale));
                Assert.That(smallBaseline + south.min.y * smaller, Is.EqualTo(unchangedGround).Within(.001f));
                Assert.That(largeBaseline + south.min.y * larger, Is.EqualTo(unchangedGround).Within(.001f));
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(catalog); }
        }

        [Test] public void All45KeepIdentitySizeAndFootAnchorAtRestAndAcrossEightTravelDirections() => VerifyTravel(null);
        [Test] public void MikoKeepsFootAnchorAndSizeDuringTravel() => VerifyTravel("miko");
        void VerifyTravel(string selected)
        {
            var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").Where(c=>c!=null).ToArray();Assert.AreEqual(45,characters.Length);
            if (selected != null)
            {
                characters = characters.Where(c => c.Id == selected).ToArray();
                Assert.AreEqual(1, characters.Length);
            }
            var catalog=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(characters);
            try
            {
                foreach(var character in characters)
                {
                    var definition=character.CreateRuntimeDefinition();var art=catalog.Get(definition.Id);
                    Assert.IsTrue(UnitVisibleGeometry.TryBounds(art.Id,art.Idle(UnitFacing.South),out var canonical),art.Id+" south metadata");
                    for(int direction=0;direction<8;direction++)
                    {
                        var go=new GameObject(art.Id+"-size-"+direction);
                        try
                        {
                            var actor=go.AddComponent<WhelpUnit>();actor.Initialize("size-probe",BoardSide.Blue,UnitStats.FromDefinition(definition));
                            var view=go.AddComponent<UnitPresentation>();view.Configure(actor,null,art,character.Animations);
                            float angle=direction*Mathf.PI/4;var to=new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),0);
                            view.Face(Mathf.RoundToInt(to.x),-Mathf.RoundToInt(to.y));view.AdvancePresentation(0);
                            Assert.IsTrue(view.TryVisiblePoseBounds(out var idle),go.name+" idle metadata");
                            Assert.IsTrue(view.TryVisibleWorldBounds(out var idleWorld));
                            TestContext.WriteLine(art.Id+","+view.Facing+",rest,widthTiles="+(idleWorld.size.x/UnitPresentation.ReferenceTileWidth)+",heightTiles="+(idleWorld.size.y/UnitPresentation.ReferenceTileWidth));
                            Assert.That(idle.size.y/canonical.size.y,Is.InRange(.85f,1.15f),go.name+" idle visible size");
                            Assert.That(idle.min.y,Is.EqualTo(canonical.min.y).Within(.025f),go.name+" idle foot anchor");
                            float duration=actor.BaseStats.MoveInterval;view.Move(Vector3.zero,to,duration);
                            foreach(float fraction in new[]{.1f,.4f,.35f})
                            {
                                view.AdvancePresentation(duration*fraction);
                                Assert.IsTrue(view.TryVisiblePoseBounds(out var pose),go.name+" travel metadata");
                                // Crouch and extended legs are drawings, not import scaling.
                                Assert.That(pose.size.y/canonical.size.y,Is.InRange(.68f,1.03f),go.name+" pose size");
                                Assert.That(pose.min.y,Is.EqualTo(canonical.min.y).Within(.14f),go.name+" foot anchor");
                                Assert.IsTrue(view.TryVisibleWorldBounds(out var visible),go.name+" world bounds");Assert.Greater(visible.size.y,0);
                                TestContext.WriteLine(art.Id+","+view.Facing+",travel,widthTiles="+(visible.size.x/UnitPresentation.ReferenceTileWidth)+",heightTiles="+(visible.size.y/UnitPresentation.ReferenceTileWidth));
                            }
                            view.AdvancePresentation(duration*.15f);Assert.That(Vector3.Distance(go.transform.position,to),Is.LessThan(.001f),go.name+" travel destination");
                            Assert.IsFalse(actor.IsProtectedDuringJump,go.name+" visual hop is not invulnerability");
                        }
                        finally{Object.DestroyImmediate(go);}
                    }
                }
            }
            finally{Object.DestroyImmediate(catalog);}
        }
        // Recorded standing heights on the board before the art redraw, expressed in tiles.
        [TestCase("maestro-de-las-mareas",1.173f)]
        [TestCase("antidota",1.14f)]
        public void TamarAndNidraUseVisibleSouthCalibrationAndKeepCustomSize(string id,float originalHeightInTiles)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
            var catalog=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(new[]{character});var art=catalog.Get(id);var go=new GameObject(id+"-custom-size");
            try
            {
                Assert.IsTrue(UnitVisibleGeometry.TryBounds(id,art.Idle(UnitFacing.South),out var canonical));Assert.Greater(canonical.size.y,0);
                var actor=go.AddComponent<WhelpUnit>();actor.Initialize("size-probe",BoardSide.Blue,UnitStats.FromDefinition(character.CreateRuntimeDefinition()));
                var view=go.AddComponent<UnitPresentation>();view.Configure(actor,null,art,character.Animations);view.Face(1,0);view.AdvancePresentation(0);
                Assert.IsTrue(view.TryVisiblePoseBounds(out var pose));Assert.That(pose.size.y,Is.EqualTo(canonical.size.y).Within(.001f));
                Assert.IsTrue(view.TryVisibleWorldBounds(out var initial));
                float heightInTiles = initial.size.y / UnitPresentation.ReferenceTileWidth;
                Assert.That(heightInTiles, Is.EqualTo(originalHeightInTiles).Within(originalHeightInTiles * .05f),
                    "Preserve apparent standing height when re-illustrating a character at a different resolution.");
                // The saved combat percentage is the absolute footprint. DisplayScale
                // is part of its calibration denominator, not a second size multiplier.
                float configuredPercent=art.GetInGameSizePercent(UnitPresentation.ReferenceTileWidth);
                art.InGameSizePercent=configuredPercent;
                float originalDisplay=art.DisplayScale;art.DisplayScale=originalDisplay*1.2f;
                view.Configure(actor,null,art,character.Animations);view.Face(1,0);view.AdvancePresentation(0);
                Assert.IsTrue(view.TryVisibleWorldBounds(out var calibrated));
                Assert.That(calibrated.size.y/initial.size.y,Is.EqualTo(1f).Within(.001f),"Keep the configured absolute combat size while changing source calibration.");
                art.DisplayScale=originalDisplay;
                float baselineWidth=Mathf.Lerp(UnitArt.MinimumWidthInTiles,UnitArt.MaximumWidthInTiles,configuredPercent/100f);
                foreach(float percent in new[]{0f,41f,100f})
                {
                    art.InGameSizePercent=percent;
                    view.Configure(actor,null,art,character.Animations);view.Face(1,0);view.AdvancePresentation(0);
                    Assert.IsTrue(view.TryVisibleWorldBounds(out var edited));
                    float selectedWidth=Mathf.Lerp(UnitArt.MinimumWidthInTiles,UnitArt.MaximumWidthInTiles,percent/100f);
                    Assert.That(edited.size.y/initial.size.y,Is.EqualTo(selectedWidth/baselineWidth).Within(.001f),"The actual combat size control must resize the figure.");
                    Assert.IsTrue(view.TryVisiblePoseBounds(out var unchangedPose));
                    Assert.That(unchangedPose.size.y,Is.EqualTo(canonical.size.y).Within(.001f),"Size selection does not rewrite sprite geometry.");
                    Assert.That(unchangedPose.min.y,Is.EqualTo(canonical.min.y).Within(.001f));
                }
                art.InGameSizePercent=configuredPercent;
            }
            finally{Object.DestroyImmediate(go);Object.DestroyImmediate(catalog);}
        }
    }
}
