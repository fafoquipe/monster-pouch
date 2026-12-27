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
    public sealed class JazzyReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,target;UnitDefinition definition;readonly List<BattleUnit> barrels=new List<BattleUnit>();
        [SetUp] public void Setup(){root=new GameObject("jazzy-barrel-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();barrels.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats,bool passive=true)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=passive;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        void Begin(int trick=-1,bool eronya=false,bool activeTarget=false,bool squareBarrelFixture=false)
        {
            definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/jazar/Character").CreateRuntimeDefinition();
            if(squareBarrelFixture)definition.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=5,IncludeCenter=true};
            var own=new OwnedUnit(definition);if(trick>=0)own.Tricks[trick]=true;
            source=Spawn("jazzy",BoardSide.Blue,2,6,UnitStats.FromDefinition(definition,own));
            UnitDefinition victim=eronya?EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"):new UnitDefinition{Id="training-victim"};victim.MaxHealth=200;victim.Damage=2;victim.AttackRange=6;victim.AttackInterval=.2f;victim.AttackWindup=.1f;victim.MoveInterval=.2f;victim.ProjectileSpeed=10;
            target=Spawn("target",BoardSide.Red,2,3,UnitStats.FromDefinition(victim),!activeTarget);
        }
        void Start(){sim=new CombatSimulation(board,15,0);sim.Summoned+=(u,d)=>{if(d.Id=="toxic-barrel")barrels.Add(u);};sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Cast(){source.AddEnergy(20);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),target));}
        void CastAndLand(){Cast();sim.Step(.8f);Assert.IsTrue(barrels.Count>0);Assert.IsTrue(barrels.All(b=>!b.IsFlying));}
        List<ActorEffectBadge> Badges(BattleUnit u){var r=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(u,r);return r;}
        void HitBasic(int damage=4)
        {
            Call("QueueImpact",Clock(source),target,damage,"jazar",false,0);var impacts=(IList)typeof(CombatSimulation).GetField("pending",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);var p=impacts[impacts.Count-1];var type=p.GetType();int tick=(int)typeof(CombatSimulation).GetField("tick",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);type.GetField("DueTick").SetValue(p,tick);type.GetField("RangeValidated").SetValue(p,true);Call("ResolveDocumentedImpacts");
        }
        [TestCase(false)] [TestCase(true)] public void BasicAndActualBarrelShareTheRadiationSnapshotAndCleanseImmediately(bool barrel)
        {
            Begin();Start();
            if(barrel){CastAndLand();barrels.Single().ApplyDamage(1);sim.Step(.1f);}else HitBasic();
            Assert.IsTrue(target.IsSlowed);// The status snapshot below owns effect identity; SlowEffectId is a legacy visual hint.
            var frame=sim.CaptureStatusFrame(target);var slow=frame.Statuses.Single(s=>s.Id=="slow");
            Assert.AreEqual(target.CombatResetVersion,slow.UnitResetVersion);
            Assert.AreEqual("jazzy-personal-slow",slow.EffectId);
            Call("EronyaCleanse",Clock(target));
            Assert.IsFalse(sim.CaptureStatusFrame(target).Statuses.Any(s=>s.Id=="slow"));
            Assert.IsFalse(target.IsSlowed);
        }
        [Test] public void RuntimeKeepsProgressIdsHasAnEnergySuperAndItsRealAuthoredBarrelArt()
        {
            Begin();Assert.AreEqual("jazar-radiation",definition.BaseAbility.Id);Assert.AreEqual(JazzyReworkDefinition.Main,definition.BaseAbility.EffectId);Assert.AreEqual(AbilityTrigger.Energy,definition.BaseAbility.Trigger);Assert.IsNull(definition.PassiveAbility);Assert.AreEqual(Resources.Load<CharacterDefinition>("MonsterPouch/Characters/jazar/Character").General.EnergyMax,definition.EnergyMax,"Keep the editable saved capacity.");Assert.AreEqual(50,definition.BasicSlowPercent);Assert.AreEqual(3,definition.BasicSlowDuration);
            CollectionAssert.AreEqual(new[]{"jazar-intense-radiation","jazar-cross","jazar-front-row"},definition.Tricks.Select(t=>t.Id));Assert.AreEqual(3,definition.BaseAbility.Area.SquareSize);var authored=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/jazar/Character").Upgrades[1].Definition.Area;Assert.AreEqual(authored.Shape,definition.Tricks[1].Area.Shape);Assert.AreEqual(authored.DiamondRadius,definition.Tricks[1].Area.DiamondRadius);
            foreach(var a in new[]{definition.BaseAbility}.Concat(definition.Tricks))foreach(bool es in new[]{true,false}){string text=AbilitySummaryDescriptions.Describe(a,definition,es);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Contains("("),text);}
            var art=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").Get("toxic-barrel");Assert.NotNull(art);Assert.AreEqual("toxic-barrel",art.Id);Assert.AreSame(ToxicBarrelArt.Sprite,art.Portrait);Assert.AreSame(Resources.Load<Sprite>(ToxicBarrelArt.Resource),art.Portrait);Assert.NotNull(art.Portrait.texture);Assert.Greater(art.Portrait.rect.width,16);
        }
        [TestCase(false)] [TestCase(true)] public void ActualCastThrowsAThreeHealthBarrelBehindTheEnemyAndOneNonlethalHitExplodesItOnce(bool eronya)
        {
            Begin(-1,eronya);var ally=Spawn("ally",BoardSide.Blue,3,2,new UnitStats(100,0));Start();Cast();sim.Step(.3f);Assert.IsEmpty(barrels);sim.Step(.1f);var barrel=barrels.Single();Assert.AreEqual(3,barrel.CurrentHealth);Assert.IsTrue(barrel.IsCombatSummon);Assert.IsTrue(barrel.IsFlying);Assert.AreEqual(board.GetCell(2,2),barrel.CurrentCell);Assert.AreEqual(2,source.Energy);
            Assert.IsTrue(sim.TryGetJazzyBarrelLaunch(barrel,out var origin));Assert.AreEqual(source.CurrentCell,origin);sim.Step(.4f);Assert.IsFalse(barrel.IsFlying);Assert.IsFalse(sim.TryGetJazzyBarrelLaunch(barrel,out _));int blasts=0;sim.AreaEffect+=(s,id,c)=>{if(id=="edited-area:"+JazzyReworkDefinition.Main){blasts++;Assert.AreEqual(9,c.Length);}};
            Call("DirectDamage",Clock(target),Clock(barrel),1);Call("EronyaFlushPackets");Assert.AreEqual(2,barrel.CurrentHealth);sim.Step(.1f);Assert.AreEqual(195,target.CurrentHealth);Assert.AreEqual(100,ally.CurrentHealth);Assert.IsFalse(barrel.IsAlive);Assert.IsNull(barrel.CurrentCell);Assert.AreEqual(1,blasts);Assert.IsTrue(Badges(target).Any(s=>s.Effect==RuleEffectId.Slow));sim.Step(.3f);Assert.AreEqual(195,target.CurrentHealth);Assert.AreEqual(1,blasts);
        }
        [Test] public void FractionalHealthLossStillTriggersEvenWhenTheBarrelIsHealedBeforeTheNextTick()
        {
            Begin();Start();CastAndLand();var barrel=barrels.Single();typeof(BattleUnit).GetMethod("SetPreciseCombatHealth",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(barrel,new object[]{2.6m});Assert.AreEqual(3,barrel.CurrentHealth);barrel.Heal(1);Assert.AreEqual(2.6m,barrel.PreciseHealth);sim.Step(.1f);Assert.AreEqual(195,target.CurrentHealth);Assert.IsFalse(barrel.IsAlive);
        }
        [TestCase(false)] [TestCase(true)] public void SecondTrickGrowsTheBarrelBlastFromNineToTwentyFiveCells(bool expanded)
        {
            Begin(expanded?1:-1,squareBarrelFixture:true);var far=Spawn("far",BoardSide.Red,4,2,new UnitStats(100,0));Start();CastAndLand();BoardCell[] cells=null;sim.AreaEffect+=(s,id,c)=>{if(id=="edited-area:"+(expanded?JazzyReworkDefinition.Expanded:JazzyReworkDefinition.Main))cells=c;};barrels.Single().ApplyDamage(1);sim.Step(.1f);Assert.NotNull(cells);Assert.AreEqual(expanded?25:9,cells.Length);Assert.AreEqual(expanded?95:100,far.CurrentHealth);
        }
        [TestCase(false)] [TestCase(true)] public void SecondTrickTurnsTheBasicIntoAFiveCellCrossWithoutHittingDiagonals(bool expanded)
        {
            Begin(expanded?1:-1);var arm=Spawn("arm",BoardSide.Red,3,3,new UnitStats(100,0));var diagonal=Spawn("diagonal",BoardSide.Red,3,4,new UnitStats(100,0));Start();HitBasic();Assert.AreEqual(196,target.CurrentHealth);Assert.AreEqual(expanded?96:100,arm.CurrentHealth);Assert.AreEqual(100,diagonal.CurrentHealth);
        }
        [Test] public void ThirdTrickThrowsThreeDistinctBarrelsAtItsThreePreferencesWithoutAnOpeningGroundZone()
        {
            Begin(2);var second=Spawn("second",BoardSide.Red,4,3,new UnitStats(100,0));Start();Assert.IsFalse(target.IsSlowed);Assert.IsFalse(second.IsSlowed);Assert.IsEmpty(Badges(target));CastAndLand();Assert.AreEqual(3,barrels.Count);CollectionAssert.AreEquivalent(new[]{board.GetCell(2,5),board.GetCell(2,2),board.GetCell(4,2)},barrels.Select(b=>b.CurrentCell));Assert.IsTrue(barrels.All(b=>b.IsAlive));
        }
        [TestCase(false)] [TestCase(true)] public void SlowIsPersonalNonStackingAndExpiresAfterThreeSecondsOnBothRosters(bool eronya)
        {
            Begin(-1,eronya);Start();Call("Radiation",Clock(source),Clock(target));Call("Radiation",Clock(source),Clock(target));Assert.AreEqual(1,Badges(target).Count(s=>s.Effect==RuleEffectId.Slow));Assert.AreEqual(1f/1.5f,(float)Call("AttackSpeed",Clock(target),true),.001f);Assert.IsTrue(target.IsSlowed);sim.Step(3.1f);Assert.AreEqual(1f,(float)Call("AttackSpeed",Clock(target),true),.001f);Assert.IsFalse(target.IsSlowed);Assert.IsFalse(Badges(target).Any(s=>s.Effect==RuleEffectId.Slow));
        }
        [TestCase(false)] [TestCase(true)] public void FirstTricksHundredPercentSlowKeepsBasicsAtHalfRateAndPreservesMovementWithoutApplyingStun(bool eronya)
        {
            Begin(0,eronya,true);var moverDefinition=new UnitDefinition{Id="training-mover",UsesDocumentedRules=true,MaxHealth=100,Damage=1,AttackRange=1,AttackInterval=1,AttackWindup=.1f,MoveInterval=.2f};var mover=Spawn("mover",BoardSide.Red,5,6,UnitStats.FromDefinition(moverDefinition),false);Start();int attacks=0,moves=0;sim.Attacked+=(u,t,r)=>{if(u==target||u==mover)attacks++;};sim.Moved+=(u,f,t)=>{if(u==target||u==mover)moves++;};
            Call("Radiation",Clock(source),Clock(target));Call("Radiation",Clock(source),Clock(mover));sim.Step(2.9f);Assert.Greater(attacks,1,"100% slow must allow repeated basic attacks while active.");Assert.AreEqual(.5f,(float)Call("AttackSpeed",Clock(target),true),.001f);Assert.AreEqual(0,moves);Assert.IsFalse(target.IsStunned);Assert.IsFalse(mover.IsStunned);Assert.IsTrue(Badges(target).Any(s=>s.Effect==RuleEffectId.Slow));Assert.IsFalse(Badges(target).Any(s=>s.Effect==RuleEffectId.Stun));sim.Step(.5f);Assert.Greater(attacks,0);Assert.Greater(moves,0);
        }
        [TestCase(false)] [TestCase(true)] public void AReleasedBarrelStillExplodesAfterItsCasterDies(bool eronya)
        {
            Begin(-1,eronya);Spawn("surviving-ally",BoardSide.Blue,5,8,new UnitStats(100,0));Start();CastAndLand();Call("DirectDamage",Clock(target),Clock(source),1000);sim.Step(.1f);Assert.IsFalse(source.IsAlive);barrels.Single().ApplyDamage(5);sim.Step(.1f);Assert.AreEqual(195,target.CurrentHealth);Assert.IsFalse(barrels.Single().IsAlive);
        }
        [Test] public void ActualSummonEventPlaysTheAuthoredBarrelsFlightAndLandsAtItsOwnedCell()
        {
            Begin();Start();var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,board.transform,Vector2.one,Vector2.zero);UnitPresentation view=null;Vector3 from=default,to=default;
            sim.Summoned+=(unit,d)=>{if(d.Id!="toxic-barrel")return;view=unit.gameObject.AddComponent<UnitPresentation>();view.Configure(unit,mapper,Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").Get(d.Id));Assert.IsTrue(sim.TryGetJazzyBarrelLaunch(unit,out var origin));from=mapper.GetWorldPosition(origin);to=mapper.GetWorldPosition(unit.CurrentCell);view.Move(from,to,unit.FlightDuration);};
            Cast();sim.Step(.4f);Assert.NotNull(view);Assert.AreEqual(from,view.transform.position);view.AdvancePresentation(.2f);Assert.AreSame(ToxicBarrelArt.Sprite,view.Renderer.sprite);Assert.Greater(view.VisualRoot.localPosition.y,.1f);Assert.Greater(Vector3.Distance(to,view.transform.position),.1f);Assert.Greater(Vector3.Distance(from,view.transform.position),.1f);sim.Step(.4f);view.AdvancePresentation(.2f);Assert.AreEqual(to,view.transform.position);Assert.IsFalse(view.IsMoving);
        }
    }
}
