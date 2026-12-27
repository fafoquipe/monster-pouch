using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class MonsterSheetCombatTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;
        [SetUp] public void Setup(){root=new GameObject("monster-sheets");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        UnitDefinition Sheet(string id)=>Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character").CreateRuntimeDefinition();
        BattleUnit Spawn(string name,BoardSide side,int x,int y,UnitStats stats,bool passive=true)
        {
            var go=new GameObject(name);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(name,side,stats);u.IsPassiveTrainingTarget=passive;
            Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
        }
        object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>()
            .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Call(string name,params object[] values)
        {
            var method=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(method,name);
            var p=method.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return method.Invoke(sim,args);
        }
        [TestCase(false)] [TestCase(true)] public void KazuruHalfDamageRingAndEveryProjectileCreditEnergy(bool eronyaPresent)
        {
            var d=Sheet("kazuru");d.Damage=5;d.EnergyMax=100;d.EnergyPerAttack=1;d.AttackInterval=100;d.AttackWindup=.1f;
            var own=new OwnedUnit(d);own.Tricks[0]=true;
            var k=Spawn("kazuru",BoardSide.Blue,2,6,UnitStats.FromDefinition(d,own),false);
            var target=Spawn("target",BoardSide.Red,2,5,new UnitStats(100,0));
            var units=new System.Collections.Generic.List<BattleUnit>{k,target};
            if(eronyaPresent)units.Add(Spawn("eronya-observer",BoardSide.Blue,0,8,UnitStats.FromDefinition(EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"))));
            sim=new CombatSimulation(board,12,0);sim.Begin(units);sim.Step(1);
            Assert.AreEqual(92.5m,target.PreciseHealth);Assert.AreEqual(2,k.Energy);Assert.AreEqual(d.AttackRange+2,k.BaseStats.AttackRange);
        }
        [Test] public void KazuruSuperAddsSixDamageForThreeAndAHalfSeconds()
        {
            var d=Sheet("kazuru");var k=Spawn("kazuru",BoardSide.Blue,2,6,UnitStats.FromDefinition(d));var enemy=Spawn("enemy",BoardSide.Red,2,2,new UnitStats(100,0));
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{k,enemy});Call("CastKazuruRings",Clock(k));
            Assert.AreEqual(d.Damage+6,(int)Call("BasicDamage",Clock(k)));sim.Step(3.4f);Assert.AreEqual(d.Damage+6,(int)Call("BasicDamage",Clock(k)));
            sim.Step(.1f);Assert.AreEqual(d.Damage,(int)Call("BasicDamage",Clock(k)));
        }
        [Test] public void KazuruRenewalHealsTwentyPerSecondForThreeSeconds()
        {
            var d=Sheet("kazuru");var own=new OwnedUnit(d);own.Tricks[2]=true;
            var k=Spawn("kazuru",BoardSide.Blue,2,6,UnitStats.FromDefinition(d,own));var enemy=Spawn("enemy",BoardSide.Red,2,2,new UnitStats(100,0));
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{k,enemy});k.ApplyDamage(80);int before=k.CurrentHealth;Call("CastKazuruRings",Clock(k));
            sim.Step(3);Assert.AreEqual(before+60,k.CurrentHealth);sim.Step(1);Assert.AreEqual(before+60,k.CurrentHealth);
        }
    }
}
