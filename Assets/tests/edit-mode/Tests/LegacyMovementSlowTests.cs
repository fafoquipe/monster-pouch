using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class LegacyMovementSlowTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit recipient,source;
        [SetUp]public void Setup(){root=new GameObject("mixed-movement-slow");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string id,params object[] supplied){var method=typeof(CombatSimulation).GetMethod(id,Hidden);var args=method.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return method.Invoke(sim,args);}
        void Begin(float interval=1)
        {
            var legacy=new UnitDefinition{Id="slow-fixture",MaxHealth=1000,Damage=0,UsesDocumentedRules=true,MoveInterval=interval,AttackInterval=100};
            var e=EronyaRoster.CreateAll().Single(d=>d.Id=="serya");e.Damage=0;e.BasicBurnDamage=0;
            BattleUnit Add(UnitDefinition d,int y,BoardSide side){var go=new GameObject(d.Id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(d.Id,side,UnitStats.FromDefinition(d));Assert.IsTrue(board.TryOccupyCell(u,2,y));return u;}
            recipient=Add(legacy,8,BoardSide.Blue);source=Add(e,1,BoardSide.Red);sim=new CombatSimulation(board);sim.Begin(new[]{recipient,source});foreach(var u in new[]{recipient,source}){Actor(u).GetType().GetField("NextMove").SetValue(Actor(u),99999);Actor(u).GetType().GetField("NextAttack").SetValue(Actor(u),99999);}
        }
        void Slow(float magnitude,int ticks=20)
        {var kind=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Slow");Call("EronyaApplyStatus",Actor(source),Actor(recipient),kind,"fixture-slow",magnitude,ticks);}
        [TestCase(.25f,14)][TestCase(1f,25)]public void LedgerSlowAffectsMovementOnceAndPreservesTheExistingFullSlowFloor(float amount,int ticks)
        {
            Begin();Slow(amount);Actor(recipient).GetType().GetField("AttackSpeedMultiplier").SetValue(Actor(recipient),1-amount);
            Assert.AreEqual(ticks,Call("LegacyMoveTicks",Actor(recipient)));
        }
        [Test]public void ActualMovementUsesTheSlowedClockAndRestoresAfterExpiry()
        {
            Begin();Slow(.25f);Actor(recipient).GetType().GetField("NextMove").SetValue(Actor(recipient),0);sim.Step(.1f);
            Assert.AreEqual(15,Actor(recipient).GetType().GetField("NextMove").GetValue(Actor(recipient)),"One tick starts the 14-tick slowed step.");sim.Step(1.9f);Assert.AreEqual(10,Call("LegacyMoveTicks",Actor(recipient)));
        }
        [TestCase(.2f,2)][TestCase(3f,30)]public void NoSlowPreservesFastAndSlowLegacyIntervals(float interval,int ticks)
        {Begin(interval);Assert.AreEqual(ticks,Call("LegacyMoveTicks",Actor(recipient)));}
        [Test]public void FullSlowNeverAcceleratesAnAlreadySlowerLegacyUnit()
        {Begin(3);Slow(1);Assert.AreEqual(30,Call("LegacyMoveTicks",Actor(recipient)));}
    }
}
