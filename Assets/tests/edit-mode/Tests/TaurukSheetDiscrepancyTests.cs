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
    public sealed class TaurukSheetDiscrepancyTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;MatchConfig config;BattleUnit source,target,guard;UnitDefinition definition;OwnedUnit owned;
        [SetUp] public void Setup(){root=new GameObject("tauruk-personal-triumph");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);if(config!=null)Object.DestroyImmediate(config);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,Private);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        EffectPayload Payload(int slot,RuleEffectId effect)=>definition.Effects.Alarde.Single(p=>p.RequiredTrick==slot).Payloads.Single(p=>p.Effect==effect);
        List<ActorEffectBadge> Badges(BattleUnit u){var r=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(u,r);return r;}
        void Begin(int slot,bool mixed=false)
        {
            definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/tauris/Character").CreateRuntimeDefinition();owned=new OwnedUnit(definition);if(slot>=0)owned.Tricks[slot]=true;
            source=Spawn("tauruk",BoardSide.Blue,2,7,UnitStats.FromDefinition(definition,owned));
            var d=mixed?EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"):new UnitDefinition{Id="legacy-victim"};d.MaxHealth=100;d.Damage=0;
            target=Spawn("target",BoardSide.Red,2,6,UnitStats.FromDefinition(d));guard=Spawn("guard",BoardSide.Red,3,6,new UnitStats(1000,0));
        }
        void Start(){config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=new[]{definition};sim=new CombatSimulation(board,120,0);sim.ConfigureRuleEffects(config);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Damage(BattleUnit from,BattleUnit to,int amount){Call("DirectDamage",Clock(from),Clock(to),amount);Call("EronyaFlushPackets");}
        void Defeat(BattleUnit u){Damage(source,u,2000);sim.Step(.1f);}
        [Test] public void SavedAndCanonicalDefinitionsMountThePersonalProfilesWithoutLegacyBalanceParameters()
        {
            Begin(1);var canonical=DocumentedRoster.CreateTauris();Assert.AreEqual("Tauruk",canonical.DisplayName);Assert.AreEqual(90,canonical.MaxHealth);Assert.AreEqual(4,canonical.Damage);Assert.AreEqual(FormationPreference.FrontMiddle,canonical.Formation);
            CollectionAssert.AreEqual(new[]{"tauris-mark","tauris-sweep","tauris-hunger"},definition.Tricks.Select(x=>x.Id));
            foreach(var d in new[]{canonical,definition}){
                var growthProfile=d.Effects.Alarde.Single(p=>p.RequiredTrick==1);Assert.IsTrue(growthProfile.Enabled,d.Id+" growth profile must be enabled after native deserialization");var growth=growthProfile.Payloads.Single();Assert.AreEqual(RuleEffectId.MaxHealthAdd,growth.Effect);Assert.AreEqual(10,growth.Amount);Assert.AreEqual(0,growth.SecondaryAmount);Assert.IsTrue(growth.PersistBetweenRounds);
                var fury=d.Effects.Alarde.Single(p=>p.RequiredTrick==2);Assert.IsTrue(fury.Enabled,d.Id+" fury profile must be enabled after native deserialization");CollectionAssert.AreEquivalent(new[]{RuleEffectId.Enrage,RuleEffectId.DamageAdd,RuleEffectId.Invulnerable},fury.Payloads.Select(p=>p.Effect));Assert.IsTrue(fury.Payloads.All(p=>p.Stacking==EffectStacking.RefreshStrongest&&p.MaxStacks==1&&!p.PersistBetweenRounds));Assert.IsEmpty(d.Tricks[1].Parameters);Assert.IsEmpty(d.Tricks[2].Parameters);
            }
            foreach(bool es in new[]{true,false}){string growth=AbilitySummaryDescriptions.Describe(definition.Tricks[1],definition,es),fury=AbilitySummaryDescriptions.Describe(definition.Tricks[2],definition,es);Assert.IsTrue(growth.Contains("10"),growth);Assert.IsFalse(growth.Contains(es?"cura":"healing"),growth);Assert.IsTrue(fury.Contains("50"),fury);Assert.IsTrue(fury.Contains("+2"),fury);Assert.IsTrue(fury.Contains("0.5"),fury);Assert.IsFalse(fury.Contains("40"),fury);Assert.IsFalse((growth+fury).Contains("{"));}
        }
        [Test] public void IndividualCharacterMountsEnabledDetachedProfilesThroughTheActualConfigFactory()
        {
            var author=ScriptableObject.CreateInstance<MatchConfig>();MatchConfig runtime=null;
            try{
                author.Characters=new[]{Resources.Load<CharacterDefinition>("MonsterPouch/Characters/tauris/Character")};
                author.Units=new[]{new UnitDefinition{Id="obsolete-inline-copy"}};
                runtime=author.CreateRuntimeConfig();var d=runtime.Units.Single();Assert.AreEqual("tauris",d.Id);Assert.IsTrue(d.Effects.Alarde.All(p=>p.Enabled));
                var growth=d.Effects.Alarde.Single(p=>p.RequiredTrick==1).Payloads.Single();Assert.IsTrue(growth.PersistBetweenRounds);Assert.AreEqual(10,growth.Amount);
                growth.Amount=17;Assert.AreEqual(10,author.Characters[0].CreateRuntimeDefinition().Effects.Alarde.Single(p=>p.RequiredTrick==1).Payloads.Single().Amount,"Editing a detached match must not mutate the saved character.");
            }finally{if(runtime!=null)Object.DestroyImmediate(runtime);Object.DestroyImmediate(author);}
        }
        [TestCase(false)] [TestCase(true)] public void SecondTrickRewardsConfirmedDeathsOnceIncreasesOnlyTheCapAndDoesNotHeal(bool mixed)
        {
            Begin(1,mixed);Start();Damage(guard,source,20);Assert.AreEqual(70,source.CurrentHealth);int awards=0;sim.PermanentHealthEarned+=(u,n)=>{if(u==source){Assert.AreEqual(10,n);awards++;}};Defeat(target);Assert.AreEqual(100,source.BaseStats.MaxHealth);Assert.AreEqual(70,source.CurrentHealth);Defeat(guard);Assert.AreEqual(110,source.BaseStats.MaxHealth);Assert.AreEqual(70,source.CurrentHealth);Assert.AreEqual(2,awards);Call("ResolveDocumentedDeaths");Assert.AreEqual(2,awards);Assert.AreEqual(4,(int)Call("BasicDamage",Clock(source)));
        }
        [TestCase(false)] [TestCase(true)] public void ThirdTrickAddsTwoDamageAndFiftyPercentSpeedWithoutStackingAndRefreshesHalfSecondInvulnerability(bool mixed)
        {
            Begin(2,mixed);var second=Spawn("second",BoardSide.Red,4,6,new UnitStats(100,0));Start();Damage(guard,source,20);Defeat(target);Assert.AreEqual(90,source.BaseStats.MaxHealth);Assert.AreEqual(70,source.CurrentHealth);Assert.AreEqual(6,(int)Call("BasicDamage",Clock(source)));Assert.AreEqual(1.5f,(float)Call("AttackSpeed",Clock(source)),.001f);Assert.IsTrue(Badges(source).Any(s=>s.Effect==RuleEffectId.Invulnerable));Damage(guard,source,10);Assert.AreEqual(70,source.CurrentHealth);sim.Step(.3f);Defeat(second);Assert.AreEqual(6,(int)Call("BasicDamage",Clock(source)));Assert.AreEqual(1.5f,(float)Call("AttackSpeed",Clock(source)),.001f);sim.Step(.4f);Assert.IsTrue(Badges(source).Any(s=>s.Effect==RuleEffectId.Invulnerable));sim.Step(.1f);Assert.IsFalse(Badges(source).Any(s=>s.Effect==RuleEffectId.Invulnerable));Damage(guard,source,10);Assert.AreEqual(60,source.CurrentHealth);Assert.AreEqual(90,source.BaseStats.MaxHealth);
        }
        [TestCase(-1,false)] [TestCase(1,false)] [TestCase(2,false)] [TestCase(-1,true)] [TestCase(1,true)] [TestCase(2,true)] public void ActualEnergyBiteExecutesItsSingleTargetWithEitherTrickAndRefundsTen(int slot,bool mixed)
        {
            Begin(slot,mixed);Start();target.AddShield(20,1000);source.AddEnergy(25);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),target));sim.Step(.8f);Assert.IsFalse(target.IsAlive);Assert.AreEqual(1000,guard.CurrentHealth);Assert.AreEqual(10,source.Energy);Assert.AreEqual(slot==1?100:90,source.BaseStats.MaxHealth);
        }
        [Test] public void EditedPersonalPayloadsArePreservedAndDriveCombatAndBothLanguages()
        {
            Begin(2);Payload(2,RuleEffectId.Enrage).Amount=75;Payload(2,RuleEffectId.DamageAdd).Amount=7;Payload(2,RuleEffectId.Invulnerable).DurationSeconds=.9f;TaurukSheetDefinition.Apply(definition);Start();Defeat(target);Assert.AreEqual(1.75f,(float)Call("AttackSpeed",Clock(source)),.001f);Assert.AreEqual(11,(int)Call("BasicDamage",Clock(source)));Assert.AreEqual(.9f,Badges(source).Single(s=>s.Effect==RuleEffectId.Invulnerable).RemainingSeconds,.01f);foreach(bool es in new[]{true,false}){string text=AbilitySummaryDescriptions.Describe(definition.Tricks[2],definition,es);Assert.IsTrue(text.Contains("75"),text);Assert.IsTrue(text.Contains("+7"),text);Assert.IsTrue(text.Contains("0.9"),text);}
        }
        [Test] public void ActualControllerRetainsGrowthBetweenRoundsAndFrozenSnapshotsThenStartsANewMatchWithoutIt()
        {
            config=MatchConfig.CreateDocumented();config.OpeningAbilityWindowSeconds=0;var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);var match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);match.StartMatch("tauris",41);Assert.AreEqual(MatchPhase.Preparation,match.Phase);var owner=match.Player.Monster;owner.Tricks[1]=true;match.Ready();sim=match.Simulation;var unit=match.Actors[owner];int basis=unit.BaseStats.MaxHealth;unit.IsPassiveTrainingTarget=true;Call("OnKill",Clock(unit));Call("OnKill",Clock(unit));Assert.AreEqual(20,owner.PersistentHealthBonus);Assert.AreEqual(basis+20,unit.BaseStats.MaxHealth);var echo=new MatchController.OpponentEcho(owner,match.Round);Assert.AreEqual(20,echo.Inspection.PersistentHealthBonus);
            foreach(var enemy in match.Actors.Values.Where(u=>u.Side!=unit.Side))enemy.ApplyDamage(99999);match.Advance(.1f);Assert.AreEqual(MatchPhase.RoundResult,match.Phase);match.Advance(match.RoundTransitionDuration+.1f);match.Ready();sim=match.Simulation;unit=match.Actors[owner];Assert.AreEqual(basis+20,unit.BaseStats.MaxHealth);Assert.AreEqual(basis+20,unit.CurrentHealth);Call("OnKill",Clock(unit));Assert.AreEqual(30,owner.PersistentHealthBonus);Assert.AreEqual(20,echo.Inspection.PersistentHealthBonus);match.StartMatch("tauris",42);sim=null;Assert.AreEqual(0,match.Player.Monster.PersistentHealthBonus);Assert.AreEqual(basis,UnitStats.FromDefinition(match.Player.Monster.Definition,match.Player.Monster).MaxHealth);
        }
    }
}
