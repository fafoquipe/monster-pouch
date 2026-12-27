using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class FloruReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,enemy;readonly List<BattleUnit> summons=new List<BattleUnit>();
        [SetUp] public void Setup(){root=new GameObject("floru-daisy-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();summons.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        // Keep both independent sources covered. The inspector assets override the
        // documented roster's balance without changing effect or purchase identifiers.
        static UnitDefinition Definition(bool authored) => authored
            ? Resources.Load<CharacterDefinition>("MonsterPouch/Characters/flo/Character").CreateRuntimeDefinition()
            : DocumentedRoster.CreateFlo();
        void Begin(int trick=-1,bool eronya=false,bool authored=true)
        {
            var d=Definition(authored);var own=new OwnedUnit(d);if(trick>=0)own.Tricks[trick]=true;
            source=Spawn("floru",BoardSide.Blue,2,6,UnitStats.FromDefinition(d,own));enemy=Spawn("enemy",BoardSide.Red,2,1,new UnitStats(1000,0));
            if(eronya){var observer=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");observer.Damage=0;observer.MaxHealth=1000;Spawn("eronya-observer",BoardSide.Red,5,0,UnitStats.FromDefinition(observer));}
        }
        void Start()
        {sim=new CombatSimulation(board,12,0);sim.Summoned+=(unit,d)=>summons.Add(unit);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Cast(){source.AddEnergy(20);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),enemy));}
        [TestCase(false,4)] [TestCase(true,3)]
        public void BothRostersKeepIdsAndEditableDiamondAreasWithoutOpeningEnergy(bool authored,int radius)
        {
            var d=Definition(authored);Assert.AreEqual("flo-flower",d.BaseAbility.Id);Assert.AreEqual(FloruReworkDefinition.Main,d.BaseAbility.EffectId);
            Assert.AreEqual("flo-full-energy",d.Tricks[1].Id);Assert.AreEqual(FloruReworkDefinition.Expanded,d.Tricks[1].EffectId);Assert.AreEqual(AbilityAreaShape.Diamond,d.BaseAbility.Area.Shape);Assert.AreEqual(2,d.BaseAbility.Area.DiamondRadius);Assert.AreEqual(radius,d.Tricks[1].Area.DiamondRadius);
            foreach(var a in new[]{d.BaseAbility}.Concat(d.Tricks))foreach(bool spanish in new[]{true,false}){string text=AbilitySummaryDescriptions.Describe(a,d,spanish);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Contains("("),text);}
            Begin(1,authored:authored);Start();Assert.AreEqual(0,source.Energy);Assert.IsFalse(source.BaseStats.HasEffect("flo-full-energy"));
        }
        [TestCase(false,false,25,20)] [TestCase(true,false,25,20)]
        [TestCase(false,true,15,30)] [TestCase(true,true,15,30)]
        public void ActualCastCreatesDaisyAndItsDestructionHealsOnlyDiamondTwoOnce(bool eronya,bool authored,int health,int heal)
        {
            Begin(-1,eronya,authored);var inside=Spawn("inside",BoardSide.Blue,3,4,new UnitStats(100,0));var outside=Spawn("outside",BoardSide.Blue,4,4,new UnitStats(100,0));Start();inside.ApplyDamage(50);outside.ApplyDamage(50);
            Cast();sim.Step(.4f);Assert.IsEmpty(summons);sim.Step(.1f);var flower=summons.Single();Assert.AreEqual(health,flower.CurrentHealth);Assert.IsTrue(flower.IsCombatSummon);Assert.AreEqual(board.GetCell(2,5),flower.CurrentCell);
            int bursts=0;sim.AreaEffect+=(actor,id,cells)=>{if(id=="floru-daisy-bloom"){bursts++;Assert.IsTrue(cells.Contains(inside.CurrentCell));Assert.IsFalse(cells.Contains(outside.CurrentCell));Assert.AreEqual(13,cells.Length);}};
            Call("DirectDamage",Clock(enemy),Clock(flower),50);sim.Step(.1f);Assert.AreEqual(50+heal,inside.CurrentHealth);Assert.AreEqual(50,outside.CurrentHealth);Assert.AreEqual(1,bursts);Assert.IsNull(flower.CurrentCell);
            sim.Step(.3f);Assert.AreEqual(50+heal,inside.CurrentHealth);Assert.AreEqual(1,bursts);
        }
        [TestCase(false,30)] [TestCase(true,40)]
        public void FirstTrickStillHealsAfterFloruDies(bool authored,int heal)
        {
            Begin(0,authored:authored);var ally=Spawn("ally",BoardSide.Blue,3,5,new UnitStats(100,0));Start();ally.ApplyDamage(50);Cast();sim.Step(.5f);var flower=summons.Single();
            source.ApplyDamage(10000);sim.Step(.1f);Assert.IsFalse(source.IsAlive);Call("DirectDamage",Clock(enemy),Clock(flower),50);sim.Step(.1f);Assert.AreEqual(50+heal,ally.CurrentHealth);
        }
        [TestCase(false,4,20)] [TestCase(true,3,30)]
        public void SecondTrickUsesEditableDiamondWithoutGivingStartingEnergy(bool authored,int radius,int heal)
        {
            Begin(1,authored:authored);
            var inside=Spawn("inside",BoardSide.Blue,5,8-radius,new UnitStats(100,0));
            var outside=Spawn("outside",BoardSide.Blue,5,7-radius,new UnitStats(100,0));Start();inside.ApplyDamage(50);outside.ApplyDamage(50);Assert.AreEqual(0,source.Energy);Cast();sim.Step(.5f);var flower=summons.Single();
            BoardCell[] captured=null;sim.AreaEffect+=(a,id,cells)=>{if(id=="floru-daisy-bloom")captured=cells;};Call("DirectDamage",Clock(enemy),Clock(flower),50);sim.Step(.1f);
            Assert.AreEqual(50+heal,inside.CurrentHealth);Assert.AreEqual(50,outside.CurrentHealth);CollectionAssert.AreEquivalent(board.GetAllCells().Where(c=>Math.Abs(c.X-2)+Math.Abs(c.Y-5)<=radius),captured);
        }
        [TestCase(false,5)] [TestCase(true,1)]
        public void ThirdTrickProtectsDaisyForExactlyTwoSeconds(bool authored,int health)
        {
            Begin(2,authored:authored);Start();Cast();sim.Step(.5f);var flower=summons.Single();Assert.AreEqual(health,flower.CurrentHealth);
            Call("DirectDamage",Clock(enemy),Clock(flower),2);Assert.AreEqual(health,flower.CurrentHealth);sim.Step(1.9f);Call("DirectDamage",Clock(enemy),Clock(flower),2);Assert.AreEqual(health,flower.CurrentHealth);
            var icons=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(flower,icons);Assert.IsTrue(icons.Any(i=>i.Effect==RuleEffectId.Invulnerable));Assert.IsFalse(icons.Any(i=>i.Effect==RuleEffectId.Clone));
            sim.Step(.1f);sim.CollectActorEffectBadges(flower,icons);
            Assert.IsFalse(icons.Any(i=>i.Effect==RuleEffectId.Invulnerable));
            Call("DirectDamage",Clock(enemy),Clock(flower),Math.Min(health,2));
            Assert.AreEqual(Math.Max(0,health-2),flower.CurrentHealth);
            Assert.AreEqual(health>2,flower.IsAlive);
        }
        [Test] public void DefeatDuringExtractionDoesNotLeaveAnUnownedFlower()
        {Begin();Spawn("ally",BoardSide.Blue,3,6,new UnitStats(100,0));Start();Cast();sim.Step(.3f);source.ApplyDamage(10000);sim.Step(.3f);Assert.IsEmpty(summons);Assert.IsEmpty(sim.CombatOnlyUnits);}
    }
}
