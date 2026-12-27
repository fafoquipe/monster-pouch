using System.Collections;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class BaltrikBaseFlashVisualPlayTests
{
    [UnityTest] public IEnumerator BaseFlashHasMovementOnlyWithoutAnyTrickAndExpiresAtTwoSeconds()
    {
        var root=new GameObject("Baltrik base Flash visual projection");CombatSimulation simulation=null;
        try
        {
            var board=root.AddComponent<BoardManager>();board.BuildBoard();
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/atori/Character");Assert.NotNull(asset);
            var definition=asset.CreateRuntimeDefinition();definition.Damage=0;definition.AttackInterval=1000;
            var owned=new OwnedUnit(definition);Assert.IsTrue(owned.Tricks.AllFalse());
            var source=new GameObject("base Baltrik");source.transform.SetParent(root.transform,false);
            var baltrik=source.AddComponent<WhelpUnit>();baltrik.Initialize("base-baltrik",BoardSide.Blue,UnitStats.FromDefinition(definition,owned));Assert.IsTrue(board.TryOccupyCell(baltrik,2,5));
            var target=new GameObject("passive enemy");target.transform.SetParent(root.transform,false);
            var enemy=target.AddComponent<WhelpUnit>();enemy.Initialize("target",BoardSide.Red,new UnitStats(10000,0,attackInterval:1000,moveInterval:1000));Assert.IsTrue(board.TryOccupyCell(enemy,2,4));
            Assert.IsTrue(baltrik.BaseStats.HasEffect("baltrik-opening-rage"));Assert.IsFalse(baltrik.BaseStats.HasEffect("baltrik-haste-chase"));
            Assert.AreEqual(15,baltrik.BaseStats.AbilityValue("baltrik-opening-rage","moveSpeed",-1));
            Assert.AreEqual(0,baltrik.BaseStats.AbilityValue("baltrik-opening-rage","attackSpeed",-1));
            Assert.AreEqual(2,baltrik.BaseStats.AbilityValue("baltrik-opening-rage","duration",-1));
            simulation=new CombatSimulation(board,13,0);simulation.Begin(new BattleUnit[]{baltrik,enemy});
            simulation.CaptureVisualSpeedBonuses(baltrik,out bool attack,out bool movement);Assert.IsFalse(attack);Assert.IsTrue(movement);
            simulation.Step(.1f);Assert.AreNotEqual(UnitState.Moving,baltrik.State);
            simulation.CaptureVisualSpeedBonuses(baltrik,out attack,out movement);Assert.IsFalse(attack);Assert.IsTrue(movement,"The Flash remains visible while standing between movement opportunities.");
            simulation.Step(1.8f);simulation.CaptureVisualSpeedBonuses(baltrik,out attack,out movement);Assert.IsFalse(attack);Assert.IsTrue(movement);
            simulation.Step(.2f);simulation.CaptureVisualSpeedBonuses(baltrik,out attack,out movement);Assert.IsFalse(attack);Assert.IsFalse(movement);
        }
        finally{simulation?.Stop();Object.DestroyImmediate(root);}
        yield return null;
    }
}

static class BaltrikVisualTrickFixture
{
    public static bool AllFalse(this bool[] values){foreach(bool value in values)if(value)return false;return true;}
}
