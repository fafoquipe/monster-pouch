using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

[assembly: InternalsVisibleTo("MonsterPouch.Local")]
namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestLegacyDailySaturn
    {
        public string Day,TableId;
        public long Amount;
    }
    [Serializable] public sealed class GuestLegacySaturnMigration
    {
        public bool Initialized;
        public string PolicyId,ProfileId,TimestampUtc;
        public GuestLegacyDailySaturn[] Snapshot;
    }
    public sealed partial class LocalGuestProfile
    {
        public GuestLegacySaturnMigration LegacySaturnMigration;
        internal const string LegacySaturnTransition="saturn-purchased-only-v1";
        internal static bool ValidLegacyDailySaturn(GuestLegacyDailySaturn item)=>item!=null&&item.TableId=="small-daily-gift-v2"&&
            item.Amount==5&&DateTime.TryParseExact(item.Day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _);
        internal static bool ExactLegacyDailyWallet(GuestWalletEvent wallet,GuestLegacyDailySaturn item)=>wallet!=null&&
            wallet.Kind==GuestWalletEventKind.FreeCredit&&wallet.Id=="daily-gift:"+item.Day&&wallet.SourceId=="daily-gift:"+item.TableId&&
            wallet.Amounts!=null&&wallet.Amounts.Length==1&&wallet.Amounts[0].Currency==PermanentCurrency.Saturncoins&&wallet.Amounts[0].Amount==item.Amount;
        void ValidateLegacySaturnMigration()
        {
            var m=LegacySaturnMigration;
            if(m==null||!m.Initialized)
            {
                if(m!=null&&(!string.IsNullOrEmpty(m.PolicyId)||!string.IsNullOrEmpty(m.ProfileId)||
                    !string.IsNullOrEmpty(m.TimestampUtc)||m.Snapshot!=null&&m.Snapshot.Length>0))
                    throw new InvalidDataException("Incomplete Saturn transition.");
                return;
            }
            if(m.PolicyId!=LegacySaturnTransition||m.ProfileId!=ProfileId||m.Snapshot==null||
                !DateTime.TryParse(m.TimestampUtc,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out _)||
                m.Snapshot.Any(r=>!ValidLegacyDailySaturn(r))||m.Snapshot.Select(r=>r.Day).Distinct(StringComparer.Ordinal).Count()!=m.Snapshot.Length||
                !m.Snapshot.Select(r=>r.Day).SequenceEqual(m.Snapshot.Select(r=>r.Day).OrderBy(d=>d,StringComparer.Ordinal)))
                throw new InvalidDataException("Invalid historical daily Saturn snapshot.");
            foreach(var row in m.Snapshot)
                if(!ExactLegacyDailyWallet(WalletEvents.SingleOrDefault(w=>w.Id=="daily-gift:"+row.Day),row))
                    throw new InvalidDataException("Saturn snapshot and imported receipts must commit atomically.");
        }
    }
    public sealed partial class LocalGuestProfileStore
    {
        // The Local adapter supplies receipts read/validated by LocalDailyGiftStore before any V3 claim.
        // This preserves device-local historical rights. It is not evidence for real-money purchases.
        internal GuestVendingResult ImportLegacyDailySaturn(string profileId,GuestLegacyDailySaturn[] captured)
        {
            if(captured==null||captured.Any(r=>!LocalGuestProfile.ValidLegacyDailySaturn(r))||
                captured.Select(r=>r.Day).Distinct(StringComparer.Ordinal).Count()!=captured.Length)
                return VendingResult(GuestVendingStatus.InvalidRequest,reason:"Historical Saturn receipt needs review.");
            using(Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery)return VendingResult(GuestVendingStatus.RecoveryRequired);
                if(profile==null)return VendingResult(GuestVendingStatus.MissingProfile);
                if(profile.ProfileId!=profileId)return VendingResult(GuestVendingStatus.Conflict);
                var existing=profile.LegacySaturnMigration;
                if(existing!=null&&existing.Initialized)
                {
                    foreach(var row in captured)
                        if(!existing.Snapshot.Any(s=>s.Day==row.Day&&s.TableId==row.TableId&&s.Amount==row.Amount))
                            return VendingResult(GuestVendingStatus.InvalidRequest,profile,reason:"Saturn receipt was not present at transition; preserved for review.");
                    return VendingResult(GuestVendingStatus.AlreadyApplied,profile);
                }
                var next=CloneVending(profile);string timestamp=DateTime.UtcNow.ToString("O");
                var snapshot=JsonUtility.FromJson<GuestLegacySaturnMigration>(JsonUtility.ToJson(new GuestLegacySaturnMigration{
                    Initialized=true,PolicyId=LocalGuestProfile.LegacySaturnTransition,ProfileId=profileId,TimestampUtc=timestamp,
                    Snapshot=captured.OrderBy(r=>r.Day,StringComparer.Ordinal).ToArray()}));
                foreach(var row in snapshot.Snapshot)
                {
                    var old=next.WalletEvents.FirstOrDefault(w=>w.Id=="daily-gift:"+row.Day);
                    if(old!=null)
                    {
                        if(!LocalGuestProfile.ExactLegacyDailyWallet(old,row))return VendingResult(GuestVendingStatus.Conflict,profile);
                        continue;
                    }
                    next.WalletEvents.Add(new GuestWalletEvent{Id="daily-gift:"+row.Day,SourceId="daily-gift:"+row.TableId,
                        Kind=GuestWalletEventKind.FreeCredit,TimestampUtc=timestamp,
                        Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=row.Amount}}});
                }
                next.LegacySaturnMigration=snapshot;next.Revision=checked(next.Revision+1);
                Save(next);return VendingResult(GuestVendingStatus.Committed,next);
            }
        }
    }
}
