using System.Collections;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class SpeedChannelContractPlayTests
{
    [UnityTest] public IEnumerator SeloraSuperProjectsAttackOnlyAndRosieBloomProjectsBothToTheActualRecipient()
    {
        foreach(string id in new[]{"sepora","rosie"})
        {
            var root=new GameObject("speed channels "+id);CombatSimulation simulation=null;
            try
            {
                var board=root.AddComponent<BoardManager>();board.BuildBoard();
                var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(asset);
                var definition=asset.CreateRuntimeDefinition();definition.MaxHealth=10000;definition.Damage=0;definition.AttackInterval=1000;definition.MoveInterval=1000;
                var owned=new OwnedUnit(definition);if(id=="rosie")owned.Tricks[0]=true;
                BattleUnit Make(string name,UnitStats stats,BoardSide side,int x,int y)
                {var go=new GameObject(name);go.transform.SetParent(root.transform,false);var unit=go.AddComponent<WhelpUnit>();unit.Initialize(name,side,stats);Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;}
                var source=Make(id,UnitStats.FromDefinition(definition,owned),BoardSide.Blue,2,6);
                var receiver=Make("receiver",new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),BoardSide.Blue,2,5);
                var enemy=Make("enemy",new UnitStats(10000,0,attackInterval:1000,moveInterval:1000),BoardSide.Red,2,0);
                simulation=new CombatSimulation(board,17,0);simulation.Begin(new[]{source,receiver,enemy});receiver.ApplyDamage(100);source.AddEnergy(source.BaseStats.EnergyMax);
                var observed=id=="rosie"?receiver:source;bool attack=false,movement=false;
                for(int tick=0;tick<80&&!attack;tick++){simulation.Step(CombatSimulation.TickDuration);simulation.CaptureVisualSpeedBonuses(observed,out attack,out movement);}
                Assert.IsTrue(attack,id+" must actually grant attack haste through its own ability.");
                Assert.AreEqual(id=="rosie",movement,id=="sepora"?"Selora's Super has no movement grant.":"Rosie's reached ally must receive both channels.");
            }
            finally{simulation?.Stop();Object.DestroyImmediate(root);}
            yield return null;
        }
    }
}
