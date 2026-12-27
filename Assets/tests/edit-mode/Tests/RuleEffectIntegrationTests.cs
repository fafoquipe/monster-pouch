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
    // Real saved character -> runtime copy -> real board/simulator. Compilation != execution.
    public sealed class RuleEffectIntegrationTests
    {
        GameObject root;BoardManager board;CombatSimulation simulation;MatchConfig config;
        const BindingFlags P=BindingFlags.Instance|BindingFlags.NonPublic;
        [SetUp]public void Setup(){root=new GameObject("fx-01-actual-combat");board=root.AddComponent<BoardManager>();board.BuildBoard();config=ScriptableObject.CreateInstance<MatchConfig>();config.Characters=Array.Empty<CharacterDefinition>();}
        [TearDown]public void Cleanup(){simulation?.Stop();Object.DestroyImmediate(root);Object.DestroyImmediate(config);}
        UnitDefinition Def(string id)
        {
            var asset=AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Resources/MonsterPouch/Characters/"+id+"/Character.asset");
            Assert.NotNull(asset,"Real character asset required: "+id);return asset.CreateRuntimeDefinition();
        }
        BattleUnit Unit(UnitDefinition d,BoardSide side,int x,int y,int trick=-1)
        {
            var owned=new OwnedUnit(d);if(trick>=0)owned.Tricks[trick]=true;
            var go=new GameObject(side+"-"+d.Id);go.transform.SetParent(root.transform);
            BattleUnit u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));
            Assert.True(board.TryOccupyCell(u,x,y));u.IsPassiveTrainingTarget=true;return u;
        }
        BattleUnit Dummy(int x=2,int y=5)=>Unit(new UnitDefinition {Id="fx-enemy",MaxHealth=10000,Damage=0,UsesDocumentedRules=true,AttackInterval=1000,MoveInterval=1000},BoardSide.Red,x,y);
        void Begin(UnitDefinition[] definitions,params BattleUnit[] units){config.Units=definitions;simulation=new CombatSimulation(board,123);simulation.ConfigureRuleEffects(config);simulation.Begin(units);}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",P).GetValue(simulation)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Kind(string value)=>Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),value);
        object Call(string method,params object[] values){var info=typeof(CombatSimulation).GetMethod(method,P);Assert.NotNull(info,method);var parameters=info.GetParameters();var args=new object[parameters.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:parameters[i].DefaultValue;return info.Invoke(simulation,args);}
        void Periodic(BattleUnit source,BattleUnit target,string kind)=>Call("EronyaPeriodic",Clock(source),Clock(target),Kind(kind),"fx-status",3,100,10);
        bool Has(BattleUnit target,string kind)=>(bool)Call("EronyaHasStatus",Clock(target),Kind(kind));
        void Advance(float seconds){for(int i=0;i<Mathf.RoundToInt(seconds*10);i++)simulation.Step(.1f);}
        static CompositeEffectProfile Composite(EffectTrigger trigger,RuleEffectId effect,float amount=1,int trick=-1)=>new CompositeEffectProfile {Enabled=true,RequiredTrick=trick,Trigger=trigger,Every=1,Payloads=new[]{new EffectPayload {Effect=effect,Amount=amount,Target=EffectTarget.Self,DurationSeconds=0,Stacking=EffectCatalog.CanAccumulate(effect)?EffectStacking.Accumulate:EffectStacking.RefreshStrongest,MaxStacks=20}}};

        [Test]public void GlobalAntidoteListIsInheritedByTwoSavedCharacters()
        {
            var a=Def("antidota");var b=Def("alveyr");var ua=Unit(a,BoardSide.Blue,2,6);var ub=Unit(b,BoardSide.Blue,3,6);var enemy=Dummy();
            config.GlobalEffects.AntidoteCures=new[]{RuleEffectId.Poison};Begin(new[]{a,b},ua,ub,enemy);
            foreach(var target in new[]{ua,ub}){Periodic(enemy,target,"Poison");Periodic(enemy,target,"Burn");Call("EronyaCleanse",Clock(target));Assert.False(Has(target,"Poison"));Assert.True(Has(target,"Burn"));}
        }
        [Test]public void BrankoGroundSurvivesAntidoteAndStopsWhenVictimLeavesCell()
        {
            var d=Def("canonero-del-orvek");var branko=Unit(d,BoardSide.Blue,2,7,1);var enemy=Dummy();Begin(new[]{d},branko,enemy);
            Call("EronyaVolkanarImpactBomb",Clock(branko),Clock(enemy),"canonero-del-orvek-bomba-de-crater");Call("EronyaFlushPackets");
            Periodic(branko,enemy,"Poison");Call("EronyaCleanse",Clock(enemy));Assert.False(Has(enemy,"Poison"));Assert.That(simulation.GroundEffects.Count(g=>g.Kind=="burn"),Is.GreaterThan(0));
            decimal before=enemy.PreciseHealth;Advance(1);Assert.That(enemy.PreciseHealth,Is.LessThan(before),"Same cleansed unit still takes direct floor damage");
            Assert.True(board.TryRepositionUnit(enemy,board.GetCell(5,0)));before=enemy.PreciseHealth;Advance(1);Assert.That(enemy.PreciseHealth,Is.EqualTo(before),"Leaving the floor ends exposure");
            Assert.True(board.TryRepositionUnit(enemy,board.GetCell(2,5)));Call("EronyaCleanse",Clock(enemy));before=enemy.PreciseHealth;Advance(1);Assert.That(enemy.PreciseHealth,Is.LessThan(before),"Antidote never grants future ground damage immunity");
        }
        [Test]public void InamovableGlobalListAppliesToBrolAndRosieWithoutBlockingUnselectedStun()
        {
            var brol=Def("arboreo");var rosie=Def("rosie");var a=Unit(brol,BoardSide.Blue,2,6);var b=Unit(rosie,BoardSide.Blue,3,6);var enemy=Dummy();
            config.GlobalEffects.ImmovableBlocks=new[]{RuleEffectId.Slow};Begin(new[]{brol,rosie},a,b,enemy);
            var bc=Clock(b);bc.GetType().GetField("RoseControlUntil").SetValue(bc,100);
            foreach(var target in new[]{a,b}){Assert.True((bool)Call("RuleBlocks",Clock(target),RuleEffectId.Slow));Assert.False((bool)Call("RuleBlocks",Clock(target),RuleEffectId.Stun));Call("Stun",Clock(target),5);Assert.True(target.IsStunned);}
        }
        [Test]public void LocalAlardePayloadsAndChargesDoNotContaminateAnotherCharacter()
        {
            var a=Def("dagata");var b=Def("titanica");a.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.DamageAdd,2),Composite(EffectTrigger.Kills,RuleEffectId.Heal,3,1)};a.Effects.Alarde[0].Charges=1;
            b.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.DamageAdd,7)};
            var ua=Unit(a,BoardSide.Blue,2,6,1);var ub=Unit(b,BoardSide.Blue,3,6);var enemy=Dummy();Begin(new[]{a,b},ua,ub,enemy);
            ua.ApplyDamage(10);int health=ua.CurrentHealth;
            Call("RuleTrigger",Clock(ua),EffectTrigger.Kills);Call("RuleTrigger",Clock(ua),EffectTrigger.Kills);
            Call("EronyaFlushPackets");Assert.That(ua.CurrentHealth,Is.EqualTo(health+6),"Second unlocked Alarde entry also executes");
            Assert.That((float)Call("RuleAmount",Clock(ua),RuleEffectId.DamageAdd),Is.EqualTo(2));Assert.That((float)Call("RuleAmount",Clock(ub),RuleEffectId.DamageAdd),Is.Zero);
            Call("RuleTrigger",Clock(ub),EffectTrigger.Kills);Assert.That((float)Call("RuleAmount",Clock(ub),RuleEffectId.DamageAdd),Is.EqualTo(7));
        }
        [Test]public void ActualKillSettlementTriggersAuthoredAlardeExactlyOnce()
        {
            var a=Def("dagata");a.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.DamageAdd,4)};
            var ua=Unit(a,BoardSide.Blue,2,6);var enemy=Dummy();var spare=Unit(new UnitDefinition {Id="fx-spare",MaxHealth=1000,Damage=0,UsesDocumentedRules=true},BoardSide.Red,5,0);Begin(new[]{a},ua,enemy,spare);
            var origin=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Ability");
            Call("EronyaDealDamage",Clock(ua),Clock(enemy),20000f,"fx-kill",origin);Call("EronyaFlushPackets");Advance(.1f);
            Assert.False(enemy.IsAlive);Assert.That((float)Call("RuleAmount",Clock(ua),RuleEffectId.DamageAdd),Is.EqualTo(4));Advance(.2f);Assert.That((float)Call("RuleAmount",Clock(ua),RuleEffectId.DamageAdd),Is.EqualTo(4));
        }
        [Test]public void EscalatorAreaAndTargetLimitUseRealBoardAndRespectTrickGate()
        {
            var a=Def("legionario");a.Effects.Escalator=new[]{Composite(EffectTrigger.Time,RuleEffectId.Heal,5,0)};
            var p=a.Effects.Escalator[0].Payloads[0];p.Target=EffectTarget.AlliesInArea;p.TargetLimit=1;p.Area=new AbilityAreaDefinition {Shape=AbilityAreaShape.Diamond,DiamondRadius=1};
            var ua=Unit(a,BoardSide.Blue,2,6,0);var ally=Unit(Def("antidota"),BoardSide.Blue,3,6);var far=Unit(Def("alveyr"),BoardSide.Blue,4,6);var enemy=Dummy();Begin(new[]{a},ua,ally,far,enemy);
            ally.ApplyDamage(10);far.ApplyDamage(10);int before=ally.CurrentHealth,farBefore=far.CurrentHealth;Advance(1);
            Assert.That(ally.CurrentHealth,Is.EqualTo(before+5));Assert.That(far.CurrentHealth,Is.EqualTo(farBefore));
        }
        [Test]public void ShrinkGlobalListAndVisualScaleRestoreAtExpiry()
        {
            var a=Def("antidota");a.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.Shrink)};a.Effects.Alarde[0].Payloads[0].DurationSeconds=1;
            var ua=Unit(a,BoardSide.Blue,2,6);var enemy=Dummy();var original=ua.transform.localScale;
            config.GlobalEffects.ShrinkScale=.8f;Begin(new[]{a},ua,enemy);Call("RuleTrigger",Clock(ua),EffectTrigger.Kills);
            Assert.That(ua.transform.localScale.x,Is.EqualTo(original.x*.8f).Within(.001f));Advance(1.1f);Assert.That(ua.transform.localScale,Is.EqualTo(original));
        }
        [Test]public void RuntimeCopyKeepsGlobalAndLocalAuthoringDetached()
        {
            var d=Def("antidota");d.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.Heal)};config.Units=new[]{d};var copy=config.CreateRuntimeConfig();
            try{copy.GlobalEffects.AntidoteCures=Array.Empty<RuleEffectId>();copy.Units[0].Effects.Alarde[0].Payloads[0].Amount=99;Assert.That(config.GlobalEffects.AntidoteCures.Length,Is.GreaterThan(0));Assert.That(d.Effects.Alarde[0].Payloads[0].Amount,Is.EqualTo(1));}finally{Object.DestroyImmediate(copy);}
        }
        [Test]public void UnsupportedPayloadFailsClosedBeforeCombat()
        {
            var a=Def("antidota");a.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.Confusion)};config.Units=new[]{a};simulation=new CombatSimulation(board);
            Assert.Throws<InvalidOperationException>(()=>simulation.ConfigureRuleEffects(config));
        }
        [Test]public void RoundLongLocalDurationPersistsPastFortyAndStopsWithRound()
        {
            var a=Def("antidota");a.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.DamageAdd,2)};a.Effects.Alarde[0].LifetimeSeconds=40;a.Effects.Alarde[0].Payloads[0].DurationSeconds=40;
            var ua=Unit(a,BoardSide.Blue,2,6);var enemy=Dummy();Begin(new[]{a},ua,enemy);
            typeof(CombatSimulation).GetProperty("TimeoutTickLimit",P).SetValue(simulation,1000);
            Call("RuleTrigger",Clock(ua),EffectTrigger.Kills);typeof(CombatSimulation).GetField("tick",P).SetValue(simulation,500);Call("TickRuleEffects");
            Assert.That((float)Call("RuleAmount",Clock(ua),RuleEffectId.DamageAdd),Is.EqualTo(2));Call("RuleTrigger",Clock(ua),EffectTrigger.Kills);Assert.That((float)Call("RuleAmount",Clock(ua),RuleEffectId.DamageAdd),Is.EqualTo(4));
            simulation.Stop();Assert.That((float)Call("RuleAmount",Clock(ua),RuleEffectId.DamageAdd),Is.Zero);
        }
        [Test]public void AddedDamagePrecedesAllLegacyAndAuthoredMultipliers()
        {
            var a=Def("antidota");a.Effects.Alarde=new[]{Composite(EffectTrigger.Kills,RuleEffectId.DamageAdd,2),Composite(EffectTrigger.Kills,RuleEffectId.DamageMultiply,50)};
            var ua=Unit(a,BoardSide.Blue,2,6);var enemy=Dummy();Begin(new[]{a},ua,enemy);var actor=Clock(ua);
            actor.GetType().GetField("DamageBonus").SetValue(actor,3);actor.GetType().GetField("DamageMultiplier").SetValue(actor,2f);
            Call("RuleTrigger",actor,EffectTrigger.Kills);Assert.That((decimal)Call("EronyaRawBasicDamage",actor),Is.EqualTo((ua.BaseStats.Attack+3+2)*2.5m));
        }
    }
}
