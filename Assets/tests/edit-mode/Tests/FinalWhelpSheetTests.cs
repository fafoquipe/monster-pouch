using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class FinalWhelpSheetTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        MatchConfig config;
        readonly List<BattleUnit> units = new List<BattleUnit>();

        [SetUp] public void SetUp()
        {
            root = new GameObject("Final whelps");
            board = root.AddComponent<BoardManager>();
            board.BuildBoard();
            config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        }
        [TearDown] public void TearDown()
        {
            sim?.Stop();
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(config);
            units.Clear();
        }
        UnitDefinition Character(string id) => config.Units.Single(d => d.Id == id);
        BattleUnit Place(UnitDefinition definition, int x, int y, BoardSide side, params int[] tricks)
        {
            var obj = new GameObject(definition.Id + x + y);
            obj.transform.SetParent(root.transform);
            var owned = new OwnedUnit(definition);
            foreach (int i in tricks) owned.Tricks[i] = true;
            var unit = obj.AddComponent<WhelpUnit>();
            unit.Initialize(obj.name, side, UnitStats.FromDefinition(definition, owned));
            Assert.IsTrue(board.TryOccupyCell(unit, x, y));
            units.Add(unit);
            return unit;
        }
        BattleUnit Dummy(int x,int y) => Place(new UnitDefinition {Id="dummy", MaxHealth=200, Damage=0, AttackInterval=100, MoveInterval=100},x,y,BoardSide.Red);
        object Actor(BattleUnit unit) => ((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(sim)).Cast<object>()
            .Single(actor => ReferenceEquals(actor.GetType().GetField("Unit").GetValue(actor),unit));
        object Call(string name, params object[] args) => typeof(CombatSimulation).GetMethod(name,Private).Invoke(sim,args);
        void Start()
        {
            sim = new CombatSimulation(board);
            sim.Begin(units);
            foreach (var unit in units)
            {
                var actor = Actor(unit);
                actor.GetType().GetField("NextMove").SetValue(actor,99999);
                actor.GetType().GetField("NextAttack").SetValue(actor,99999);
            }
        }
        [TestCase("trimol")][TestCase("tsu")][TestCase("tokoro")]
        public void LiveDescriptionsHaveNamesAndResolvableValues(string id)
        {
            var d = Character(id);
            foreach (var skill in new[]{d.BaseAbility}.Concat(d.Tricks))
            foreach (bool spanish in new[]{true,false})
            {
                string text = AbilitySummaryDescriptions.Describe(skill,d,spanish);
                Assert.IsNotEmpty(text,skill.EffectId);
                Assert.False(text.Contains("{"),text);
                Assert.IsTrue(AbilitySummaryDescriptions.HasSummary(skill.EffectId),skill.EffectId);
            }
        }
        [Test] public void IncomingStunCreditsToronkoPerCompletedSecond()
        {
            var unit=Place(Character("tokoro"),2,4,BoardSide.Blue,0,1);
            Dummy(1,4);
            Start();
            unit.IsPassiveTrainingTarget=true;
            unit.ApplyDamage(40);
            unit.ClearEnergy();
            int hp=unit.CurrentHealth;
            Call("Stun",Actor(unit),20,"impact");
            sim.Step(.9f);
            Assert.AreEqual(hp,unit.CurrentHealth);
            Assert.AreEqual(0,unit.Energy);
            sim.Step(.1f);
            Assert.AreEqual(hp+15,unit.CurrentHealth);
            Assert.AreEqual(1,unit.Energy);
            sim.Step(1f);
            Assert.AreEqual(hp+30,unit.CurrentHealth);
            Assert.AreEqual(2,unit.Energy);
        }
        [Test] public void TsumiCrossRootsCenterAndNeighborWithFlatTicks()
        {
            var tsu=Place(Character("tsu"),2,5,BoardSide.Blue,0,1,2);
            var target=Dummy(2,4);
            var adjacent=Dummy(3,4);
            var diagonal=Dummy(3,3);
            Start();
            var pending=typeof(CombatSimulation).GetNestedType("PendingImpact",BindingFlags.NonPublic);
            var impact=System.Activator.CreateInstance(pending,true);
            pending.GetField("Source").SetValue(impact,Actor(tsu));
            pending.GetField("Effect").SetValue(impact,"tsu-gum");
            Call("ApplyHitEffects",impact,Actor(target));
            sim.Step(.1f);
            Assert.True(target.IsRooted);
            Assert.True(adjacent.IsRooted);
            Assert.False(diagonal.IsRooted);
            sim.Step(.9f);
            Assert.AreEqual(195,adjacent.CurrentHealth);
            sim.Step(1);
            Assert.AreEqual(190,adjacent.CurrentHealth);
        }
        [Test] public void TrimarsOpeningRockUsesSameDamageAndStunAsThirdAttack()
        {
            var trimar=Place(Character("trimol"),2,7,BoardSide.Blue,0,1,2);
            var target=Dummy(2,3);
            var behind=Dummy(2,2);
            Start();
            var actor=Actor(trimar);
            Assert.AreEqual(2,actor.GetType().GetField("Attacks").GetValue(actor));
            Call("QueueBasicAttack",actor,target);
            sim.Step(2);
            Assert.AreEqual(180,target.CurrentHealth);
            Assert.AreEqual(180,behind.CurrentHealth);
            Assert.True(target.IsStunned);
            Assert.True(behind.IsStunned);
        }
    }
}
