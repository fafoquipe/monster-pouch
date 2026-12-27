using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class MatchController
    {
        readonly Dictionary<OwnedUnit,OwnedUnit> brolPreparationDecoys=new Dictionary<OwnedUnit,OwnedUnit>();
        bool WantsBrolDecoy(PouchState pouch,OwnedUnit own,out BoardCell cell)
        {
            cell=null;
            if(IsTraining||pouch==null||own?.Definition.BaseAbility?.EffectId!=BrolReworkDefinition.Main||own.Location!=UnitLocation.Field||
                own.PreviousDeploymentRound!=Round-1||Round<=1||own.Deployment==own.PreviousDeployment)return false;
            if(pouch.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==own.PreviousDeployment))return false;
            cell=Board.GetCell(own.PreviousDeployment.x,own.PreviousDeployment.y);
            return cell!=null&&!cell.IsBlocked&&cell.ReservedBy==null;
        }
        void ReleaseBrolDecoyAt(BoardCell cell)
        {
            if(cell==null)return;
            foreach(var pair in brolPreparationDecoys.ToArray())
                if(actors.TryGetValue(pair.Value,out var actor)&&actor.CurrentCell==cell)
                {RemoveActor(pair.Value,actor);brolPreparationDecoys.Remove(pair.Key);}
        }
        void ReconcileBrolPreparationDecoys()
        {
            if(Player==null||Bot==null)return;
            if(Phase!=MatchPhase.Preparation&&Phase!=MatchPhase.Combat)return;
            if(Phase==MatchPhase.Combat&&Simulation!=null)return;
            var owners=Phase==MatchPhase.Preparation?new[]{Player}:new[]{Player,Bot};
            foreach(var pair in brolPreparationDecoys.ToArray())
            {
                var pouch=owners.FirstOrDefault(p=>p.Owned.Values.Contains(pair.Key));
                if(pouch!=null&&WantsBrolDecoy(pouch,pair.Key,out var destination)&&actors.TryGetValue(pair.Value,out var kept)&&kept!=null&&kept.CurrentCell==destination)continue;
                if(actors.TryGetValue(pair.Value,out var stale))RemoveActor(pair.Value,stale);
                brolPreparationDecoys.Remove(pair.Key);
            }
            foreach(var pouch in owners)foreach(var own in pouch.Owned.Values)
            {
                if(brolPreparationDecoys.ContainsKey(own)||!WantsBrolDecoy(pouch,own,out var cell)||cell.OccupiedBy!=null)continue;
                var passive=AbilityBalance.Resolve(own.Definition.PassiveAbility);int health=Mathf.Max(1,Mathf.RoundToInt(passive.First(p=>p.Key=="health").Value));
                var definition=BrolReworkDefinition.TreeDefinition(health);var view=new OwnedUnit(definition){Location=UnitLocation.Field,Deployment=cell.Coordinates};
                var go=new GameObject(pouch.Side+"-arboreo/brol-tree-decoy");go.transform.SetParent(transform,false);
                var actor=go.AddComponent<WhelpUnit>();actor.Initialize(go.name,pouch.Side,UnitStats.FromDefinition(definition),true);
                if(!Board.TryOccupyCell(actor,cell)){Dispose(go);continue;}
                actor.transform.position=Mapper.GetWorldPosition(cell);brolPreparationDecoys.Add(own,view);actors.Add(view,actor);ActorCreated?.Invoke(actor,view);
            }
        }
    }
}
