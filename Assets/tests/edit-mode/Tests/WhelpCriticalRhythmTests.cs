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
    public sealed class WhelpCriticalRhythmTests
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
        void Begin(params BattleUnit[] units){config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=definitions.ToArray();sim=new CombatSimulation(board);sim.ConfigureRuleEffects(config);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextAttack").SetValue(a,99999);a.GetType().GetField("NextMove").SetValue(a,99999);}}
        void Basic(BattleUnit source,BattleUnit target){Call("QueueBasicAttack",Actor(source),target);sim.Step(.1f);}
        float Speed(BattleUnit u)=>(float)Call("AttackSpeed",Actor(u),true);
        [TestCase(-1,10,15,false)][TestCase(0,10,20,false)][TestCase(1,15,15,false)]
        [TestCase(-1,10,15,true)][TestCase(0,10,20,true)][TestCase(1,15,15,true)]
        public void RobtronAlternatesNormalThenCriticalAndTrickTwoStartsCritical(int slot,int first,int second,bool coexistence)
        {
            var d=DocumentedRoster.CreateAtong();d.Damage=10;d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;
            var r=Unit(d,2,5,BoardSide.Blue,slot<0?Array.Empty<int>():new[]{slot});var enemyDefinition=coexistence?EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"):new UnitDefinition{Id="critical-fixture",Damage=0};enemyDefinition.MaxHealth=1000;var enemy=Unit(enemyDefinition,3,5,BoardSide.Red);Begin(r,enemy);
            Basic(r,enemy);Assert.AreEqual(1000-first,enemy.CurrentHealth);Basic(r,enemy);Assert.AreEqual(1000-first-second,enemy.CurrentHealth);
        }
        [TestCase(false)][TestCase(true)]public void PinnyDoesNotStackForZeroDamageOrForAnEscapedTarget(bool escaped)
        {
            var d=DocumentedRoster.CreateBugui();d.Damage=escaped?3:0;d.AttackWindup=.3f;
            var p=Unit(d,2,5);var enemy=Dummy(3,5);Begin(p,enemy);Call("QueueBasicAttack",Actor(p),enemy);
            if(escaped)Assert.IsTrue(board.TryRepositionUnit(enemy,board.GetCell(5,0)));sim.Step(.5f);
            Assert.AreEqual(1000,enemy.CurrentHealth);Assert.AreEqual(1,Speed(p),.001,"Starting or missing a basic grants no Escalador stack.");
        }
        [Test]public void PinnyAddsOneStackForAHitEvenIfOneBasicHasTwoImpactRoutes()
        {
            var d=DocumentedRoster.CreateBugui();d.AttackWindup=.1f;d.ProjectileSpeed=100;var p=Unit(d,2,5);var enemy=Dummy(3,5);Begin(p,enemy);
            Call("QueueBasicAttack",Actor(p),enemy);Call("QueueImpact",Actor(p),enemy,3,"bugui",false,1,false,true);sim.Step(.3f);
            Assert.Less(enemy.CurrentHealth,1000);Assert.AreEqual(1.15f,Speed(p),.001,"The same logical basic must not grant two stacks.");
        }
        [TestCase(false,2.5f)][TestCase(true,8.65f)]public void PinnyCapsOnlyWithoutHerSecondStar(bool upgraded,float expected)
        {
            var d=DocumentedRoster.CreateBugui();d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;d.ProjectileSpeed=100;
            var p=Unit(d,2,5,BoardSide.Blue,upgraded?new[]{1}:Array.Empty<int>());var enemy=Dummy(3,5,100000);Begin(p,enemy);
            for(int i=0;i<51;i++){Call("QueueBasicAttack",Actor(p),enemy);sim.Step(.2f);}Assert.AreEqual(expected,Speed(p),.001);
        }
        [Test]public void CanonicalCriticalAndEscalatorKitsPreserveIdsAndExposeFicheStats()
        {
            var r=DocumentedRoster.CreateAtong();Assert.AreEqual("Robtron",r.DisplayName);Assert.AreEqual(90,r.MaxHealth);Assert.AreEqual(35,r.Damage);Assert.AreEqual(3,r.AttackInterval);Assert.AreEqual(2.5f,r.MoveInterval);Assert.AreEqual("atong-critical",r.BaseAbility.Id);Assert.AreEqual(150,AbilityBalance.Value(r.BaseAbility,"damagePercent"));Assert.AreEqual(15,AbilityBalance.Value(r.Tricks[2],"duration"));
            var p=DocumentedRoster.CreateBugui();Assert.AreEqual("Pinny",p.DisplayName);Assert.AreEqual(35,p.MaxHealth);Assert.AreEqual(3,p.Damage);Assert.AreEqual(2.8f,p.AttackInterval);Assert.AreEqual("bugui-kill-power",p.Tricks[2].Id);Assert.AreEqual("pinny-shieldbreaker",p.Tricks[2].EffectId);Assert.AreEqual(20,p.Tricks[0].RangeBonus);
            var payload=p.Effects.Escalator.Single().Payloads.Single();Assert.AreEqual(15,payload.Amount);Assert.AreEqual(10,payload.MaxStacks);Assert.AreEqual(1,payload.StackLimitTrick);Assert.AreEqual(40,payload.AdditionalStacks);
            foreach(var d in new[]{r,p}){Assert.AreEqual(0,d.EnergyMax);Assert.IsNull(d.PassiveAbility);foreach(var a in new[]{d.BaseAbility}.Concat(d.Tricks))Assert.IsTrue(MonsterPouch.Local.AbilitySummaryDescriptions.HasSummary(a.EffectId),a.EffectId);}
        }
        [TestCase(false)][TestCase(true)]public void PinnyShieldbreakerChecksTheShieldAtImpactAndEachBasicStacksOnce(bool coexistence)
        {
            var d=DocumentedRoster.CreateBugui();d.AttackWindup=.1f;d.ProjectileSpeed=100;var p=Unit(d,2,5,BoardSide.Blue,2);
            var enemyDef=coexistence?EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"):new UnitDefinition{Id="shield-fixture",MaxHealth=1000,EnergyMax=100};enemyDef.MaxHealth=1000;var e=Unit(enemyDef,3,5,BoardSide.Red);Begin(p,e);
            Call("QueueBasicAttack",Actor(p),e);e.AddShield(10);sim.Step(.2f);Assert.AreEqual(1000,e.CurrentHealth);Assert.AreEqual(2,e.Shield);Assert.AreEqual(1.15f,Speed(p),.001);
            Call("QueueBasicAttack",Actor(p),e);sim.Step(.2f);Assert.AreEqual(994,e.CurrentHealth);Assert.AreEqual(1.30f,Speed(p),.001);
        }
        [TestCase(false)][TestCase(true)]public void PinnyMixedMatchDoesNotStackWhenZeroDamageOrInvulnerabilityCancelsContact(bool invulnerable)
        {
            var d=DocumentedRoster.CreateBugui();d.Damage=invulnerable?3:0;d.AttackWindup=.1f;d.ProjectileSpeed=100;var p=Unit(d,2,5);var ed=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");ed.MaxHealth=1000;var e=Unit(ed,3,5,BoardSide.Red);Begin(p,e);if(invulnerable)Actor(e).GetType().GetField("InvulnerableUntil").SetValue(Actor(e),1000);
            Basic(p,e);Assert.AreEqual(1,Speed(p),.001);Assert.AreEqual(1000,e.CurrentHealth);
        }
        [TestCase("robtron-alternating-critical")][TestCase("robtron-critical-force")][TestCase("robtron-perfect-strike")][TestCase("robtron-unshakable")]
        [TestCase("pinny-landed-escalation")][TestCase("pinny-extended-reach")][TestCase("pinny-peak-momentum")][TestCase("pinny-shieldbreaker")]
        public void CurrentEffectKeepsItsOriginalArtwork(string effect)
        {Assert.IsNotNull(MonsterPouch.Local.AbilityArtwork.Get(effect),effect);}
    }
}
