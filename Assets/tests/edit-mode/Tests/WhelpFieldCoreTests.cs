using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class WhelpFieldCoreTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;MatchConfig config;readonly List<UnitDefinition> definitions=new List<UnitDefinition>();
        [SetUp]public void Setup(){root=new GameObject("whelps-field");board=root.AddComponent<BoardManager>();board.BuildBoard();definitions.Clear();}
        [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);if(config!=null)Object.DestroyImmediate(config);}
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values){var m=typeof(CombatSimulation).GetMethod(name,Hidden);var args=m.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(values,args,values.Length);return m.Invoke(sim,args);}
        BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] slots)
        {definitions.Add(d);var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(var slot in slots)owned.Tricks[slot]=true;var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        BattleUnit Dummy(int x,int y,int hp=1000)=>Unit(new UnitDefinition{Id="fixture"+x+y,MaxHealth=hp,Damage=0,EnergyMax=100,AttackInterval=100,MoveInterval=100},x,y,BoardSide.Red);
        void Begin(params BattleUnit[] units){config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=definitions.ToArray();sim=new CombatSimulation(board);config.GlobalEffects.ImmovableBlocks=config.GlobalEffects.ImmovableBlocks.Concat(new[]{RuleEffectId.Disarm}).Distinct().ToArray();sim.ConfigureRuleEffects(config);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextAttack").SetValue(a,99999);a.GetType().GetField("NextMove").SetValue(a,99999);}}
        void Basic(BattleUnit source,BattleUnit target){Call("QueueBasicAttack",Actor(source),target);sim.Step(.1f);}
        float Speed(BattleUnit u)=>(float)Call("AttackSpeed",Actor(u),true);
        [Test]public void AkrynUsesFiveDrainBasicsAndItsThirdAttackSpinsForFiveDamageTenDrainPerEnemy()
        {
            var d=DocumentedRoster.CreateAky();d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;var a=Unit(d,2,5,BoardSide.Blue,1);var one=Dummy(3,5);var two=Dummy(3,6);Begin(a,one,two);
            one.AddEnergy(60);two.AddEnergy(60);a.ApplyDamage(55);
            Basic(a,one);Assert.AreEqual(997,one.CurrentHealth);Assert.AreEqual(55,one.Energy);
            Basic(a,one);Assert.AreEqual(994,one.CurrentHealth);Assert.AreEqual(50,one.Energy);
            Basic(a,one);Assert.AreEqual(989,one.CurrentHealth);Assert.AreEqual(40,one.Energy);Assert.AreEqual(995,two.CurrentHealth);Assert.AreEqual(50,two.Energy);Assert.AreEqual(50,a.CurrentHealth);Assert.AreEqual(0,a.Energy);
        }
        [TestCase(-1)][TestCase(0)][TestCase(1)][TestCase(2)]
        public void BaltrikChoosesLowestCurrentHpAcrossTheFieldAndAllTricks(int trick)
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5,BoardSide.Blue,trick<0?Array.Empty<int>():new[]{trick});
            var nearer=Dummy(3,5,150);var farther=Dummy(5,1,25);Begin(b,nearer,farther);
            nearer.ApplyDamage(120);farther.ApplyDamage(5); // 30/150 (20%) versus 20/25 (80%).
            var selected=CombatTargetSelector.SelectTarget(board,b,new[]{nearer,farther});
            Assert.AreSame(farther,selected.Target,"Current HP outranks percentage, missing HP and proximity.");
            Assert.AreEqual(CombatTargetSelectionStatus.MoveRequested,selected.Status,"The lower-HP enemy still requires walking into normal reach.");
            sim.Step(.1f);Assert.AreSame(farther,sim.CurrentTarget(b));
            farther.Heal(5);nearer.ApplyDamage(20);sim.Step(.1f);
            Assert.AreSame(nearer,sim.CurrentTarget(b),"Health changes are recognized despite waiting action clocks.");
            nearer.Heal(140);sim.Step(.1f);Assert.AreSame(farther,sim.CurrentTarget(b));
        }
        [Test]public void BaltrikHealthTiesUseStableExistingPriorityRegardlessOfInputOrder()
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5);var left=Dummy(1,4,25);var right=Dummy(3,4,150);Begin(b,left,right);
            left.ApplyDamage(5);right.ApplyDamage(130);
            var chosen=CombatTargetSelector.SelectTarget(board,b,new[]{left,right}).Target;
            Assert.IsNotNull(chosen);Assert.AreSame(chosen,CombatTargetSelector.SelectTarget(board,b,new[]{right,left,left}).Target);
        }
        [TestCase("dead")][TestCase("inactive")][TestCase("underground")][TestCase("jump")][TestCase("invisible")][TestCase("unplaced")]
        public void BaltrikIgnoresInvalidLowerHpEnemies(string invalid)
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5);var valid=Dummy(5,1,25);var hidden=Dummy(3,5,150);Begin(b,valid,hidden);
            valid.ApplyDamage(5);hidden.ApplyDamage(149);
            if(invalid=="dead")hidden.ApplyDamage(1);
            if(invalid=="inactive")hidden.gameObject.SetActive(false);
            if(invalid=="underground")hidden.IsUnderground=true;
            if(invalid=="jump")typeof(BattleUnit).GetMethod("BindJumpProtection",Hidden).Invoke(hidden,new object[]{new Func<bool>(()=>true)});
            if(invalid=="invisible"){Actor(hidden).GetType().GetField("StealthUntil").SetValue(Actor(hidden),99999);hidden.IsInvisible=true;}
            if(invalid=="unplaced")Assert.IsTrue(board.ReleaseUnit(hidden));
            sim.Step(.1f);Assert.AreSame(valid,sim.CurrentTarget(b));
        }
        [TestCase(false,true)][TestCase(true,true)][TestCase(false,false)][TestCase(true,false)]
        public void BaltrikChangesUnreleasedBasicOrSuperOnItsReleaseTickWithoutRestartingPreparation(bool super,bool inRange)
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5);var original=Dummy(1,5,25);var replacement=inRange?Dummy(3,5,150):Dummy(5,1,150);Begin(b,original,replacement);
            b.IsPassiveTrainingTarget=true;original.ApplyDamage(5);replacement.ApplyDamage(120);
            sim.Step(OpeningFlashTiming.PreparationTicks(b.BaseStats,"baltrik-opening-rage")*CombatSimulation.TickDuration);
            var clock=Actor(b);int launches=0,impacts=0;BattleUnit hit=null;
            sim.Attacked+=(source,target,_)=>{if(source==b)launches++;};
            sim.Impacted+=(source,target,_)=>{if(source==b){impacts++;hit=target;}};
            if(super){b.AddEnergy(20);Assert.IsTrue((bool)Call("TryEnergyAbility",clock,original));}
            else Call("QueueBasicAttack",clock,original);
            var pending=((IEnumerable)typeof(CombatSimulation).GetField("pending",Hidden).GetValue(sim)).Cast<object>().Single();
            int release=(int)pending.GetType().GetField("ReleaseTick").GetValue(pending);
            int due=(int)pending.GetType().GetField("DueTick").GetValue(pending);
            int nextAttack=(int)clock.GetType().GetField("NextAttack").GetValue(clock);
            while((int)typeof(CombatSimulation).GetField("tick",Hidden).GetValue(sim)<release-1)sim.Step(CombatSimulation.TickDuration);
            replacement.ApplyDamage(20);sim.Step(CombatSimulation.TickDuration);
            Assert.AreSame(replacement,sim.CurrentTarget(b));Assert.AreEqual(20,original.CurrentHealth,"The former prey is not hit at the release boundary.");
            if(!inRange)
            {
                Assert.AreEqual(0,sim.PendingImpactCount,"The old preparation is cancelled when the new prey needs pursuit.");
                if(super)Assert.AreEqual(20,b.Energy,"An unreleased, cancelled headbutt refunds its single energy bar.");
                sim.Step(.2f);Assert.AreEqual(10,replacement.CurrentHealth);Assert.AreEqual(0,impacts);Assert.AreEqual(1,launches);
                return;
            }
            Assert.AreSame(replacement,pending.GetType().GetField("Target").GetValue(pending));
            Assert.AreEqual(release,pending.GetType().GetField("ReleaseTick").GetValue(pending));
            Assert.AreEqual(due,pending.GetType().GetField("DueTick").GetValue(pending));
            Assert.AreEqual(nextAttack,clock.GetType().GetField("NextAttack").GetValue(clock));
            sim.Step(.2f);Assert.AreEqual(super?3:5,replacement.CurrentHealth);Assert.AreEqual(1,impacts);Assert.AreSame(replacement,hit);
            Assert.AreEqual(1,launches,"Retargeting does not enqueue a second attack or repeat its presentation event.");
        }
        [Test]public void BaltrikChaseStacksResetWhenALowerHpEnemyBecomesItsNewPrey()
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5,BoardSide.Blue,2);var first=Dummy(5,1,25);var next=Dummy(0,1,150);Begin(b,first,next);
            first.ApplyDamage(5);next.ApplyDamage(120);sim.Step(.6f);
            Assert.AreSame(first,sim.CurrentTarget(b));Assert.AreEqual(.2f,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);
            next.ApplyDamage(20);sim.Step(.1f);Assert.AreSame(next,sim.CurrentTarget(b));Assert.AreEqual(0,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);
            sim.Step(.5f);Assert.AreEqual(.2f,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);
        }
        [Test]public void BaltrikReworkedDefinitionNormalizesOnlyItsTargetPolicy()
        {
            var d=DocumentedRoster.CreateAtori();d.TargetPolicy=TargetPolicy.MostMissingHealth;d.AttackRange=2;d.AttackWindup=2.3f;
            var ability=d.BaseAbility;var tricks=d.Tricks;var effects=d.Effects;WhelpFieldCoreDefinitions.Apply(d);
            Assert.AreEqual(TargetPolicy.LowestHealth,d.TargetPolicy);Assert.AreEqual(2,d.AttackRange);Assert.AreEqual(2.3f,d.AttackWindup);
            Assert.AreSame(ability,d.BaseAbility);Assert.AreSame(tricks,d.Tricks);Assert.AreSame(effects,d.Effects);
        }
        [TestCase(false,15f)][TestCase(true,10f)]public void BlotunGeneratesOneMoonkenAtItsEditedInterval(bool upgraded,float seconds)
        {
            var b=Unit(DocumentedRoster.CreateBlotan(),2,5,BoardSide.Blue,upgraded?new[]{0}:Array.Empty<int>());var enemy=Dummy(5,0);Begin(b,enemy);int earned=0;sim.CurrencyEarned+=(side,n)=>{if(side==BoardSide.Blue)earned+=n;};
            sim.Step(seconds-.1f);Assert.AreEqual(0,earned);sim.Step(.1f);Assert.AreEqual(1,earned);
        }
        [Test]public void CanonicalFieldKitsExposeFicheMechanicsAndKeepAllProgressionIds()
        {
            var a=DocumentedRoster.CreateAky();Assert.AreEqual("Akryn",a.DisplayName);Assert.AreEqual(65,a.MaxHealth);Assert.AreEqual(5,a.BasicEnergyDrain);Assert.AreEqual("aky-energy-drain",a.BaseAbility.Id);Assert.AreEqual("akryn-draining-spin",a.BaseAbility.EffectId);Assert.AreEqual("aky-sweep",a.Tricks[2].Id);
            var b=DocumentedRoster.CreateAtori();Assert.AreEqual("Baltrik",b.DisplayName);Assert.AreEqual(60,b.MaxHealth);Assert.AreEqual(20,b.EnergyMax);Assert.AreEqual(TargetPolicy.LowestHealth,b.TargetPolicy);Assert.AreEqual("baltrik-opening-rage",b.PassiveAbility.EffectId);Assert.AreEqual("atori-hunt",b.BaseAbility.Id);
            var c=DocumentedRoster.CreateBlotan();Assert.AreEqual("Blotun",c.DisplayName);Assert.AreEqual(25,c.MaxHealth);Assert.AreEqual(.5f,c.BasicDisarmDuration);Assert.AreEqual(AbilityAreaShape.Cross,c.BasicRangeArea.Shape);Assert.AreEqual("blotan-health",c.Tricks[1].Id);
            foreach(var d in new[]{a,b,c})foreach(var ability in new[]{d.BaseAbility}.Concat(d.Tricks))Assert.IsTrue(MonsterPouch.Local.AbilitySummaryDescriptions.HasSummary(ability.EffectId),ability.EffectId);
        }
        [Test]public void AkrynDrainUsesTheEronyaLedgerAndHealsOnlyWhenEnergyWasActuallyRemoved()
        {
            var d=DocumentedRoster.CreateAky();d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;var a=Unit(d,2,5,BoardSide.Blue,1);var e=EronyaRoster.CreateAll().Single(x=>x.Id=="serya");e.MaxHealth=1000;e.EnergyMax=100;e.EnergyOnDamage=0;var enemy=Unit(e,3,5,BoardSide.Red);Begin(a,enemy);a.ApplyDamage(55);Call("EronyaAddMana",Actor(enemy),5f);
            Basic(a,enemy);Assert.AreEqual(0,enemy.Energy);Assert.AreEqual(20,a.CurrentHealth);sim.Step(.1f);Assert.AreEqual(0,enemy.Energy);
            Basic(a,enemy);Assert.AreEqual(20,a.CurrentHealth,"An empty enemy energy bar grants no drain healing.");
        }
        [Test]public void AkrynEmergencyVeilTriggersOnceAtHalfHealthAndRespectsEditedDuration()
        {
            var d=DocumentedRoster.CreateAky();d.Tricks[2].Parameters.Single(p=>p.Key=="duration").Value=.3f;var a=Unit(d,2,5,BoardSide.Blue,2);var e=Dummy(5,0);Begin(a,e);a.ApplyDamage(33);sim.Step(.1f);Assert.IsTrue(a.IsInvisible);sim.Step(.3f);Assert.IsFalse(a.IsInvisible);a.ApplyDamage(1);sim.Step(.1f);Assert.IsFalse(a.IsInvisible);
        }
        [Test]public void BaltrikOpeningRageIsMovementOnlyAndOpeningShieldReducesHalfDamage()
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5,BoardSide.Blue,0);var e=Dummy(3,5);Begin(b,e);
            Assert.AreEqual(0,(float)Call("RuleMoveBonus",Actor(b)),.001,"Opening rage waits for its preparation.");
            int preparation=Math.Max(OpeningFlashTiming.PreparationTicks(b.BaseStats,"baltrik-opening-rage"),OpeningFlashTiming.PreparationTicks(b.BaseStats,"baltrik-opening-shield"));
            sim.Step(preparation*CombatSimulation.TickDuration);
            Assert.AreEqual(.15f,(float)Call("RuleMoveBonus",Actor(b)),.001);Assert.AreEqual(1,Speed(b),.001);
            Call("DirectDamage",Actor(e),Actor(b),20);Assert.AreEqual(50,b.CurrentHealth);sim.Step(2);Assert.AreEqual(0,(float)Call("RuleMoveBonus",Actor(b)),.001);Call("DirectDamage",Actor(e),Actor(b),20);Assert.AreEqual(40,b.CurrentHealth);
        }
        [Test]public void BaltrikHeadbuttDealsSevenStunsTwoSecondsAndRefundsOne()
        {
            var d=DocumentedRoster.CreateAtori();d.BaseAbility.Parameters.Single(p=>p.Key=="castDuration").Value=.1f;d.BaseAbility.Parameters.Single(p=>p.Key=="holdDuration").Value=0;d.BaseAbility.Parameters.Single(p=>p.Key=="recoveryDuration").Value=0;var b=Unit(d,2,5);b.IsPassiveTrainingTarget=true;var e=Dummy(3,5);Begin(b,e);b.AddEnergy(20);
            Assert.IsTrue((bool)Call("TryEnergyAbility",Actor(b),e));sim.Step(.1f);Assert.AreEqual(993,e.CurrentHealth);Assert.IsTrue(e.IsStunned);Assert.AreEqual(1,b.Energy);
            var states=new List<MonsterPouch.Gameplay.Status.ActiveStatus>();sim.CollectStatuses(e,states);Assert.AreEqual(2,states.Single(s=>s.Id=="stun").Remaining,.001);
        }
        [Test]public void BaltrikChaseStacksEveryHalfSecondAndEndsOnReachingItsPrey()
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5,BoardSide.Blue,2);var e=Dummy(5,0);Begin(b,e);sim.Step(.4f);Assert.AreEqual(0,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);sim.Step(.1f);Assert.AreEqual(.2f,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);sim.Step(.5f);Assert.AreEqual(.4f,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);
            Assert.IsTrue(board.TryRepositionUnit(e,board.GetCell(3,5)));sim.Step(.1f);Assert.AreEqual(0,(float)Call("BaltrikChaseMoveBonus",Actor(b)),.001);
        }
        [Test]public void BaltrikAlardeStacksAttackSpeedForTwentySeconds()
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5,BoardSide.Blue,1);var e=Dummy(5,0);Begin(b,e);Call("RuleTrigger",Actor(b),EffectTrigger.Kills);Call("RuleTrigger",Actor(b),EffectTrigger.Kills);Assert.AreEqual(1.2f,Speed(b),.001);sim.Step(19.9f);Assert.AreEqual(1.2f,Speed(b),.001);sim.Step(.1f);Assert.AreEqual(1,Speed(b),.001);
        }
        [Test]public void BlotunCrossRangeRejectsDiagonalContactsButPreservesOriginalShapesElsewhere()
        {
            var b=Unit(DocumentedRoster.CreateBlotan(),2,5);var diagonal=Dummy(3,6);var straight=Dummy(3,5);Begin(b,diagonal,straight);
            Assert.IsFalse(CombatTargetSelector.IsInAttackRange(b.BaseStats,b.CurrentCell,diagonal.CurrentCell));Assert.IsTrue(CombatTargetSelector.IsInAttackRange(b.BaseStats,b.CurrentCell,straight.CurrentCell));Call("QueueBasicAttack",Actor(b),diagonal);sim.Step(1);Assert.AreEqual(1000,diagonal.CurrentHealth);
            var legacy=new UnitStats(20,1,1,1,1,1);Assert.IsTrue(CombatTargetSelector.IsInAttackRange(legacy,b.CurrentCell,diagonal.CurrentCell));
        }
        [TestCase(false)][TestCase(true)]public void BlotunDisarmsOnlyBasicsAndAntidoteCanCleanseTheActualSlot(bool coexistence)
        {
            var d=DocumentedRoster.CreateBlotan();d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;var b=Unit(d,2,5);var enemyDefinition=coexistence?EronyaRoster.CreateAll().Single(x=>x.Id=="serya"):new UnitDefinition{Id="disarm-fixture",Damage=10,EnergyMax=20};enemyDefinition.MaxHealth=1000;enemyDefinition.Damage=10;enemyDefinition.AttackWindup=.1f;var e=Unit(enemyDefinition,3,5,BoardSide.Red);Begin(b,e);
            Basic(b,e);int count=(int)Actor(e).GetType().GetField("Attacks").GetValue(Actor(e));Call("QueueBasicAttack",Actor(e),b);Assert.AreEqual(count,Actor(e).GetType().GetField("Attacks").GetValue(Actor(e)));Assert.IsTrue(sim.CaptureStatusFrame(e).Statuses.Any(s=>s.Id=="disarm"));
            Call("ApplyRuleAntidote",Actor(e),new Func<RuleEffectId,bool>(id=>id==RuleEffectId.Disarm));Call("QueueBasicAttack",Actor(e),b);Assert.AreEqual(count+1,Actor(e).GetType().GetField("Attacks").GetValue(Actor(e)));
        }
        [Test]public void BlotunIncomeEscapeUsesThreeByThreeAndOneSecondInvisibility()
        {
            var d=DocumentedRoster.CreateBlotan();d.BaseAbility.Parameters.Single(p=>p.Key=="interval").Value=.1f;var b=Unit(d,2,5,BoardSide.Blue,1);var e=Dummy(5,0);Begin(b,e);var origin=b.CurrentCell;sim.Step(.1f);Assert.IsTrue(b.IsInvisible);Assert.AreNotSame(origin,b.CurrentCell);Assert.LessOrEqual(Math.Abs(b.CurrentCell.X-origin.X),1);Assert.LessOrEqual(Math.Abs(b.CurrentCell.Y-origin.Y),1);
        }
        [TestCase(false,0)][TestCase(true,1)]public void BlotunStealsOneOnlyWhenTheRoundActuallyFinishes(bool completed,int expected)
        {
            var b=Unit(DocumentedRoster.CreateBlotan(),2,5,BoardSide.Blue,2);var e=Dummy(5,0);Begin(b,e);int stolen=0;sim.CurrencyStolen+=(side,n)=>{if(side==BoardSide.Blue)stolen+=n;};if(completed)Call("Finish",(BoardSide?)BoardSide.Blue,"fixture completed round");else sim.Stop();Assert.AreEqual(expected,stolen);
        }
        [Test]public void ConfiguredImmovableBlocksBlotunsDisarmWithoutBlockingItsDamage()
        {
            var d=DocumentedRoster.CreateBlotan();d.AttackWindup=.1f;var b=Unit(d,2,5);var r=Unit(DocumentedRoster.CreateAtong(),3,5,BoardSide.Red,2);Begin(b,r);
            Assert.AreEqual(0,(int)Call("ControlImmunityUntil",Actor(r)),"Robtron is not immune while preparing its Flash.");
            sim.Step(OpeningFlashTiming.PreparationTicks(r.BaseStats,"robtron-unshakable")*CombatSimulation.TickDuration);
            Assert.Greater((int)Call("ControlImmunityUntil",Actor(r)),0);
            Basic(b,r);Assert.AreEqual(89,r.CurrentHealth);Assert.IsFalse(sim.CaptureStatusFrame(r).Statuses.Any(s=>s.Id=="disarm"));
        }
        [Test]public void BaltrikRetargetsEveryTickWhileItsActionClocksAreStillWaiting()
        {
            var b=Unit(DocumentedRoster.CreateAtori(),2,5);var one=Dummy(1,5);var two=Dummy(3,5);Begin(b,one,two);two.ApplyDamage(100);sim.Step(.1f);Assert.AreSame(two,Actor(b).GetType().GetField("LockedTarget").GetValue(Actor(b)));one.ApplyDamage(200);sim.Step(.1f);Assert.AreSame(one,Actor(b).GetType().GetField("LockedTarget").GetValue(Actor(b)));
        }
        [TestCase("akryn-draining-spin")][TestCase("aky-opening-flight")][TestCase("akryn-vital-drain")][TestCase("akryn-emergency-veil")]
        [TestCase("baltrik-stunning-headbutt")][TestCase("baltrik-opening-rage")][TestCase("baltrik-opening-shield")][TestCase("baltrik-hunters-fury")][TestCase("baltrik-haste-chase")]
        [TestCase("blotun-moonken-generation")][TestCase("blotun-faster-income")][TestCase("blotun-vanishing-escape")][TestCase("blotun-coin-heist")]
        public void FieldAbilityKeepsItsSlotArtwork(string effect)
        {Assert.IsNotNull(MonsterPouch.Local.AbilityArtwork.Get(effect),effect);}
        [TestCase("aky")][TestCase("atori")][TestCase("blotan")]
        public void AuthoredResourceUsesTheSameCurrentKitAsTheCanonicalFallback(string id)
        {
            var character=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.IsNotNull(character);var d=character.CreateRuntimeDefinition();var canonical=DocumentedRoster.CreateAll().Single(x=>x.Id==id);Assert.AreEqual(canonical.BaseAbility.EffectId,d.BaseAbility.EffectId);CollectionAssert.AreEqual(canonical.Tricks.Select(t=>t.EffectId),d.Tricks.Select(t=>t.EffectId));
            var stats=UnitStats.FromDefinition(d,new OwnedUnit(d));
            if(id=="aky")Assert.AreEqual(5,stats.BasicEnergyDrain);
            if(id=="atori"){Assert.AreEqual(TargetPolicy.LowestHealth,d.TargetPolicy);Assert.AreEqual("baltrik-opening-rage",d.PassiveAbility?.EffectId);Assert.IsTrue(stats.HasEffect("baltrik-opening-rage"));Assert.AreEqual(10,d.Effects.Alarde.Single().Payloads.Single().Amount);Assert.AreEqual(1,d.Effects.Alarde.Single().RequiredTrick);}
            if(id=="blotan"){Assert.AreEqual(.5f,stats.BasicDisarmDuration);Assert.AreEqual(AbilityAreaShape.Cross,stats.BasicRangeArea.Shape);}
        }
    }
}
