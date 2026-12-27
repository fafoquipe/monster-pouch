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
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class DagataJumpProtectionTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit dagata,enemy,ally,alternate,third;
        [SetUp] public void Setup(){root=new GameObject("dagata-protection");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);unit.IsPassiveTrainingTarget=true;
            Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
        }
        void Begin(float protection=1,float travel=.6f,int tricks=0,bool second=false,bool thirdEnemy=false)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/dagata/Character");Assert.NotNull(character);
            var def=character.CreateRuntimeDefinition();
            // This fixture measures the landing bonus independently of editable roster damage.
            def.Damage=8;
            def.AttackWindup=.2f;def.AttackInterval=.7f;
            def.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="castDuration",Value=.3f},
                new AbilityParameter{Key="travelDuration",Value=travel},new AbilityParameter{Key="holdDuration",Value=.1f},
                new AbilityParameter{Key="recoveryDuration",Value=.2f},new AbilityParameter{Key="airborneProtection",Value=protection},
                new AbilityParameter{Key="landingBonusDamage",Value=7},new AbilityParameter{Key="jumpHeight",Value=.5f}};
            def.Tricks[2].Parameters=new[]{new AbilityParameter{Key="bonusDamage",Value=9},new AbilityParameter{Key="healthThreshold",Value=50}};
            var owned=new OwnedUnit(def);for(int i=0;i<3;i++)owned.Tricks[i]=(tricks&(1<<i))!=0;
            dagata=Spawn("dagata",BoardSide.Blue,2,6,UnitStats.FromDefinition(def,owned));
            var dummy=new UnitDefinition{Id="fixture-enemy",MaxHealth=1000,Damage=0,AttackRange=9,AttackInterval=1000,MoveInterval=1000,IQSpeed=10};
            enemy=Spawn("enemy",BoardSide.Red,2,2,UnitStats.FromDefinition(dummy));
            ally=Spawn("ally",BoardSide.Blue,3,6,new UnitStats(1000,0));
            var units=new List<BattleUnit>{dagata,enemy,ally};
            if(second){alternate=Spawn("alternate",BoardSide.Red,4,5,UnitStats.FromDefinition(dummy));units.Add(alternate);}
            if(thirdEnemy){third=Spawn("third",BoardSide.Red,1,5,UnitStats.FromDefinition(dummy));units.Add(third);}
            sim=new CombatSimulation(board,123,0);sim.Begin(units);
            Assert.IsTrue(sim.CaptureDagataJump(dagata).Active);
        }
        object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>()
            .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Kind(string value)=>Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),value);
        object Call(string name,params object[] values)
        {
            var method=typeof(CombatSimulation).GetMethod(name,Hidden);Assert.NotNull(method,name);
            var parameters=method.GetParameters();var args=new object[parameters.Length];
            for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:parameters[i].DefaultValue;
            return method.Invoke(sim,args);
        }
        void Depart(){sim.Step(.3f);Assert.IsTrue(dagata.IsProtectedDuringJump);Assert.IsFalse(dagata.IsInvisible);}
        void FinishJump(){for(int i=0;i<100&&sim.CaptureDagataJump(dagata).Active;i++)sim.Step(.1f);Assert.IsFalse(sim.CaptureDagataJump(dagata).Active);}

        [Test] public void PreparationIsVulnerableAirborneIsProtectedAndLandingRestoresDamage()
        {
            Begin();int before=dagata.CurrentHealth;Assert.IsFalse(dagata.IsProtectedDuringJump);
            Assert.AreEqual(5,dagata.ApplyDamage(5));sim.Step(.2f);Assert.AreEqual(5,dagata.ApplyDamage(5));
            sim.Step(.1f);Assert.IsTrue(dagata.IsProtectedDuringJump);Assert.AreEqual(0,dagata.ApplyDamage(10000));
            Assert.AreEqual(before-10,dagata.CurrentHealth);sim.Step(.6f);Assert.IsFalse(dagata.IsProtectedDuringJump);
            Assert.AreEqual(5,dagata.ApplyDamage(5));Assert.AreEqual(before-15,dagata.CurrentHealth);
        }
        [Test] public void EnemyAndAllySelectionIgnoreHerOnlyInTheAir()
        {
            Begin();Assert.AreNotEqual(CombatTargetSelectionStatus.NoTarget,CombatTargetSelector.SelectTarget(board,enemy,new[]{dagata}).Status);
            Depart();Assert.AreEqual(CombatTargetSelectionStatus.NoTarget,CombatTargetSelector.SelectTarget(board,enemy,new[]{dagata}).Status);
            var allies=(IEnumerable)Call("EronyaAllies",Clock(ally),9,true);
            Assert.IsFalse(allies.Cast<object>().Any(a=>ReferenceEquals(a.GetType().GetField("Unit").GetValue(a),dagata)));
            sim.Step(.6f);Assert.AreNotEqual(CombatTargetSelectionStatus.NoTarget,CombatTargetSelector.SelectTarget(board,enemy,new[]{dagata}).Status);
        }
        [Test] public void NewAlliedHealsAndShieldsCannotTargetHerWhileAirborne()
        {
            Begin();dagata.ApplyDamage(20);Depart();decimal before=dagata.PreciseHealth;
            Assert.AreEqual(0,(int)Call("EronyaHeal",Clock(ally),Clock(dagata),10,"fixture-heal"));
            Assert.AreEqual(0L,(long)Call("EronyaShield",Clock(ally),Clock(dagata),"fixture-shield",10,20));
            var fish=typeof(CombatSimulation).GetMethod("FishRecipient",BindingFlags.Static|BindingFlags.NonPublic);
            var rose=typeof(CombatSimulation).GetMethod("RoseRecipient",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.IsFalse((bool)fish.Invoke(null,new[]{Clock(dagata)}));Assert.IsFalse((bool)rose.Invoke(null,new[]{Clock(dagata)}));
            Assert.AreEqual(before,dagata.PreciseHealth);Assert.AreEqual(0,dagata.Shield);
        }
        [Test] public void ExistingRegenerationContinuesWithoutAnAirborneAntiHealPenalty()
        {
            Begin();dagata.ApplyDamage(20);
            Assert.IsTrue((bool)Call("EronyaApplyStatus",Clock(enemy),Clock(dagata),Kind("AntiHeal"),"fixture-antiheal",.5f,20));
            Call("EronyaPeriodic",Clock(ally),Clock(dagata),Kind("Regeneration"),"fixture-regen",2,30,1);
            Depart();decimal before=dagata.PreciseHealth;sim.Step(.3f);
            Assert.AreEqual(before+6m,dagata.PreciseHealth);
        }
        [Test] public void ProjectileLaunchedBeforeTakeoffDoesNotResolveDuringFlight()
        {
            Begin();int impacts=0;int before=dagata.CurrentHealth;
            Call("EronyaQueueProjectile",Clock(enemy),Clock(dagata),"fixture-projectile",(Action)(()=>{impacts++;dagata.ApplyDamage(30);}));
            sim.Step(.5f);Assert.IsTrue(dagata.IsProtectedDuringJump);Assert.AreEqual(0,impacts);Assert.AreEqual(before,dagata.CurrentHealth);
        }
        [Test] public void BasicProjectileReleasedBeforeTakeoffMissesDuringFlight()
        {
            Begin();int before=dagata.CurrentHealth;
            Call("QueueImpact",Clock(enemy),dagata,50,"fixture-basic",false,0,false,false);
            sim.Step(.5f);Assert.IsTrue(dagata.IsProtectedDuringJump);Assert.AreEqual(before,dagata.CurrentHealth);
        }
        [Test] public void ExistingEnemyLockCanRetargetAnotherUnitAfterTakeoff()
        {
            Begin();enemy.IsPassiveTrainingTarget=false;sim.Step(.1f);Assert.AreSame(dagata,sim.CurrentTarget(enemy));
            sim.Step(.3f);Assert.IsTrue(dagata.IsProtectedDuringJump);Assert.AreSame(ally,sim.CurrentTarget(enemy));
        }
        [TestCase("Burn")] [TestCase("Poison")]
        public void ExistingPeriodicDamageExpiresNormallyButCannotHurtHerInFlight(string kind)
        {
            Begin(travel:2f);Call("EronyaPeriodic",Clock(enemy),Clock(dagata),Kind(kind),"fixture-dot",2,40,1);
            Depart();decimal before=dagata.PreciseHealth;sim.Step(1f);
            Assert.AreEqual(before,dagata.PreciseHealth);sim.Step(1f);
            Assert.IsFalse(dagata.IsProtectedDuringJump);Assert.Less(dagata.PreciseHealth,before);
        }
        [Test] public void ExplosionStillHitsOtherUnitsButNotAirborneDagata()
        {
            Begin();int before=dagata.CurrentHealth;
            Call("QueueImpact",Clock(enemy),ally,10,"gochan-super",true,4,false,false);
            sim.Step(.8f);Assert.IsTrue(dagata.IsProtectedDuringJump);Assert.AreEqual(before,dagata.CurrentHealth);Assert.AreEqual(990,ally.CurrentHealth);
        }
        [TestCase("Root")] [TestCase("Stun")] [TestCase("Slow")] [TestCase("Taunt")] [TestCase("AntiHeal")]
        public void NegativeStatusesAndForcedMovementAreRejectedInFlight(string status)
        {
            Begin();Depart();var origin=dagata.CurrentCell;
            Assert.IsFalse((bool)Call("EronyaApplyStatus",Clock(enemy),Clock(dagata),Kind(status),"fixture-control",1f,20));
            Assert.IsFalse(board.TryRepositionUnit(dagata,board.GetCell(1,6)));
            Assert.IsFalse((bool)Call("StartHookPull",Clock(enemy),Clock(dagata),board.GetCell(1,6)));
            Assert.AreSame(origin,dagata.CurrentCell);Assert.IsFalse(dagata.IsStunned);Assert.IsFalse(dagata.IsRooted);
        }
        [Test] public void ProtectionCanBeDisabledWithoutChangingTheJump()
        {
            Begin(protection:0);sim.Step(.3f);Assert.IsTrue(sim.CaptureDagataJump(dagata).Active);
            Assert.IsFalse(dagata.IsProtectedDuringJump);Assert.AreEqual(5,dagata.ApplyDamage(5));
            Assert.AreNotEqual(CombatTargetSelectionStatus.NoTarget,CombatTargetSelector.SelectTarget(board,enemy,new[]{dagata}).Status);
        }
        [Test] public void CancellingTheJumpOrEndingCombatAlwaysReleasesProtection()
        {
            Begin();Depart();enemy.gameObject.SetActive(false);sim.Step(.1f);
            Assert.IsFalse(sim.CaptureDagataJump(dagata).Active);Assert.IsFalse(dagata.IsProtectedDuringJump);Assert.AreEqual(5,dagata.ApplyDamage(5));
            sim.Stop();Assert.IsFalse(dagata.IsProtectedDuringJump);
        }
        [Test] public void RoundEndDuringFlightReleasesProtection()
        {
            Begin();Depart();enemy.ApplyDamage(1000);sim.Step(.1f);
            Assert.IsTrue(sim.Finished);Assert.IsFalse(dagata.IsProtectedDuringJump);
        }
        [Test] public void ASecondJumpStartsWhenHerTargetDiesAndUsesTheSameProtection()
        {
            Begin(second:true);FinishJump();Assert.AreSame(enemy,sim.CurrentTarget(dagata));
            enemy.ApplyDamage(1000);sim.Step(.1f);Assert.IsTrue(sim.CaptureDagataJump(dagata).Active);
            Assert.IsFalse(dagata.IsProtectedDuringJump);sim.Step(.3f);Assert.IsTrue(dagata.IsProtectedDuringJump);
            Assert.AreEqual(0,dagata.ApplyDamage(100));FinishJump();Assert.IsFalse(dagata.IsProtectedDuringJump);
            Assert.AreSame(alternate,sim.CurrentTarget(dagata));
        }
        [Test] public void TargetDeathDuringFlightCancelsTheOldJumpAndStartsANewOneCleanly()
        {
            Begin(second:true);Depart();enemy.ApplyDamage(1000);sim.Step(.1f);
            Assert.IsTrue(sim.CaptureDagataJump(dagata).Active);Assert.IsFalse(dagata.IsProtectedDuringJump);
            Assert.AreEqual(5,dagata.ApplyDamage(5));sim.Step(.3f);Assert.IsTrue(dagata.IsProtectedDuringJump);
            FinishJump();Assert.IsFalse(dagata.IsProtectedDuringJump);Assert.AreSame(alternate,sim.CurrentTarget(dagata));
        }
        [Test] public void EachDefeatedTargetTriggersAnotherProtectedJump()
        {
            Begin(second:true,thirdEnemy:true);FinishJump();Assert.AreSame(enemy,sim.CurrentTarget(dagata));
            enemy.ApplyDamage(1000);sim.Step(.1f);Assert.IsTrue(sim.CaptureDagataJump(dagata).Active);FinishJump();
            Assert.AreSame(alternate,sim.CurrentTarget(dagata));alternate.ApplyDamage(1000);sim.Step(.1f);
            Assert.IsTrue(sim.CaptureDagataJump(dagata).Active);sim.Step(.3f);Assert.IsTrue(dagata.IsProtectedDuringJump);
            FinishJump();Assert.IsFalse(dagata.IsProtectedDuringJump);Assert.AreSame(third,sim.CurrentTarget(dagata));
        }
        [TestCase(0,1000,992)] [TestCase(1,1000,992)] [TestCase(4,499,491)]
        public void LandingBurstUsesBaseDamageWithoutRetiredBonusTricks(int tricks,int initialHealth,int expected)
        {
            Begin(tricks:tricks);FinishJump();if(initialHealth<1000)enemy.ApplyDamage(1000-initialHealth);
            Assert.AreEqual(0,dagata.BaseStats.EnergyMax);dagata.IsPassiveTrainingTarget=false;
            for(int i=0;i<30&&enemy.CurrentHealth==initialHealth;i++)sim.Step(.1f);
            Assert.AreEqual(expected,enemy.CurrentHealth);int first=enemy.CurrentHealth;
            for(int i=0;i<30&&enemy.CurrentHealth==first;i++)sim.Step(.1f);
            Assert.AreEqual(first-8,enemy.CurrentHealth,"The next burst impact uses the same base damage.");
        }
        [Test] public void OtherUnitsRemainVulnerableAndOldSuperCannotActivate()
        {
            Begin();Depart();Assert.IsFalse(enemy.IsProtectedDuringJump);Assert.AreEqual(5,enemy.ApplyDamage(5));
            Assert.AreEqual(0,dagata.BaseStats.EnergyMax);Assert.AreEqual(0,dagata.AddEnergy(100));
        }
        [Test] public void EditorParametersFlowIntoCombatAndDescriptionsWithoutChangingTheAuthoredAsset()
        {
            var original=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/dagata/Character");Assert.NotNull(original);
            if(original.Ability!=null)Assert.IsNotEmpty(AbilityBalance.Resolve(original.Ability.Definition),"The preserved legacy asset must remain readable in the editor.");
            var authored=original.CreateRuntimeDefinition();var authoredOwned=new OwnedUnit(authored);authoredOwned.Tricks[2]=true;
            var authoredStats=UnitStats.FromDefinition(authored,authoredOwned);
            Assert.AreEqual(AbilityBalance.Value(original.General.PassiveAbility,"hitCount",3),
                authoredStats.AbilityValue("dagata-entrada-entre-humo","hitCount",-1));
            Assert.AreEqual(-1,
                authoredStats.AbilityValue("dagata-caza-de-brasas","bonusDamage",-1));
            string before=JsonUtility.ToJson(original.General);var copy=Object.Instantiate(original);
            try
            {
                var serialized=new SerializedObject(copy);
                var parameters=serialized.FindProperty("General").FindPropertyRelative("PassiveAbility").FindPropertyRelative("Parameters");
                void Set(string key,float value)
                {
                    int i;for(i=0;i<parameters.arraySize;i++)if(parameters.GetArrayElementAtIndex(i).FindPropertyRelative("Key").stringValue==key)break;
                    if(i==parameters.arraySize)parameters.InsertArrayElementAtIndex(i);
                    var entry=parameters.GetArrayElementAtIndex(i);entry.FindPropertyRelative("Key").stringValue=key;entry.FindPropertyRelative("Value").floatValue=value;
                }
                Set("airborneProtection",0);Set("hitCount",11);Set("jumpHeight",.8f);serialized.ApplyModifiedProperties();
                var definition=copy.CreateRuntimeDefinition();var stats=UnitStats.FromDefinition(definition,new OwnedUnit(definition));
                Assert.IsNull(definition.BaseAbility);Assert.AreEqual(0,stats.EnergyMax);
                Assert.IsNull(EronyaRoster.CreateAll().Single(d=>d.Id=="dagata").BaseAbility);
                Assert.AreEqual(0,stats.AbilityValue("dagata-entrada-entre-humo","airborneProtection",-1));
                Assert.AreEqual(11,stats.AbilityValue("dagata-entrada-entre-humo","hitCount",-1));
                Assert.AreEqual(.8f,stats.AbilityValue("dagata-entrada-entre-humo","jumpHeight",-1),.001f);
                StringAssert.Contains("11",GameText.AbilityDescription(definition.PassiveAbility,definition,true));
                StringAssert.DoesNotContain("invulnerable",GameText.AbilityDescription(definition.PassiveAbility,definition,true));
                var other=UnitStats.FromDefinition(EronyaRoster.CreateAll().Single(d=>d.Id=="serya"));Assert.Greater(other.EnergyMax,0);
                Assert.AreEqual(before,JsonUtility.ToJson(original.General));
            }
            finally{Object.DestroyImmediate(copy);}
        }
    }
}
