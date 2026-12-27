using System;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        readonly Queue<Packet> roundTransitionPackets = new Queue<Packet>();
        int roundTransitionBytes;
        float roundTransitionDeadline;
        bool flushingRoundTransition;

        // Reliable transport orders messages, but the peer can finish its visual
        // curtain earlier. Preserve that order until this client's board exists.
        bool TryQueueRoundTransitionPacket(Packet packet, int bytes)
        {
            if (!match.IsOnline || !match.RoundTransitionPending) return false;
            switch (packet.kind)
            {
                case "ready": case "lock": case "unlock": case "locked": case "commit":
                case "reveal": case "start": case "result": case "next": break;
                default: return false;
            }
            Require(packet.matchId == sharedMatchId);
            if (packet.round <= match.Round) return true;
            Require(packet.round == match.Round + 1);
            Require(CanQueueCasualPacket(roundTransitionPackets.Count, roundTransitionBytes, bytes));
            roundTransitionPackets.Enqueue(packet);
            roundTransitionBytes += bytes;
            return true;
        }

        void FlushRoundTransitionPackets()
        {
            if (flushingRoundTransition || match.RoundTransitionPending) return;
            roundTransitionDeadline = 0;
            if (!match.IsOnline) { ClearRoundTransitionPackets(); return; }
            flushingRoundTransition = true;
            try
            {
                while (roundTransitionPackets.Count > 0 && match.IsOnline && !match.RoundTransitionPending)
                    ProcessPacket(roundTransitionPackets.Dequeue());
                if (roundTransitionPackets.Count == 0) roundTransitionBytes = 0;
            }
            finally { flushingRoundTransition = false; }
        }

        bool TickRoundTransition()
        {
            try
            {
                if (match.RoundTransitionPending)
                {
                    if (roundTransitionDeadline <= 0) roundTransitionDeadline = Time.realtimeSinceStartup + 10f;
                    if (Time.realtimeSinceStartup >= roundTransitionDeadline)
                        throw new InvalidOperationException("round_transition_timeout");
                }
                else FlushRoundTransitionPackets();
                return true;
            }
            catch (Exception)
            {
                Fail(OnlineMatchAdmission.Text("No se pudo preparar la siguiente ronda. Vuelve a crear la sala.",
                    "The next round could not be prepared. Create the room again."));
                return false;
            }
        }

        void ClearRoundTransitionPackets()
        {
            roundTransitionPackets.Clear();
            roundTransitionBytes = 0;
            roundTransitionDeadline = 0;
        }
    }
}
