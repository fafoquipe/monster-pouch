using System;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    public enum GuestFirstWeekStatus { Claimed, AlreadyApplied, WaitForNextDay, Complete, Conflict, RecoveryRequired, MissingProfile, InvalidRequest, NeedsConfiguration }
    public sealed class GuestFirstWeekResult
    {
        public GuestFirstWeekStatus Status;
        public LocalGuestProfile Profile;
        public GuestWalletEvent Receipt;
        public string EconomyRewardId;
    }
    public sealed partial class LocalGuestProfileStore
    {
        // Expected identity and displayed day make retries safe across midnight and account changes.
        // Claim + all credits + D7 map receipt are one existing durable profile Save.
        public GuestFirstWeekResult ClaimFirstWeek(string expectedProfileId,int day,DateTime utc)
        {
            // The asset itself has no resolved runtime roster. Callers without a live
            // match still need the same catalogue used by the current reward system.
            var asset=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
            var catalogue=asset==null?null:asset.CreateRuntimeConfig();
            try { return ClaimFirstWeek(catalogue,expectedProfileId,day,utc); }
            finally { if(catalogue!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(catalogue);else UnityEngine.Object.DestroyImmediate(catalogue);} }
        }
        public GuestFirstWeekResult ClaimFirstWeek(MatchConfig catalogue,string expectedProfileId,int day,DateTime utc)
        {
            if(utc.Kind!=DateTimeKind.Utc||day<1||day>7||!Guid.TryParseExact(expectedProfileId,"N",out _))
                return FirstWeekResult(GuestFirstWeekStatus.InvalidRequest);
            using(Lock()) {
                var profile=LoadExisting();
                if(NeedsRecovery)return FirstWeekResult(GuestFirstWeekStatus.RecoveryRequired,profile);
                if(profile==null)return FirstWeekResult(GuestFirstWeekStatus.MissingProfile);
                if(profile.ProfileId!=expectedProfileId)return FirstWeekResult(GuestFirstWeekStatus.Conflict,profile);
                var prior=profile.WalletEvents.FirstOrDefault(e=>e.Id==GuestFirstWeek.Id(day));
                if(prior!=null)return FirstWeekResult(GuestFirstWeekStatus.AlreadyApplied,profile,prior);
                if(profile.FirstWeekClaimedDays==7)return FirstWeekResult(GuestFirstWeekStatus.Complete,profile);
                if(day!=profile.FirstWeekClaimedDays+1)return FirstWeekResult(GuestFirstWeekStatus.Conflict,profile);
                if(!profile.CanClaimFirstWeek(utc))return FirstWeekResult(GuestFirstWeekStatus.WaitForNextDay,profile);
                var next=CloneVending(profile);
                bool legacy=profile.CollectionMode==GuestCollectionMode.Legacy;
                if(day<=6&&!legacy) {
                    try {
                        var reward=GuestRewardSourceConfig.LoadDefault().Welcome[day-1];
                        GuestEconomyRewards.Apply(next,catalogue,GuestEconomyConfig.LoadDefault(),"welcome-v3-day-"+day,
                            reward.Amounts,reward.Pouches(),utc,PouchRoll);
                    }
                    catch(ArgumentException) { return FirstWeekResult(GuestFirstWeekStatus.NeedsConfiguration,profile); }
                    catch(InvalidOperationException) { return FirstWeekResult(GuestFirstWeekStatus.NeedsConfiguration,profile); }
                }
                var receipt=new GuestWalletEvent{Id=GuestFirstWeek.Id(day),SourceId=legacy?GuestFirstWeek.PreviousApproval:GuestFirstWeek.Approval,
                    Kind=GuestWalletEventKind.FirstWeek,TimestampUtc=utc.ToString("O",CultureInfo.InvariantCulture),
                    Amounts=GuestFirstWeek.Amounts(day,legacy?GuestFirstWeek.PreviousApproval:GuestFirstWeek.Approval),MapId=day==7?"classic":null};
                next.WalletEvents.Add(receipt);next.Revision=checked(next.Revision+1);
                Save(next);return FirstWeekResult(GuestFirstWeekStatus.Claimed,next,receipt);
            }
        }
        static GuestFirstWeekResult FirstWeekResult(GuestFirstWeekStatus status,LocalGuestProfile profile=null,GuestWalletEvent receipt=null)=>
            new GuestFirstWeekResult{Status=status,Profile=profile,Receipt=receipt,
                EconomyRewardId=receipt?.SourceId==GuestFirstWeek.Approval&&receipt.Id!=GuestFirstWeek.Id(7)?
                    "welcome-v3-day-"+receipt.Id.Substring(GuestFirstWeek.Prefix.Length):null};
    }
}
