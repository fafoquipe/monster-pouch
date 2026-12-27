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
    public sealed class WudoReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,enemy;UnitDefinition definition;readonly List<BattleUnit> dolls=new List<BattleUnit>();
        [SetUp] public void Setup(){root=new GameObject("wudo-doll-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();dolls.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        void Begin(int[] tricks=null,bool eronya=false,Action<UnitDefinition> edit=null)
        {
            definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/kayon/Character").CreateRuntimeDefinition();edit?.Invoke(definition);var own=new OwnedUnit(definition);foreach(int i in tricks??Array.Empty<int>())own.Tricks[i]=true;source=Spawn("wudo",BoardSide.Blue,2,6,UnitStats.FromDefinition(definition,own));
            var victim=eronya?EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"):new UnitDefinition{Id="training-victim"};victim.MaxHealth=10000;victim.Damage=0;enemy=Spawn("enemy",BoardSide.Red,2,1,UnitStats.FromDefinition(victim));
        }
        void Start(){sim=new CombatSimulation(board,30,0);sim.Summoned+=(u,d)=>{if(d.Id=="dummy"){u.IsPassiveTrainingTarget=true;dolls.Add(u);}};sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Cast(){source.AddEnergy(20);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),enemy));}
        void CastAndSettle(){Cast();sim.Step(.7f);}
        List<ActorEffectBadge> Badges(BattleUnit u){var r=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(u,r);return r;}
        void Kill(BattleUnit doll){Call("DirectDamage",Clock(enemy),Clock(doll),1000);sim.Step(.1f);Assert.IsFalse(doll.IsAlive);}
        [Test] public void RuntimeKeepsProgressIdsHasTheDocumentedSlotsAndNoVisibleRoundLongDuration()
        {
            Begin();Assert.AreEqual("kayon-summon",definition.BaseAbility.Id);Assert.AreEqual(WudoReworkDefinition.Main,definition.BaseAbility.EffectId);CollectionAssert.AreEqual(new[]{"kayon-double-summon","kayon-dummy-health","kayon-dummy-legacy"},definition.Tricks.Select(t=>t.Id));Assert.AreEqual(AbilityAreaShape.Diamond,definition.Tricks[2].Area.Shape);Assert.AreEqual(2,definition.Tricks[2].Area.DiamondRadius);
            foreach(var a in new[]{definition.BaseAbility}.Concat(definition.Tricks))foreach(bool es in new[]{true,false}){string text=AbilitySummaryDescriptions.Describe(a,definition,es);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Contains("("),text);if(a==definition.Tricks[2])Assert.IsFalse(text.Contains("40"),text);}
        }
        [TestCase(false)] [TestCase(true)] public void ActualCastCreatesTwoRealDollsWithTheirOwnStatsAndReusesTheWoodenArt(bool health)
        {
            Begin(health?new[]{1}:null);Start();Cast();sim.Step(.3f);Assert.IsEmpty(dolls);sim.Step(.1f);Assert.AreEqual(2,dolls.Count);Assert.AreEqual(0,source.Energy);
            foreach(var doll in dolls){Assert.IsTrue(doll.IsCombatSummon);Assert.AreEqual(health?10:3,doll.CurrentHealth);Assert.AreEqual(7,doll.BaseStats.Attack);Assert.AreEqual(1,doll.BaseStats.AttackRange);Assert.AreEqual(1,doll.BaseStats.AttackInterval,.001f);Assert.AreEqual(.5f,doll.BaseStats.AttackWindup,.001f);Assert.AreEqual(.8f,doll.BaseStats.MoveInterval,.001f);Assert.AreEqual(5,doll.BaseStats.IQSpeed);Assert.AreEqual(0,doll.BaseStats.EnergyMax);Assert.IsFalse(Badges(doll).Any(s=>s.Effect==RuleEffectId.Clone));}
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,board.transform,Vector2.one,Vector2.zero);var view=dolls[0].gameObject.AddComponent<UnitPresentation>();view.Configure(dolls[0],mapper,Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").Get("dummy"));Assert.NotNull(view.Renderer.sprite);Assert.AreEqual("kayon-wooden-dummy",view.Renderer.sprite.name);
        }
        [TestCase(false,2,20)] [TestCase(true,5,25)] public void LivingDollLimitIsEnforcedAndADeathReopensOnlyTheFreedSlot(bool extra,int perCast,int cap)
        {
            Begin(extra?new[]{0}:null);Start();for(int i=0;i<cap/perCast;i++)CastAndSettle();Assert.AreEqual(cap,dolls.Count(d=>d.IsAlive));Assert.AreEqual(0,source.Energy);source.AddEnergy(20);Assert.IsFalse((bool)Call("TryEnergyAbility",Clock(source),enemy));Assert.AreEqual(20,source.Energy);
            Kill(dolls[0]);CastAndSettle();Assert.AreEqual(cap,dolls.Count(d=>d.IsAlive));Assert.AreEqual(cap+1,dolls.Count);Assert.AreEqual(cap,dolls.Where(d=>d.IsAlive).Select(d=>d.CurrentCell).Distinct().Count());
        }
        [TestCase(false)] [TestCase(true)] public void ThirdTrickAppliesTenAddedDamageInDiamondTwoToPeopleWithoutLeavingGroundBehind(bool eronya)
        {
            Begin(new[]{2},eronya);var inside=Spawn("inside",BoardSide.Blue,4,5,new UnitStats(100,4));var outside=Spawn("outside",BoardSide.Blue,4,4,new UnitStats(100,4));Start();CastAndSettle();var doll=dolls[0];var origin=doll.CurrentCell;Assert.AreEqual(board.GetCell(2,5),origin);BoardCell[] pulse=null;sim.AreaEffect+=(u,id,c)=>{if(id=="edited-area:"+WudoReworkDefinition.Legacy)pulse=c;};Kill(doll);Assert.NotNull(pulse);CollectionAssert.AreEquivalent(AbilityAreaResolver.Resolve(definition.Tricks[2].Area,origin.X,origin.Y,BoardManager.Width,BoardManager.Height).Select(c=>board.GetCell(c.X,c.Y)),pulse);
            Assert.AreEqual(14,(int)Call("BasicDamage",Clock(inside)));Assert.AreEqual(4,(int)Call("BasicDamage",Clock(outside)));Assert.IsTrue(Badges(inside).Any(s=>s.Effect==RuleEffectId.DamageAdd));Assert.AreEqual(-1,Badges(inside).Single(s=>s.Effect==RuleEffectId.DamageAdd).RemainingSeconds);
            var free=board.GetAllCells().First(c=>c.OccupiedBy==null&&c.ReservedBy==null&&Math.Abs(c.X-origin.X)+Math.Abs(c.Y-origin.Y)>2);Assert.IsTrue((bool)Call("Reposition",Clock(inside),free,true));Assert.IsTrue((bool)Call("Reposition",Clock(outside),origin,true));sim.Step(.2f);Assert.AreEqual(14,(int)Call("BasicDamage",Clock(inside)));Assert.AreEqual(4,(int)Call("BasicDamage",Clock(outside)));Assert.IsFalse(Badges(outside).Any(s=>s.Effect==RuleEffectId.DamageAdd));inside.ResetForCombat();sim.Step(.1f);Assert.AreEqual(4,(int)Call("BasicDamage",Clock(inside)));Assert.IsFalse(Badges(inside).Any(s=>s.Effect==RuleEffectId.DamageAdd));
        }
        [TestCase(1,14)] [TestCase(2,24)] public void LegacyStackLimitIsEditableAndRepeatingDeathsRespectsIt(int cap,int expectedDamage)
        {
            Begin(new[]{2},false,d=>d.Tricks[2].Parameters.Single(p=>p.Key=="maxStacks").Value=cap);Start();CastAndSettle();Assert.IsTrue(dolls.All(d=>Math.Abs(d.CurrentCell.X-source.CurrentCell.X)+Math.Abs(d.CurrentCell.Y-source.CurrentCell.Y)<=2));Kill(dolls[0]);Kill(dolls[1]);Assert.AreEqual(expectedDamage,(int)Call("BasicDamage",Clock(source)));Assert.AreEqual(cap,Badges(source).Single(s=>s.Effect==RuleEffectId.DamageAdd).Stacks);
        }
        [TestCase(false)] [TestCase(true)] public void DollsSurviveTheirCasterAndTheirLegacyStillBuffsTheRemainingDoll(bool eronya)
        {
            Begin(new[]{2},eronya);Start();CastAndSettle();Call("DirectDamage",Clock(enemy),Clock(source),1000);sim.Step(.1f);Assert.IsFalse(source.IsAlive);Assert.IsTrue(dolls.All(d=>d.IsAlive));Assert.IsFalse(sim.Finished);Assert.LessOrEqual(Math.Abs(dolls[0].CurrentCell.X-dolls[1].CurrentCell.X)+Math.Abs(dolls[0].CurrentCell.Y-dolls[1].CurrentCell.Y),2);Kill(dolls[0]);Assert.AreEqual(17,(int)Call("BasicDamage",Clock(dolls[1])));Assert.IsTrue(Badges(dolls[1]).Any(s=>s.Effect==RuleEffectId.DamageAdd));
        }
        [Test] public void EditedDollStatsDriveTheActorsInsteadOfLegacySummonFields()
        {
            Begin(null,false,d=>{foreach(var p in d.BaseAbility.Parameters){if(p.Key=="health")p.Value=9;if(p.Key=="damage")p.Value=11;if(p.Key=="range")p.Value=2;if(p.Key=="attackInterval")p.Value=.7f;if(p.Key=="firstAttack")p.Value=.2f;if(p.Key=="moveInterval")p.Value=.9f;if(p.Key=="iq")p.Value=4;}});Start();CastAndSettle();foreach(var doll in dolls){Assert.AreEqual(9,doll.CurrentHealth);Assert.AreEqual(11,doll.BaseStats.Attack);Assert.AreEqual(2,doll.BaseStats.AttackRange);Assert.AreEqual(.7f,doll.BaseStats.AttackInterval,.001f);Assert.AreEqual(.2f,doll.BaseStats.AttackWindup,.001f);Assert.AreEqual(.9f,doll.BaseStats.MoveInterval,.001f);Assert.AreEqual(4,doll.BaseStats.IQSpeed);}
        }
        [Test] public void ARealDollPreparesItsFirstMeleeForHalfASecondAndDealsSevenDamage()
        {
            Begin();Assert.IsTrue(board.TryRepositionUnit(source,board.GetCell(2,4)));Assert.IsTrue(board.TryRepositionUnit(enemy,board.GetCell(2,2)));Start();Cast();sim.Step(.4f);var doll=dolls.First(d=>Math.Max(Math.Abs(d.CurrentCell.X-enemy.CurrentCell.X),Math.Abs(d.CurrentCell.Y-enemy.CurrentCell.Y))<=1);float began=-1,hit=-1;sim.Attacked+=(u,t,p)=>{if(u==doll&&began<0)began=sim.Elapsed;};sim.Impacted+=(u,t,n)=>{if(u==doll&&n>0&&hit<0)hit=sim.Elapsed;};doll.IsPassiveTrainingTarget=false;for(int i=0;i<20&&hit<0;i++)sim.Step(.1f);Assert.GreaterOrEqual(began,0);Assert.GreaterOrEqual(hit,0);Assert.AreEqual(.5f,hit-began,.001f);Assert.AreEqual(9993,enemy.CurrentHealth);
        }
    }
}
