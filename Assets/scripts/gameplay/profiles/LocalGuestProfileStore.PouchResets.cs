using System;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        static bool PouchClockRolledBack(LocalGuestProfile profile, DateTime utc) =>
            GuestPouchRules.Timestamp(profile.PouchRoomLastMutationUtc, out var previous) && utc < previous;

        // The room may stay open through midnight while a video is playing. Refresh
        // first, under the existing lock, so yesterday's openings cannot use today's quota.
        GuestPouchRoomResult LoadPouchResetProfile(MatchConfig catalogue,string day,DateTime utc,out LocalGuestProfile profile)
        {
            profile=LoadExisting();
            var status=PouchProfileStatus(profile,catalogue,day);
            if(status!=GuestPouchRoomStatus.Ready)return PouchResult(status);
            if(PouchClockRolledBack(profile,utc))return PouchResult(GuestPouchRoomStatus.ClockRollback);
            if(string.IsNullOrEmpty(profile.PouchRoomDay)||!AdvancePouchDay(profile,day))return null;
            try{CommitPouchProfile(profile);}
            catch(Exception failure)when(failure is IOException||failure is UnauthorizedAccessException)
            {return PouchResult(GuestPouchRoomStatus.PersistenceFailed,reason:"The day change was not saved. Retry the same request.");}
            return null;
        }

        /// <summary>Persists the exact opened positions authorized by this ad attempt. Grants nothing.</summary>
        public GuestPouchRoomResult PreparePouchRoomReset(MatchConfig catalogue,
            GuestPouchRoomConfiguration configuration, string requestId, DateTime utc)
        {
            if(!GuestPouchRules.Id(requestId))return PouchResult(GuestPouchRoomStatus.InvalidRequest);
            if(!PouchInputs(catalogue,configuration,utc,out _,out string day,out string error))
                return PouchResult(GuestPouchRoomStatus.NeedsConfiguration,reason:error);
            using(Lock())
            {
                var blocked=LoadPouchResetProfile(catalogue,day,utc,out var profile);
                if(blocked!=null)return blocked;
                var prior=profile.PouchRoomResets.FirstOrDefault(r=>r.RequestId==requestId);
                if(prior!=null)return ResetResult(GuestPouchRoomStatus.AlreadyApplied,profile,receipt:prior);
                var prepared=profile.PouchRoomResetPreparations.FirstOrDefault(r=>r.RequestId==requestId);
                if(prepared!=null&&prepared.OpenedPouchIds.Any(id=>!profile.PouchRoomActiveIds.Contains(id)))
                    return PouchResult(GuestPouchRoomStatus.Conflict,profile);
                if(prepared!=null)return ResetResult(GuestPouchRoomStatus.ResetPrepared,profile,prepared);
                var opened=profile.PouchRoomActiveIds.Where(id=>profile.PouchOpenings.Any(r=>r.PouchId==id)).ToArray();
                if(opened.Length==0)return PouchResult(GuestPouchRoomStatus.NothingToReset,profile);
                if(ResetCount(profile,day)>=Math.Max(0,GuestPouchRoomPolicy.ResetsPerUtcDay))
                    return PouchResult(GuestPouchRoomStatus.DailyLimitReached,profile);
                var next=ClonePouchProfile(profile);
                prepared=new GuestPouchResetPreparation{RequestId=requestId,PreparedUtc=utc.ToString("O",CultureInfo.InvariantCulture),OpenedPouchIds=opened};
                next.PouchRoomResetPreparations.Add(prepared);
                next.PouchRoomLastMutationUtc=prepared.PreparedUtc;
                try{CommitPouchProfile(next);}
                catch(Exception failure)when(failure is IOException||failure is UnauthorizedAccessException)
                {return PouchResult(GuestPouchRoomStatus.PersistenceFailed,profile,reason:"The reset attempt was not saved; no reward or quota was consumed.");}
                return ResetResult(GuestPouchRoomStatus.ResetPrepared,next,prepared);
            }
        }

        /// <summary>
        /// Local idempotent commit of an earned callback. This DTO is NOT verification of an ad
        /// by a server. The provisional direct action uses a separate API and never synthesizes this callback.
        /// </summary>
        public GuestPouchRoomResult CompletePouchRoomReset(MatchConfig catalogue,
            GuestPouchRoomConfiguration configuration, GuestPouchResetAdResult adResult, DateTime utc)
        {
            if(adResult==null||!GuestPouchRules.Id(adResult.RequestId)||
                !Enum.IsDefined(typeof(GuestPouchResetAdOutcome),adResult.Outcome)||
                adResult.Outcome==GuestPouchResetAdOutcome.RewardEarned&&
                    (!GuestPouchRules.Id(adResult.ProviderId,64)||!GuestPouchRules.Id(adResult.RewardReceiptId,160)||
                     adResult.ProviderId==GuestPouchRoomPolicy.ProvisionalResetReceiptSource))
                return PouchResult(GuestPouchRoomStatus.InvalidRequest);
            if(!PouchInputs(catalogue,configuration,utc,out _,out string day,out string error))
                return PouchResult(GuestPouchRoomStatus.NeedsConfiguration,reason:error);
            using(Lock())
            {
                var blocked=LoadPouchResetProfile(catalogue,day,utc,out var profile);
                if(blocked!=null)return blocked;
                if(adResult.Outcome!=GuestPouchResetAdOutcome.RewardEarned)
                    return PouchResult(adResult.Outcome==GuestPouchResetAdOutcome.Unavailable?
                        GuestPouchRoomStatus.AdUnavailable:GuestPouchRoomStatus.AdNotRewarded,profile);
                var prior=profile.PouchRoomResets.FirstOrDefault(r=>r.RequestId==adResult.RequestId);
                if(prior!=null)return prior.ProviderId==adResult.ProviderId&&prior.RewardReceiptId==adResult.RewardReceiptId?
                    ResetResult(GuestPouchRoomStatus.AlreadyApplied,profile,receipt:prior):PouchResult(GuestPouchRoomStatus.Conflict,profile);
                if(profile.PouchRoomResets.Any(r=>r.ProviderId==adResult.ProviderId&&r.RewardReceiptId==adResult.RewardReceiptId))
                    return PouchResult(GuestPouchRoomStatus.Conflict,profile);
                var prepared=profile.PouchRoomResetPreparations.FirstOrDefault(r=>r.RequestId==adResult.RequestId);
                if(prepared==null)return PouchResult(GuestPouchRoomStatus.InvalidRequest,profile);
                if(!profile.PouchRoomActiveIds.Any(id=>profile.PouchOpenings.Any(r=>r.PouchId==id)))
                    return PouchResult(GuestPouchRoomStatus.NothingToReset,profile);
                if(prepared.OpenedPouchIds.Any(id=>!profile.PouchRoomActiveIds.Contains(id)))
                    return PouchResult(GuestPouchRoomStatus.Conflict,profile,reason:"The prepared positions were already removed by another reset.");
                if(ResetCount(profile,day)>=Math.Max(0,GuestPouchRoomPolicy.ResetsPerUtcDay))
                    return PouchResult(GuestPouchRoomStatus.DailyLimitReached,profile);
                return CommitPouchRoomReset(profile,prepared.OpenedPouchIds,adResult.RequestId,
                    adResult.ProviderId,adResult.RewardReceiptId,day,utc);
            }
        }

        /// <summary>Explicit temporary local action. Does not create or verify an ad reward.</summary>
        public GuestPouchRoomResult ResetPouchRoomWithoutAd(MatchConfig catalogue,
            GuestPouchRoomConfiguration configuration,string requestId,DateTime utc)
        {
            if(!GuestPouchRoomPolicy.ProvisionalResetWithoutAd)
                return PouchResult(GuestPouchRoomStatus.AdUnavailable,reason:"Direct resets are disabled by configuration.");
            if(!GuestPouchRules.Id(requestId))return PouchResult(GuestPouchRoomStatus.InvalidRequest);
            if(!PouchInputs(catalogue,configuration,utc,out _,out string day,out string error))
                return PouchResult(GuestPouchRoomStatus.NeedsConfiguration,reason:error);
            using(Lock())
            {
                var blocked=LoadPouchResetProfile(catalogue,day,utc,out var profile);
                if(blocked!=null)return blocked;
                var prior=profile.PouchRoomResets.FirstOrDefault(r=>r.RequestId==requestId);
                if(prior!=null)return prior.ProviderId==GuestPouchRoomPolicy.ProvisionalResetReceiptSource?
                    ResetResult(GuestPouchRoomStatus.AlreadyApplied,profile,receipt:prior):PouchResult(GuestPouchRoomStatus.Conflict,profile);
                // An outstanding ad attempt cannot be converted into a direct reset.
                if(profile.PouchRoomResetPreparations.Any(r=>r.RequestId==requestId))
                    return PouchResult(GuestPouchRoomStatus.Conflict,profile);
                var opened=profile.PouchRoomActiveIds.Where(id=>profile.PouchOpenings.Any(r=>r.PouchId==id)).ToArray();
                if(opened.Length==0)return PouchResult(GuestPouchRoomStatus.NothingToReset,profile);
                if(ResetCount(profile,day)>=Math.Max(0,GuestPouchRoomPolicy.ResetsPerUtcDay))
                    return PouchResult(GuestPouchRoomStatus.DailyLimitReached,profile);
                return CommitPouchRoomReset(profile,opened,requestId,GuestPouchRoomPolicy.ProvisionalResetReceiptSource,requestId,day,utc,recordLocalAuthorization:true);
            }
        }

        GuestPouchRoomResult CommitPouchRoomReset(LocalGuestProfile profile,string[] openedIds,
            string requestId,string source,string receiptId,string day,DateTime utc,bool recordLocalAuthorization=false)
        {
                var next=ClonePouchProfile(profile);
                // Preserve the existing schema's authorization-to-receipt link atomically.
                // This captures local positions; it is not an ad attempt or SDK reward.
                if(recordLocalAuthorization)next.PouchRoomResetPreparations.Add(new GuestPouchResetPreparation{
                    RequestId=requestId,PreparedUtc=utc.ToString("O",CultureInfo.InvariantCulture),OpenedPouchIds=openedIds.ToArray()});
                // Only the opened prizes captured at authorization can be removed.
                // Closed positions and openings made after authorization stay occupied.
                next.PouchRoomActiveIds.RemoveAll(openedIds.Contains);
                int promote=Math.Min(GuestPouchRoomPolicy.Capacity-next.PouchRoomActiveIds.Count,next.PouchRoomLegacyPendingIds.Count);
                next.PouchRoomActiveIds.AddRange(next.PouchRoomLegacyPendingIds.Take(promote));
                next.PouchRoomLegacyPendingIds.RemoveRange(0,promote);
                var receipt=new GuestPouchResetReceipt{
                    RequestId=requestId,ProviderId=source,RewardReceiptId=receiptId,
                    TimestampUtc=utc.ToString("O",CultureInfo.InvariantCulture),RemovedPouchIds=openedIds.ToArray()
                };
                next.PouchRoomResets.Add(receipt);
                next.PouchRoomLastMutationUtc=receipt.TimestampUtc;
                try{CommitPouchProfile(next);}
                catch(Exception failure)when(failure is IOException||failure is UnauthorizedAccessException)
                {return PouchResult(GuestPouchRoomStatus.PersistenceFailed,profile,reason:"The reset was not saved; retry the same request.");}
                return ResetResult(GuestPouchRoomStatus.ResetCompleted,next,receipt:receipt);
        }

        static int ResetCount(LocalGuestProfile profile,string day)=>profile.PouchRoomResets.Count(r=>
            GuestPouchRules.Timestamp(r.TimestampUtc,out var timestamp)&&GuestPouchRules.Day(timestamp)==day);
        static GuestPouchRoomResult ResetResult(GuestPouchRoomStatus status,LocalGuestProfile profile,
            GuestPouchResetPreparation prepared=null,GuestPouchResetReceipt receipt=null)
        {
            var result=PouchResult(status,profile);result.ResetPreparation=prepared;result.ResetReceipt=receipt;return result;
        }
    }
}
