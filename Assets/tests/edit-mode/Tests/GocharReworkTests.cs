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
    public sealed class GocharReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,target;UnitDefinition definition;
        [SetUp] public void Setup(){root=new GameObject("gochar-leaf-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        void Begin(int trick=-1,bool eronya=false,Action<UnitDefinition> edit=null)
        {
            definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/gochan/Character").CreateRuntimeDefinition();edit?.Invoke(definition);var own=new OwnedUnit(definition);if(trick>=0)own.Tricks[trick]=true;
            source=Spawn("gochar",BoardSide.Blue,2,6,UnitStats.FromDefinition(definition,own));target=Spawn("target",BoardSide.Red,2,3,new UnitStats(200,0));
            if(eronya){var observer=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");observer.Damage=0;observer.MaxHealth=1000;Spawn("eronya-observer",BoardSide.Red,5,0,UnitStats.FromDefinition(observer));}
        }
        void Start(){sim=new CombatSimulation(board,12,0);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Hit(bool super=false,int damage=0)
        {
            Call("QueueImpact",Clock(source),target,damage,super?"gochan-super":"gochan",super,0);
            var impacts=(IList)typeof(CombatSimulation).GetField("pending",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);var p=impacts[impacts.Count-1];var type=p.GetType();
            int tick=(int)typeof(CombatSimulation).GetField("tick",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);type.GetField("DueTick").SetValue(p,tick);type.GetField("RangeValidated").SetValue(p,true);Call("ResolveDocumentedImpacts");
        }
        List<ActorEffectBadge> Badges(){var r=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(target,r);return r;}
        [Test] public void RuntimeRetainsProgressIdsAndExposesTheDocumentedSlotsAndBothEditableAreas()
        {
            Begin();Assert.AreEqual("gochan-seal-burst",definition.BaseAbility.Id);Assert.AreEqual(GocharReworkDefinition.Main,definition.BaseAbility.EffectId);
            CollectionAssert.AreEqual(new[]{"gochan-burn","gochan-expanded-seal","gochan-anti-heal"},definition.Tricks.Select(t=>t.Id));
            Assert.AreEqual(AbilityAreaShape.Cross,definition.BasicImpactArea.Shape);Assert.AreEqual(5,AbilityAreaResolver.Resolve(definition.BasicImpactArea,2,3,6,10).Count());
            Assert.AreEqual(AbilityAreaShape.Square,definition.BaseAbility.Area.Shape);Assert.AreEqual(9,AbilityAreaResolver.Resolve(definition.BaseAbility.Area,2,3,6,10).Count());
            Assert.AreEqual(AbilityAreaShape.Diamond,definition.Tricks[1].Area.Shape);Assert.AreEqual(13,AbilityAreaResolver.Resolve(definition.Tricks[1].Area,2,3,6,10).Count());
            foreach(var a in new[]{definition.BaseAbility}.Concat(definition.Tricks))foreach(bool es in new[]{true,false}){string text=AbilitySummaryDescriptions.Describe(a,definition,es);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Contains("("),text);}
        }
        [TestCase(false)] [TestCase(true)] public void BaseBasicHitsTheCrossAndExpandedBasicHitsItsDiagonals(bool expanded)
        {
            Begin(expanded?1:-1);var arm=Spawn("arm",BoardSide.Red,3,3,new UnitStats(100,0));var diagonal=Spawn("diagonal",BoardSide.Red,3,4,new UnitStats(100,0));Start();Hit(false,5);
            Assert.AreEqual(195,target.CurrentHealth);Assert.AreEqual(95,arm.CurrentHealth);Assert.AreEqual(expanded?95:100,diagonal.CurrentHealth);
        }
        [Test] public void SuperUsesNineOrThirteenCellsAndTheRealCastRestoresTwoEnergy()
        {
            Begin(1);var axial=Spawn("axial",BoardSide.Red,2,1,new UnitStats(100,0));var diagonal=Spawn("diagonal",BoardSide.Red,3,4,new UnitStats(100,0));Start();BoardCell[] cells=null;sim.AreaEffect+=(s,id,c)=>{if(id=="edited-area:"+GocharReworkDefinition.Expanded)cells=c;};
            source.AddEnergy(20);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),target));Assert.AreEqual(2,source.Energy);sim.Step(1f);
            Assert.AreEqual(180,target.CurrentHealth);Assert.AreEqual(80,axial.CurrentHealth);Assert.AreEqual(80,diagonal.CurrentHealth);Assert.NotNull(cells);Assert.AreEqual(13,cells.Length);
        }
        [TestCase(false)] [TestCase(true)] public void RepeatedBasicAndSuperBurnRefreshOnePersonalStreamForThreePulses(bool eronya)
        {
            Begin(0,eronya);Start();/* Zero base damage must not suppress a separately authored burn. */Hit();Hit();Hit(true);Assert.AreEqual(1,Badges().Count(b=>b.Effect==RuleEffectId.Burn));
            sim.Step(1f);Assert.AreEqual(198,target.CurrentHealth);sim.Step(1f);Assert.AreEqual(196,target.CurrentHealth);sim.Step(1.1f);Assert.AreEqual(194,target.CurrentHealth);Assert.IsFalse(Badges().Any(b=>b.Effect==RuleEffectId.Burn));
        }
        [TestCase(false)] [TestCase(true)] public void AntiHealIsEightyPercentForTwoSecondsAndOnlyBasicAttacksApplyIt(bool eronya)
        {
            Begin(2,eronya);Start();target.ApplyDamage(100);Hit(true);Call("Heal",Clock(target),10);Call("EronyaFlushPackets");Assert.AreEqual(110,target.CurrentHealth);Assert.IsFalse(Badges().Any(b=>b.Effect==RuleEffectId.AntiHeal));
            Hit();Call("Heal",Clock(target),10);Call("EronyaFlushPackets");Assert.AreEqual(112,target.CurrentHealth);Assert.IsTrue(Badges().Any(b=>b.Effect==RuleEffectId.AntiHeal));sim.Step(2.1f);Call("Heal",Clock(target),10);Call("EronyaFlushPackets");Assert.AreEqual(122,target.CurrentHealth);Assert.IsFalse(Badges().Any(b=>b.Effect==RuleEffectId.AntiHeal));
        }
        [Test] public void EditorValuesDriveThePurchasedBasicWidthAndSuperDiamondRadius()
        {
            Begin(1,false,d=>{d.Tricks[1].Area.DiamondRadius=1;d.Tricks[1].Parameters.Single(p=>p.Key=="basicWidth").Value=1;});var diagonal=Spawn("diagonal",BoardSide.Red,3,4,new UnitStats(100,0));Start();Hit(false,5);Assert.AreEqual(100,diagonal.CurrentHealth);Assert.AreEqual(1,source.BaseStats.BasicImpactArea.SquareSize);
            Hit(true,20);Assert.AreEqual(175,target.CurrentHealth);Assert.AreEqual(100,diagonal.CurrentHealth);Assert.AreEqual(1,source.BaseStats.AreaFor(GocharReworkDefinition.Expanded).DiamondRadius);
        }
        [Test] public void ReleasedSuperExplodesAtTheDefeatedTargetsLastCell()
        {
            Begin();var neighbor=Spawn("neighbor",BoardSide.Red,3,3,new UnitStats(100,0));Start();Call("QueueImpact",Clock(source),target,20,"gochan-super",true,0);sim.Step(.1f);Call("DirectDamage",Clock(source),Clock(target),1000);sim.Step(.1f);Assert.IsNull(target.CurrentCell);
            sim.Step(.6f);Assert.AreEqual(80,neighbor.CurrentHealth);Assert.IsFalse(target.IsAlive);
        }
    }
}
