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
    // Proposed native tests: run in Unity after importing the payload. Not executed in staging.
    public sealed class CosmeticKillReceiptTests
    {
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        readonly List<CosmeticKillReceipt> receipts=new List<CosmeticKillReceipt>();
        [SetUp] public void Setup()
        {root=new GameObject("cosmetic kill receipts");board=root.AddComponent<BoardManager>();board.BuildBoard();receipts.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Unit(string id,BoardSide side,int x,int y,UnitStats stats)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);
            unit.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
        }
        static UnitStats Character(string id)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
            Assert.NotNull(character,id);
            return UnitStats.FromDefinition(character.CreateRuntimeDefinition());
        }
        void Begin(params BattleUnit[] units)
        {
            sim=new CombatSimulation(board,17,0);sim.Begin(units);
            sim.Died+=victim=>{if(sim.TryCaptureCosmeticKill(victim,out var receipt))receipts.Add(receipt);};
        }
        object Call(string name,params object[] args)=>typeof(CombatSimulation)
            .GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,args);
        object Clock(BattleUnit unit)=>Call("Clock",unit);
        void Damage(BattleUnit source,BattleUnit victim,int amount=10000)
        {Call("DirectDamage",Clock(source),Clock(victim),amount);Call("EronyaFlushPackets");}
        void Settle()=>Call("ResolveDocumentedDeaths");

        [Test] public void TerminalDiedReadsTheSameSourceAsTriumphAndClaimsOnlyOnce()
        {
            var wudo=Unit("wudo",BoardSide.Blue,1,6,Character("kayon"));
            var target=Unit("target",BoardSide.Red,1,5,new UnitStats(20,0));Begin(wudo,target);
            Damage(wudo,target);Settle();Assert.AreEqual(1,receipts.Count);Assert.AreSame(wudo,receipts[0].Source);
            var gate=new CharacterSkinKillGate();var skin=CharacterSkinCatalog.Find("wudo-nutcracker");
            int health=wudo.CurrentHealth;float energy=wudo.Energy;var cell=wudo.CurrentCell;
            Assert.IsTrue(gate.TryClaim(sim,receipts[0],skin,out var kind));Assert.AreEqual(CharacterSkinKillKind.NutcrackerHats,kind);
            Assert.IsFalse(gate.TryClaim(sim,receipts[0],skin,out _));
            Settle();Assert.AreEqual(1,receipts.Count);Assert.AreEqual(health,wudo.CurrentHealth);
            Assert.AreEqual(energy,wudo.Energy);Assert.AreSame(cell,wudo.CurrentCell);
        }
        [Test] public void EachVictimAndADeadAttackerKeepIndependentAttribution()
        {
            var pombu=Unit("pombu",BoardSide.Blue,1,6,Character("popow"));
            var a=Unit("a",BoardSide.Red,1,5,new UnitStats(20,0));var b=Unit("b",BoardSide.Red,2,5,new UnitStats(20,0));Begin(pombu,a,b);
            Call("DirectDamage",Clock(pombu),Clock(a),10000);
            Call("DirectDamage",Clock(pombu),Clock(b),10000);
            Call("DirectDamage",Clock(a),Clock(pombu),10000);
            Call("EronyaFlushPackets");Settle();
            Assert.AreEqual(3,receipts.Count);Assert.IsFalse(pombu.IsAlive);
            var gate=new CharacterSkinKillGate();int souls=0;
            foreach(var receipt in receipts)
                if(gate.TryClaim(sim,receipt,receipt.Source==pombu?CharacterSkinCatalog.Find("pombu-dragon"):null,out var kind)&&kind==CharacterSkinKillKind.BlueSoul)souls++;
            Assert.AreEqual(2,souls);
        }
        [Test] public void WudoWoodenDollUsesItsOwnBindingAndOtherSummonsDoNotQualify()
        {
            var wudo=Unit("wudo",BoardSide.Blue,1,6,Character("kayon"));
            var target=Unit("target",BoardSide.Red,1,4,new UnitStats(20,0));Begin(wudo,target);
            Call("Spawn",Clock(wudo),board.GetCell(1,5),"dummy");
            var doll=sim.CombatOnlyUnits.Single();Damage(doll,target);Settle();
            var receipt=receipts.Single();Assert.IsTrue(receipt.WudoDoll);Assert.AreSame(doll,receipt.Source);
            Assert.AreEqual(CharacterSkinKillKind.None,CharacterSkinKillGate.Kind(receipt,null));
            Assert.AreEqual(CharacterSkinKillKind.NutcrackerHats,CharacterSkinKillGate.Kind(receipt,CharacterSkinCatalog.Find("wudo-nutcracker")));
            Assert.AreEqual(CharacterSkinKillKind.None,CharacterSkinKillGate.Kind(receipt,CharacterSkinCatalog.Find("pombu-dragon")));
        }
        [Test] public void RevivalAndTimeoutCancellationDoNotBecomeNewKills()
        {
            var source=Unit("source",BoardSide.Blue,1,6,Character("popow"));
            var victim=Unit("reviver",BoardSide.Red,1,5,new UnitStats(20,0,revivesPerCombat:1));Begin(source,victim);
            Damage(source,victim);Settle();Assert.IsTrue(victim.IsReviving);Assert.IsEmpty(receipts);
            Assert.IsFalse(sim.TryCaptureCosmeticKill(victim,out _));Call("Finish",BoardSide.Blue,"test timeout");
            Assert.IsEmpty(receipts);Assert.IsFalse(sim.TryCaptureCosmeticKill(victim,out _));
        }
        [Test] public void AnotherCharacterNeverBorrowsTheLocalWudoOrPombuSkin()
        {
            var source=Unit("another character",BoardSide.Blue,1,6,Character("bugaloo"));
            var victim=Unit("victim",BoardSide.Red,1,5,new UnitStats(20,0));Begin(source,victim);
            Damage(source,victim);Settle();var receipt=receipts.Single();
            Assert.AreEqual(CharacterSkinKillKind.None,CharacterSkinKillGate.Kind(receipt,CharacterSkinCatalog.Find("wudo-nutcracker")));
            Assert.AreEqual(CharacterSkinKillKind.None,CharacterSkinKillGate.Kind(receipt,CharacterSkinCatalog.Find("pombu-dragon")));
        }
        [Test] public void UnattributedDeathAndStaleSourceGenerationAreRejected()
        {
            var source=Unit("source",BoardSide.Blue,1,6,Character("popow"));
            var a=Unit("a",BoardSide.Red,1,5,new UnitStats(20,0));var b=Unit("b",BoardSide.Red,2,5,new UnitStats(20,0));Begin(source,a,b);
            a.ApplyDamage(10000);Settle();Assert.IsEmpty(receipts);
            Damage(source,b);source.ResetForCombat();Settle();Assert.IsEmpty(receipts);
        }
        [Test] public void FrozenReceiptIsInvalidAfterVictimResetAndContextResetAllowsNewRound()
        {
            var source=Unit("source",BoardSide.Blue,1,6,Character("popow"));
            var target=Unit("target",BoardSide.Red,1,5,new UnitStats(20,0));Begin(source,target);
            Damage(source,target);Settle();var receipt=receipts.Single();var skin=CharacterSkinCatalog.Find("pombu-dragon");
            var gate=new CharacterSkinKillGate();Assert.IsTrue(gate.TryClaim(sim,receipt,skin,out _));
            Assert.IsTrue(gate.TryClaim(new object(),receipt,skin,out _));
            target.ResetForCombat();Assert.IsFalse(gate.TryClaim(sim,receipt,skin,out _));
        }
    }
}
