using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class BrolMinraBalanceTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        [TestCase("arboreo",0,BrolReworkDefinition.Burst)] [TestCase("la-minera",2,"la-minera-derrumbe")]
        public void NativeAndGeneratedDamageDefaultsAreTwelveAndRemainEditable(string id,int slot,string effect)
        {
            var native=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character").CreateRuntimeDefinition();
            var generated=EronyaRoster.CreateAll().Single(d=>d.Id==id);
            foreach(var d in new[]{native,generated})
            {
                Assert.AreEqual(12,d.Tricks[slot].Parameters.Single(p=>p.Key=="damage").Value);
                Assert.AreEqual(3,d.Tricks[slot].Area.SquareSize);
                var own=new OwnedUnit(d);own.Tricks[slot]=true;
                Assert.AreEqual(12,UnitStats.FromDefinition(d,own).AbilityValue(effect,"damage",-1));
                d.Tricks[slot].Parameters.Single(p=>p.Key=="damage").Value=17;
                Assert.AreEqual(17,UnitStats.FromDefinition(d,own).AbilityValue(effect,"damage",-1));
            }
        }
        [TestCase(12)] [TestCase(17)]
        public void MineUsesEditedDamageOnceAfterItsExistingTriggerDelay(int damage)
        {
            GameObject root=new GameObject("minra-mine-balance");CombatSimulation sim=null;
            try
            {
                var board=root.AddComponent<BoardManager>();board.BuildBoard();
                BattleUnit Unit(string id,BoardSide side,int x,int y,UnitStats stats){var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
                var d=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character").CreateRuntimeDefinition();
                d.PassiveAbility.Parameters.Single(p=>p.Key=="distance").Value=0;
                d.Tricks[2].Parameters.Single(p=>p.Key=="damage").Value=damage;
                var own=new OwnedUnit(d);own.Tricks[2]=true;
                var miner=Unit("miner",BoardSide.Blue,2,7,UnitStats.FromDefinition(d,own));
                var target=Unit("target",BoardSide.Red,3,4,new UnitStats(1000,0));
                sim=new CombatSimulation(board,71);sim.Begin(new[]{miner,target});
                var clock=typeof(CombatSimulation).GetMethod("Clock",Hidden).Invoke(sim,new object[]{miner});
                typeof(CombatSimulation).GetMethod("PlantMineraMine",Hidden).Invoke(sim,new[]{clock,(object)target.CurrentCell});
                sim.Step(.3f);Assert.AreEqual(1000,target.CurrentHealth,"Trigger begins when the next simulation tick sees the occupant.");
                sim.Step(.1f);Assert.AreEqual(1000-damage,target.CurrentHealth);
                sim.Step(5);Assert.AreEqual(1000-damage,target.CurrentHealth,"A triggered mine cannot also detonate on expiry.");
            }
            finally{sim?.Stop();Object.DestroyImmediate(root);}
        }
    }
}
