using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        public const float RivalArrivalStaggerSeconds = .05f;
        sealed class RoundArrivalReceipt
        {
            public string Session;
            public PouchState UnidentifiedPlayer;
            public readonly HashSet<int> ShownRounds = new HashSet<int>();
        }
        // Store the receipt on the match: page/Changed/replacement UI cannot replay it.
        static readonly ConditionalWeakTable<MatchController,RoundArrivalReceipt> rivalArrivalReceipts =
            new ConditionalWeakTable<MatchController,RoundArrivalReceipt>();

        public void EnsureRoundArrivalsScheduled()
        {
            if(Match==null || !isActiveAndEnabled || Match.IsTraining || Match.Phase!=MatchPhase.Combat)return;
            var receipt=rivalArrivalReceipts.GetValue(Match,_=>new RoundArrivalReceipt());
            var unidentified=Match.SessionId==null?Match.Player:null;
            if(receipt.Session!=Match.SessionId || !ReferenceEquals(receipt.UnidentifiedPlayer,unidentified))
            {
                receipt.Session=Match.SessionId;receipt.UnidentifiedPlayer=unidentified;
                receipt.ShownRounds.Clear();
            }
            if(!receipt.ShownRounds.Add(Match.Round))return;
            var owner=Match;int round=owner.Round;string session=owner.SessionId;var player=owner.Player;
            // Only the locked-in roster. Later summons and live movement never reorder it.
            var actors=owner.Actors.Values.Where(a=>a!=null && a.Side==owner.RivalSide &&
                !a.IsCombatSummon && a.CurrentCell!=null && a.IsAlive)
                .OrderBy(a=>owner.LocalSide==MonsterPouch.Gameplay.Board.BoardSide.Blue?a.CurrentCell.Y:-a.CurrentCell.Y)
                .ThenBy(a=>owner.LocalSide==MonsterPouch.Gameplay.Board.BoardSide.Blue?a.CurrentCell.X:-a.CurrentCell.X)
                .ThenBy(a=>a.UnitId,System.StringComparer.Ordinal).ToArray();
            for(int index=0;index<actors.Length;index++)
            {
                var actor=actors[index];var view=actor.GetComponent<UnitPresentation>();if(view==null)continue;
                view.PlayArrivalLanding(()=>this!=null && isActiveAndEnabled && Match==owner &&
                    owner.Phase==MatchPhase.Combat && owner.Round==round && owner.SessionId==session &&
                    ReferenceEquals(owner.Player,player),()=>owner.Paused,
                    delay:index*RivalArrivalStaggerSeconds,allowCombatActions:true);
            }
        }

        // Includes an ally still settling from preparation, without scheduling it again.
        // A delayed rival counts before its first visible pose.
        public bool AreRoundArrivalsInProgress
        {
            get
            {
                EnsureRoundArrivalsScheduled();
                return Match!=null && isActiveAndEnabled && Match.Phase==MatchPhase.Combat &&
                    Match.Actors.Values.Any(a=>a!=null && a.GetComponent<UnitPresentation>()?.IsArrivalInProgress==true);
            }
        }
    }
}
