using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class MatchController
    {
        bool onlinePrepared,onlinePreparing;
        public bool OnlineAdmissionPrepared=>onlinePrepared||onlinePreparing;

        // Build the real pouches, board, first round and actors BEFORE ready/ACK.
        // The public session is not online until CommitPreparedOnlineMatch; Advance,
        // preparation commands and pause are fenced while this reversible view exists.
        public bool PrepareOnlineMatch(BoardSide localSide,string localMonster,string[] localWhelps,
            string rivalMonster,string[] rivalWhelps,int matchSeed,string localMap,string rivalMap,
            AbilityAccessSnapshot localAccess,AbilityAccessSnapshot rivalAccess)
        {
            if(IsOnline||OnlineAdmissionPrepared||Phase!=MatchPhase.Menu)return false;
            onlinePreparing=true;
            try
            {
                if(!StartOnlineMatch(localSide,localMonster,localWhelps,rivalMonster,rivalWhelps,matchSeed,
                    localMap,rivalMap,localAccess,rivalAccess))
                {IsOnline=false;Menu();return false;}
                IsOnline=false;onlinePrepared=true;return true;
            }
            catch(System.Exception error)
            {
                // No ready is sent after failure, including Board/Actor initialization.
                IsOnline=false;onlinePrepared=false;
                Debug.LogWarning("Online view preparation failed: "+error.GetType().Name);
                Menu();return false;
            }
            finally{onlinePreparing=false;}
        }
        public bool CommitPreparedOnlineMatch()
        {
            if(!onlinePrepared||IsOnline||Player==null||Bot==null||(!AuthorityControlled&&Round!=1)||Phase!=MatchPhase.Preparation||Simulation!=null)return false;
            // No allocation, Board.BuildBoard, PouchState or BeginRound after server ACK.
            onlinePrepared=false;IsOnline=true;Changed?.Invoke();return true;
        }
        public void DiscardPreparedOnlineMatch()
        {
            if(!OnlineAdmissionPrepared)return;
            onlinePrepared=onlinePreparing=false;IsOnline=false;Menu();
        }
    }
}
