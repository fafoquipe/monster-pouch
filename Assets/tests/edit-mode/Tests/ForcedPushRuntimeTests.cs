using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class ForcedPushRuntimeTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        MatchConfig config;
        CombatSimulation simulation;
        readonly List<Object> assets=new List<Object>();
        [SetUp]public void SetUp()
        {
            root=new GameObject("forced-push-runtime");board=root.AddComponent<BoardManager>();board.BuildBoard();
            config=ScriptableObject.CreateInstance<MatchConfig>();config.Characters=Array.Empty<CharacterDefinition>();
        }
        [TearDown]public void TearDown()
        {simulation?.Stop();Object.DestroyImmediate(root);Object.DestroyImmediate(config);foreach(var asset in assets)Object.DestroyImmediate(asset);assets.Clear();}
        static UnitDefinition Definition(string id="push-qa",bool documented=true)=>new UnitDefinition {
            Id=id,UsesDocumentedRules=documented,MaxHealth=1000,Damage=2,AttackRange=6,
            AttackWindup=.1f,AttackInterval=.1f,MoveInterval=.1f,IQSpeed=10
        };
        BattleUnit Unit(BoardSide side,int x,int y,bool documented=true,UnitDefinition definition=null,int trick=-1)
        {
            var go=new GameObject(side+"-"+x+"-"+y);go.transform.SetParent(root.transform);
            var actual=definition??Definition(documented:documented);var owned=new OwnedUnit(actual);if(trick>=0)owned.Tricks[trick]=true;
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(go.name,side,UnitStats.FromDefinition(actual,owned));
            Assert.True(board.TryOccupyCell(unit,x,y));unit.IsPassiveTrainingTarget=true;return unit;
        }
        void Begin(params BattleUnit[] units)
        {simulation=new CombatSimulation(board,123);simulation.ConfigureRuleEffects(config);simulation.Begin(units);}
        object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(simulation)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Call(string name,params object[] supplied)
        {
            var matches=typeof(CombatSimulation).GetMethods(Private).Where(m=>m.Name==name&&m.GetParameters().Length>=supplied.Length&&m.GetParameters().Skip(supplied.Length).All(p=>p.IsOptional)).ToArray();
            Assert.That(matches.Length,Is.EqualTo(1),name);
            var args=matches[0].GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return matches[0].Invoke(simulation,args);
        }
        void Advance(int ticks){for(int i=0;i<ticks;i++)simulation.Step(.1f);}
        void Apply(BattleUnit source,BattleUnit target,float seconds,int cells=1)=>Call("ApplyRulePayload",Clock(source),Clock(target),new EffectPayload {Effect=RuleEffectId.Push,Amount=cells,DurationSeconds=seconds},"push-qa");
        void Cell(BattleUnit unit,int x,int y){Assert.That(unit.CurrentCell.X,Is.EqualTo(x));Assert.That(unit.CurrentCell.Y,Is.EqualTo(y));}

        [TestCase(4,6,2,5,1,1,4)]
        [TestCase(0,3,2,4,1,3,5)]
        [TestCase(3,5,2,4,1,1,3)]
        [TestCase(4,6,3,5,2,1,3)]
        [TestCase(2,0,3,4,1,3,5)]
        [TestCase(2,2,2,4,2,2,6)]
        [TestCase(2,2,2,4,0,2,4)]
        public void LandingFollowsObliqueRayAndForwardExitEdge(int ox,int oy,int x,int y,int cells,int expectedX,int expectedY)
        {
            var source=Unit(BoardSide.Blue,ox,oy);var target=Unit(BoardSide.Red,x,y);Begin(source,target);
            var result=(BoardCell)Call("ResolvePushDestination",target.CurrentCell,source.CurrentCell,cells);
            Assert.That(result.X,Is.EqualTo(expectedX));Assert.That(result.Y,Is.EqualTo(expectedY));
        }
        [Test]public void DiagonalCannotCutOccupiedOrReservedCorners()
        {
            var source=Unit(BoardSide.Blue,4,6);var target=Unit(BoardSide.Red,2,4);var blocker=Unit(BoardSide.Blue,1,4);Begin(source,target,blocker);
            Assert.False((bool)Call("EronyaPush",Clock(source),Clock(target),1,.3f));Cell(target,2,4);Assert.False(target.IsBeingPushed);
            Assert.True(board.TryRepositionUnit(blocker,board.GetCell(5,8)));Assert.True(board.TryReserveCell(blocker,1,4));
            Assert.False((bool)Call("EronyaPush",Clock(source),Clock(target),1,.3f));Cell(target,2,4);
        }
        [Test]public void BlockedRouteStopsAtLastFreeCell()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,3);Begin(source,target);
            typeof(BoardCell).GetMethod("TrySetBlocked",Private).Invoke(board.GetCell(2,5),new object[]{true});
            Assert.True((bool)Call("EronyaPush",Clock(source),Clock(target),4,.6f));Cell(target,2,4);Assert.That(target.PushDuration,Is.EqualTo(.6f).Within(.0001f));
        }
        [TestCase(true)] [TestCase(false)]
        public void TotalFlightTimeIsIndependentOfDistanceAndCorePath(bool documented)
        {
            var source=Unit(BoardSide.Blue,2,1,documented);var shortTarget=Unit(BoardSide.Red,1,3,documented);var longTarget=Unit(BoardSide.Red,3,3,documented);Begin(source,shortTarget,longTarget);
            Apply(source,shortTarget,.6f,1);Apply(source,longTarget,.6f,3);
            Assert.That(shortTarget.PushDuration,Is.EqualTo(.6f).Within(.0001f));Assert.That(longTarget.PushDuration,Is.EqualTo(.6f).Within(.0001f));
            Advance(5);Assert.True(shortTarget.IsBeingPushed);Assert.True(longTarget.IsBeingPushed);
            Assert.That(shortTarget.PushRemaining,Is.EqualTo(.1f).Within(.0001f));Assert.That(longTarget.PushRemaining,Is.EqualTo(.1f).Within(.0001f));
            Advance(1);Assert.False(shortTarget.IsBeingPushed);Assert.False(longTarget.IsBeingPushed);
        }
        [Test]public void RootAndStunDoNotCancelPushAndIncomingDamageStillLands()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,3);Begin(source,target);
            Call("Stun",Clock(target),20);Clock(target).GetType().GetField("RootUntil").SetValue(Clock(target),20);target.IsRooted=true;Apply(source,target,.6f);
            Assert.True(target.IsBeingPushed);Assert.False(target.IsFlying);var hp=target.PreciseHealth;
            Call("DirectDamage",Clock(source),Clock(target),10);Call("EronyaFlushPackets");Assert.That(target.PreciseHealth,Is.LessThan(hp));
            Advance(2);Assert.True(target.IsBeingPushed);
        }
        [TestCase(true)] [TestCase(false)]
        public void PushedActorCannotAttackOrMoveVoluntarily(bool documented)
        {
            var source=Unit(BoardSide.Blue,2,1,documented);var target=Unit(BoardSide.Red,2,3,documented);Begin(source,target);Advance(10);
            Apply(source,target,.6f);var destination=target.CurrentCell;target.IsPassiveTrainingTarget=false;
            int attacks=0;simulation.Attacked+=(unit,enemy,projectile)=>{if(unit==target)attacks++;};
            var clock=Clock(target);clock.GetType().GetField("NextAttack").SetValue(clock,0);clock.GetType().GetField("NextMove").SetValue(clock,0);
            Advance(5);Assert.That(attacks,Is.Zero);Assert.AreSame(destination,target.CurrentCell);Assert.True(target.IsBeingPushed);
        }
        [Test]public void InstantAndZeroDistanceAreIndependent()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,3);Begin(source,target);var snapshots=new List<CombatDisplacementSnapshot>();simulation.Displaced+=snapshots.Add;
            Apply(source,target,0);Cell(target,2,4);Assert.False(target.IsBeingPushed);Assert.True(snapshots.Single().IsAuthoritativeInstant);
            Apply(source,target,.6f,0);Cell(target,2,4);Assert.That(snapshots.Count,Is.EqualTo(1));
        }
        [Test]public void SnapshotAndClockUseQuantizedTotalTime()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,3);Begin(source,target);CombatDisplacementSnapshot motion=default;simulation.Displaced+=value=>motion=value;
            Apply(source,target,.31f);Assert.That(motion.EndTick-motion.StartTick,Is.EqualTo(4));Assert.False(motion.IsAuthoritativeInstant);Assert.That(target.PushDuration,Is.EqualTo(.4f).Within(.0001f));
        }
        [Test]public void DeathResetAndRoundStopClearPush()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,3);Begin(source,target);Apply(source,target,.6f);target.ResetForCombat();Assert.False(target.IsBeingPushed);
            typeof(BattleUnit).GetMethod("BeginPush",Private).Invoke(target,new object[]{.6f});target.SetPreciseCombatHealth(0m);Assert.False(target.IsBeingPushed);
            target.ResetForCombat();typeof(BattleUnit).GetMethod("BeginPush",Private).Invoke(target,new object[]{.6f});simulation.Stop();Assert.False(target.IsBeingPushed);
        }
        [Test]public void AbilityAndBasicTimesRemainIndependentAfterSerialization()
        {
            var a=ScriptableObject.CreateInstance<CharacterAttack>();var b=ScriptableObject.CreateInstance<CharacterAttack>();assets.Add(a);assets.Add(b);
            a.EffectsAuthored=b.EffectsAuthored=true;
            a.BasicEffects=new[]{new BasicEffectAssignment {Payload=new EffectPayload {Effect=RuleEffectId.Push,Amount=1,DurationSeconds=.2f}}};
            b.BasicEffects=new[]{new BasicEffectAssignment {Payload=new EffectPayload {Effect=RuleEffectId.Push,Amount=3,DurationSeconds=.8f}}};
            var da=new UnitDefinition();var db=new UnitDefinition();a.Apply(da);b.Apply(db);
            var copiedA=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(da));var copiedB=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(db));
            Assert.That(copiedA.BasicEffects[0].Payload.DurationSeconds,Is.EqualTo(.2f));Assert.That(copiedB.BasicEffects[0].Payload.DurationSeconds,Is.EqualTo(.8f));
            var aa=new TrickDefinition {EffectId="cael-torbellino-de-hojas",Parameters=new[]{new AbilityParameter {Key="pushTravelSeconds",Value=.2f}}};
            var ab=new TrickDefinition {EffectId="zephalontropo-esfera-comprimida",Parameters=new[]{new AbilityParameter {Key="pushTravelSeconds",Value=.8f}}};
            Assert.That(AbilityBalance.Resolve(JsonUtility.FromJson<TrickDefinition>(JsonUtility.ToJson(aa))).Single(p=>p.Key=="pushTravelSeconds").Value,Is.EqualTo(.2f));
            Assert.That(AbilityBalance.Resolve(JsonUtility.FromJson<TrickDefinition>(JsonUtility.ToJson(ab))).Single(p=>p.Key=="pushTravelSeconds").Value,Is.EqualTo(.8f));
        }
        [TestCase("cael-torbellino-de-hojas")][TestCase("korran-bastion-imperial")][TestCase("palista-golpe-de-vendaval")]
        [TestCase("zephalontropo-esfera-comprimida")][TestCase("tamar-pushing-tide")][TestCase("anuik-revive-impact")]
        public void EveryAuthoredPushAbilityExposesItsOwnDefaultTime(string effect)
        {Assert.That(AbilityBalance.Resolve(new TrickDefinition{EffectId=effect}).Single(p=>p.Key=="pushTravelSeconds").Value,Is.EqualTo(.3f).Within(.0001f));}

        static UnitDefinition Character(string id,string effect,float seconds)
        {
            var asset=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Resources/MonsterPouch/Characters/"+id+"/Character.asset");
            Assert.NotNull(asset,id);var definition=asset.CreateRuntimeDefinition();var ability=definition.BaseAbility;
            Assert.That(ability.EffectId,Is.EqualTo(effect));
            ability.Parameters=ability.Parameters.Where(p=>p.Key!="pushTravelSeconds").Concat(new[]{new AbilityParameter{Key="pushTravelSeconds",Value=seconds}}).ToArray();
            return definition;
        }
        [Test]public void HymalPullFollowsTargetRayAndStopsBeforeItsCaster()
        {
            var definition=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Resources/MonsterPouch/Characters/hymay/Character.asset").CreateRuntimeDefinition();
            definition.BaseAbility.Parameters=definition.BaseAbility.Parameters.Where(p=>p.Key!="pullDuration").Concat(new[]{new AbilityParameter{Key="pullDuration",Value=.6f}}).ToArray();
            var hymal=Unit(BoardSide.Blue,4,6,definition:definition);
            var target=Unit(BoardSide.Red,1,5);Begin(hymal,target);Call("ApplyHymalSuperEffects",Clock(hymal),Clock(target));
            Cell(target,3,6);Assert.True(target.IsBeingPulled);Assert.False(target.IsBeingPushed);Assert.That(target.PullDuration,Is.EqualTo(.6f).Within(.0001f));
            Advance(6);Cell(target,3,6);Assert.False(target.IsBeingPulled);
        }
        [Test]public void BrolPullUsesItsTreeAsOriginAndCrossesIntermediateObstacles()
        {
            var definition=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Resources/MonsterPouch/Characters/arboreo/Character.asset").CreateRuntimeDefinition();
            var pull=definition.Tricks.Single(t=>t.EffectId==BrolReworkDefinition.Pull);
            // Isolate trajectory from the editable live target-acquisition radius (currently two tiles).
            pull.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=4,IncludeCenter=true};
            pull.Parameters=pull.Parameters.Where(p=>p.Key!="pullDuration").Concat(new[]{new AbilityParameter{Key="pullDuration",Value=.45f}}).ToArray();
            var owner=Unit(BoardSide.Blue,0,8,definition:definition,trick:1);var target=Unit(BoardSide.Red,1,5);Begin(owner,target);
            var tree=Call("SpawnBrolTree",Clock(owner),board.GetCell(4,6),40,false);Assert.NotNull(tree);
            var trees=(IEnumerable)typeof(CombatSimulation).GetField("brolTrees",Private).GetValue(simulation);var state=trees.Cast<object>().Single();state.GetType().GetField("NextPull").SetValue(state,0);
            Call("TickBrolTrees");Cell(target,3,6);Assert.True(target.IsBeingPulled);Assert.That(target.PullDuration,Is.EqualTo(.5f).Within(.0001f));
            Call("CancelControlMotions",Clock(target));Assert.True(board.TryRepositionUnit(target,board.GetCell(1,5)));
            typeof(BoardCell).GetMethod("TrySetBlocked",Private).Invoke(board.GetCell(2,5),new object[]{true});state.GetType().GetField("NextPull").SetValue(state,0);
            Call("TickBrolTrees");Cell(target,3,6);Assert.True(target.IsBeingPulled);
            Call("CancelControlMotions",Clock(target));Assert.True(board.TryRepositionUnit(target,board.GetCell(1,5)));
            typeof(BoardCell).GetMethod("TrySetBlocked",Private).Invoke(board.GetCell(2,5),new object[]{false});
            var blocker=Unit(BoardSide.Blue,2,5);state.GetType().GetField("NextPull").SetValue(state,0);
            Call("TickBrolTrees");Cell(target,3,6);Assert.AreSame(blocker,board.GetCell(2,5).OccupiedBy);
            Call("CancelControlMotions",Clock(target));Assert.True(board.TryRepositionUnit(target,board.GetCell(1,5)));Assert.True(board.TryRepositionUnit(blocker,board.GetCell(3,6)));
            state.GetType().GetField("NextPull").SetValue(state,0);Call("TickBrolTrees");Cell(target,2,5);Assert.AreSame(blocker,board.GetCell(3,6).OccupiedBy);
        }
        [TestCase(0,0)][TestCase(.31f,.4f)][TestCase(.45f,.5f)]
        public void BrolAuthoredPullTimeSurvivesTheCombatSnapshot(float authored,float expected)
        {
            var definition=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Resources/MonsterPouch/Characters/arboreo/Character.asset").CreateRuntimeDefinition();
            var pull=definition.Tricks.Single(t=>t.EffectId==BrolReworkDefinition.Pull);
            pull.Parameters.Single(p=>p.Key=="pullDuration").Value=authored;
            var owner=Unit(BoardSide.Blue,4,6,definition:definition,trick:1);var target=Unit(BoardSide.Red,1,5);Begin(owner,target);
            Assert.That(owner.BaseStats.AbilityValue(BrolReworkDefinition.Pull,"pullDuration",-1),Is.EqualTo(expected).Within(.0001f));
            Assert.True((bool)Call("StartHookPullWithTiming",Clock(owner),Clock(target),board.GetCell(3,6),owner.BaseStats.AbilityValue(BrolReworkDefinition.Pull,"pullDuration",-1),0f));
            Cell(target,3,6);Assert.AreEqual(expected>0,target.IsBeingPulled);
            if(expected>0)Assert.That(target.PullDuration,Is.EqualTo(expected).Within(.0001f));
        }
        [Test]public void LatestHookCancelsPushAndZeroDurationPullArrivesImmediately()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,4);Begin(source,target);Apply(source,target,.6f);Assert.True(target.IsBeingPushed);
            var snapshots=new List<CombatDisplacementSnapshot>();simulation.Displaced+=snapshots.Add;
            Assert.True((bool)Call("StartHookPullWithTiming",Clock(source),Clock(target),board.GetCell(2,3),(float?)0,(float?)0));
            Assert.False(target.IsBeingPushed);Assert.False(target.IsBeingPulled);Cell(target,2,3);
            Assert.That(snapshots.Single().Kind,Is.EqualTo(CombatDisplacementKind.Teleport));Assert.True(snapshots.Single().IsAuthoritativeInstant);
        }
        [Test]public void RealCaelAndZephImpactsConsumeTheirOwnAuthoredTotalTime()
        {
            var cael=Unit(BoardSide.Blue,1,1,definition:Character("cael","cael-torbellino-de-hojas",.2f));
            var zeph=Unit(BoardSide.Blue,4,1,definition:Character("zephalontropo","zephalontropo-esfera-comprimida",.8f));
            var near=Unit(BoardSide.Red,1,3);var far=Unit(BoardSide.Red,4,3);Begin(cael,zeph,near,far);
            var motions=new List<CombatDisplacementSnapshot>();simulation.Displaced+=motions.Add;
            Call("EronyaNaturalisCaelCast",Clock(cael),null);Call("ZephImpact",Clock(zeph),Clock(far),far.CurrentCell);
            var shortMotion=motions.Single(m=>m.Unit==near);var longMotion=motions.Single(m=>m.Unit==far);
            Assert.That(shortMotion.EndTick-shortMotion.StartTick,Is.EqualTo(2));Assert.That(longMotion.EndTick-longMotion.StartTick,Is.EqualTo(8));
            Cell(near,1,4);Cell(far,4,5);
        }
        [Test]public void KorranRetainsTwoSecondsOfStunAfterThreeTicksOfPush()
        {
            var korran=Unit(BoardSide.Blue,2,3,definition:Character("korran","korran-bastion-imperial",.3f));
            var target=Unit(BoardSide.Red,2,4);Begin(korran,target);Call("KorranImpact",Clock(korran),Clock(target));
            Assert.That(target.PushDuration,Is.EqualTo(.3f).Within(.0001f));Advance(3);
            Assert.False(target.IsBeingPushed);Assert.True(target.IsStunned);
            Assert.That((int)Clock(target).GetType().GetField("StunUntil").GetValue(Clock(target))-3,Is.EqualTo(20));
        }
        [Test]public void LatestPushCancelsAnExistingHookAndKeepsItsLanding()
        {
            var source=Unit(BoardSide.Blue,2,1);var target=Unit(BoardSide.Red,2,4);Begin(source,target);
            Assert.True((bool)Call("StartHookPullWithTiming",Clock(source),Clock(target),board.GetCell(2,3),(float?)1f,(float?)0));
            Assert.True(target.IsBeingPulled);Apply(source,target,.6f);Assert.False(target.IsBeingPulled);Cell(target,2,4);
            Advance(12);Cell(target,2,4);Assert.False(target.IsBeingPushed);
        }
        [Test]public void ReleasedProjectileKeepsLaunchOriginAfterItsSourceMovesAndIsPushed()
        {
            var source=Unit(BoardSide.Blue,4,6);var target=Unit(BoardSide.Red,2,5);var pusher=Unit(BoardSide.Red,4,8);Begin(source,target,pusher);
            Action impact=()=>Call("EronyaPush",Clock(source),Clock(target),1,.3f);
            Call("EronyaQueueProjectile",Clock(source),Clock(target),"push-projectile-qa",impact);
            Apply(pusher,source,.6f);Assert.True(source.IsBeingPushed);
            Assert.True(board.TryRepositionUnit(source,board.GetCell(0,5)));
            Advance(10);Call("ResolveEronyaProjectileImpacts");Cell(target,1,4);
        }
    }
}
