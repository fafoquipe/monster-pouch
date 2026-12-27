using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class MatchController
    {
        // Only a scalar progression snapshot crosses the UI boundary. No inventory or save access.
        public Func<long> CurrentLocalTrophies { private get; set; }
        public BotPreparationSettings LocalBotSettings { private get; set; }
        BotPreparationSettings activeBotSettings = new BotPreparationSettings();
        public long BotArenaTrophies { get; private set; }
        PouchState preparedBot, preparedPlayer;
        int preparedBotRound, preparedPlayerRound;

        public void RunBot(PouchState owner)
        {
            if(IsOnline || OnlineAdmissionPrepared || IsTraining || Phase!=MatchPhase.Preparation ||
                owner==null || (owner!=Bot && owner!=Player) || !owner.IsPreparation)return;
            if(owner==Bot)
            {
                if(preparedBot==owner && preparedBotRound==Round)return;
                preparedBot=owner;preparedBotRound=Round;
            }
            else
            {
                if(preparedPlayer==owner && preparedPlayerRound==Round)return;
                preparedPlayer=owner;preparedPlayerRound=Round;
            }
            BotPreparationPolicy.Prepare(owner,seed ^ 0x34af12,activeBotSettings,(unit,position)=> {
                var cell=Board.GetCell(position.x,position.y);
                if(cell==null || cell.IsBlocked)return false;
                actors.TryGetValue(unit,out var actor);
                return (cell.OccupiedBy==null || ReferenceEquals(cell.OccupiedBy,actor)) &&
                    (cell.ReservedBy==null || ReferenceEquals(cell.ReservedBy,actor));
            });
            // Compatibility with local automated-player fixtures: keep existing actors at their legal new cells.
            foreach(var unit in owner.Owned.Values)
                if(unit.Location==UnitLocation.Field && actors.TryGetValue(unit,out var actor) &&
                    actor.CurrentCell?.Coordinates!=unit.Deployment &&
                    Board.TryRepositionUnit(actor,Board.GetCell(unit.Deployment.x,unit.Deployment.y)))
                    actor.transform.position=Mapper.GetWorldPosition(actor.CurrentCell);
            SyncActors();
        }
    }
}
