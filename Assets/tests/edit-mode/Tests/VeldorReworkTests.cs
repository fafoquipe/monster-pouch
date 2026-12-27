using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class VeldorReworkTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;
        [SetUp]public void Setup(){root=new GameObject("veldor-seeds");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        static UnitDefinition Definition()=>EronyaRoster.CreateAll().Single(x=>x.Id=="guarda-veterano");
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string id,params object[] supplied){var method=typeof(CombatSimulation).GetMethod(id,Hidden);var args=method.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return method.Invoke(sim,args);}
        BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] slots)
        {var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(var slot in slots)owned.Tricks[slot]=true;var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        BattleUnit Dummy(int x,int y,BoardSide side=BoardSide.Red)=>Unit(new UnitDefinition{Id="fixture"+x+y,MaxHealth=1000,Damage=0,AttackInterval=100,MoveInterval=100},x,y,side);
        void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);foreach(var u in units){Actor(u).GetType().GetField("NextMove").SetValue(Actor(u),99999);Actor(u).GetType().GetField("NextAttack").SetValue(Actor(u),99999);}}
        [Test]public void CanonicalVeldorHasTheSpecifiedPassiveSeedsAndSavedSlots()
        {
            var d=Definition();Assert.AreEqual("Veldor",d.DisplayName);Assert.AreEqual(60,d.MaxHealth);Assert.AreEqual(10,d.EnergyMax);Assert.AreEqual("guarda-veterano-dialogo-con-la-raiz",d.PassiveAbility.Id);Assert.AreEqual("veldor-stillness",d.PassiveAbility.EffectId);Assert.AreEqual(5,AbilityBalance.Value(d.PassiveAbility,"heal"));Assert.AreEqual(5,AbilityBalance.Value(d.PassiveAbility,"interval"));Assert.AreEqual("guarda-veterano-liana-vinculante",d.BaseAbility.Id);Assert.AreEqual("veldor-rooting-seeds",d.BaseAbility.EffectId);
        }
        [Test]public void VeldorHealsEveryFiveStationarySecondsAndMovementRestartsTheTimer()
        {
            var v=Unit(Definition(),2,8);var e=Dummy(5,0);Begin(v,e);v.ApplyDamage(10);sim.Step(4.9f);Assert.AreEqual(50,v.CurrentHealth);sim.Step(.1f);Assert.AreEqual(55,v.CurrentHealth);Assert.IsTrue(board.TryRepositionUnit(v,board.GetCell(3,8)));sim.Step(5);Assert.AreEqual(55,v.CurrentHealth);sim.Step(.1f);Assert.AreEqual(60,v.CurrentHealth);Assert.IsFalse(sim.CaptureStatusFrame(v).Statuses.Any(s=>s.Id=="damage-reduction"));
        }
        [Test]public void VeldorPlantsOneSeedPerCastSkipsOccupiedTilesAndKeepsTheActiveLimit()
        {
            var v=Unit(Definition(),2,8);var ally=Dummy(2,7,BoardSide.Blue);var e=Dummy(5,0);Begin(v,ally,e);
            for(int i=0;i<3;i++){Assert.AreEqual(1,Call("PlantVeldorSeeds",Actor(v)));Assert.AreSame(board.GetCell(2,6-i),sim.GroundEffects.Last().Cell);}
            Assert.AreEqual(1000,ally.CurrentHealth);Assert.AreEqual(1000,e.CurrentHealth);Assert.AreEqual(3,sim.GroundEffects.Count);
            Assert.IsFalse(sim.GroundEffects.Any(g=>g.Cell==ally.CurrentCell));Assert.AreEqual(0,Call("PlantVeldorSeeds",Actor(v)));
        }
        [TestCase(false,2f)][TestCase(true,3.5f)]public void SeedIsConsumedOnEnemyEntryAndRootsForTheEditableDuration(bool longer,float seconds)
        {
            var v=Unit(Definition(),2,8,BoardSide.Blue,longer?new[]{1}:Array.Empty<int>());var e=Dummy(5,0);Begin(v,e);Assert.AreEqual(1,Call("PlantVeldorSeeds",Actor(v)));Assert.IsTrue(board.TryRepositionUnit(e,board.GetCell(2,7)));sim.Step(.1f);Assert.IsTrue(e.IsRooted);Assert.AreEqual(0,sim.GroundEffects.Count);Assert.AreEqual(1000,e.CurrentHealth);var statuses=new List<MonsterPouch.Gameplay.Status.ActiveStatus>();sim.CollectStatuses(e,statuses);Assert.AreEqual(seconds,statuses.Single(s=>s.Id=="root").Remaining,.001);
        }
        [Test]public void HarmfulRootsDealFourPerSecondWithoutStackingAndStopWhenAntidoteCleansRoots()
        {
            var v=Unit(Definition(),2,8,BoardSide.Blue,0);var e=Dummy(5,0);Begin(v,e);Call("PlantVeldorSeeds",Actor(v));Call("PlantVeldorSeeds",Actor(v));Assert.IsTrue(board.TryRepositionUnit(e,board.GetCell(2,7)));sim.Step(.1f);sim.Step(1);Assert.AreEqual(996,e.CurrentHealth);Call("ApplyRuleAntidote",Actor(e),new Func<RuleEffectId,bool>(id=>id==RuleEffectId.RootVines));sim.Step(1.1f);Assert.AreEqual(996,e.CurrentHealth);Assert.IsFalse(e.IsRooted);Assert.AreEqual(1,sim.GroundEffects.Count,"Cleansing the unit never erases other planted ground seeds.");
        }
        [Test]public void HarmfulRootsIncludeTheFinalFullSecondOfTheirOwnDuration()
        {
            var v=Unit(Definition(),2,8,BoardSide.Blue,0);var e=Dummy(5,0);Begin(v,e);Call("PlantVeldorSeeds",Actor(v));board.TryRepositionUnit(e,board.GetCell(2,7));sim.Step(2.2f);Assert.AreEqual(992,e.CurrentHealth);
        }
        [Test]public void OverlappingSeedRootsRefreshTheWinnerWithoutDoublingDamageOrRestartingPulses()
        {
            var v=Unit(Definition(),2,8,BoardSide.Blue,0);var e=Dummy(5,0);Begin(v,e);Call("PlantVeldorSeeds",Actor(v));Call("PlantVeldorSeeds",Actor(v));board.TryRepositionUnit(e,board.GetCell(2,7));sim.Step(.5f);board.TryRepositionUnit(e,board.GetCell(2,6));sim.Step(.6f);Assert.AreEqual(996,e.CurrentHealth);sim.Step(1);Assert.AreEqual(992,e.CurrentHealth);
        }
        [Test]public void ReleasedSeedsRemainOperativeAfterTheirCasterDies()
        {
            var v=Unit(Definition(),2,8,BoardSide.Blue,0);var a=Dummy(5,8,BoardSide.Blue);var e=Dummy(5,0);Begin(v,a,e);Call("PlantVeldorSeeds",Actor(v));Call("DirectDamage",Actor(e),Actor(v),1000);Call("EronyaFlushPackets");sim.Step(.1f);Assert.IsFalse(v.IsAlive);Assert.IsFalse(sim.Finished);board.TryRepositionUnit(e,board.GetCell(2,7));sim.Step(1.1f);Assert.IsTrue(e.IsRooted);Assert.AreEqual(996,e.CurrentHealth);
        }
        void Set(TrickDefinition ability,string key,float value)
        {ability.Parameters=ability.Parameters.Where(p=>p.Key!=key).Concat(new[]{new AbilityParameter{Key=key,Value=value}}).ToArray();}
        bool Plan(BattleUnit unit)
        {object[] args={Actor(unit),null};return (bool)typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden).Invoke(sim,args);}
        int Plant(BattleUnit unit)=>(int)Call("PlantVeldorSeeds",Actor(unit));
        void AssertCells(params Vector2Int[] expected)=>CollectionAssert.AreEqual(expected,sim.GroundEffects.Select(g=>g.Cell.Coordinates).ToArray());
        [TestCase(BoardSide.Blue)][TestCase(BoardSide.Red)]
        public void ThirdTrickSowsFourSuccessiveRowsWithoutTheNormalActiveCap(BoardSide side)
        {
            int y=side==BoardSide.Blue?8:1,forward=side==BoardSide.Blue?-1:1,right=-forward;
            var v=Unit(Definition(),2,y,side,2);var e=Dummy(5,side==BoardSide.Blue?0:9,side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue);Begin(v,e);
            for(int cast=1;cast<=4;cast++) {
                Assert.AreEqual(3,Plant(v));var actual=sim.GroundEffects.Skip((cast-1)*3).Select(g=>g.Cell.Coordinates);
                CollectionAssert.AreEqual(new[]{new Vector2Int(2,y+forward*cast),new Vector2Int(2+right,y+forward*cast),new Vector2Int(2-right,y+forward*cast)},actual);
            }
            Assert.AreEqual(12,sim.GroundEffects.Count);
        }
        [TestCase(BoardSide.Blue,0)][TestCase(BoardSide.Blue,5)][TestCase(BoardSide.Red,0)][TestCase(BoardSide.Red,5)]
        public void ExpandedSowingClipsBothEdgesAndKeepsCenterFirst(BoardSide side,int x)
        {
            int y=side==BoardSide.Blue?9:0,f=side==BoardSide.Blue?-1:1;
            var v=Unit(Definition(),x,y,side,2);var e=Dummy(2,side==BoardSide.Blue?0:9,side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue);Begin(v,e);
            Assert.AreEqual(2,Plant(v));AssertCells(new Vector2Int(x,y+f),new Vector2Int(x==0?1:4,y+f));
            Assert.AreEqual(2,Plant(v));Assert.AreEqual(4,sim.GroundEffects.Select(g=>g.Cell).Distinct().Count());
            Assert.IsTrue(sim.GroundEffects.All(g=>g.Cell.X==x||g.Cell.X==(x==0?1:4)));
        }
        [TestCase(BoardSide.Blue)][TestCase(BoardSide.Red)]
        public void NormalSowingUsesTheCurrentColumnAndKeepsEarlierSeedsAndTheirCap(BoardSide side)
        {
            int y=side==BoardSide.Blue?8:1,f=side==BoardSide.Blue?-1:1;
            var v=Unit(Definition(),2,y,side);var e=Dummy(5,side==BoardSide.Blue?0:9,side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue);Begin(v,e);
            Assert.AreEqual(1,Plant(v));Assert.IsTrue(board.TryRepositionUnit(v,board.GetCell(3,y)));Assert.AreEqual(1,Plant(v));Assert.AreEqual(1,Plant(v));
            AssertCells(new Vector2Int(2,y+f),new Vector2Int(3,y+f),new Vector2Int(3,y+2*f));Assert.AreEqual(0,Plant(v));
        }
        [Test]public void ConsumingATrapFreesTheNormalActiveSeedSlot()
        {
            var v=Unit(Definition(),2,8);var e=Dummy(5,0);Begin(v,e);for(int i=0;i<3;i++)Assert.AreEqual(1,Plant(v));Assert.IsFalse(Plan(v));
            Assert.IsTrue(board.TryRepositionUnit(e,board.GetCell(2,7)));sim.Step(.1f);Assert.AreEqual(2,sim.GroundEffects.Count);
            Assert.IsTrue(board.TryRepositionUnit(e,board.GetCell(5,0)));Assert.IsTrue(Plan(v));Assert.AreEqual(1,Plant(v));Assert.AreSame(board.GetCell(2,7),sim.GroundEffects.Last().Cell);
        }
        [Test]public void ExpandedSowingFillsOnlyTheGapsOfTheNearestRowBeforeAdvancing()
        {
            var v=Unit(Definition(),2,8,BoardSide.Blue,2);var ally=Dummy(2,7,BoardSide.Blue);var e=Dummy(5,0);Begin(v,ally,e);
            Assert.AreEqual(2,Plant(v));AssertCells(new Vector2Int(3,7),new Vector2Int(1,7));
            Assert.IsTrue(board.TryRepositionUnit(ally,board.GetCell(4,8)));Assert.AreEqual(1,Plant(v));Assert.AreSame(board.GetCell(2,7),sim.GroundEffects.Last().Cell);
            Assert.AreEqual(3,Plant(v));Assert.IsTrue(sim.GroundEffects.Skip(3).All(g=>g.Cell.Y==6));
        }
        [Test]public void SowingSkipsBlockedReservedOccupiedAndOtherVeldorsRoots()
        {
            var v=Unit(Definition(),2,8);var other=Unit(Definition(),2,9);var ally=Dummy(2,6,BoardSide.Blue);var e=Dummy(5,0);Begin(v,other,ally,e);
            Assert.AreEqual(1,Plant(v));Assert.AreEqual(1,Plant(other));Assert.AreSame(board.GetCell(2,5),sim.GroundEffects.Last().Cell);
            Assert.IsTrue(board.TrySetCellBlocked(2,4,true));Assert.IsTrue(board.TryReserveCell(ally,2,3));
            Assert.AreEqual(1,Plant(other));Assert.AreSame(board.GetCell(2,2),sim.GroundEffects.Last().Cell);
            Assert.AreEqual(3,sim.GroundEffects.Select(g=>g.Cell).Distinct().Count());
        }
        [Test]public void EditedSeedGeometryMasksForwardLanesAndNeverPlantsBehindOrToTheSide()
        {
            var d=Definition();d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2};
            var v=Unit(d,2,8);var e=Dummy(5,0);Begin(v,e);Assert.AreEqual(1,Plant(v));Assert.AreEqual(1,Plant(v));Assert.AreEqual(0,Plant(v));
            AssertCells(new Vector2Int(2,7),new Vector2Int(2,6));
        }
        [Test]public void ExplicitEmptyAreaDisablesSowingInsteadOfFallingBack()
        {
            var d=Definition();d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=0};
            var v=Unit(d,2,8,BoardSide.Blue,2);var e=Dummy(5,0);Begin(v,e);Assert.IsFalse(Plan(v));Assert.AreEqual(0,Plant(v));
        }
        [Test]public void EditedExpandedAreaUsesOnlyNearestRowsAndRelativeLaneOrdering()
        {
            var d=Definition();d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2};
            var v=Unit(d,2,8,BoardSide.Blue,2);var e=Dummy(5,0);Begin(v,e);
            Assert.AreEqual(3,Plant(v));Assert.AreEqual(1,Plant(v));Assert.AreEqual(0,Plant(v));
            AssertCells(new Vector2Int(2,7),new Vector2Int(3,7),new Vector2Int(1,7),new Vector2Int(2,6));
        }
        [Test]public void EditableRowsColumnsAndActiveLimitsAreNotIgnored()
        {
            var d=Definition();Set(d.BaseAbility,"rows",2);Set(d.BaseAbility,"width",1);Set(d.BaseAbility,"seedLimit",1);
            Set(d.Tricks[2],"extraColumns",0);Set(d.Tricks[2],"seedLimit",2);
            var v=Unit(d,2,8,BoardSide.Blue,2);var e=Dummy(5,0);Begin(v,e);Assert.AreEqual(1,Plant(v));Assert.AreEqual(1,Plant(v));Assert.AreEqual(0,Plant(v));
            AssertCells(new Vector2Int(2,7),new Vector2Int(2,6));
        }
        [Test]public void NoForwardSpaceDoesNotStartPreparationOrSpendEnergy()
        {
            var v=Unit(Definition(),2,1);var e=Dummy(5,9);Begin(v,e);Assert.IsTrue(board.TrySetCellBlocked(2,0,true));
            Call("EronyaAddMana",Actor(v),10f);Assert.IsFalse(Plan(v));sim.Step(2);Assert.AreEqual(10,v.Energy);Assert.AreEqual(0,sim.GroundEffects.Count);
        }
        [Test]public void ReleaseRevalidatesTheLiveRowAfterPreflightAndNeverDuplicatesRoots()
        {
            var v=Unit(Definition(),2,8);var e=Dummy(5,0);Begin(v,e);Call("EronyaAddMana",Actor(v),10f);
            object[] args={Actor(v),null};var method=typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden);Assert.IsTrue((bool)method.Invoke(sim,args));
            Assert.AreEqual(0,sim.GroundEffects.Count,"Planning is read-only.");Assert.IsTrue(board.TrySetCellBlocked(2,7,true));
            Call("EronyaNaturalisResolveCast",Actor(v),args[1]);AssertCells(new Vector2Int(2,6));Assert.AreEqual(1,Plant(v));Assert.AreSame(board.GetCell(2,5),sim.GroundEffects.Last().Cell);
            for(int y=0;y<=4;y++)board.TrySetCellBlocked(2,y,true);Assert.IsFalse(Plan(v));Assert.AreEqual(0,Plant(v));
        }
        object PrepareCast(BattleUnit unit)
        {
            var actor=Actor(unit);Call("EronyaAddMana",actor,10f);object[] args={actor,null};
            Assert.IsTrue((bool)typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden).Invoke(sim,args));
            var state=Call("EronyaState",actor);var type=state.GetType();
            var clock=(EronyaCastClock)type.GetField("Cast").GetValue(state);var mana=(EronyaManaLedger)type.GetField("Mana").GetValue(state);
            Assert.IsTrue(clock.Begin(mana,0,unit.CombatResetVersion,true,false,3));type.GetField("Plan").SetValue(state,args[1]);
            Call("EronyaSyncMana",actor);return state;
        }
        [Test]public void SchedulerReleaseReplansAfterThePlannedTileBecomesOccupied()
        {
            var v=Unit(Definition(),2,8);var ally=Dummy(4,8,BoardSide.Blue);var e=Dummy(5,0);Begin(v,ally,e);var state=PrepareCast(v);
            Assert.AreEqual(0,v.Energy);Assert.IsTrue(board.TryRepositionUnit(ally,board.GetCell(2,7)));
            Call("EronyaReleaseCast",Actor(v),state);AssertCells(new Vector2Int(2,6));Assert.AreEqual(0,v.Energy);
            Assert.AreEqual(1,Plant(v));Assert.AreSame(board.GetCell(2,5),sim.GroundEffects.Last().Cell);
        }
        [Test]public void SchedulerReleaseWithNoRemainingSpacePreservesTheExistingLostTargetRefund()
        {
            var v=Unit(Definition(),2,1);var e=Dummy(5,9);Begin(v,e);var state=PrepareCast(v);Assert.IsTrue(board.TrySetCellBlocked(2,0,true));
            Call("EronyaReleaseCast",Actor(v),state);Assert.IsEmpty(sim.GroundEffects);Assert.AreEqual(10,v.Energy);
            Assert.IsFalse(((EronyaCastClock)state.GetType().GetField("Cast").GetValue(state)).Preparing);
        }
        [TestCase(false)][TestCase(true)]public void SearchPreviewUsesForwardPotentialLanesWithoutPretendingTheyAreOneCast(bool red)
        {
            var d=Definition();int y=red?1:8;
            AbilityAreaCell[] Preview(bool expanded)=>AbilityAreaCatalog.OriginalPreview("veldor-rooting-seeds",(effect,key,fallback)=>AbilityBalance.Value(effect=="veldor-rooting-seeds"?d.BaseAbility:d.Tricks[2],key,fallback),effect=>expanded&&effect=="veldor-broad-sowing",2,y,red);
            var narrow=Preview(false);var wide=Preview(true);Assert.AreEqual(8,narrow.Length);Assert.AreEqual(24,wide.Length);
            Assert.IsTrue(narrow.All(c=>c.X==2&&(red?c.Y>y:c.Y<y)));Assert.IsTrue(wide.All(c=>Math.Abs(c.X-2)<=1&&(red?c.Y>y:c.Y<y)));
        }
        [Test]public void VeldorSearchAndLimitParameterLabelsDescribeTheirActualMeaning()
        {
            StringAssert.Contains("búsqueda frontal",AbilityBalance.ParameterLabel("veldor-rooting-seeds","rows"));
            Assert.AreEqual("Columnas adicionales",AbilityBalance.ParameterLabel("veldor-broad-sowing","extraColumns"));
            StringAssert.Contains("activas",AbilityBalance.ParameterLabel("veldor-rooting-seeds","seedLimit"));
        }
        [TestCase(true)][TestCase(false)]public void VeldorLobbyAndMatchTextDescribeLanesAndMatchStaysNumberFree(bool es)
        {
            var d=Definition();string normal=GameText.AbilityDescription(d.BaseAbility,d,es),wide=GameText.AbilityDescription(d.Tricks[2],d,es);
            StringAssert.Contains(es?"carril frontal":"forward lane",normal);StringAssert.Contains(es?"primera fila frontal":"nearest available forward row",wide);
            foreach(var a in new[]{d.BaseAbility,d.Tricks[2]}){string match=MatchAbilitySummaries.Describe(a,d,es);Assert.IsFalse(match.Any(char.IsDigit));Assert.That(match,Does.Not.Contain("{").And.Not.Contain("}"));}
        }
        [Test]public void ChargedVeldorCanPlanSeedsWithoutAnEnemyInHisBasicRange()
        {
            var v=Unit(Definition(),2,8);var e=Dummy(5,0);Begin(v,e);Call("EronyaAddMana",Actor(v),10f);var method=typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden);object[] args={Actor(v),null};Assert.IsTrue((bool)method.Invoke(sim,args));Assert.IsNotNull(args[1]);
        }
        [Test]public void AuthoredVeldorResourceKeepsHisRealPassiveAndCurrentKit()
        {
            var c=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/guarda-veterano/Character");Assert.IsNotNull(c);Assert.IsNotNull(c.Ability);Assert.IsTrue(c.Upgrades.Length==3&&c.Upgrades.All(a=>a!=null));var d=c.CreateRuntimeDefinition();Assert.AreEqual("veldor-stillness",d.PassiveAbility?.EffectId);Assert.AreEqual("veldor-rooting-seeds",d.BaseAbility.EffectId);Assert.AreEqual("veldor-broad-sowing",d.Tricks[2].EffectId);Assert.AreEqual(AbilityAreaShape.Original,d.BaseAbility.Area.Shape);Assert.AreEqual(1,AbilityBalance.Value(d.BaseAbility,"width"));Assert.AreEqual(10,AbilityBalance.Value(d.BaseAbility,"rows"));Assert.AreEqual(2,AbilityBalance.Value(d.Tricks[2],"extraColumns"));Assert.AreEqual(0,AbilityBalance.Value(d.Tricks[2],"seedLimit"));
        }
        [TestCase("veldor-stillness")][TestCase("veldor-rooting-seeds")][TestCase("veldor-harmful-seeds")][TestCase("veldor-lasting-roots")][TestCase("veldor-broad-sowing")]
        public void CurrentVeldorEffectsKeepTheirSlotArtwork(string id)
        {Assert.IsNotNull(MonsterPouch.Local.AbilityArtwork.Get(id),id);}
    }
}
