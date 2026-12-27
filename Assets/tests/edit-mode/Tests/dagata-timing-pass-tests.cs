using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
        public sealed class DagataTimingPassTests
    {
        GameObject root;
        BoardManager board;
        BoardWorldMapper mapper;
        MonsterUnit actor,enemy;
        CombatSimulation simulation;
        UnitDefinition definition;
        UnitPresentation view;
        Texture2D texture;
        Sprite[] frames;
        [SetUp]public void Setup()
        {
            root=new GameObject("dagata-timing");board=root.AddComponent<BoardManager>();board.BuildBoard();
            mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
        }
        [TearDown]public void Cleanup()
        {
            simulation?.Stop();Object.DestroyImmediate(root);
            if(frames!=null)foreach(var frame in frames)Object.DestroyImmediate(frame);
            if(texture!=null)Object.DestroyImmediate(texture);
        }
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static IEnumerable<TestCaseData> AdjacentCells()
        {
            foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)
                    if(dx!=0||dy!=0)yield return new TestCaseData(side,dx,dy);
        }
        void CreateAdjacent(BoardSide side,int dx,int dy,bool alternate=false)
        {
            var character=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/resources/MonsterPouch/Characters/dagata/Character.asset");
            Assert.NotNull(character);Assert.IsEmpty(character.Validate());
            definition=character.CreateRuntimeDefinition();
            definition.AttackInterval=.7f;definition.AttackWindup=.2f;
            var go=new GameObject("dagata");go.transform.SetParent(root.transform);
            actor=go.AddComponent<MonsterUnit>();actor.Initialize("dagata",side,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));
            Assert.IsTrue(board.TryOccupyCell(actor,2,4));
            var rival=side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
            go=new GameObject("enemy");go.transform.SetParent(root.transform);
            enemy=go.AddComponent<MonsterUnit>();enemy.Initialize("enemy",rival,new UnitStats(1000,0));enemy.IsPassiveTrainingTarget=true;
            Assert.IsTrue(board.TryOccupyCell(enemy,2+dx,4+dy));enemy.gameObject.SetActive(false);
            var units=new List<BattleUnit>{actor,enemy};
            if(alternate)
            {
                go=new GameObject("alternate");go.transform.SetParent(root.transform);
                var other=go.AddComponent<MonsterUnit>();other.Initialize("alternate",rival,new UnitStats(1000,0));other.IsPassiveTrainingTarget=true;
                Assert.IsTrue(board.TryOccupyCell(other,3,3));other.gameObject.SetActive(false);units.Add(other);
            }
            simulation=new CombatSimulation(board,1,0);simulation.Begin(units);
            foreach(var unit in units.Skip(1))unit.gameObject.SetActive(true);
        }
        [TestCaseSource(nameof(AdjacentCells))]
        public void BasicAttackHitsEveryValidAdjacentCellWithoutMoving(BoardSide side,int dx,int dy)
        {
            CreateAdjacent(side,dx,dy);var origin=actor.CurrentCell;
            Assert.AreEqual(1,actor.BaseStats.AttackRange);
            Assert.AreEqual(CombatTargetSelectionStatus.ReadyToAttack,CombatTargetSelector.SelectTarget(board,actor,new[]{enemy}).Status);
            int impacts=0;simulation.Impacted+=(source,target,damage)=>{if(source==actor&&target==enemy&&damage>0)impacts++;};
            simulation.Step(2.5f);
            Assert.GreaterOrEqual(impacts,2,"The basic attack must continue after its first contact.");
            Assert.AreSame(origin,actor.CurrentCell);Assert.IsNull(actor.ReservedCell);
            Assert.AreNotEqual(UnitState.Moving,actor.State);
        }
        [TestCaseSource(nameof(AdjacentCells))]
        public void NoEnergySuperIsUsedAgainstAnyValidAdjacentCell(BoardSide side,int dx,int dy)
        {
            CreateAdjacent(side,dx,dy);var origin=actor.CurrentCell;
            Assert.AreEqual(1,actor.BaseStats.AttackRange);
            Assert.AreEqual(0,actor.BaseStats.EnergyMax);
            Assert.AreEqual(CombatTargetSelectionStatus.ReadyToAttack,CombatTargetSelector.SelectTarget(board,actor,new[]{enemy}).Status);
            int releases=0;simulation.AbilityUsed+=(unit,effect)=>{if(unit==actor&&effect=="dagata-doble-ascua")releases++;};
            Assert.AreEqual(0,actor.AddEnergy(100));simulation.Step(2.5f);
            Assert.AreEqual(0,releases);Assert.Less(enemy.PreciseHealth,1000m);
            Assert.AreSame(origin,actor.CurrentCell);Assert.IsNull(actor.ReservedCell);
        }
        [Test] public void BasicAttackRejectsTargetThatLeavesRangeDuringPreparation()
        {
            CreateAdjacent(BoardSide.Blue,1,1);
            simulation.Step(.1f);
            Assert.IsTrue(board.TryRepositionUnit(enemy,board.GetCell(4,4)));
            simulation.Step(1f);Assert.AreEqual(1000m,enemy.PreciseHealth);
        }
        [TestCase("inactive")] [TestCase("released-cell")]
        public void BasicAttackRejectsTargetWithInvalidBoardState(string invalidation)
        {
            CreateAdjacent(BoardSide.Blue,0,-1);
            simulation.Step(.1f);
            if(invalidation=="inactive")enemy.gameObject.SetActive(false);
            else Assert.IsTrue(board.ReleaseUnit(enemy));
            simulation.Step(1.2f);Assert.AreEqual(1000m,enemy.PreciseHealth);Assert.IsNull(simulation.CurrentTarget(actor));
        }
        [Test] public void AfterLandingDagataCanUseBasicAttackAgainstDiagonalTarget()
        {
            var character=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/resources/MonsterPouch/Characters/dagata/Character.asset");
            Assert.NotNull(character);definition=character.CreateRuntimeDefinition();
            var go=new GameObject("dagata");go.transform.SetParent(root.transform);actor=go.AddComponent<MonsterUnit>();
            actor.Initialize("dagata",BoardSide.Blue,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));actor.IsPassiveTrainingTarget=true;
            Assert.IsTrue(board.TryOccupyCell(actor,2,6));
            go=new GameObject("enemy");go.transform.SetParent(root.transform);enemy=go.AddComponent<MonsterUnit>();
            enemy.Initialize("enemy",BoardSide.Red,new UnitStats(1000,0));enemy.IsPassiveTrainingTarget=true;
            Assert.IsTrue(board.TryOccupyCell(enemy,2,2));
            simulation=new CombatSimulation(board,1,0);simulation.Begin(new[]{actor,enemy});
            Assert.IsTrue(simulation.CaptureDagataJump(actor).Active);
            for(int i=0;i<100&&simulation.CaptureDagataJump(actor).Active;i++)simulation.Step(.1f);
            Assert.IsFalse(simulation.CaptureDagataJump(actor).Active);Assert.IsNull(actor.ReservedCell);
            var origin=actor.CurrentCell;Assert.AreSame(actor,origin.OccupiedBy);
            Assert.IsTrue(board.TryRepositionUnit(enemy,board.GetCell(origin.X+1,origin.Y-1)));
            Assert.IsTrue(CombatTargetSelector.IsInAttackRange(origin,enemy.CurrentCell,actor.BaseStats.AttackRange));
            actor.IsPassiveTrainingTarget=false;
            for(int i=0;i<30&&enemy.PreciseHealth==1000m;i++)simulation.Step(.1f);
            Assert.AreEqual(1000m-actor.BaseStats.Attack,enemy.PreciseHealth);
            Assert.AreSame(origin,actor.CurrentCell);Assert.AreNotEqual(UnitState.Moving,actor.State);
        }
        [Test] public void DagataContinuesAgainstDiagonalReplacementAfterFirstTargetFalls()
        {
            CreateAdjacent(BoardSide.Blue,0,-1,true);var other=(BattleUnit)board.GetCell(3,3).OccupiedBy;
            enemy.ApplyDamage(999);
            for(int i=0;i<30&&enemy.IsAlive;i++)simulation.Step(.1f);
            Assert.IsFalse(enemy.IsAlive,"The first basic attack must resolve before retargeting.");
            Assert.IsFalse(simulation.CaptureDagataJump(actor).Active,"No kill-jump Trick is purchased and the replacement is nearby.");
            for(int i=0;i<80&&other.PreciseHealth==1000m;i++)simulation.Step(.1f);
            Assert.AreEqual(1000m-actor.BaseStats.Attack,other.PreciseHealth);
            Assert.AreSame(actor,actor.CurrentCell.OccupiedBy);Assert.IsNull(actor.ReservedCell);
            Assert.AreNotEqual(UnitState.Moving,actor.State);
        }
        [Test] public void BasicAttacksContinueAgainstDiagonalReplacementAfterFirstTargetFalls()
        {
            CreateAdjacent(BoardSide.Blue,0,-1,true);
            var other=(BattleUnit)board.GetCell(3,3).OccupiedBy;enemy.ApplyDamage(999);
            int impacts=0;simulation.Impacted+=(source,target,damage)=>{if(source==actor&&target==other&&damage>0)impacts++;};
            for(int i=0;i<80&&impacts<2;i++)simulation.Step(.1f);
            Assert.IsFalse(enemy.IsAlive);Assert.GreaterOrEqual(impacts,2,"The replacement must receive repeated basic attacks.");
            Assert.AreSame(other,simulation.CurrentTarget(actor));
            Assert.AreSame(actor,actor.CurrentCell.OccupiedBy);Assert.IsNull(actor.ReservedCell);Assert.AreNotEqual(UnitState.Moving,actor.State);
        }
        void Create(bool zeroJump=false,float[] jumpPhases=null)
        {
            definition=EronyaRoster.CreateAll().Single(d=>d.Id=="dagata");
            definition.AttackInterval=.7f;definition.AttackWindup=.2f;definition.AttackHold=.08f;definition.AttackRecovery=.12f;
            var phases=jumpPhases??new[]{zeroJump?0:.2f,zeroJump?0:.4f,zeroJump?0:.1f,zeroJump?0:.2f};
            definition.PassiveAbility.Parameters=new[]{P("castDuration",phases[0]),P("travelDuration",phases[1]),P("holdDuration",phases[2]),P("recoveryDuration",phases[3])};
            var owned=new OwnedUnit(definition);owned.Tricks[0]=owned.Tricks[1]=true;
            var go=new GameObject("dagata");go.transform.SetParent(root.transform);actor=go.AddComponent<MonsterUnit>();
            actor.Initialize("dagata",BoardSide.Blue,UnitStats.FromDefinition(definition,owned));board.TryOccupyCell(actor,2,6);
            go=new GameObject("enemy");go.transform.SetParent(root.transform);enemy=go.AddComponent<MonsterUnit>();
            enemy.Initialize("enemy",BoardSide.Red,new UnitStats(10000,0));enemy.IsPassiveTrainingTarget=true;board.TryOccupyCell(enemy,2,2);
            simulation=new CombatSimulation(board,1,0);simulation.Begin(new[]{actor,enemy});
        }
        void CreateView()
        {
            texture=new Texture2D(4,1);frames=new Sprite[4];
            for(int i=0;i<4;i++)frames[i]=Sprite.Create(texture,new Rect(i,0,1,1),new Vector2(.5f,0),1);
            var art=new UnitArt{Id="dagata",ReferencePixelWidth=1,VitalsHeadAnchor=Vector2.up,TravelMotion=UnitTravelMotion.WholeBodyHop};
            for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{
                Idle=new[]{frames[3]},Attack=new[]{frames[0],frames[1],frames[2]},Special=new[]{frames[0],frames[1],frames[2]},
                HopLeft=new[]{frames[0],frames[1],frames[2]},OpeningJump=new[]{frames[0],frames[1],frames[2]},AttackContactFrame=1};
            view=actor.gameObject.AddComponent<UnitPresentation>();view.Configure(actor,mapper,art);view.SnapToCell();
            view.BindActionPreparation(()=>simulation.CaptureActionPreparation(actor),definition.BaseAbility?.EffectId);
            view.BindDagataTiming(()=>simulation.Elapsed,()=>simulation.CaptureDagataJump(actor));
        }
        [Test]public void JumpCommitsAndGrantsInvisibilityOnlyAtLandingThenReleasesRecovery()
        {
            Create();var start=simulation.CaptureDagataJump(actor);Assert.IsTrue(start.Active);
            Assert.AreSame(start.From,actor.CurrentCell);Assert.AreSame(start.To,actor.ReservedCell);Assert.AreEqual(0,actor.EronyaShieldDisplay);
            Assert.IsFalse(actor.IsFlying);Assert.IsFalse(actor.IsInvisible);
            simulation.Step(.5f);Assert.AreSame(start.From,actor.CurrentCell);Assert.AreEqual(0,actor.EronyaShieldDisplay);
            simulation.Step(.1f);Assert.AreSame(start.To,actor.CurrentCell);Assert.IsNull(actor.ReservedCell);
            Assert.AreEqual(0,actor.EronyaShieldDisplay);Assert.IsTrue(simulation.CaptureDagataJump(actor).Active);
            simulation.Step(.2f);Assert.IsTrue(simulation.CaptureDagataJump(actor).Active);
            simulation.Step(.1f);Assert.IsFalse(simulation.CaptureDagataJump(actor).Active);
            Assert.IsFalse(actor.IsFlying);Assert.IsTrue(actor.IsInvisible);
        }
        [TestCase("root")][TestCase("stun")][TestCase("death")][TestCase("reset")][TestCase("target-death")]
        [TestCase("disable")][TestCase("displaced")]
        public void InterruptedJumpNeverCommitsOrGrantsItsLandingReward(string reason)
        {
            Create();var start=simulation.CaptureDagataJump(actor);simulation.Step(reason=="death"||reason=="displaced"?.1f:.3f);
            if(reason=="root")typeof(BattleUnit).GetProperty("IsRooted").SetValue(actor,true);
            if(reason=="stun")typeof(BattleUnit).GetProperty("IsStunned").SetValue(actor,true);
            if(reason=="death")actor.ApplyDamage(10000);
            if(reason=="disable")actor.gameObject.SetActive(false);
            if(reason=="displaced")Assert.IsTrue(board.TryRepositionUnit(actor,board.GetCell(0,6)));
            if(reason=="reset")
            {
                actor.ResetForCombat();Assert.IsFalse(simulation.CaptureDagataJump(actor).Active);
                simulation.Step(.1f);var fresh=simulation.CaptureDagataJump(actor);
                Assert.IsTrue(fresh.Active);Assert.AreNotEqual(start.ResetVersion,fresh.ResetVersion);
                Assert.AreEqual(0,actor.EronyaShieldDisplay);Assert.AreSame(start.From,actor.CurrentCell);
                return;
            }
            if(reason=="target-death")enemy.ApplyDamage(10000);
            simulation.Step(.1f);
            Assert.IsFalse(ReferenceEquals(actor.CurrentCell,start.To));
            Assert.IsFalse(ReferenceEquals(start.To.ReservedBy,actor));Assert.AreEqual(0,actor.EronyaShieldDisplay);
        }
        [Test]public void ZeroJumpPhasesLandOnceWithoutInventingFlightOrAPause()
        {
            Create(true);Assert.IsFalse(simulation.CaptureDagataJump(actor).Active);Assert.IsNull(actor.ReservedCell);
            Assert.AreEqual(0,actor.EronyaShieldDisplay);Assert.IsFalse(actor.IsFlying);
            simulation.Step(.1f);Assert.AreEqual(0,actor.EronyaShieldDisplay);
        }
        [Test]public void JumpDrawingSamplesSimulationAndStopsAdvancingWhenSimulationStops()
        {
            Create();CreateView();view.AdvancePresentation(0);Assert.AreSame(frames[0],view.Renderer.sprite);
            Vector3 initial=view.VisualRoot.position;view.AdvancePresentation(99);Assert.AreEqual(initial,view.VisualRoot.position);
            simulation.Step(.4f);view.AdvancePresentation(0);Assert.AreSame(frames[1],view.Renderer.sprite);
            Vector3 midway=view.VisualRoot.position;view.AdvancePresentation(99);Assert.AreEqual(midway,view.VisualRoot.position);
            simulation.Step(.2f);view.AdvancePresentation(0);Assert.AreSame(frames[2],view.Renderer.sprite);
            actor.IsPassiveTrainingTarget=true;simulation.Step(.3f);view.AdvancePresentation(0);
            Assert.AreSame(frames[3],view.Renderer.sprite);Assert.IsFalse(view.IsPresentingDisplacement);
            Assert.AreEqual(Vector3.zero,view.VisualRoot.localPosition);
        }
        [Test]public void BasicUsesEditedPreparationAndKeepsTheExistingCadence()
        {
            Create(true);int before=enemy.CurrentHealth;
            simulation.Step(.1f);Assert.AreEqual(before,enemy.CurrentHealth);
            simulation.Step(.1f);Assert.AreEqual(before,enemy.CurrentHealth);
            simulation.Step(.1f);Assert.AreEqual(before-actor.BaseStats.Attack,enemy.CurrentHealth);
            simulation.Step(.1f);Assert.AreEqual(before-2*actor.BaseStats.Attack,enemy.CurrentHealth);
            simulation.Step(.1f);Assert.AreEqual(before-3*actor.BaseStats.Attack,enemy.CurrentHealth);
            simulation.Step(.4f);Assert.AreEqual(before-3*actor.BaseStats.Attack,enemy.CurrentHealth);
            simulation.Step(.1f);Assert.AreEqual(before-4*actor.BaseStats.Attack,enemy.CurrentHealth,"After the burst, the next ordinary basic keeps its cadence.");
        }
        [Test]public void DagataHasNoEnergySuperAndContinuesWithBasicAttacks()
        {
            Create(true);Assert.AreEqual(0,actor.BaseStats.EnergyMax);Assert.AreEqual(0,actor.AddEnergy(100));
            int releases=0;simulation.AbilityUsed+=(unit,effect)=>{if(unit==actor&&effect=="dagata-doble-ascua")releases++;};
            simulation.Step(1f);Assert.AreEqual(0,releases);Assert.Less(enemy.CurrentHealth,10000);
        }
        [Test]public void EditedPassiveValuesReachTheActualJumpTimeline()
        {
            Create(jumpPhases:new[]{.3f,.8f,.2f,.4f});
            var start=simulation.CaptureDagataJump(actor);
            Assert.IsTrue(start.Active);
            Assert.AreEqual(3,start.Timing.Depart-start.Timing.Start);
            Assert.AreEqual(8,start.Timing.Land-start.Timing.Depart);
            Assert.AreEqual(2,start.Timing.Recover-start.Timing.Land);
            Assert.AreEqual(4,start.Timing.End-start.Timing.Recover);
            simulation.Step(1f);Assert.AreSame(start.From,actor.CurrentCell);Assert.AreEqual(0,actor.EronyaShieldDisplay);
            simulation.Step(.1f);Assert.AreSame(start.To,actor.CurrentCell);Assert.AreEqual(0,actor.EronyaShieldDisplay);
            simulation.Step(.5f);Assert.IsTrue(simulation.CaptureDagataJump(actor).Active);
            simulation.Step(.1f);Assert.IsFalse(simulation.CaptureDagataJump(actor).Active);
        }
        [Test]public void EveryJumpPhaseIsEditableIncludingExplicitZero()
        {
            var effect=new TrickDefinition{EffectId="dagata-entrada-entre-humo",Parameters=new[]{P("castDuration",0),P("travelDuration",.71f),P("holdDuration",.11f),P("recoveryDuration",.21f)}};
            var values=EronyaAbilityParameters.Resolve(effect).ToDictionary(p=>p.Key,p=>p.Value);
            Assert.AreEqual(0,values["castDuration"]);Assert.AreEqual(.8f,values["travelDuration"]);
            Assert.AreEqual(.2f,values["holdDuration"]);Assert.AreEqual(.3f,values["recoveryDuration"]);
        }
    }
}
