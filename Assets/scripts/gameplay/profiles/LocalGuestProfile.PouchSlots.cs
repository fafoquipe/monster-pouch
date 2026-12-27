using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfile
    {
        void ValidatePouchRoomSlots(Dictionary<string,GuestPouchInstance> instances,HashSet<string> opened)
        {
            if(PouchRoomActiveIds==null||PouchRoomLegacyPendingIds==null||PouchRoomResetPreparations==null||PouchRoomResets==null||
                PouchRoomLastMutationUtc==null||PouchRoomActiveIds.Count>GuestPouchRoomPolicy.Capacity||
                PouchRoomLastMutationUtc.Length>0&&(!GuestPouchRules.Timestamp(PouchRoomLastMutationUtc,out var clock)||
                    string.CompareOrdinal(GuestPouchRules.Day(clock),PouchRoomDay)>0))
                throw new InvalidDataException("Invalid pouch-room positions or mutation clock.");
            var positions=new HashSet<string>(StringComparer.Ordinal);
            foreach(string id in PouchRoomActiveIds.Concat(PouchRoomLegacyPendingIds))
                if(id==null||!instances.ContainsKey(id)||!positions.Add(id))
                    throw new InvalidDataException("Unknown or repeated occupied pouch position.");
            if(PouchRoomLegacyPendingIds.Any(opened.Contains)||PouchRoomLegacyPendingIds.Count>0&&PouchRoomActiveIds.Count!=GuestPouchRoomPolicy.Capacity||
                instances.Keys.Any(id=>!opened.Contains(id)&&!positions.Contains(id)))
                throw new InvalidDataException("An outstanding pouch prize was lost or the historical reserve is not draining.");
            var prepared=new Dictionary<string,GuestPouchResetPreparation>(StringComparer.Ordinal);
            foreach(var attempt in PouchRoomResetPreparations)
            {
                if(attempt==null||!GuestPouchRules.Id(attempt.RequestId)||prepared.ContainsKey(attempt.RequestId)||
                    !GuestPouchRules.Timestamp(attempt.PreparedUtc,out var timestamp)||!ValidClock(timestamp)||
                    attempt.OpenedPouchIds==null||attempt.OpenedPouchIds.Length==0||attempt.OpenedPouchIds.Length>GuestPouchRoomPolicy.Capacity||
                    attempt.OpenedPouchIds.Distinct(StringComparer.Ordinal).Count()!=attempt.OpenedPouchIds.Length||
                    attempt.OpenedPouchIds.Any(id=>id==null||!opened.Contains(id)||
                        !GuestPouchRules.Timestamp(PouchOpenings.Single(r=>r.PouchId==id).TimestampUtc,out var opening)||opening>timestamp))
                    throw new InvalidDataException("Invalid reset preparation or opening link.");
                prepared.Add(attempt.RequestId,attempt);
            }
            var requests=new HashSet<string>(StringComparer.Ordinal);
            var adReceipts=new HashSet<string>(StringComparer.Ordinal);
            var removed=new HashSet<string>(StringComparer.Ordinal);
            foreach(var receipt in PouchRoomResets)
            {
                if(receipt==null||!GuestPouchRules.Id(receipt.RequestId)||!requests.Add(receipt.RequestId)||
                    !GuestPouchRules.Id(receipt.ProviderId,64)||!GuestPouchRules.Id(receipt.RewardReceiptId,160)||
                    !adReceipts.Add(receipt.ProviderId.Length+":"+receipt.ProviderId+receipt.RewardReceiptId)||
                    !GuestPouchRules.Timestamp(receipt.TimestampUtc,out var timestamp)||!ValidClock(timestamp)||
                    !prepared.TryGetValue(receipt.RequestId,out var attempt)||
                    !GuestPouchRules.Timestamp(attempt.PreparedUtc,out var preparationUtc)||preparationUtc>timestamp||
                    receipt.RemovedPouchIds==null||!receipt.RemovedPouchIds.SequenceEqual(attempt.OpenedPouchIds,StringComparer.Ordinal)||
                    receipt.RemovedPouchIds.Any(id=>positions.Contains(id)||!removed.Add(id)))
                    throw new InvalidDataException("Invalid, repeated or unlinked rewarded reset receipt.");
            }
            foreach(string timestamp in PouchVictories.Select(r=>r.RecordedUtc).Concat(PouchOpenings.Select(r=>r.TimestampUtc)))
                if(!GuestPouchRules.Timestamp(timestamp,out var recorded)||!ValidClock(recorded))
                    throw new InvalidDataException("The pouch-room clock predates its committed mutations.");
        }
        bool ValidClock(DateTime timestamp)=>GuestPouchRules.Timestamp(PouchRoomLastMutationUtc,out var maximum)&&timestamp<=maximum;
    }
}
