using System;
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

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class MineraReworkTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root; BoardManager board; CombatSimulation sim; BattleUnit miner, enemy;

        [SetUp] public void Setup(){root=new GameObject("minera-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();UnityEngine.Object.DestroyImmediate(root);}

        BattleUnit Spawn(string id,BoardSide side,UnitStats stats,int x,int y)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);
            Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
        }
        static void SetParameter(TrickDefinition trick,string key,float value)
        {
            var values=(trick.Parameters??Array.Empty<AbilityParameter>()).Where(p=>p.Key!=key).ToList();
            values.Add(new AbilityParameter{Key=key,Value=value});trick.Parameters=values.ToArray();
        }
        UnitDefinition Minera(float distance=0f,float entry=.2f,float exit=.2f,float moveInterval=.2f)
        {
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");Assert.NotNull(asset);
            var def=asset.CreateRuntimeDefinition();Assert.IsNull(def.BaseAbility);
            def.AttackInterval=.3f;def.AttackWindup=.1f;def.AttackHold=0;def.AttackRecovery=0;def.MoveInterval=moveInterval;
            SetParameter(def.PassiveAbility,"distance",distance);
            SetParameter(def.Tricks[0],"entryDuration",entry);SetParameter(def.Tricks[0],"exitDuration",exit);
            SetParameter(def.Tricks[1],"shield",10);
            // Exercise the current mine parameters independently of the edited roster.
            SetParameter(def.Tricks[2],"damage",5);SetParameter(def.Tricks[2],"duration",5);
            return def;
        }
        void Begin(UnitDefinition def,bool movement,bool heal,bool empowered,int enemyX,int enemyY,bool enemyFlying=false)
        {
            var owned=new OwnedUnit(def);owned.Tricks[0]=movement;owned.Tricks[1]=heal;owned.Tricks[2]=empowered;
            miner=Spawn("miner",BoardSide.Blue,UnitStats.FromDefinition(def,owned),2,7);
            enemy=Spawn("enemy",BoardSide.Red,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),enemyX,enemyY);
            enemy.IsPassiveTrainingTarget=true;
            sim=new CombatSimulation(board,1,0);sim.Begin(new[]{miner,enemy});
            if(enemyFlying)enemy.BeginFlight(1000f);
        }
        object Clock(BattleUnit unit)=>typeof(CombatSimulation).GetMethod("Clock",Private).Invoke(sim,new object[]{unit});
        object InvokeCore(string name,params object[] supplied)
        {
            var method=typeof(CombatSimulation).GetMethod(name,Private);var p=method.GetParameters();
            var args=p.Select(x=>x.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return method.Invoke(sim,args);
        }
        void Field(BattleUnit unit,string name,object value)=>Clock(unit).GetType().GetField(name).SetValue(Clock(unit),value);

        [Test] public void OpeningTunnelMovesFiveStraightCellsThenSurfacesWithoutMovementTrick()
        {
            var def=Minera(distance:5f);
            Begin(def,false,false,false,5,9,enemyFlying:true);
            var moves=new List<Vector2Int>();
            sim.Moved+=(unit,from,to)=>{if(unit==miner)moves.Add(new Vector2Int(to.X-from.X,to.Y-from.Y));};
            for(int i=0;i<80&&miner.CurrentCell.Y>2;i++)sim.Step(.1f);
            Assert.AreEqual(2,miner.CurrentCell.X);
            Assert.AreEqual(2,miner.CurrentCell.Y);
            Assert.AreEqual(5,moves.Count);
            Assert.IsTrue(moves.All(step=>step==new Vector2Int(0,-1)),"The opening route must stay straight.");
            Assert.IsFalse(miner.IsUnderground);
            Assert.IsNull(miner.ReservedCell);
            sim.Stop();miner.ResetForCombat();
            Assert.IsFalse(miner.IsUnderground);
            Assert.AreEqual(0,miner.UndergroundRemaining);
            Assert.AreEqual(miner.BaseStats.MaxHealth,miner.CurrentHealth,"Reset restores health; this fixture never took damage or enabled the shield Trick.");
            Assert.AreEqual(0,miner.Shield,"The opening passive does not grant the unequipped emergence-shield Trick.");
        }

        [Test] public void MovementTrickHasNoUndergroundTimeoutAndExitsWhenTargetBecomesReachable()
        {
            var def=Minera(distance:5f);
            Begin(def,true,false,false,3,2,enemyFlying:true);
            sim.Step(.3f);Assert.IsTrue(miner.IsUnderground);
            for(int i=0;i<40&&miner.CurrentCell.Y>2;i++)sim.Step(.1f);
            Assert.AreEqual(2,miner.CurrentCell.Y);
            sim.Step(5.5f);
            Assert.IsTrue(miner.IsUnderground,"Only the current travel step has a clock; being underground has no timeout.");
            Assert.AreEqual(0,miner.BurrowEntryRemaining);
            Assert.AreEqual(0,miner.BurrowExitRemaining);
            enemy.EndFlight();
            int attacks=0;sim.Attacked+=(source,target,projectile)=>{if(source==miner)attacks++;};
            sim.Step(.3f);
            Assert.IsFalse(miner.IsUnderground);
            Assert.GreaterOrEqual(attacks,1);
        }

        [Test] public void ChaseStepsAreAlwaysCardinalWhileUnderground()
        {
            var def=Minera(distance:0f);
            Begin(def,true,false,false,5,0);
            var steps=new List<(Vector2Int delta,bool underground)>();
            sim.Moved+=(unit,from,to)=>{if(unit==miner)steps.Add((new Vector2Int(to.X-from.X,to.Y-from.Y),miner.IsUnderground));};
            for(int i=0;i<60;i++)sim.Step(.1f);
            Assert.Greater(steps.Count,4);
            foreach(var step in steps)
            {
                Assert.AreEqual(1,Mathf.Abs(step.delta.x)+Mathf.Abs(step.delta.y));
                Assert.IsTrue(step.delta.x==0||step.delta.y==0);
                Assert.IsTrue(step.underground);
            }
        }

        [Test] public void EntryAndExitDurationsAreEditableAndExitGatesTheAttack()
        {
            var def=Minera(distance:0f,entry:.6f,exit:.5f,moveInterval:100f);
            Begin(def,true,false,false,5,0);
            Field(miner,"NextMove",100000);
            Assert.IsTrue((bool)InvokeCore("BeginMineraTunnel",Clock(miner)));
            sim.Step(.5f);
            Assert.IsFalse(miner.IsUnderground);
            Assert.Greater(miner.BurrowEntryRemaining,0f);
            sim.Step(.1f);
            Assert.IsTrue(miner.IsUnderground);
            Assert.AreEqual(0f,miner.BurrowEntryRemaining,.001f);
            Assert.IsTrue(board.TryRepositionUnit(enemy,board.GetCell(2,6)));
            int attacks=0;sim.Attacked+=(source,target,projectile)=>{if(source==miner)attacks++;};
            sim.Step(.1f);
            Assert.IsFalse(miner.IsUnderground);
            Assert.That(miner.BurrowExitRemaining,Is.EqualTo(.5f).Within(.11f));
            Assert.AreEqual(0,attacks,"The attack waits for the editable exit duration.");
            sim.Step(.4f);
            Assert.Greater(miner.BurrowExitRemaining,0f);
            Assert.AreEqual(0,attacks);
            sim.Step(.1f);
            Assert.AreEqual(0f,miner.BurrowExitRemaining);
            Assert.AreEqual(1,attacks);
        }

        [Test] public void NoEntryHealAndAbsorptionShieldIsGrantedOnlyWhenEmerging()
        {
            var def=Minera(distance:0f);
            Begin(def,true,true,false,5,0,enemyFlying:true);
            Field(miner,"NextMove",100000);
            int maximum=miner.BaseStats.MaxHealth;miner.ApplyDamage(20);
            Assert.IsTrue((bool)InvokeCore("BeginMineraTunnel",Clock(miner)));
            sim.Step(.3f);
            Assert.IsTrue(miner.IsUnderground);
            Assert.AreEqual(maximum-20,miner.CurrentHealth);Assert.AreEqual(0,miner.Shield);
            sim.Step(3f);
            Assert.AreEqual(maximum-20,miner.CurrentHealth,"Being underground does not heal.");
            InvokeCore("ExitMineraTunnel",Clock(miner),InvokeCore("EronyaGeotharStateFor",Clock(miner)));
            sim.Step(.1f); // Public Shield display is published from its ledger at the end of the simulation tick.
            Assert.AreEqual(10,miner.Shield);Assert.AreEqual(maximum-20,miner.CurrentHealth);
        }

        [Test] public void EmergenceShieldRequiresItsTrickAndDoesNotHeal()
        {
            var withoutHeal=Minera(distance:0f);
            Begin(withoutHeal,false,false,false,5,0,enemyFlying:true);
            Field(miner,"NextMove",100000);
            int maximum=miner.BaseStats.MaxHealth;miner.ApplyDamage(20);
            Assert.IsTrue((bool)InvokeCore("BeginMineraTunnel",Clock(miner)));
            sim.Step(.3f);
            Assert.AreEqual(maximum-20,miner.CurrentHealth);
            sim.Stop();UnityEngine.Object.DestroyImmediate(root);
            root=new GameObject("minera-rework-cap");board=root.AddComponent<BoardManager>();board.BuildBoard();
            var withHeal=Minera(distance:0f);
            Begin(withHeal,false,true,false,5,0,enemyFlying:true);
            Field(miner,"NextMove",100000);
            miner.ApplyDamage(2);
            Assert.IsTrue((bool)InvokeCore("BeginMineraTunnel",Clock(miner)));
            sim.Step(.3f);
            Assert.AreEqual(miner.BaseStats.MaxHealth-2,miner.CurrentHealth);Assert.AreEqual(10,miner.Shield);
        }

        [Test] public void TunnelBlocksAttackTargetsButExistingBurnStillDamages()
        {
            var def=Minera(distance:5f);
            Begin(def,true,false,false,5,0);
            Assert.AreNotEqual(CombatTargetSelectionStatus.NoTarget,
                CombatTargetSelector.SelectTarget(board,enemy,new[]{miner}).Status);
            int maximum=miner.BaseStats.MaxHealth;miner.ApplyDamage(20);
            sim.Step(.1f);
            Assert.IsFalse(miner.IsUnderground);
            sim.Step(.2f);
            Assert.IsTrue(miner.IsUnderground);
            Assert.AreEqual(CombatTargetSelectionStatus.NoTarget,
                CombatTargetSelector.SelectTarget(board,enemy,new[]{miner}).Status);
            var burn=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Burn");
            InvokeCore("EronyaPeriodic",Clock(enemy),Clock(miner),burn,"fixture-burn",1,1,1);sim.Step(.1f);
            Assert.AreEqual(maximum-21,miner.CurrentHealth);
        }

        [Test] public void MineTrickDoesNotAddAnEmpoweredBasic()
        {
            var def=Minera(distance:0f);
            Begin(def,false,false,true,2,6);
            int attack=miner.BaseStats.Attack,afterSix=1000-6*attack;
            for(int i=0;i<100&&enemy.CurrentHealth>afterSix;i++)sim.Step(.1f);
            Assert.AreEqual(afterSix,enemy.CurrentHealth,"Six normal hits prepare the bonus.");
            for(int i=0;i<20&&enemy.CurrentHealth==afterSix;i++)sim.Step(.1f);
            int afterSeven=afterSix-attack;Assert.AreEqual(afterSeven,enemy.CurrentHealth,"Mine Trick no longer changes the seventh basic hit.");
            for(int i=0;i<20&&enemy.CurrentHealth==afterSeven;i++)sim.Step(.1f);
            Assert.AreEqual(afterSeven-attack,enemy.CurrentHealth,"Basic damage stays constant without movement to place mines.");
        }

        [Test] public void MineTrickKeepsBasicDamageStableAcrossRoundReset()
        {
            var def=Minera(distance:0f);
            Begin(def,false,false,true,2,6);
            int attack=miner.BaseStats.Attack;
            for(int i=0;i<50&&enemy.CurrentHealth>1000-3*attack;i++)sim.Step(.1f);
            Assert.AreEqual(1000-3*attack,enemy.CurrentHealth);
            sim.Stop();miner.ResetForCombat();enemy.ResetForCombat();enemy.IsPassiveTrainingTarget=true;
            sim.Begin(new[]{miner,enemy});
            for(int i=0;i<60&&enemy.CurrentHealth>1000-4*attack;i++)sim.Step(.1f);
            Assert.AreEqual(1000-4*attack,enemy.CurrentHealth,"The mine Trick does not add damage to ordinary basic attacks.");
        }

        [TestCase(BoardSide.Blue,7,5)] [TestCase(BoardSide.Red,2,5)]
        [TestCase(BoardSide.Blue,7,3)] [TestCase(BoardSide.Red,2,3)]
        public void OpeningFlashCrossesUnitsAndObstaclesWithoutStoppingInAttackRange(BoardSide side,int startY,int distance)
        {
            int forward=side==BoardSide.Blue?-1:1;
            var def=Minera(distance:distance,entry:.2f,exit:.2f,moveInterval:1.2f);
            SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            miner=Spawn("miner",side,UnitStats.FromDefinition(def),2,startY);
            var opposite=side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
            enemy=Spawn("enemy",opposite,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),2,startY+forward);
            var ally=Spawn("ally",side,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),2,startY+2*forward);
            var units=new List<BattleUnit>{miner,enemy,ally};
            BattleUnit reservationOwner=null;
            if(distance==5)
            {
                Assert.IsTrue(board.TrySetCellBlocked(2,startY+3*forward,true));
                reservationOwner=Spawn("reservation",side,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),3,startY+4*forward);
                units.Add(reservationOwner);
            }
            foreach(var unit in units)unit.IsPassiveTrainingTarget=true;
            sim=new CombatSimulation(board,1,0);
            var route=new List<Vector2Int>();int attacks=0;
            sim.Moved+=(unit,from,to)=>{if(unit==miner)route.Add(to.Coordinates-from.Coordinates);};
            sim.Attacked+=(unit,target,projectile)=>{if(unit==miner)attacks++;};
            sim.Begin(units);
            if(reservationOwner!=null)Assert.IsTrue(board.TryReserveCell(reservationOwner,2,startY+4*forward));
            for(int i=0;i<40&&(route.Count<distance||miner.IsUnderground||miner.BurrowEntryRemaining>0);i++)sim.Step(.1f);
            Assert.AreEqual(distance,route.Count);
            Assert.IsTrue(route.All(delta=>delta==new Vector2Int(0,forward)));
            Assert.AreEqual(new Vector2Int(2,startY+distance*forward),miner.CurrentCell.Coordinates);
            Assert.IsFalse(miner.IsUnderground);Assert.IsNull(miner.ReservedCell);
            Assert.AreSame(miner,miner.CurrentCell.OccupiedBy);
            Assert.AreSame(enemy,board.GetCell(2,startY+forward).OccupiedBy);
            Assert.AreSame(ally,board.GetCell(2,startY+2*forward).OccupiedBy);
            if(reservationOwner!=null)Assert.AreSame(reservationOwner,board.GetCell(2,startY+4*forward).ReservedBy);
            Assert.AreEqual(0,attacks,"The opening flash completes before any basic action, even with an adjacent enemy.");
        }

        [TestCase(.3f,1.2f,false)] [TestCase(.6f,2.4f,false)]
        [TestCase(.3f,1.2f,true)] [TestCase(.6f,2.4f,true)]
        public void OpeningFlashUsesItsOwnEditableStepClock(float flashSeconds,float normalSeconds,bool movementTrick)
        {
            var def=Minera(distance:3f,entry:.4f,exit:.5f,moveInterval:normalSeconds);
            SetParameter(def.PassiveAbility,"initialStepSeconds",flashSeconds);
            Begin(def,movementTrick,false,false,5,0,enemyFlying:true);miner.IsPassiveTrainingTarget=true;
            var steps=new List<CombatDisplacementSnapshot>();
            sim.Displaced+=motion=>{if(motion.Unit==miner&&motion.Kind==CombatDisplacementKind.Tunnel&&motion.From!=motion.To)steps.Add(motion);};
            // Unequipped Trick parameters are intentionally absent from combat stats.
            // The opening passive then uses its 0.2 s transition fallback.
            float entrySeconds=movementTrick ? .4f : .2f,exitSeconds=movementTrick ? .5f : .2f;
            sim.Step(entrySeconds-.1f);Assert.IsFalse(miner.IsUnderground);Assert.Greater(miner.BurrowEntryRemaining,0);
            for(int i=0;i<50&&(steps.Count<3||miner.IsUnderground);i++)sim.Step(.1f);
            Assert.AreEqual(3,steps.Count);
            foreach(var step in steps)Assert.AreEqual(Mathf.RoundToInt(flashSeconds/.1f),step.EndTick-step.StartTick);
            Assert.AreEqual(normalSeconds,miner.BaseStats.MoveInterval,.001f);
            Assert.IsFalse(miner.IsUnderground);
            Assert.That(miner.BurrowExitRemaining,Is.EqualTo(exitSeconds).Within(.001f));
        }

        [TestCase(BoardSide.Blue,2,0)] [TestCase(BoardSide.Red,7,9)]
        public void OpeningFlashClampsAtBoardEdge(BoardSide side,int startY,int endY)
        {
            var def=Minera(distance:5f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            miner=Spawn("miner",side,UnitStats.FromDefinition(def),2,startY);
            enemy=Spawn("enemy",side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),5,5);
            miner.IsPassiveTrainingTarget=enemy.IsPassiveTrainingTarget=true;
            sim=new CombatSimulation(board,1,0);int steps=0;sim.Moved+=(unit,from,to)=>{if(unit==miner)steps++;};sim.Begin(new[]{miner,enemy});
            sim.Step(1.5f);
            Assert.AreEqual(2,steps);Assert.AreEqual(endY,miner.CurrentCell.Y);
            Assert.IsFalse(miner.IsUnderground);Assert.AreSame(miner,miner.CurrentCell.OccupiedBy);
        }

        [TestCase(false)] [TestCase(true)]
        public void OccupiedLandingMovesItsOccupantToNearestFreeCellAfterAllFiveSteps(bool alliedOccupant)
        {
            var def=Minera(distance:5f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            miner=Spawn("miner",BoardSide.Blue,UnitStats.FromDefinition(def),2,7);
            enemy=Spawn("enemy",alliedOccupant?BoardSide.Blue:BoardSide.Red,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),2,2);
            var ally=Spawn("reservation",BoardSide.Blue,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),1,1);
            Assert.IsTrue(board.TrySetCellBlocked(2,1,true));Assert.IsTrue(board.TrySetCellBlocked(2,3,true));
            miner.IsPassiveTrainingTarget=enemy.IsPassiveTrainingTarget=ally.IsPassiveTrainingTarget=true;
            sim=new CombatSimulation(board,1,0);var route=new List<BoardCell>();
            sim.Moved+=(unit,from,to)=>{if(unit==miner)route.Add(to);};
            var combatants=new List<BattleUnit>{miner,enemy,ally};
            if(alliedOccupant){var sentinel=Spawn("sentinel",BoardSide.Red,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),5,0);sentinel.IsPassiveTrainingTarget=true;combatants.Add(sentinel);}
            sim.Begin(combatants);
            Assert.IsTrue(board.TryReserveCell(ally,1,2));
            Assert.IsTrue(board.TryReserveCell(enemy,3,2));Field(enemy,"NextMove",1000);
            InvokeCore("BeginMovementStep",Clock(enemy));
            CombatDisplacementSnapshot hop=default;sim.Displaced+=motion=>{if(motion.Unit==enemy&&motion.Kind==CombatDisplacementKind.QuickHop)hop=motion;};
            sim.Step(1.5f);
            Assert.AreEqual(5,route.Count);Assert.AreSame(board.GetCell(2,2),route.Last());
            Assert.AreSame(board.GetCell(2,2),miner.CurrentCell);
            Assert.AreSame(enemy,board.GetCell(3,2).OccupiedBy);
            Assert.AreSame(miner,board.GetCell(2,2).OccupiedBy);Assert.IsNull(miner.ReservedCell);Assert.IsFalse(miner.IsUnderground);
            Assert.IsNull(enemy.ReservedCell);Assert.IsFalse((bool)InvokeCore("IsTravelling",Clock(enemy)));
            Assert.AreSame(enemy,hop.Unit);Assert.AreEqual(2,hop.EndTick-hop.StartTick);Assert.IsFalse(hop.IsAuthoritativeInstant);
            Assert.AreEqual(1000,enemy.CurrentHealth);Assert.IsFalse(enemy.IsStunned);Assert.IsFalse(enemy.IsBeingPushed);
        }

        [Test] public void NaturalMovementTrickRetainsNormalSpeedAndCardinalSteps()
        {
            var def=Minera(distance:0f,moveInterval:1.2f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            Begin(def,true,false,false,5,0);
            var steps=new List<CombatDisplacementSnapshot>();int undergroundAttacks=0;
            sim.Displaced+=motion=>{if(motion.Unit==miner&&motion.Kind==CombatDisplacementKind.Tunnel&&motion.From!=motion.To)steps.Add(motion);};
            sim.Attacked+=(unit,target,projectile)=>{if(unit==miner&&miner.IsUnderground)undergroundAttacks++;};
            for(int i=0;i<50&&steps.Count<2;i++)sim.Step(.1f);
            Assert.AreEqual(2,steps.Count);
            foreach(var step in steps)
            {
                Assert.AreEqual(12,step.EndTick-step.StartTick,"The opening speed does not change normal Trick movement.");
                Assert.AreEqual(1,CombatTargetSelector.ManhattanDistance(step.From,step.To));
            }
            Assert.AreEqual(0,undergroundAttacks);
        }

        [TestCase(false)] [TestCase(true)]
        public void InterruptedOpeningClearsTravelWithoutOverwritingAnOccupant(bool death)
        {
            var def=Minera(distance:5f);
            Begin(def,false,false,false,5,0,enemyFlying:true);sim.Step(.4f);Assert.IsTrue(miner.IsUnderground);
            var origin=miner.CurrentCell;
            var occupant=Spawn("new-surface-occupant",BoardSide.Blue,new UnitStats(1000,0),origin.X,origin.Y);
            if(death){miner.ApplyDamage(10000);sim.Step(.1f);}else sim.Stop();
            Assert.IsFalse(miner.IsUnderground);Assert.IsNull(miner.ReservedCell);
            Assert.AreEqual(0,miner.UndergroundRemaining);Assert.AreEqual(0,miner.BurrowEntryRemaining);Assert.AreEqual(0,miner.BurrowExitRemaining);
            Assert.AreSame(occupant,origin.OccupiedBy);
            Assert.AreEqual(death?0:1,board.GetAllCells().Count(cell=>ReferenceEquals(cell.OccupiedBy,miner)));
            var finalCell=miner.CurrentCell;sim.Step(1f);Assert.AreSame(finalCell,miner.CurrentCell);
        }

        [Test] public void OpeningFlashRunsAgainAfterRoundReset()
        {
            var def=Minera(distance:3f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            Begin(def,false,false,false,5,0,enemyFlying:true);miner.IsPassiveTrainingTarget=true;
            int steps=0;sim.Moved+=(unit,from,to)=>{if(unit==miner)steps++;};sim.Step(1.2f);
            Assert.AreEqual(3,steps);Assert.AreEqual(4,miner.CurrentCell.Y);
            sim.Stop();miner.ResetForCombat();enemy.ResetForCombat();
            Assert.IsTrue(board.TryRepositionUnit(miner,board.GetCell(2,7)));
            miner.IsPassiveTrainingTarget=enemy.IsPassiveTrainingTarget=true;sim.Begin(new[]{miner,enemy});sim.Step(1.2f);
            Assert.AreEqual(6,steps);Assert.AreEqual(4,miner.CurrentCell.Y);Assert.IsFalse(miner.IsUnderground);
        }

        [Test] public void OpeningSpeedParameterSurvivesSerializationAndUpdatesBothDescriptions()
        {
            var def=Minera(distance:3f);SetParameter(def.PassiveAbility,"initialStepSeconds",.3f);
            def.PassiveAbility=JsonUtility.FromJson<TrickDefinition>(JsonUtility.ToJson(def.PassiveAbility));
            Assert.AreEqual(.3f,AbilityBalance.Value(def.PassiveAbility,"initialStepSeconds",-1));
            Assert.AreEqual(.1f,EronyaAbilityParameters.Normalize("la-minera-tunel-subterraneo","initialStepSeconds",0));
            foreach(bool spanish in new[]{true,false})
            {
                string text=GameText.AbilityDescription(def.PassiveAbility,def,spanish);
                StringAssert.Contains("0.3",text);StringAssert.Contains("3",text);
                StringAssert.DoesNotContain("{initialStepSeconds}",text);
            }
        }


        [Test] public void OccupantHopUsesStableNearestCellTieBreak()
        {
            var def=Minera(distance:5f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            Begin(def,false,false,false,2,2);miner.IsPassiveTrainingTarget=true;
            sim.Step(1.5f);
            Assert.AreEqual(new Vector2Int(2,2),miner.CurrentCell.Coordinates);
            Assert.AreEqual(new Vector2Int(2,1),enemy.CurrentCell.Coordinates,"Nearest distance, then Y, then X.");
        }

        [Test] public void FullSurfaceWaitsUndergroundUntilTheOccupantCanHop()
        {
            var def=Minera(distance:5f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            Begin(def,false,false,false,2,2);miner.IsPassiveTrainingTarget=true;
            BattleUnit released=null;
            foreach(var cell in board.GetAllCells())
            {
                if(cell.OccupiedBy!=null)continue;
                var filler=Spawn("filler-"+cell.X+"-"+cell.Y,BoardSide.Blue,new UnitStats(1000,0),cell.X,cell.Y);
                if(cell.X==2&&cell.Y==1)released=filler;
            }
            sim.Step(.3f);Assert.IsTrue(miner.IsUnderground);
            Spawn("fill-vacated-origin",BoardSide.Blue,new UnitStats(1000,0),2,7);
            sim.Step(1.2f);
            Assert.IsTrue(miner.IsUnderground);Assert.AreEqual(new Vector2Int(2,2),miner.CurrentCell.Coordinates);
            Assert.AreSame(enemy,board.GetCell(2,2).OccupiedBy);
            Assert.IsTrue(board.ReleaseUnit(released));sim.Step(.1f);
            Assert.IsFalse(miner.IsUnderground);Assert.AreSame(miner,board.GetCell(2,2).OccupiedBy);
            Assert.AreSame(enemy,board.GetCell(2,1).OccupiedBy);
        }

        [Test] public void StunPausesOpeningWithoutConsumingUnfinishedDistance()
        {
            var def=Minera(distance:5f);SetParameter(def.PassiveAbility,"initialStepSeconds",.2f);
            Begin(def,false,false,false,5,0,enemyFlying:true);miner.IsPassiveTrainingTarget=true;
            sim.Step(.3f);Assert.IsTrue(miner.IsUnderground);
            var stun=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Stun");
            Assert.IsTrue((bool)InvokeCore("EronyaApplyStatus",Clock(enemy),Clock(miner),stun,"fixture-stun",1f,5));
            sim.Step(.4f);Assert.AreEqual(7,miner.CurrentCell.Y);Assert.IsTrue(miner.IsUnderground);
            sim.Step(1.5f);Assert.AreEqual(2,miner.CurrentCell.Y);Assert.IsFalse(miner.IsUnderground);
            Assert.AreSame(miner,miner.CurrentCell.OccupiedBy);
        }

    }
}
