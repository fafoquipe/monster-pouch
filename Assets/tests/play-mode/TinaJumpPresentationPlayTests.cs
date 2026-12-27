using System.Collections;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class TinaJumpPresentationPlayTests
{
    [UnityTest] public IEnumerator ReleaseKeepsTheCommittedJumpAndItsApexFollowsTheCombatClock()
    {
        var root = new GameObject("Tina jump presentation");
        try
        {
            var board = root.AddComponent<BoardManager>();
            board.BuildBoard();
            var mapper = root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board, root.transform, Vector2.one, Vector2.zero);
            var asset = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/titanica/Character");
            Assert.NotNull(asset);
            var unitObject = new GameObject("Tina");
            unitObject.transform.SetParent(root.transform);
            var tina = unitObject.AddComponent<WhelpUnit>();
            tina.Initialize("tina", BoardSide.Blue, UnitStats.FromDefinition(asset.CreateRuntimeDefinition()));
            var origin = board.GetCell(2, 7);
            var destination = board.GetCell(2, 4);
            Assert.IsTrue(board.TryOccupyCell(tina, origin.X, origin.Y));
            var view = unitObject.AddComponent<UnitPresentation>();
            view.Configure(tina, mapper, asset.Visuals);
            view.enabled = false;
            float clock = 0;
            view.BindDisplacementClock(() => clock, () => clock);
            Assert.IsTrue(board.TryRepositionUnit(tina, destination));
            view.PresentDisplacement(new CombatDisplacementSnapshot(
                tina, origin, destination, CombatDisplacementKind.Charge, 1, 0, 6, false));
            Assert.IsTrue(view.IsPresentingDisplacement);
            view.UseAbility("tina-frost-charge");
            Assert.IsTrue(view.IsPresentingDisplacement, "The release notification must retain the jump.");
            var advance = typeof(UnitPresentation).GetMethod("AdvancePresentation", BindingFlags.Instance | BindingFlags.NonPublic);
            float height=Mathf.Abs(mapper.CellSize.y)*tina.BaseStats.AbilityValue("tina-frost-charge","jumpHeight",1.5f);
            clock=.15f;
            advance.Invoke(view,new object[]{0f});
            Assert.IsTrue(view.TryGetPresentationAnchors(out var quarter));
            Assert.AreEqual(height*.75f,quarter.FootPivotWorldPosition.y-quarter.GroundWorldPosition.y,.01f,
                "A parabolic jump reaches 75 percent of its height at a quarter of its travel.");
            clock = .3f;
            advance.Invoke(view, new object[] { 0f });
            Assert.IsTrue(view.TryGetPresentationAnchors(out var apex));
            Assert.AreEqual(Vector3.Lerp(mapper.GetWorldPosition(origin), mapper.GetWorldPosition(destination), .5f).y,
                apex.GroundWorldPosition.y, .01f);
            Assert.AreEqual(height,apex.FootPivotWorldPosition.y-apex.GroundWorldPosition.y,.01f);
            Assert.GreaterOrEqual(height,Mathf.Abs(mapper.CellSize.y)*1.4f);
            advance.Invoke(view, new object[] { 0f });
            Assert.IsTrue(view.TryGetPresentationAnchors(out var held));
            Assert.AreEqual(apex.FootPivotWorldPosition, held.FootPivotWorldPosition,
                "A paused simulation must hold the same point on the jump.");
            clock = .6f;
            advance.Invoke(view, new object[] { 0f });
            Assert.IsFalse(view.IsPresentingDisplacement);
            Assert.AreEqual(destination, tina.CurrentCell);
            yield return null;
        }
        finally { Object.DestroyImmediate(root); }
    }
}
