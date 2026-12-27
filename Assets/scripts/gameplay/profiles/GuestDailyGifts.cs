using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    public enum GuestDailyGiftStatus
    {
        Claimed, AlreadyApplied, WaitForNextDay, FirstWeekRequired, Conflict,
        RecoveryRequired, MissingProfile, InvalidRequest, NeedsConfiguration, StarterRequired,
        LegacyUnavailable, ClockRollback
    }
    // The acquisition and its economic opening commit together, before presentation.
    // Replaying an animation is read-only and cannot select another prize.
    [Serializable] public sealed class GuestDailyGiftReceipt
    {
        public int Ordinal;
        public int RewardVersion;
        public string TimestampUtc,EconomyRewardId,ProductId,WorldId;
        public PlayerMachineAmount[] Amounts;
        public string[] ReachedWorldIds;
        public GuestPouchInstance Pouch;
        public GuestPouchOpenReceipt OpenReceipt;
    }
    public sealed class GuestDailyGiftResult
    {
        public GuestDailyGiftStatus Status;
        public LocalGuestProfile Profile;
        public GuestPouchInstance Pouch;
        public GuestPouchOpenReceipt OpenReceipt;
        public GuestDailyGiftReceipt Receipt;
        public string EconomyRewardId;
    }
    public static class GuestDailyGifts
    {
        public const string Approval="daily-faction-gift:v1", Prefix="daily-faction-gift:v1:";
        public static bool Reserved(string id)=>id!=null&&id.StartsWith("daily-faction-gift:",StringComparison.Ordinal);
        public static string Id(int ordinal)=>Prefix+ordinal.ToString(CultureInfo.InvariantCulture);
        internal static string GrantId(int ordinal)=>Id(ordinal)+":open";
        public static string RewardId(int ordinal)=>"daily-reward-v2-"+ordinal.ToString(CultureInfo.InvariantCulture);
        public static GuestSourceReward Reward(int ordinal)=>GuestRewardSourceConfig.LoadDefault().Daily(ordinal);
    }
    public sealed partial class LocalGuestProfile
    {
        public List<GuestDailyGiftReceipt> DailyGiftReceipts=new List<GuestDailyGiftReceipt>();
        public int DailyGiftClaimedCount=>DailyGiftReceipts.Count;
        public GuestDailyGiftReceipt LastDailyGift=>DailyGiftReceipts.LastOrDefault();
        public bool CanClaimDailyGift(DateTime utc)
        {
            string today=GuestFirstWeek.Day(utc);
            if(FirstWeekClaimedDays!=7)return false;
            return string.CompareOrdinal(GuestFirstWeek.Day(LastDailyGiftUtc()),today)<0;
        }
        internal DateTime LastDailyGiftUtc()=>LastDailyGift==null?
            GuestFirstWeek.Timestamp(WalletEvents.Last(e=>e.Kind==GuestWalletEventKind.FirstWeek)):
            DailyGiftTimestamp(LastDailyGift.RewardVersion==2?LastDailyGift.TimestampUtc:LastDailyGift.OpenReceipt.TimestampUtc);
        internal static DateTime DailyGiftTimestamp(string text)
        {
            if(!DateTime.TryParseExact(text,"O",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var utc)||utc.Kind!=DateTimeKind.Utc)
                throw new InvalidDataException("Invalid daily-gift UTC timestamp.");
            return utc;
        }
        void UpgradeDailyGiftSchema()
        {
            if(Version>=1&&Version<=14)
            {
                if(DailyGiftReceipts!=null&&DailyGiftReceipts.Count!=0)
                    throw new InvalidDataException("An older profile cannot contain daily faction gifts.");
                DailyGiftReceipts=new List<GuestDailyGiftReceipt>();
            }
        }
        void ValidateDailyGifts()
        {
            ValidateDailyGiftPlan();
            if(DailyGiftReceipts==null)throw new InvalidDataException("Missing daily-gift receipts.");
            if(DailyGiftReceipts.Count>0&&FirstWeekClaimedDays!=7)
                throw new InvalidDataException("Daily gifts require the completed first week.");
            var grants=new HashSet<string>(StringComparer.Ordinal);
            string previous=FirstWeekClaimedDays==7?GuestFirstWeek.Day(GuestFirstWeek.Timestamp(WalletEvents.Last(e=>e.Kind==GuestWalletEventKind.FirstWeek))):null;
            int ordinal=0;
            foreach(var gift in DailyGiftReceipts)
            {
                ++ordinal;
                if(gift?.RewardVersion==2) {
                    if(gift.Ordinal!=ordinal||gift.EconomyRewardId!=GuestDailyGifts.RewardId(ordinal)||gift.Amounts==null||
                        !string.IsNullOrEmpty(gift.Pouch?.Id)||!string.IsNullOrEmpty(gift.OpenReceipt?.PouchId)||gift.ReachedWorldIds==null||gift.ReachedWorldIds.Length==0||
                        !string.IsNullOrEmpty(gift.ProductId)&&gift.ProductId!="general"&&gift.ProductId!="faction"||
                        (gift.ProductId=="faction"?!gift.ReachedWorldIds.Contains(gift.WorldId):!string.IsNullOrEmpty(gift.WorldId)))
                        throw new InvalidDataException("Invalid recurring daily gift receipt.");
                    string claimDay=GuestFirstWeek.Day(DailyGiftTimestamp(gift.TimestampUtc));
                    if(string.CompareOrdinal(previous,claimDay)>=0)throw new InvalidDataException("Daily gifts require increasing UTC days.");
                    RequireSourceReward(gift.EconomyRewardId,gift.TimestampUtc,gift.Amounts,gift.ProductId,gift.WorldId);
                    previous=claimDay;continue;
                }
                if(gift?.RewardVersion!=0)throw new InvalidDataException("Unsupported daily gift reward version.");
                var pouch=gift?.Pouch;var opening=gift?.OpenReceipt;
                string id=GuestDailyGifts.Id(ordinal),grantId=GuestDailyGifts.GrantId(ordinal);
                if(gift==null||gift.Ordinal!=ordinal||pouch==null||opening==null||gift.ReachedWorldIds==null||
                    gift.ReachedWorldIds.Length==0||gift.ReachedWorldIds.Distinct(StringComparer.Ordinal).Count()!=gift.ReachedWorldIds.Length||
                    gift.ReachedWorldIds.Except(GuestProgressionCatalogue.ReachedWorldIds(this)).Any()||!gift.ReachedWorldIds.Contains(pouch.WorldId)||
                    pouch.Id!=id||pouch.MatchId!=id||pouch.SlotIndex!=0||pouch.Kind!=GuestPouchKind.Faction||
                    !string.IsNullOrEmpty(pouch.CharacterId)||pouch.BasicWorldIds==null||pouch.BasicWorldIds.Length!=0||
                    pouch.Configuration==null||pouch.Configuration.Version!=3||
                    pouch.CharacterRoll<0||pouch.CharacterRoll>=10000||pouch.ResourceRoll<0||pouch.ResourceRoll>=10000||
                    pouch.GroupRoll<0||pouch.GroupRoll>=10000||pouch.EronyaWeight<=0||pouch.LegacyWeight<=0||
                    (long)pouch.EronyaWeight+pouch.LegacyWeight>int.MaxValue)
                    throw new InvalidDataException("Invalid daily-gift acquisition.");
                try{pouch.Configuration.Validate();}catch(ArgumentException ex){throw new InvalidDataException("Invalid daily-gift reward table.",ex);}
                var world=GuestProgressionCatalogue.LegacyWorld(pouch.WorldId);
                var utc=DailyGiftTimestamp(opening.TimestampUtc);string day=GuestFirstWeek.Day(utc);
                if(world==null||pouch.CharacterOrder==null||!pouch.CharacterOrder.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(world.CharacterIds)||
                    pouch.Day!=day||string.CompareOrdinal(previous,day)>=0||opening.PouchId!=id||opening.RequestId!=id||
                    opening.RewardRulesVersion!=2||opening.CharacterOwnedBefore||opening.EligibleCharacterIds==null||opening.Amounts==null)
                    throw new InvalidDataException("Invalid daily-gift sequence, pool or opening.");
                var eligible=opening.EligibleCharacterIds;
                if(CollectionMode==GuestCollectionMode.Legacy?eligible.Length!=0:
                    !pouch.CharacterOrder.Where(eligible.Contains).SequenceEqual(eligible)||pouch.CharacterOrder.Except(eligible).Any(character=>!OwnsCharacter(character)))
                    throw new InvalidDataException("Invalid daily-gift eligible inventory.");
                bool characterPrize=GuestProgressionCatalogue.CharacterPrize(pouch.CharacterRoll,eligible.Length,pouch.Configuration);
                if(characterPrize)
                {
                    string expected=GuestProgressionCatalogue.SelectCharacter(eligible,pouch.GroupRoll,pouch.EronyaWeight,pouch.LegacyWeight);
                    var grant=CharacterUnlocks.SingleOrDefault(c=>c.ReceiptId==grantId);
                    if(opening.RewardKind!=GuestPouchRewardKind.Character||opening.CharacterId!=expected||opening.Amounts.Length!=0||
                        grant==null||grant.CharacterId!=expected||grant.Source!=GuestUnlockSource.NormalPouch||grant.TimestampUtc!=opening.TimestampUtc||
                        WalletEvents.Any(e=>e.Id==grantId))throw new InvalidDataException("Daily-gift character was not committed with its opening.");
                }
                else
                {
                    var reward=pouch.Configuration.At(pouch.ResourceRoll);var grant=WalletEvents.SingleOrDefault(e=>e.Id==grantId);
                    if(opening.RewardKind!=GuestPouchRewardKind.Resources||!string.IsNullOrEmpty(opening.CharacterId)||opening.Amounts.Length!=1||opening.Amounts[0]==null||
                        opening.Amounts[0].Currency!=reward.Currency||opening.Amounts[0].Amount!=reward.Amount||grant==null||
                        grant.Kind!=GuestWalletEventKind.FreeCredit||grant.SourceId!=GuestDailyGifts.Approval||grant.TimestampUtc!=opening.TimestampUtc||
                        !SameAmounts(opening.Amounts,grant.Amounts)||CharacterUnlocks.Any(c=>c.ReceiptId==grantId))
                        throw new InvalidDataException("Daily-gift resources were not committed with their opening.");
                }
                grants.Add(grantId);previous=day;
            }
            if(WalletEvents.Any(e=>(GuestDailyGifts.Reserved(e.Id)||e.SourceId==GuestDailyGifts.Approval)&&!grants.Contains(e.Id))||
                CharacterUnlocks.Any(c=>GuestDailyGifts.Reserved(c.ReceiptId)&&!grants.Contains(c.ReceiptId))||
                AbilityUnlocks.Any(c=>GuestDailyGifts.Reserved(c.ReceiptId)))
                throw new InvalidDataException("Orphan daily-gift economic receipt.");
        }
    }
}
