using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class LegionarioCadencePlayTests
{
    [UnityTest] public IEnumerator SpeedStacksMaintainRealCadenceAndPresentation()
    {
        var root=new GameObject("legionario-cadence-play");var board=root.AddComponent<BoardManager>();board.BuildBoard();
        var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        CombatSimulation sim=null;
        try
        {
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/legionario/Character");Assert.NotNull(asset);
            var def=asset.CreateRuntimeDefinition();def.AttackInterval=.4f;def.AttackWindup=.1f;def.AttackHold=def.AttackRecovery=0;
            def.Tricks[0].Parameters=new[]{new AbilityParameter{Key="attackSpeed",Value=15},new AbilityParameter{Key="maxStacks",Value=2}};
            def.Tricks[1].Parameters=new[]{new AbilityParameter{Key="attackSpeed",Value=30},new AbilityParameter{Key="boostDuration",Value=1}};
            var owned=new OwnedUnit(def);owned.Tricks[0]=owned.Tricks[1]=true;
            var sourceObject=new GameObject("legion");sourceObject.transform.SetParent(root.transform);
            var legion=sourceObject.AddComponent<WhelpUnit>();legion.Initialize("legion",BoardSide.Blue,UnitStats.FromDefinition(def,owned));
            Assert.IsTrue(board.TryOccupyCell(legion,2,6));
            var enemyObject=new GameObject("enemy");enemyObject.transform.SetParent(root.transform);
            var enemy=enemyObject.AddComponent<WhelpUnit>();enemy.Initialize("enemy",BoardSide.Red,new UnitStats(1000,0));
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(enemy,true);Assert.IsTrue(board.TryOccupyCell(enemy,2,5));
            var view=sourceObject.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(legion,mapper,asset.Visuals);view.SnapToCell();
            var advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
            var starts=new List<float>();int overlaps=0;sim=new CombatSimulation(board,1,0);
            sim.Attacked+=(actor,target,projectile)=>
            {
                if(actor!=legion)return;if(view.IsAttacking)overlaps++;starts.Add(sim.Elapsed);
                view.Attack(enemy.transform.position,false,CombatSimulation.GetAttackWindup(legion));
            };
            sim.Begin(new[]{legion,enemy});
            for(int i=0;i<40&&starts.Count<3;i++){sim.Step(.1f);advance.Invoke(view,new object[]{.1f});yield return null;}
            Assert.GreaterOrEqual(starts.Count,3);Assert.That(starts[2]-starts[1],Is.EqualTo(.3f).Within(.001f));
            Assert.AreEqual(0,overlaps);Assert.IsTrue(view.Renderer.enabled);Assert.IsNotNull(view.Renderer.sprite);
        }
        finally{sim?.Stop();Object.DestroyImmediate(root);}
    }
}
