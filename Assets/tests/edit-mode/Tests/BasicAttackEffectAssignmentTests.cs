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
    public sealed class BasicAttackEffectAssignmentTests
    {
        const BindingFlags P=BindingFlags.Instance|BindingFlags.NonPublic;
        const string Asset="Assets/__basic_effect_assignment_qa.asset";
        GameObject root;BoardManager board;CombatSimulation simulation;MatchConfig config;
        readonly List<Object> disposable=new List<Object>();
        [SetUp]public void Setup(){root=new GameObject("basic-effect-qa");board=root.AddComponent<BoardManager>();board.BuildBoard();config=ScriptableObject.CreateInstance<MatchConfig>();}
        [TearDown]public void Cleanup(){simulation?.Stop();Object.DestroyImmediate(root);Object.DestroyImmediate(config);foreach(var o in disposable)if(o!=null&&!EditorUtility.IsPersistent(o))Object.DestroyImmediate(o);disposable.Clear();AssetDatabase.DeleteAsset(Asset);}
        CharacterAttack Attack(){var a=ScriptableObject.CreateInstance<CharacterAttack>();disposable.Add(a);return a;}
        static Type EditorType=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchBasicEffectsEditor")).First(t=>t!=null);
        static object Edit(string name,params object[] args)=>EditorType.GetMethod(name,BindingFlags.Public|BindingFlags.Static).Invoke(null,args);
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",P).GetValue(simulation)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string method,params object[] args)
        {
            var matches=typeof(CombatSimulation).GetMethods(P).Where(m=>m.Name==method&&m.GetParameters().Length>=args.Length&&
                m.GetParameters().Skip(args.Length).All(p=>p.IsOptional)).ToArray();
            Assert.That(matches.Length,Is.EqualTo(1),method+": expected one overload accepting supplied and optional arguments");
            var parameters=matches[0].GetParameters();var supplied=parameters.Select(p=>p.DefaultValue).ToArray();
            Array.Copy(args,supplied,args.Length);return matches[0].Invoke(simulation,supplied);
        }
        static BasicEffectAssignment Effect(RuleEffectId id,float amount=3,BasicEffectDestination destination=BasicEffectDestination.OneTarget)=>new BasicEffectAssignment{Destination=destination,Payload=new EffectPayload{Effect=id,Amount=amount,DurationSeconds=2},Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true}};
        UnitDefinition Def(CombatRuleset rules,params BasicEffectAssignment[] effects)=>new UnitDefinition{Id=rules==CombatRuleset.Eronya?"legionario":"basic-qa-legacy",Ruleset=rules,MaxHealth=100,Damage=2,AttackRange=6,AttackWindup=.1f,AttackInterval=100,MoveInterval=100,IQSpeed=10,BasicEffectsAuthored=true,BasicEffects=effects};
        BattleUnit Unit(UnitDefinition d,BoardSide side,int x,int y,bool passive=true)
        {
            var go=new GameObject(side+"-"+x+"-"+y);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();
            u.Initialize(go.name,side,UnitStats.FromDefinition(d));Assert.True(board.TryOccupyCell(u,x,y));u.IsPassiveTrainingTarget=passive;return u;
        }
        void Begin(params BattleUnit[] units){simulation=new CombatSimulation(board,123);simulation.ConfigureRuleEffects(config);simulation.Begin(units);}
        void Advance(float seconds){for(int i=0;i<Mathf.RoundToInt(seconds*10);i++)simulation.Step(.1f);}
        void Impact(BattleUnit source,BattleUnit target){Call("ApplyAuthoredBasicEffects",Clock(source),Clock(target));Call("EronyaFlushPackets");}
        [Test]public void EmptyStartsAtZeroAndSpanishLabelsAreExact()
        {
            var a=Attack();Assert.That(a.EffectiveEffects(),Is.Empty);bool original=EditorPrefs.GetBool("MonsterPouch.Balance.Spanish",false);
            try{EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",true);Assert.That(Edit("CountLabel",0),Is.EqualTo("Efectos: 0"));Assert.That(EditorType.GetProperty("EmptyLabel").GetValue(null),Is.EqualTo("Ningún efecto ha sido seleccionado"));}
            finally{EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",original);}
        }
        [Test]public void LegacyProjectsOnlyNonzeroBaseEffectsAndKeepsDormantValues()
        {
            var a=Attack();a.SlowPercent=50;a.SlowDuration=3;a.BurnDamage=8;a.BurnDuration=0;a.EnergyDrain=5;
            CollectionAssert.AreEqual(new[]{RuleEffectId.Slow,RuleEffectId.EnergyDrain},a.EffectiveEffects().Select(e=>e.Payload.Effect));
            Assert.False(a.EffectsAuthored,"Projection must not author or dirty an existing basic");Edit("Materialize",a);Edit("Materialize",a);
            Assert.That(a.BasicEffects.Length,Is.EqualTo(2));Assert.That(a.BurnDamage,Is.EqualTo(8));
        }
        [Test]public void ShippedHymalAndGocharStayEmptyWhileJazzyShowsOnlyHisBaseSlow()
        {
            foreach(string id in new[]{"hymay","gochan","jazar"}) {
                var character=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Resources/MonsterPouch/Characters/"+id+"/Character.asset");Assert.NotNull(character,id);
                var projected=(BasicEffectAssignment[])Edit("Effective",character.Attack);
                Assert.That(projected.Length,Is.EqualTo(id=="jazar"?1:0),id+" must exclude purchased improvements");
                if(id=="jazar"){Assert.That(projected[0].Payload.Effect,Is.EqualTo(RuleEffectId.Slow));Assert.That(projected[0].Payload.Amount,Is.EqualTo(50));}
            }
        }
        [Test]public void AddConfigureThreeDestinationsReorderSaveAndReopen()
        {
            var a=Attack();Edit("Add",a,RuleEffectId.Stun,BasicEffectDestination.OneTarget);Edit("Add",a,RuleEffectId.Heal,BasicEffectDestination.Area);Edit("Add",a,RuleEffectId.DirectDamage,BasicEffectDestination.Ground);
            var so=new SerializedObject(a);so.FindProperty("BasicEffects").GetArrayElementAtIndex(1).FindPropertyRelative("Payload.Amount").floatValue=7;
            so.FindProperty("BasicEffects").GetArrayElementAtIndex(2).FindPropertyRelative("GroundInterval").floatValue=.5f;so.ApplyModifiedProperties();
            Edit("Move",a,2,0);AssetDatabase.CreateAsset(a,Asset);AssetDatabase.SaveAssets();AssetDatabase.ImportAsset(Asset,ImportAssetOptions.ForceUpdate);
            var loaded=AssetDatabase.LoadAssetAtPath<CharacterAttack>(Asset);Assert.True(loaded.EffectsAuthored);
            CollectionAssert.AreEqual(new[]{BasicEffectDestination.Ground,BasicEffectDestination.OneTarget,BasicEffectDestination.Area},loaded.BasicEffects.Select(e=>e.Destination));
            Assert.That(loaded.BasicEffects[0].GroundInterval,Is.EqualTo(.5f));Assert.That(loaded.BasicEffects[2].Payload.Amount,Is.EqualTo(7));
            var d=new UnitDefinition();loaded.Apply(d);var stats=UnitStats.FromDefinition(d);Assert.That(stats.BasicEffects[0].Destination,Is.EqualTo(BasicEffectDestination.Ground));
            stats.BasicEffects[0].Payload.Amount=99;Assert.That(loaded.BasicEffects[0].Payload.Amount,Is.EqualTo(1));
        }
        [Test]public void RemoveLastPersistsZeroDespiteLegacyFieldsAndCanonicalImport()
        {
            var a=Attack();a.SlowPercent=50;a.SlowDuration=3;Edit("Remove",a,0);Assert.True(a.EffectsAuthored);Assert.That(a.EffectiveEffects(),Is.Empty);Assert.That(a.SlowPercent,Is.EqualTo(50));
            a.Import(new UnitDefinition{BasicSlowPercent=80,BasicSlowDuration=5});Assert.True(a.EffectsAuthored);Assert.That(a.EffectiveEffects(),Is.Empty);
            var serialized=JsonUtility.ToJson(a);var b=Attack();JsonUtility.FromJsonOverwrite(serialized,b);Assert.That(b.EffectiveEffects(),Is.Empty);
        }
        [Test]public void AddAndRemoveAreUndoableWithRedo()
        {
            var a=Attack();Undo.IncrementCurrentGroup();Edit("Add",a,RuleEffectId.Heal,BasicEffectDestination.Area);Undo.FlushUndoRecordObjects();Undo.IncrementCurrentGroup();
            Assert.That(a.BasicEffects.Length,Is.EqualTo(1));Undo.PerformUndo();Assert.That(a.EffectiveEffects(),Is.Empty);Undo.PerformRedo();Assert.That(a.EffectiveEffects().Length,Is.EqualTo(1));
            Undo.IncrementCurrentGroup();Edit("Remove",a,0);Undo.FlushUndoRecordObjects();Undo.IncrementCurrentGroup();Undo.PerformUndo();Assert.That(a.EffectiveEffects().Length,Is.EqualTo(1));Undo.PerformRedo();Assert.True(a.EffectsAuthored);Assert.That(a.EffectiveEffects(),Is.Empty);
        }
        [TestCase(CombatRuleset.Legacy)][TestCase(CombatRuleset.Eronya)]
        public void RealScheduledBasicAppliesEditedEnergyDrain(CombatRuleset rules)
        {
            var source=Unit(Def(rules,Effect(RuleEffectId.EnergyDrain,7)),BoardSide.Blue,2,6,false);
            var enemyDefinition=Def(rules);enemyDefinition.EnergyMax=100;var enemy=Unit(enemyDefinition,BoardSide.Red,2,5);Begin(source,enemy);enemy.AddEnergy(30);
            Advance(1);Assert.That(enemy.Energy,Is.EqualTo(23).Within(.01f),"The scheduled basic must consume the authored amount exactly once");
        }
        [TestCase(CombatRuleset.Legacy)][TestCase(CombatRuleset.Eronya)]
        public void OffensiveTargetAndFriendlyAreaUseCorrectTeams(CombatRuleset rules)
        {
            var source=Unit(Def(rules,Effect(RuleEffectId.DirectDamage,4),Effect(RuleEffectId.Heal,7,BasicEffectDestination.Area)),BoardSide.Blue,2,6);
            var enemy=Unit(Def(rules),BoardSide.Red,2,5);var ally=Unit(Def(rules),BoardSide.Blue,3,5);Begin(source,enemy,ally);ally.ApplyDamage(20);
            decimal before=enemy.PreciseHealth;Impact(source,enemy);Assert.That(enemy.PreciseHealth,Is.EqualTo(before-4));Assert.That(ally.PreciseHealth,Is.EqualTo(87));Assert.That(source.PreciseHealth,Is.EqualTo(100));
        }
        [TestCase(CombatRuleset.Legacy)][TestCase(CombatRuleset.Eronya)]
        public void GroundDirectDamageSurvivesAntidoteStopsOutsideAndHasNoBadge(CombatRuleset rules)
        {
            var assignment=Effect(RuleEffectId.DirectDamage,3,BasicEffectDestination.Ground);assignment.Area.SquareSize=1;assignment.GroundInterval=.5f;assignment.GroundDuration=2;
            var source=Unit(Def(rules,assignment),BoardSide.Blue,2,6);var enemy=Unit(Def(rules),BoardSide.Red,2,5);Begin(source,enemy);Impact(source,enemy);
            Call("EronyaCleanse",Clock(enemy));decimal before=enemy.PreciseHealth;Advance(.5f);Assert.That(enemy.PreciseHealth,Is.EqualTo(before-3));
            var badges=new List<ActorEffectBadge>();simulation.CollectActorEffectBadges(enemy,badges);Assert.That(badges,Is.Empty);
            Assert.True(board.TryRepositionUnit(enemy,board.GetCell(5,0)));before=enemy.PreciseHealth;Advance(.5f);Assert.That(enemy.PreciseHealth,Is.EqualTo(before));
            Assert.True(board.TryRepositionUnit(enemy,board.GetCell(2,5)));Advance(.1f);Assert.That(enemy.PreciseHealth,Is.EqualTo(before-3));Advance(1);before=enemy.PreciseHealth;Advance(.5f);Assert.That(enemy.PreciseHealth,Is.EqualTo(before));
        }
        [Test]public void EntryOnlyReappliesOnceOnReentryAndGroundStatusHasNoPersonalIcon()
        {
            var effect=Effect(RuleEffectId.Slow,25,BasicEffectDestination.Ground);effect.Area.SquareSize=1;effect.Activation=BasicGroundActivation.OnEntry;
            var source=Unit(Def(CombatRuleset.Eronya,effect),BoardSide.Blue,2,6);var enemy=Unit(Def(CombatRuleset.Eronya),BoardSide.Red,2,5);Begin(source,enemy);Impact(source,enemy);
            var badges=new List<ActorEffectBadge>();simulation.CollectActorEffectBadges(enemy,badges);Assert.That(badges,Is.Empty);Call("EronyaCleanse",Clock(enemy));Advance(.5f);
            Assert.That((float)Call("RuleAmount",Clock(enemy),RuleEffectId.Slow,false),Is.Zero);
            Assert.True(board.TryRepositionUnit(enemy,board.GetCell(5,0)));Advance(.1f);Assert.True(board.TryRepositionUnit(enemy,board.GetCell(2,5)));Advance(.1f);
            Assert.That((float)Call("RuleAmount",Clock(enemy),RuleEffectId.Slow,false),Is.EqualTo(25));
        }
        [TestCase(CombatRuleset.Legacy,false)][TestCase(CombatRuleset.Eronya,false)]
        [TestCase(CombatRuleset.Legacy,true)][TestCase(CombatRuleset.Eronya,true)]
        public void BasicGroundAndIndependentPersonalSlowHaveSeparateBadgeLifetimes(CombatRuleset rules,bool payloadRoute)
        {
            var effect=Effect(RuleEffectId.Slow,50,BasicEffectDestination.Ground);effect.Area.SquareSize=1;effect.Payload.DurationSeconds=3;
            var source=Unit(Def(rules,effect),BoardSide.Blue,2,6);var enemy=Unit(Def(rules),BoardSide.Red,2,5);var other=Unit(Def(rules),BoardSide.Blue,4,5);Begin(source,enemy,other);Impact(source,enemy);
            var badges=new List<ActorEffectBadge>();simulation.CollectActorEffectBadges(enemy,badges);Assert.That(badges,Is.Empty);
            if(payloadRoute)Call("ApplyRulePayload",Clock(other),Clock(enemy),new EffectPayload{Effect=RuleEffectId.Slow,Amount=50,DurationSeconds=.2f},"independent-personal-slow");
            else Call("EronyaApplyStatus",Clock(other),Clock(enemy),Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Slow"),"independent-personal-slow",.5f,2);
            simulation.CollectActorEffectBadges(enemy,badges);Assert.That(badges.Count(b=>b.Effect==RuleEffectId.Slow),Is.EqualTo(1));
            Assert.That(badges.Single(b=>b.Effect==RuleEffectId.Slow).RemainingSeconds,Is.EqualTo(.2f).Within(.001f));
            Advance(.3f);Assert.True(enemy.IsSlowed);simulation.CollectActorEffectBadges(enemy,badges);Assert.That(badges,Is.Empty,"Only the ground consequence remains");
        }
        [TestCase(CombatRuleset.Legacy)][TestCase(CombatRuleset.Eronya)]
        public void GroundHealingPulsesOnlyForAlliesIncludingFutureEntrants(CombatRuleset rules)
        {
            var effect=Effect(RuleEffectId.Heal,5,BasicEffectDestination.Ground);effect.Area.SquareSize=1;effect.Activation=BasicGroundActivation.Pulses;effect.GroundInterval=.5f;
            var source=Unit(Def(rules,effect),BoardSide.Blue,2,6);var enemy=Unit(Def(rules),BoardSide.Red,2,5);var ally=Unit(Def(rules),BoardSide.Blue,4,5);Begin(source,enemy,ally);
            ally.ApplyDamage(20);enemy.ApplyDamage(20);Impact(source,enemy);Assert.That(enemy.PreciseHealth,Is.EqualTo(80));
            Assert.True(board.TryRepositionUnit(enemy,board.GetCell(5,0)));Assert.True(board.TryRepositionUnit(ally,board.GetCell(2,5)));Advance(.4f);Assert.That(ally.PreciseHealth,Is.EqualTo(80));
            Advance(.1f);Assert.That(ally.PreciseHealth,Is.EqualTo(85));Assert.That(enemy.PreciseHealth,Is.EqualTo(80));
        }
        [TestCase(CombatRuleset.Legacy)][TestCase(CombatRuleset.Eronya)]
        public void SplashBasicDoesNotMultiplyAnAssignmentByItsDamageVictims(CombatRuleset rules)
        {
            var effect=Effect(RuleEffectId.DirectDamage,7,BasicEffectDestination.Area);var d=Def(rules,effect);d.BasicImpactArea=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};
            var source=Unit(d,BoardSide.Blue,2,6,false);var enemy=Unit(Def(rules),BoardSide.Red,2,5);var other=Unit(Def(rules),BoardSide.Red,3,5);Begin(source,enemy,other);Advance(1);
            Assert.That(enemy.PreciseHealth,Is.EqualTo(91));Assert.That(other.PreciseHealth,Is.EqualTo(91),"One area assignment per basic impact, not once per splash victim");
        }
        [Test]public void OrientedCrossUsesCommonGeometryAndExcludesOtherDirection()
        {
            var assignment=Effect(RuleEffectId.DirectDamage,5,BasicEffectDestination.Area);assignment.Orientation=BasicEffectOrientation.TowardImpact;
            assignment.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,UpWidth=1,UpDepth=1,IncludeCenter=false};
            var source=Unit(Def(CombatRuleset.Eronya,assignment),BoardSide.Blue,2,6);var enemy=Unit(Def(CombatRuleset.Eronya),BoardSide.Red,3,6);
            var right=Unit(Def(CombatRuleset.Eronya),BoardSide.Red,4,6);var up=Unit(Def(CombatRuleset.Eronya),BoardSide.Red,3,7);Begin(source,enemy,right,up);Impact(source,enemy);
            Assert.That(right.PreciseHealth,Is.EqualTo(95));Assert.That(up.PreciseHealth,Is.EqualTo(100));Assert.That(enemy.PreciseHealth,Is.EqualTo(100));
        }
        [TestCase(RuleEffectId.AbsorptionShield)][TestCase(RuleEffectId.ReductionShield)][TestCase(RuleEffectId.Invulnerable)][TestCase(RuleEffectId.Immovable)][TestCase(RuleEffectId.MaxHealthAdd)]
        public void GroundSupportNeverCreatesPersonalBadges(RuleEffectId id)
        {
            var effect=Effect(id,5,BasicEffectDestination.Ground);effect.AtCaster=true;effect.Area.SquareSize=1;
            var source=Unit(Def(CombatRuleset.Eronya,effect),BoardSide.Blue,2,6);var enemy=Unit(Def(CombatRuleset.Eronya),BoardSide.Red,2,5);Begin(source,enemy);Impact(source,enemy);
            var badges=new List<ActorEffectBadge>();simulation.CollectActorEffectBadges(source,badges);Assert.That(badges,Is.Empty,id+" must be represented by the ground only");
        }
        [Test]public void ExplicitEmptyBypassesOldBasicBurnStunDrainAndDisarm()
        {
            var d=Def(CombatRuleset.Eronya);d.BasicBurnDamage=4;d.BasicBurnDuration=3;d.BasicStunDuration=2;d.BasicEnergyDrain=5;d.BasicDisarmDuration=3;
            var source=Unit(d,BoardSide.Blue,2,6,false);var enemyDefinition=Def(CombatRuleset.Eronya);enemyDefinition.EnergyMax=100;var enemy=Unit(enemyDefinition,BoardSide.Red,2,5);Begin(source,enemy);enemy.AddEnergy(30);Advance(1);
            Assert.That(enemy.Energy,Is.EqualTo(30));var badges=new List<ActorEffectBadge>();simulation.CollectActorEffectBadges(enemy,badges);Assert.That(badges,Is.Empty);
        }
    }
}
