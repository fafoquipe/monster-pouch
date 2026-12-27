using System;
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
    public sealed class BugrumAbsorptionTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        readonly List<GameObject> objects=new List<GameObject>();BoardManager board;CombatSimulation sim;
        CharacterDefinition sheet;
        [SetUp] public void SetUp()
        {var go=new GameObject("bugrum-sheet-qa");objects.Add(go);board=go.AddComponent<BoardManager>();board.BuildBoard();sheet=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/bugaloo/Character");Assert.NotNull(sheet);}
        [TearDown] public void TearDown()
        {sim?.Stop();for(int i=objects.Count-1;i>=0;i--)if(objects[i]!=null)Object.DestroyImmediate(objects[i]);objects.Clear();}
        object Call(string method,params object[] args)=>typeof(CombatSimulation).GetMethod(method,Private).Invoke(sim,args);
        object Clock(BattleUnit unit)=>Call("Clock",unit);
        void Flush()=>Call("EronyaFlushPackets");
        static void Parameter(TrickDefinition ability,string key,float value)
        {var values=(ability.Parameters??Array.Empty<AbilityParameter>()).Where(p=>p.Key!=key).ToList();values.Add(new AbilityParameter{Key=key,Value=value});ability.Parameters=values.ToArray();}
        UnitDefinition Bugrum(float absorb=15)
        {
            var d=sheet.CreateRuntimeDefinition();d.Damage=0;d.AttackWindup=.1f;d.AttackInterval=1000;d.AttackHold=d.AttackRecovery=0;d.MoveInterval=1000;
            d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;
            Parameter(d.BaseAbility,"tauntDuration",0);Parameter(d.BaseAbility,"tauntGroundDuration",0);Parameter(d.Tricks[1],"absorbPercent",absorb);return d;
        }
        BattleUnit Place(UnitDefinition d,BoardSide side,string id,int x,int y,bool absorb=false,bool protect=false)
        {
            var owned=new OwnedUnit(d);owned.Tricks[0]=protect;owned.Tricks[1]=absorb;
            var go=new GameObject(id);objects.Add(go);BattleUnit unit=d.IsMonster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>();
            unit.Initialize(id,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
        }
        BattleUnit Pawn(BoardSide side,string id,int x,int y)=>Place(new UnitDefinition {Id=id,MaxHealth=1000,Damage=0,AttackRange=99,
            AttackInterval=1000,AttackWindup=99,MoveInterval=1000,UsesDocumentedRules=true},side,id,x,y);
        void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);}
        void Activate(params BattleUnit[] units)
        {foreach(var unit in units)unit.AddEnergy(unit.BaseStats.EnergyMax);sim.Step(.1f);foreach(var unit in units)Assert.IsTrue(unit.IsReflecting);}
        void Hit(BattleUnit source,BattleUnit target,int amount)
        {Call("DirectDamage",Clock(source),Clock(target),amount);Flush();}
        void Reduction(BattleUnit unit,float percent)=>Call("ApplyRulePayload",Clock(unit),Clock(unit),
            new EffectPayload{Effect=RuleEffectId.ReductionShield,Amount=percent,DurationSeconds=10},"qa-reduction");
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void OnePointSplitsPreciselyAndReflectsOnlyItsAbsorbedShareToTheOriginalAttacker(BoardSide side)
        {
            var opposite=side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;int y=side==BoardSide.Blue?5:4,dy=side==BoardSide.Blue?1:-1;
            var bug=Place(Bugrum(),side,"bugrum",2,y,true);var ally=Pawn(side,"ally",3,y+dy);var enemy=Pawn(opposite,"attacker",2,y-dy);
            Begin(bug,ally,enemy);Activate(bug);int launches=0;
            sim.ReflectedMoonLaunched+=(source,target,duration)=>{Assert.AreSame(bug,source);Assert.AreSame(enemy,target);launches++;};
            Hit(enemy,ally,1);Assert.AreEqual(999.15m,ally.PreciseHealth);Assert.AreEqual(139.85m,bug.PreciseHealth);Assert.AreEqual(1000m,enemy.PreciseHealth);
            Assert.AreEqual(1,launches);sim.Step(1);Assert.AreEqual(999.85m,enemy.PreciseHealth);Assert.AreEqual(1,launches);Assert.IsFalse(enemy.IsTaunted,"A reflected moon must not replay Bugrum basic taunt.");
        }
        [TestCase(false)] [TestCase(true)]
        public void BothRecipientsApplyTheirOwnDefensesOnceAndReflectionKeepsItsFraction(bool protect)
        {
            // A Legacy hero equips one Trick. Use Trick 2 plus a real external
            // shield to test the two recipients' defenses without an invalid loadout.
            var bug=Place(Bugrum(),BoardSide.Blue,"bugrum",2,5,true);var ally=Pawn(BoardSide.Blue,"ally",3,6);var enemy=Pawn(BoardSide.Red,"attacker",2,4);
            Begin(bug,ally,enemy);Activate(bug);Reduction(ally,50);Reduction(enemy,50);
            Assert.IsTrue(bug.BaseStats.HasEffect("bugaloo-revenge"));
            if(protect)Reduction(bug,50);
            Hit(enemy,ally,10);Assert.AreEqual(995.75m,ally.PreciseHealth);Assert.AreEqual(protect?139.625m:139.25m,bug.PreciseHealth);
            sim.Step(1);Assert.AreEqual(999.625m,enemy.PreciseHealth,"Reflection below one point must not round up.");
        }
        [TestCase(false,false,false,1d)] [TestCase(false,false,true,1d)]
        [TestCase(true,false,false,.5d)] [TestCase(false,true,false,.5d)] [TestCase(true,true,false,.5d)]
        public void EronyaReductionKeepsFractionsAndLegacyPairRetainsItsRounding(bool sourceEronya,bool targetEronya,bool spectator,double damage)
        {
            Func<bool,string,UnitDefinition> definition=(eronya,id)=>new UnitDefinition {Id=eronya?"jabalinero":id,
                Ruleset=eronya?CombatRuleset.Eronya:CombatRuleset.Legacy,MaxHealth=1000,Damage=0,AttackRange=1,AttackInterval=1000,MoveInterval=1000,UsesDocumentedRules=true};
            var source=Place(definition(sourceEronya,"legacy-source"),BoardSide.Blue,"source",2,5);
            var target=Place(definition(targetEronya,"legacy-target"),BoardSide.Red,"target",2,4);
            if(spectator){var observer=Place(definition(true,"observer"),BoardSide.Blue,"observer",0,5);Begin(source,target,observer);}else Begin(source,target);
            Reduction(target,50);Hit(source,target,1);Assert.AreEqual(1000m-(decimal)damage,target.PreciseHealth);
        }
        [Test] public void OutgoingWeaknessDoesNotApplyAgainToTheRedirectedShare()
        {
            var bug=Place(Bugrum(),BoardSide.Blue,"bugrum",2,5,true);var ally=Pawn(BoardSide.Blue,"ally",3,6);var enemy=Pawn(BoardSide.Red,"attacker",2,4);
            Begin(bug,ally,enemy);Activate(bug);Call("ApplyRulePayload",Clock(enemy),Clock(enemy),new EffectPayload{Effect=RuleEffectId.WeaknessPercent,Amount=50,DurationSeconds=10},"qa-weakness");
            Hit(enemy,ally,10);Assert.AreEqual(995.75m,ally.PreciseHealth);Assert.AreEqual(139.25m,bug.PreciseHealth);
        }
        [Test] public void AlliedHpShieldAbsorbsOnlyTheRemainingShare()
        {
            var bug=Place(Bugrum(),BoardSide.Blue,"bugrum",2,5,true);var ally=Pawn(BoardSide.Blue,"ally",3,6);var enemy=Pawn(BoardSide.Red,"attacker",2,4);
            Begin(bug,ally,enemy);Activate(bug);Call("EronyaShield",Clock(bug),Clock(ally),"qa-shield",1,100);
            Hit(enemy,ally,1);Assert.AreEqual(1000m,ally.PreciseHealth);Assert.AreEqual(139.85m,bug.PreciseHealth);
            sim.Step(1);Assert.AreEqual(999.85m,enemy.PreciseHealth);
        }
        [TestCase(3,true)] [TestCase(1,false)]
        public void ARealSummonedUnitReceivesProtectionAndEditedSquareChangesEligibility(int width,bool eligible)
        {
            var d=Bugrum();d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=width,IncludeCenter=true};
            var bug=Place(d,BoardSide.Blue,"bugrum",2,5,true);var enemy=Pawn(BoardSide.Red,"attacker",2,4);
            Begin(bug,enemy);BattleUnit summon=null;sim.Summoned+=(unit,definition)=>summon=unit;
            Call("Spawn",Clock(bug),board.GetCell(3,6),"dummy");Assert.NotNull(summon);Assert.IsTrue(summon.IsCombatSummon);Activate(bug);
            decimal health=summon.PreciseHealth;Hit(enemy,summon,1);
            Assert.AreEqual(health-(eligible?.85m:1m),summon.PreciseHealth);Assert.AreEqual(eligible?139.85m:140m,bug.PreciseHealth);
        }
        [TestCase(false)] [TestCase(true)]
        public void MultipleBugrumsUseOnlyTheStrongestAuraWithoutRecursiveSharing(bool reverse)
        {
            var a=Place(Bugrum(15),BoardSide.Blue,"bugrum-a",2,5,true);var b=Place(Bugrum(25),BoardSide.Blue,"bugrum-b",3,5,true);
            var ally=Pawn(BoardSide.Blue,"ally",2,6);var enemy=Pawn(BoardSide.Red,"attacker",2,4);Begin(reverse?new[]{b,a,ally,enemy}:new[]{a,b,ally,enemy});Activate(a,b);
            int launches=0;sim.ReflectedMoonLaunched+=(s,t,d)=>launches++;Hit(enemy,ally,1);
            Assert.AreEqual(999.25m,ally.PreciseHealth);Assert.AreEqual(140m,a.PreciseHealth);Assert.AreEqual(139.75m,b.PreciseHealth);Assert.AreEqual(1,launches);
        }
        [Test] public void ReflectedMoonCannotTriggerTheOppositeTeamsAbsorptionOrAnotherMoon()
        {
            var blue=Place(Bugrum(),BoardSide.Blue,"blue-bugrum",2,5,true);var red=Place(Bugrum(),BoardSide.Red,"red-bugrum",2,3,true);
            var ally=Pawn(BoardSide.Blue,"blue-ally",3,6);var enemy=Pawn(BoardSide.Red,"red-ally",3,4);Begin(blue,red,ally,enemy);Activate(blue,red);
            int launches=0;sim.ReflectedMoonLaunched+=(s,t,d)=>launches++;Hit(enemy,ally,1);sim.Step(1);
            Assert.AreEqual(999.85m,enemy.PreciseHealth);Assert.AreEqual(140m,red.PreciseHealth);Assert.AreEqual(1,launches);
        }
        [TestCase(false)] [TestCase(true)]
        public void NoTrickNoSuperOrDeadAbsorberDoesNotRedirect(bool purchased)
        {
            var bug=Place(Bugrum(),BoardSide.Blue,"bugrum",2,5,purchased);var ally=Pawn(BoardSide.Blue,"ally",3,6);var enemy=Pawn(BoardSide.Red,"attacker",2,4);
            Begin(bug,ally,enemy);Hit(enemy,ally,1);Assert.AreEqual(999m,ally.PreciseHealth);Activate(bug);
            Hit(enemy,ally,1);Assert.AreEqual(purchased?998.15m:998m,ally.PreciseHealth);Assert.AreEqual(purchased?139.85m:140m,bug.PreciseHealth);
            bug.ApplyDamage(10000);Hit(enemy,ally,1);Assert.AreEqual(purchased?997.15m:997m,ally.PreciseHealth);
        }
        [Test] public void ExpiredSuperStopsTheAuraAndResetRejectsOldMoonIdentity()
        {
            var d=Bugrum();Parameter(d.BaseAbility,"duration",.3f);
            var bug=Place(d,BoardSide.Blue,"bugrum",2,5,true);var ally=Pawn(BoardSide.Blue,"ally",3,6);var enemy=Pawn(BoardSide.Red,"attacker",2,4);var spare=Pawn(BoardSide.Red,"spare",0,4);
            Begin(bug,ally,enemy,spare);Activate(bug);Hit(enemy,ally,1);enemy.ResetForCombat();sim.Step(.5f);
            Assert.AreEqual(1000m,enemy.PreciseHealth,"The moon must not hit a new combat lifetime.");Assert.IsFalse(bug.IsReflecting);
            Hit(spare,ally,1);Assert.AreEqual(998.15m,ally.PreciseHealth);Assert.AreEqual(139.85m,bug.PreciseHealth);
        }
        [Test] public void BasicTauntUsesAuthoredTwoSecondsAndSuperTauntUsesItsDiamondAndBriefGroundLifetime()
        {
            var d=sheet.CreateRuntimeDefinition();d.Damage=0;d.AttackWindup=.1f;d.AttackInterval=1000;d.AttackHold=d.AttackRecovery=0;
            var bug=Place(d,BoardSide.Blue,"bugrum",2,5);var enemy=Pawn(BoardSide.Red,"basic-target",2,4);
            var edge=Pawn(BoardSide.Red,"diamond-edge",3,3);var corner=Pawn(BoardSide.Red,"outside-diamond",4,3);
            Begin(bug,enemy,edge,corner);sim.Step(.3f);Assert.IsTrue(enemy.IsTaunted);sim.Step(2.1f);Assert.IsFalse(enemy.IsTaunted);
            sim.Begin(new[]{bug,enemy,edge,corner});Activate(bug);Assert.IsTrue(edge.IsTaunted);Assert.IsFalse(corner.IsTaunted);
            Assert.IsTrue(((System.Collections.IEnumerable)Call("BasicGroundEffects")).Cast<object>().Any());
            sim.Step(.1f);Assert.IsFalse(((System.Collections.IEnumerable)Call("BasicGroundEffects")).Cast<object>().Any(),"The .1-second taunt ground ends independently of the four-second victim status.");
        }
        [Test] public void CurrentMontageSurvivesTheExistingDefinitionSerializationWithoutChangingItsStableIds()
        {
            var original=sheet.CreateRuntimeDefinition();var d=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(original));
            Assert.AreEqual("bugaloo",d.Id);Assert.AreEqual("bugaloo-reflect",d.BaseAbility.Id);Assert.AreEqual("bugaloo-revenge",d.Tricks[1].Id);
            Assert.AreEqual(15,AbilityBalance.Value(d.Tricks[1],"absorbPercent",-1));Assert.AreEqual(AbilityAreaShape.Square,d.Tricks[1].Area.Shape);
            Assert.AreEqual(3,d.Tricks[1].Area.SquareSize);Assert.AreEqual(AbilityAreaShape.Diamond,d.BaseAbility.Area.Shape);
        }
        [TestCase(true)] [TestCase(false)]
        public void CurrentSheetDescriptionsUseAbsorptionAndEditableValuesInBothLanguages(bool spanish)
        {
            var d=sheet.CreateRuntimeDefinition();Assert.AreEqual(140,d.MaxHealth);Assert.AreEqual(30,d.EnergyMax);Assert.AreEqual("bugaloo-revenge",d.Tricks[1].Id);
            Assert.IsTrue(d.BasicEffectsAuthored);Assert.AreEqual(RuleEffectId.Taunt,d.BasicEffects.Single().Payload.Effect);Assert.AreEqual(2,d.BasicEffects.Single().Payload.DurationSeconds);
            Assert.IsTrue(SheetDescriptionCatalog.TryDescribe(d.Tricks[1],d,spanish,out var text));StringAssert.Contains(spanish?"ABSORCIÓN":"ABSORPTION",text);StringAssert.Contains("15",text);StringAssert.DoesNotContain("150",text);
            Parameter(d.Tricks[1],"absorbPercent",27.5f);Assert.IsTrue(SheetDescriptionCatalog.TryDescribe(d.Tricks[1],d,spanish,out text));StringAssert.Contains("27.5",text);
            Parameter(d.BaseAbility,"reflectPercent",63);Parameter(d.BaseAbility,"duration",40);
            Assert.IsTrue(SheetDescriptionCatalog.TryDescribe(d.BaseAbility,d,spanish,out text));StringAssert.Contains("63",text);StringAssert.DoesNotContain(spanish?"Duración: 40":"Duration: 40",text);
        }
    }
}
