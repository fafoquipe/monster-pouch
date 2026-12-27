using System;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using Newtonsoft.Json.Linq;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        public GuestDailyGiftResult ClaimDailyGift(MatchConfig catalogue,GuestPouchRoomConfiguration resources,
            string expectedProfileId,int ordinal,DateTime utc)=>ClaimDailyGiftCore(catalogue,resources,expectedProfileId,ordinal,utc,PouchRoll);

        // Presentation retry: no clock, tables, randomness or additional economic write.
        public GuestDailyGiftResult OpenDailyGift(string expectedProfileId,string pouchId)
        {
            if(!Guid.TryParseExact(expectedProfileId,"N",out _)||!GuestPouchRules.Id(pouchId))return DailyGiftResult(GuestDailyGiftStatus.InvalidRequest);
            using(Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery)return DailyGiftResult(GuestDailyGiftStatus.RecoveryRequired,profile);
                if(profile==null)return DailyGiftResult(GuestDailyGiftStatus.MissingProfile);
                if(profile.ProfileId!=expectedProfileId)return DailyGiftResult(GuestDailyGiftStatus.Conflict,profile);
                var prior=profile.DailyGiftReceipts.FirstOrDefault(g=>g.Pouch!=null&&g.Pouch.Id==pouchId);
                return DailyGiftResult(prior==null?GuestDailyGiftStatus.InvalidRequest:GuestDailyGiftStatus.AlreadyApplied,profile,prior);
            }
        }
        static GuestDailyGiftResult DailyGiftResult(GuestDailyGiftStatus status,LocalGuestProfile profile=null,GuestDailyGiftReceipt gift=null)=>
            new GuestDailyGiftResult{Status=status,Profile=profile,Pouch=gift?.Pouch,OpenReceipt=gift?.OpenReceipt,Receipt=gift,EconomyRewardId=gift?.EconomyRewardId};

        static void ValidateDailyGiftPayload(JObject root,int version)
        {
            if(root["DailyGiftPlans"]!=null) {
                RequireArray(root,"DailyGiftPlans");
                if(version<16&&((JArray)root["DailyGiftPlans"]).Count!=0)
                    throw new InvalidDataException("An older profile cannot contain a planned recurring reward.");
            }
            if(version>=15)RequireArray(root,"DailyGiftReceipts");
            else if(root["DailyGiftReceipts"]!=null&&root["DailyGiftReceipts"].Type!=JTokenType.Null&&
                (!(root["DailyGiftReceipts"] is JArray gifts)||gifts.Count!=0))
                throw new InvalidDataException("An older profile cannot contain daily faction gifts.");
        }
    }
}
