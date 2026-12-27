using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class ProtectoraReworkTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit guard,allyA,allyB,enemy;
        [SetUp] public void Setup(){root=new GameObject("protectora-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,UnitStats stats,int x,int y)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);unit.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;}
        void Begin(bool speed,bool reinforced,bool explosion,float duration=3,AbilityAreaDefinition area=null,bool onBreak=true,bool onExpire=true,AbilityAreaDefinition explosionArea=null)
        {
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/protectora-del-mausoleo/Character");Assert.NotNull(asset);
            var def=asset.CreateRuntimeDefinition();def.AttackInterval=1000;def.MaxHealth=100;
            def.BaseAbility.Parameters=new[]{new AbilityParameter{Key="shield",Value=20},new AbilityParameter{Key="duration",Value=duration},new AbilityParameter{Key="range",Value=4}};
            def.BaseAbility.Area=area;
            def.Tricks[0].Parameters=new[]{new AbilityParameter{Key="attackSpeedPercent",Value=15}};
            def.Tricks[1].Parameters=new[]{new AbilityParameter{Key="shield",Value=30}};
            def.Tricks[2].Parameters=new[]{new AbilityParameter{Key="damage",Value=7},new AbilityParameter{Key="radius",Value=1},
                new AbilityParameter{Key="visualSize",Value=1},new AbilityParameter{Key="onBreak",Value=onBreak?1:0},new AbilityParameter{Key="onExpire",Value=onExpire?1:0}};
            def.Tricks[2].Area=explosionArea;
            var owned=new OwnedUnit(def);owned.Tricks[0]=speed;owned.Tricks[1]=reinforced;owned.Tricks[2]=explosion;
            guard=Spawn("guard",BoardSide.Blue,UnitStats.FromDefinition(def,owned),2,6);
            allyA=Spawn("ally-a",BoardSide.Blue,new UnitStats(100,0),0,6);
            allyB=Spawn("ally-b",BoardSide.Blue,new UnitStats(200,0,attackInterval:1f,attackWindup:.9f),3,6);
            enemy=Spawn("enemy",BoardSide.Red,new UnitStats(1000,0),4,6);
            sim=new CombatSimulation(board,1,0);sim.Begin(new[]{guard,allyA,allyB,enemy});
            allyA.ApplyDamage(70);allyB.ApplyDamage(160);
        }
        object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>()
            .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Call(string name,params object[] args)=>typeof(CombatSimulation).GetMethod(name,Hidden).Invoke(sim,args);
        BattleUnit Planned()
        {
            var args=new[]{Clock(guard),null};Assert.IsTrue((bool)Call("EronyaGeotharTryPlanCast",args));
            return (BattleUnit)args[1].GetType().GetField("Target").GetValue(args[1]);
        }
        float Speed(BattleUnit unit)=>(float)Call("AttackSpeed",Clock(unit),true);
        void Cast(){guard.IsPassiveTrainingTarget=false;guard.AddEnergy(guard.BaseStats.EnergyMax);sim.Step(.5f);guard.IsPassiveTrainingTarget=true;}
        void Hit(BattleUnit source,BattleUnit target,int amount)
        {
            var origin=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Ability");
            Call("EronyaDealDamage",Clock(source),Clock(target),(float)amount,"fixture",origin,0f,true,false);Call("EronyaFlushPackets");
        }
        [Test] public void SelectsLowestHealthFractionIncludingSelfAndHonorsEditedArea()
        {
            Begin(false,false,false);Assert.AreSame(allyB,Planned(),"40/200 is lower than 30/100.");
            guard.ApplyDamage(guard.CurrentHealth-1);Assert.AreSame(guard,Planned());
        }
        [Test] public void EditedAreaExcludesOutOfAreaAllies()
        {
            Begin(false,false,false,area:new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3});
            Assert.AreSame(allyB,Planned());allyB.Heal(160);Assert.AreSame(guard,Planned(),"Distant ally A is outside the area.");
        }
        [TestCase(AbilityAreaShape.Cross)] [TestCase(AbilityAreaShape.Diamond)]
        public void SelectionUsesConfiguredCrossOrDiamond(AbilityAreaShape shape)
        {
            var area=new AbilityAreaDefinition{Shape=shape,DiamondRadius=1,IncludeCenter=true,RightWidth=1,RightDepth=1};
            Begin(false,false,false,area:area);Assert.AreSame(allyB,Planned());
            allyB.Heal(160);Assert.AreSame(guard,Planned());
        }
        [Test] public void ReinforcedShieldProtectsLifeAndOnlyItsSpeedBonusEndsOnBreak()
        {
            Begin(true,true,true);Cast();Assert.AreEqual(30,allyB.Shield);Assert.That(Speed(allyB),Is.EqualTo(1.15f).Within(.001f));
            int before=allyB.CurrentHealth,enemyBefore=enemy.CurrentHealth;Hit(enemy,allyB,31);
            Assert.AreEqual(0,allyB.Shield);Assert.AreEqual(before-1,allyB.CurrentHealth);
            Assert.That(Speed(allyB),Is.EqualTo(1f).Within(.001f));Assert.AreEqual(enemyBefore-7,enemy.CurrentHealth);
            sim.Step(.2f);Assert.AreEqual(enemyBefore-7,enemy.CurrentHealth,"The shield explodes only once.");
        }
        [Test] public void ExpirationExplodesOnceButRoundCleanupDoesNot()
        {
            Begin(false,false,true,duration:.3f);Cast();Assert.AreEqual(20,allyB.Shield);int before=enemy.CurrentHealth;
            sim.Step(.3f);Assert.AreEqual(0,allyB.Shield);Assert.AreEqual(before-7,enemy.CurrentHealth);
            sim.Stop();Assert.AreEqual(before-7,enemy.CurrentHealth);
        }
        [Test] public void SelfShieldReceivesSpeedAndActiveShieldDoesNotExplodeOnCleanup()
        {
            Begin(true,false,true);guard.ApplyDamage(guard.CurrentHealth-1);Cast();
            Assert.AreEqual(20,guard.Shield);Assert.That(Speed(guard),Is.EqualTo(1.15f).Within(.001f));
            int before=enemy.CurrentHealth;sim.Stop();Assert.AreEqual(before,enemy.CurrentHealth);
        }
        [Test] public void BreakExplosionCanBeDisabledIndependently()
        {
            Begin(false,false,true,onBreak:false);Cast();int before=enemy.CurrentHealth;Hit(enemy,allyB,20);
            Assert.AreEqual(0,allyB.Shield);Assert.AreEqual(before,enemy.CurrentHealth);
        }
        [Test] public void ExpiryExplosionCanBeDisabledIndependently()
        {
            Begin(false,false,true,duration:.3f,onExpire:false);Cast();int before=enemy.CurrentHealth;
            sim.Step(.3f);Assert.AreEqual(0,allyB.Shield);Assert.AreEqual(before,enemy.CurrentHealth);
        }
        [Test] public void ShieldSpeedDoesNotRemoveAnotherCharactersHaste()
        {
            Begin(true,false,false);
            var status=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"AttackSpeed");
            var stacking=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStackRule",BindingFlags.NonPublic),"RefreshStrongest");
            Assert.IsTrue((bool)Call("EronyaApplyStatus",Clock(allyA),Clock(allyB),status,"fixture-haste",.25f,50,stacking));
            Cast();Assert.That(Speed(allyB),Is.EqualTo(1.4f).Within(.001f));Hit(enemy,allyB,20);
            Assert.That(Speed(allyB),Is.EqualTo(1.25f).Within(.001f));
        }
        [Test] public void ExplosionUsesEditedCrossRatherThanTheDefaultRadius()
        {
            Begin(false,false,true,explosionArea:new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,UpWidth=1,UpDepth=1});
            Cast();int before=enemy.CurrentHealth;Hit(enemy,allyB,20);
            Assert.AreEqual(0,allyB.Shield);Assert.AreEqual(before,enemy.CurrentHealth,"The enemy is right of the center, outside the upward-only cross.");
        }
        [Test] public void ShieldSpeedShortensTheRecipientsActualAttackCycle()
        {
            Begin(true,false,false);Cast();var starts=new System.Collections.Generic.List<float>();
            allyB.IsPassiveTrainingTarget=false;
            sim.Attacked+=(actor,target,projectile)=>{if(actor==allyB)starts.Add(sim.Elapsed);};
            for(int i=0;i<35&&starts.Count<2;i++)sim.Step(.1f);
            Assert.GreaterOrEqual(starts.Count,2);Assert.That(starts[1]-starts[0],Is.EqualTo(.9f).Within(.001f));
        }
    }
}
