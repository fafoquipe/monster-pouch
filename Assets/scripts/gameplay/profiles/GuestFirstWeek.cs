using System;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    // Device-local earned rewards. UTC is the existing device clock, not server time.
    public static class GuestFirstWeek
    {
        public const string Approval="first-week:v3", PreviousApproval="first-week:v2", LegacyApproval="first-week:v1", Prefix="first-week:v1:day:";
        public static bool Approved(string source)=>source==Approval||source==PreviousApproval||source==LegacyApproval;
        public static bool Reserved(string id)=>id!=null&&id.StartsWith("first-week:",StringComparison.Ordinal);
        public static string Id(int day)=>Prefix+day.ToString(CultureInfo.InvariantCulture);
        public static PlayerMachineAmount[] Amounts(int day) {
            if(day<1||day>7)throw new ArgumentOutOfRangeException(nameof(day));
            return GuestRewardSourceConfig.LoadDefault().Welcome[day-1].Amounts;
        }
        public static PlayerMachineAmount[] Amounts(int day,string approval)
        {
            if(!Approved(approval))throw new ArgumentException("Unknown first-week reward version.");
            // V3 uses the common economy receipt for all credits; this wallet entry is
            // the durable calendar/map marker. V1/V2 retain their original credits.
            if(approval==Approval) {
                if(day<1||day>7)throw new ArgumentOutOfRangeException(nameof(day));
                return Array.Empty<PlayerMachineAmount>();
            }
            bool legacy=approval==LegacyApproval;
            switch(day) {
                case 1:return Coins(PermanentCurrency.Earthcoins,legacy?100:500);
                case 2:return Coins(PermanentCurrency.Suncoins,legacy?100:500);
                case 3:return new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=legacy?100:1000},new PlayerMachineAmount{Currency=PermanentCurrency.Suncoins,Amount=legacy?100:1000}};
                case 4:return Coins(PermanentCurrency.Earthcoins,legacy?150:1500);
                case 5:return Coins(PermanentCurrency.Suncoins,legacy?150:1500);
                case 6:return Coins(PermanentCurrency.Saturncoins,5);
                case 7:return Array.Empty<PlayerMachineAmount>();
                default:throw new ArgumentOutOfRangeException(nameof(day));
            }
        }
        static PlayerMachineAmount[] Coins(PermanentCurrency currency,long amount)=>new[]{new PlayerMachineAmount{Currency=currency,Amount=amount}};
        public static string Day(DateTime utc) {
            if(utc.Kind!=DateTimeKind.Utc)throw new ArgumentException("UTC required.");
            return utc.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        }
        internal static DateTime Timestamp(GuestWalletEvent e) {
            if(!DateTime.TryParseExact(e.TimestampUtc,"O",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var utc)||utc.Kind!=DateTimeKind.Utc)
                throw new InvalidDataException("Invalid first-week UTC timestamp.");
            return utc;
        }
    }
    public sealed partial class LocalGuestProfile
    {
        public int FirstWeekClaimedDays=>WalletEvents.Count(e=>e.Kind==GuestWalletEventKind.FirstWeek);
        public bool OwnsFirstWeekPlayground=>WalletEvents.Any(e=>e.Kind==GuestWalletEventKind.FirstWeek&&e.Id==GuestFirstWeek.Id(7)&&e.MapId=="classic");
        public bool CanClaimFirstWeek(DateTime utc) {
            string today=GuestFirstWeek.Day(utc);
            var last=WalletEvents.LastOrDefault(e=>e.Kind==GuestWalletEventKind.FirstWeek);
            return FirstWeekClaimedDays<7&&(last==null||string.CompareOrdinal(GuestFirstWeek.Day(GuestFirstWeek.Timestamp(last)),today)<0);
        }
        void ValidateFirstWeek()
        {
            int count=0;string previous=null;
            foreach(var entry in WalletEvents) {
                bool reserved=GuestFirstWeek.Reserved(entry.Id)||GuestFirstWeek.Approved(entry.SourceId);
                if(entry.Kind!=GuestWalletEventKind.FirstWeek) {
                    if(reserved)throw new InvalidDataException("First-week receipt namespace is reserved.");
                    continue;
                }
                int day=++count;
                if(day>7||entry.Id!=GuestFirstWeek.Id(day)||!GuestFirstWeek.Approved(entry.SourceId)||
                    entry.Amounts==null||!SameAmounts(GuestFirstWeek.Amounts(day,entry.SourceId),entry.Amounts)||
                    (day==7?entry.MapId!="classic":!string.IsNullOrEmpty(entry.MapId))||HasMachinePayload(entry)||HasShopPayload(entry)||
                    !string.IsNullOrEmpty(entry.CharacterId)||!string.IsNullOrEmpty(entry.AbilityId)||entry.PermanentPolicyVersion!=0)
                    throw new InvalidDataException("Invalid first-week reward.");
                string date=GuestFirstWeek.Day(GuestFirstWeek.Timestamp(entry));
                if(previous!=null&&string.CompareOrdinal(previous,date)>=0)throw new InvalidDataException("First-week claims require distinct increasing UTC days.");
                previous=date;
                if(day<=6&&entry.SourceId==GuestFirstWeek.Approval) {
                    string source="welcome-v3-day-"+day;
                    var economic=EconomyRewardReceipts.SingleOrDefault(r=>r.SourceId==source);
                    if(economic==null)throw new InvalidDataException("Welcome reward is missing its economic receipt.");
                    RequireSourceReward(source,entry.TimestampUtc,economic.Amounts,day==3?"general":null,null);
                }
            }
        }
    }
}
