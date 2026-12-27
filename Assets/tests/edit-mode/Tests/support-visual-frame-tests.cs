using System;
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
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class SupportVisualFrameTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        readonly List<GameObject> objects=new List<GameObject>();
        readonly List<BoardCell> cells=new List<BoardCell>();
        BoardManager board;CombatSimulation sim;
        [SetUp]public void Setup()
        {
            var go=new GameObject("support-frame-board");objects.Add(go);
            board=go.AddComponent<BoardManager>();board.BuildBoard();
        }
        [TearDown]public void Cleanup()
        {sim?.Stop();foreach(var go in objects)if(go!=null)Object.DestroyImmediate(go);objects.Clear();}
        BattleUnit Unit(UnitDefinition definition,int x,int y,BoardSide side=BoardSide.Blue,params int[] tricks)
        {
            var go=new GameObject(definition.Id+objects.Count);objects.Add(go);
            var owned=new OwnedUnit(definition);foreach(int i in tricks)owned.Tricks[i]=true;
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(go.name,side,UnitStats.FromDefinition(definition,owned));
            Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
        }
        BattleUnit Ally(int x,int y,BoardSide side=BoardSide.Blue)=>Unit(new UnitDefinition
        {Id="support-target",MaxHealth=1000,Damage=0,AttackRange=99,AttackInterval=100,MoveInterval=100},x,y,side);
        object Actor(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(sim))
            .Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        void Begin(params BattleUnit[] units)
        {
            sim=new CombatSimulation(board);sim.Begin(units);
            foreach(var unit in units)
            {
                var actor=Actor(unit);actor.GetType().GetField("NextMove").SetValue(actor,99999);
                actor.GetType().GetField("NextAttack").SetValue(actor,99999);
            }
        }
        void Cast(string method,BattleUnit unit)=>typeof(CombatSimulation).GetMethod(method,Private).Invoke(sim,new[]{Actor(unit)});

        [TestCase(false,2,7,9)] [TestCase(true,2,7,13)]
        [TestCase(false,0,9,4)] [TestCase(true,0,9,6)]
        public void PokrakFootprintUsesResolvedCastAndClipsEdges(bool expanded,int x,int y,int expected)
        {
            var caster=Unit(DocumentedRoster.CreatePokrak(),x,y,BoardSide.Blue,expanded?new[]{0}:Array.Empty<int>());
            var enemy=Ally(5,0,BoardSide.Red);Begin(caster,enemy);Cast("CastPokrakBubbles",caster);
            sim.CollectPokrakSupportCells(cells);
            Assert.AreEqual(expected,cells.Count);Assert.AreEqual(expected,cells.Distinct().Count());
            Assert.IsTrue(cells.All(c=>c!=null&&board.GetCell(c.X,c.Y)==c));
        }
        [Test]public void EditedCrossRemainsAtCastLocationAndExpiresWithItsLastRecipient()
        {
            var definition=DocumentedRoster.CreatePokrak();
            definition.BaseAbility.Area=new AbilityAreaDefinition
            {Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=2};
            var caster=Unit(definition,2,6);var ally=Ally(2,7);var enemy=Ally(5,0,BoardSide.Red);
            Begin(caster,ally,enemy);Cast("CastPokrakBubbles",caster);sim.CollectPokrakSupportCells(cells);
            var original=cells.ToArray();Assert.AreEqual(3,cells.Count);
            Assert.IsTrue(board.TryRepositionUnit(ally,board.GetCell(0,3)));
            caster.ApplyDamage(1000);sim.CollectPokrakSupportCells(cells);
            CollectionAssert.AreEquivalent(original,cells,"Released protection follows the recipient; its cast footprint stays fixed.");
            sim.Step(3.1f);sim.CollectPokrakSupportCells(cells);Assert.IsEmpty(cells);
        }
        [Test]public void RepeatedReadsNeverApplyDamageEnergyOrAdditionalAreaEventsAndStopClearsImmediately()
        {
            var caster=Unit(DocumentedRoster.CreatePokrak(),2,7);var ally=Ally(2,6);var enemy=Ally(5,0,BoardSide.Red);
            Begin(caster,ally,enemy);int events=0;sim.AreaEffect+=(u,k,c)=>events++;
            Cast("CastPokrakBubbles",caster);int released=events,health=ally.CurrentHealth;float energy=caster.Energy;
            for(int i=0;i<1000;i++){sim.CollectPokrakSupportCells(cells);sim.HasSeryaSharedFlame(ally);}
            Assert.AreEqual(released,events);Assert.AreEqual(health,ally.CurrentHealth);Assert.AreEqual(energy,caster.Energy);
            ally.ResetForCombat();caster.ResetForCombat();sim.CollectPokrakSupportCells(cells);Assert.IsEmpty(cells);
            sim.Stop();sim.CollectPokrakSupportCells(cells);Assert.IsEmpty(cells);
        }
        [Test]public void OverlappingCastsShareOneVisualPerCellAndRecipientDeathRemovesOnlyItsCast()
        {
            var first=Unit(DocumentedRoster.CreatePokrak(),1,7);var second=Unit(DocumentedRoster.CreatePokrak(),3,7);
            var ally=Ally(2,7);var enemy=Ally(5,0,BoardSide.Red);Begin(first,second,ally,enemy);
            Cast("CastPokrakBubbles",first);Cast("CastPokrakBubbles",second);
            sim.CollectPokrakSupportCells(cells);Assert.AreEqual(15,cells.Count);Assert.AreEqual(cells.Count,cells.Distinct().Count());
            first.ApplyDamage(1000);ally.ApplyDamage(1000);sim.CollectPokrakSupportCells(cells);Assert.AreEqual(9,cells.Count);
        }
        [Test]public void SeryaEmpowermentReadsActualRecordsWithoutBurningAlliesAndRetiresOnExpiryResetDeathStop()
        {
            var serya=Unit(EronyaRoster.CreateAll().Single(d=>d.Id=="serya"),2,7);
            var ally=Ally(2,6);var enemy=Ally(5,0,BoardSide.Red);Begin(serya,ally,enemy);
            Assert.IsFalse(sim.HasSeryaSharedFlame(ally));Cast("SeryaShareFlame",serya);
            int health=ally.CurrentHealth;Assert.IsTrue(sim.HasSeryaSharedFlame(serya));Assert.IsTrue(sim.HasSeryaSharedFlame(ally));
            for(int i=0;i<1000;i++)Assert.IsTrue(sim.HasSeryaSharedFlame(ally));
            Assert.AreEqual(health,ally.CurrentHealth);
            sim.Step(5.1f);Assert.IsFalse(sim.HasSeryaSharedFlame(ally));
            Cast("SeryaShareFlame",serya);Assert.IsTrue(sim.HasSeryaSharedFlame(ally));
            ally.ResetForCombat();Assert.IsFalse(sim.HasSeryaSharedFlame(ally));
            Assert.IsTrue(sim.HasSeryaSharedFlame(serya));serya.ApplyDamage(1000);Assert.IsFalse(sim.HasSeryaSharedFlame(serya));
            sim.Stop();Assert.IsFalse(sim.HasSeryaSharedFlame(serya));
        }
        [Test]public void ToxicParticlesStayWithinFivePercentHeadMarginAndRenewAcrossCycles()
        {
            var positions=new HashSet<Vector2>();
            for(int i=0;i<6;i++)for(int tick=0;tick<1000;tick++)
            {
                var p=StatusBodyParticles.Sample("toxic","victim",3,i,tick*.031f);
                Assert.LessOrEqual(p.Position.y+p.Size*p.Aspect*.5f,.5501f);
                Assert.That(p.Color.a,Is.InRange(0f,.901f));positions.Add(p.Position);
            }
            Assert.Greater(positions.Count,100);
        }
    }
}
