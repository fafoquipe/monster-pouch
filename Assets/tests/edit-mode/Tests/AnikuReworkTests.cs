using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class AnikuReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit owner;UnitDefinition definition;readonly List<BattleUnit> clones=new List<BattleUnit>();
        [SetUp] public void Setup(){root=new GameObject("aniku-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();clones.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var a=new object[p.Length];for(int i=0;i<a.Length;i++)a[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,a);}
        void Begin(int trick=-1,bool eronya=false)
        {
            definition=DocumentedRoster.CreateAnuik();definition.ReviveDelay=.2f;var own=new OwnedUnit(definition);if(trick>=0)own.Tricks[trick]=true;
            owner=Spawn("owner",BoardSide.Blue,2,6,UnitStats.FromDefinition(definition,own));Spawn("enemy",BoardSide.Red,2,4,new UnitStats(100,0));
            if(eronya){var d=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");d.Damage=0;d.MaxHealth=1000;Spawn("observer",BoardSide.Red,5,1,UnitStats.FromDefinition(d));}
            sim=new CombatSimulation(board,12,0);sim.Summoned+=(unit,d)=>{unit.IsPassiveTrainingTarget=true;clones.Add(unit);};sim.Begin(root.GetComponentsInChildren<BattleUnit>());
        }
        [Test] public void RuntimeSlotsKeepStableIdsAndSeparateTotemFromCloneSuper()
        {
            var authored=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/anuik/Character");Assert.NotNull(authored);var d=authored.CreateRuntimeDefinition();
            Assert.AreEqual("anuik-revive",d.BaseAbility.Id);Assert.AreEqual("anuik-clone",d.BaseAbility.EffectId);Assert.AreEqual("anuik-totem",d.PassiveAbility.EffectId);
            CollectionAssert.AreEqual(new[]{"anuik-second-revive","anuik-bounce","anuik-revive-impact"},d.Tricks.Select(t=>t.EffectId));
            // The migration supplies 25. Once migrated, the balance editor owns this value.
            Assert.AreEqual(25, UnitStats.FromDefinition(DocumentedRoster.CreateAnuik()).EnergyMax);
            Assert.Greater(authored.General.EnergyMax, 0);
            Assert.AreEqual(authored.General.EnergyMax, UnitStats.FromDefinition(d).EnergyMax);
            Assert.IsFalse(TileHopProfile.For("anuik").Walk);
            Assert.Greater(TileHopProfile.For("anuik").Height, 0);
            foreach(var ability in new[]{d.BaseAbility,d.PassiveAbility}.Concat(d.Tricks))foreach(bool spanish in new[]{true,false})
            {string text=AbilitySummaryDescriptions.Describe(ability,d,spanish);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Contains("("),text);}
        }
        [Test] public void EnergySuperReleasesOneCloneAndLivingCapCountsRevivingClones()
        {
            Begin(0);int casts=0;sim.AbilityUsed+=(u,id)=>{if(u==owner&&id=="anuik-super")casts++;};owner.AddEnergy(25);
            Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(owner),root.GetComponentsInChildren<BattleUnit>().Single(u=>u.UnitId=="enemy")));
            Assert.IsEmpty(clones);sim.Step(.3f);Assert.AreEqual(1,clones.Count);Assert.AreEqual(1,casts);Assert.AreEqual(0,owner.Energy);
            Assert.IsTrue((bool)Call("CreateAnikuClone",Clock(owner)));Assert.AreEqual(2,clones.Count);clones[0].ApplyDamage(100);sim.Step(.1f);
            Assert.IsTrue(clones[0].IsReviving);Assert.IsFalse((bool)Call("CreateAnikuClone",Clock(owner)));sim.Step(.2f);clones[0].ApplyDamage(100);sim.Step(.1f);
            Assert.IsFalse(clones[0].IsAlive);Assert.IsTrue((bool)Call("CreateAnikuClone",Clock(owner)));
        }
        [Test] public void PlainCloneHasOneHealthTwoDamageTwoRangeAndNoBaseRevival()
        {
            Begin();Assert.IsTrue((bool)Call("CreateAnikuClone",Clock(owner)));var c=clones.Single();Assert.AreEqual(1,c.CurrentHealth);Assert.AreEqual(2,c.BaseStats.Attack);Assert.AreEqual(2,c.BaseStats.AttackRange);
            Assert.AreEqual(0,c.BaseStats.EnergyMax);Assert.AreEqual(0,c.BaseStats.RevivesPerCombat);var badges=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(c,badges);CollectionAssert.AreEqual(new[]{RuleEffectId.Clone},badges.Select(b=>b.Effect));
            sim.CollectActorEffectBadges(owner,badges);Assert.IsFalse(badges.Any(b=>b.Effect==RuleEffectId.Clone));c.ApplyDamage(100);sim.Step(.1f);Assert.IsFalse(c.IsReviving);
        }
        [Test] public void TotemTrickRevivesOwnerTwiceAtHalfAndCloneOnceAtOneHealth()
        {
            Begin(0);Call("CreateAnikuClone",Clock(owner));var clone=clones.Single();
            for(int i=0;i<2;i++){owner.ApplyDamage(1000);sim.Step(.1f);Assert.IsTrue(owner.IsReviving);sim.Step(.2f);Assert.AreEqual(33,owner.CurrentHealth);}
            owner.ApplyDamage(1000);sim.Step(.1f);Assert.IsFalse(owner.IsReviving);clone.ApplyDamage(10);sim.Step(.1f);Assert.IsTrue(clone.IsReviving);
            var badges=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(clone,badges);Assert.IsTrue(badges.Any(b=>b.Effect==RuleEffectId.Clone));
            sim.Step(.2f);Assert.AreEqual(1,clone.CurrentHealth);clone.ApplyDamage(10);sim.Step(.1f);Assert.IsFalse(clone.IsReviving);
        }
        [TestCase(false)] [TestCase(true)] public void BounceKeepsEightyPercentAndCreditsOneEnergyInEveryRoster(bool eronya)
        {
            Begin(1,eronya);var first=root.GetComponentsInChildren<BattleUnit>().Single(u=>u.UnitId=="enemy");var next=Spawn("bounce",BoardSide.Red,3,4,new UnitStats(100,0));
            // Add the receiver through the real summon-free actor list by beginning the combat with all units again.
            sim.Stop();sim.Begin(root.GetComponentsInChildren<BattleUnit>());int bounces=0;sim.ProjectileBounced+=(u,a,b,t)=>{if(u==owner)bounces++;};
            Call("QueueImpact",Clock(owner),first,4,"anuik",false);sim.Step(2);Assert.AreEqual(96m,first.PreciseHealth);Assert.AreEqual(96.8m,next.PreciseHealth);Assert.AreEqual(1,bounces);Assert.AreEqual(1,owner.Energy);
        }
        [Test] public void CloneBounceDoesOneDamageAndNeverCreatesItsOwnClone()
        {
            Begin(1);var first=root.GetComponentsInChildren<BattleUnit>().Single(u=>u.UnitId=="enemy");var next=Spawn("bounce",BoardSide.Red,3,4,new UnitStats(100,0));sim.Stop();sim.Begin(root.GetComponentsInChildren<BattleUnit>());
            Call("CreateAnikuClone",Clock(owner));var clone=clones.Single();Assert.IsFalse((bool)Call("CanCreateAnikuClone",Clock(clone)));Call("QueueImpact",Clock(clone),first,2,"anuik",false);sim.Step(2);
            Assert.AreEqual(98m,first.PreciseHealth);Assert.AreEqual(99m,next.PreciseHealth);
        }
        [TestCase(false)] [TestCase(true)] public void FinalDefeatExplodesInDiamondAndCloneUsesHalfPayload(bool clone)
        {
            // A surviving ally keeps the round clock running after Aniku's final defeat.
            if (!clone) Spawn("ally", BoardSide.Blue, 5, 9, new UnitStats(100, 0));
            Begin(2);var originalEnemy=root.GetComponentsInChildren<BattleUnit>().Single(u=>u.UnitId=="enemy");Call("Reposition",Clock(originalEnemy),board.GetCell(0,0),true);BattleUnit caster=owner;if(clone){Call("CreateAnikuClone",Clock(owner));caster=clones.Single();}
            var center=caster.CurrentCell;var inside=Spawn("inside",BoardSide.Red,center.X,center.Y-1,new UnitStats(100,0));var diagonal=Spawn("outside",BoardSide.Red,center.X+2,center.Y-2,new UnitStats(100,0));
            // Newly authored targets join before the next Begin; preserve clone identity for this acceptance case.
            var list=(IList)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);var type=typeof(CombatSimulation).GetNestedType("ActorClock",BindingFlags.NonPublic);
            foreach(var unit in new[]{inside,diagonal}){var clock=Activator.CreateInstance(type);type.GetField("Unit").SetValue(clock,unit);type.GetField("UnitResetVersion").SetValue(clock,unit.CombatResetVersion);type.GetField("LastCell").SetValue(clock,unit.CurrentCell);list.Add(clock);}
            int bursts=0;sim.AreaEffect+=(u,id,cells)=>{if(u==caster&&id=="anuik-revive-impact"){bursts++;Assert.IsTrue(cells.Contains(inside.CurrentCell));Assert.IsFalse(cells.Contains(diagonal.CurrentCell));}};
            if(!clone){caster.ApplyDamage(1000);sim.Step(.1f);Assert.IsTrue(caster.IsReviving);Assert.AreEqual(0,bursts);sim.Step(.2f);}
            caster.ApplyDamage(1000);sim.Step(.1f);Assert.AreEqual(1,bursts);Assert.AreEqual(clone?95:90,inside.CurrentHealth);Assert.AreEqual(100,diagonal.CurrentHealth);Assert.IsTrue(inside.IsStunned);
            Assert.AreEqual(center.Y - (clone ? 2 : 3), inside.CurrentCell.Y);
            Assert.IsFalse(sim.Finished, "The round must still be active while measuring stun.");
            sim.Step(clone ? .9f : 1.9f);
            Assert.IsTrue(inside.IsStunned);
            sim.Step(.1f);
            Assert.IsFalse(inside.IsStunned);
        }
    }
}
