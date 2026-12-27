using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestSourceReward
    {
        public long Earth, Sun, Saturn;
        public string ProductId;
        public PlayerMachineAmount[] Amounts => new[] {
            new PlayerMachineAmount {Currency=PermanentCurrency.Earthcoins,Amount=Earth},
            new PlayerMachineAmount {Currency=PermanentCurrency.Suncoins,Amount=Sun},
            new PlayerMachineAmount {Currency=PermanentCurrency.Saturncoins,Amount=Saturn}
        }.Where(a=>a.Amount>0).ToArray();
        public GuestEconomyPouchSpec[] Pouches(string world=null) => string.IsNullOrEmpty(ProductId)?Array.Empty<GuestEconomyPouchSpec>():
            new[]{new GuestEconomyPouchSpec {ProductId=ProductId,WorldId=world,Count=1}};
    }
    // Tables are data, with an explicit source schema independent of historical wallet versions.
    [Serializable] public sealed class GuestRewardSourceConfig
    {
        public int Version;
        public GuestSourceReward[] Welcome,Recurring;
        public long[] RoadAmounts;
        public int RecurringBonusEvery, RecurringBonusSaturn;
        public static GuestRewardSourceConfig LoadDefault()
        {
            var asset=Resources.Load<TextAsset>("MonsterPouch/Economy/RewardSources");
            if(asset==null)throw new ArgumentException("Missing reward source configuration.");
            var config=JsonUtility.FromJson<GuestRewardSourceConfig>(asset.text);
            if(config==null)throw new ArgumentException("Empty reward source configuration.");
            config.Validate();return config;
        }
        public void Validate()
        {
            if(Version!=1||Welcome==null||Welcome.Length!=7||Recurring==null||Recurring.Length!=7||
                RoadAmounts==null||RoadAmounts.Length!=6||RoadAmounts.Any(a=>a<1||a>1000000000)||
                RecurringBonusEvery!=28||RecurringBonusSaturn!=2)
                throw new ArgumentException("Invalid reward source table.");
            foreach(var reward in Welcome.Concat(Recurring))
                if(reward==null||reward.Earth<0||reward.Sun<0||reward.Saturn<0||reward.Earth>1000000000||reward.Sun>1000000000||
                    reward.Saturn>1000000000||reward.ProductId!=null&&reward.ProductId!=""&&reward.ProductId!="general"&&reward.ProductId!="faction")
                    throw new ArgumentException("Invalid reward source components.");
            if(Welcome.Where((r,i)=>i!=2).Any(r=>!string.IsNullOrEmpty(r.ProductId))||Welcome[2].ProductId!="general"||
                Welcome[6].Amounts.Length!=0||Welcome.Take(6).Any(r=>r.Amounts.Length==0)||
                Recurring[6].ProductId!="faction"||Recurring[2].ProductId!="general"||
                Recurring.Where((r,i)=>i!=2&&i!=6).Any(r=>!string.IsNullOrEmpty(r.ProductId))||Recurring.Take(6).Any(r=>r.Amounts.Length==0))
                throw new ArgumentException("Invalid welcome/map or recurring case source.");
        }
        public GuestSourceReward Daily(int ordinal)
        {
            if(ordinal<1)throw new ArgumentOutOfRangeException(nameof(ordinal));
            var original=Recurring[(ordinal-1)%7];
            return new GuestSourceReward {Earth=original.Earth,Sun=original.Sun,ProductId=original.ProductId,
                Saturn=checked(original.Saturn+(ordinal%RecurringBonusEvery==0?RecurringBonusSaturn:0))};
        }
    }
    [Serializable] public sealed class GuestDailyGiftPlan
    {
        public int Ordinal;
        public string ProductId,WorldId,PreparedUtc;
    }
    public sealed partial class LocalGuestProfile
    {
        // Use a collection: Unity can materialize null inline objects on reload.
        public List<GuestDailyGiftPlan> DailyGiftPlans=new List<GuestDailyGiftPlan>();
        public GuestDailyGiftPlan DailyGiftPlan {
            get=>DailyGiftPlans?.FirstOrDefault();
            set=>DailyGiftPlans=value==null?new List<GuestDailyGiftPlan>():new List<GuestDailyGiftPlan>{value};
        }
        internal void UpgradeRewardSourceSchema(int originalVersion)
        {
            if(originalVersion>=16)return;
            if(DailyGiftPlans!=null&&DailyGiftPlans.Count!=0)
                throw new InvalidDataException("An older profile cannot contain planned recurring gifts.");
            DailyGiftPlans=new List<GuestDailyGiftPlan>();
        }
        internal void RequireSourceReward(string source,string timestamp,PlayerMachineAmount[] amounts,string product,string world)
        {
            var receipt=EconomyRewardReceipts.SingleOrDefault(r=>r.SourceId==source);
            if(receipt==null||receipt.TimestampUtc!=timestamp||!SameAmounts(amounts,receipt.Amounts)||
                receipt.PouchIds.Length!=(string.IsNullOrEmpty(product)?0:1))
                throw new InvalidDataException("Reward source and economic receipt must commit together.");
            if(!string.IsNullOrEmpty(product)) {
                var pouch=EconomyPouches.SingleOrDefault(p=>p.Instance.Id==receipt.PouchIds[0]);
                if(pouch==null||pouch.Table.Id!=product||(string.IsNullOrEmpty(world)?!string.IsNullOrEmpty(pouch.Instance.WorldId):pouch.Instance.WorldId!=world))
                    throw new InvalidDataException("Reward source has the wrong closed pouch.");
            }
        }
        // New source receipts refer to the independent domain ledger by a stable source id.
        internal void ValidateDailyGiftPlan()
        {
            if(DailyGiftPlans==null||DailyGiftPlans.Count>1||DailyGiftPlans.Any(p=>p==null))
                throw new InvalidDataException("Invalid daily gift plan collection.");
            foreach(var reward in EconomyRewardReceipts) {
                bool bound=reward.SourceId.StartsWith("welcome-v3-day-",StringComparison.Ordinal)?
                    Enumerable.Range(1,6).Any(d=>reward.SourceId=="welcome-v3-day-"+d&&WalletEvents.Any(e=>e.Kind==GuestWalletEventKind.FirstWeek&&e.Id==GuestFirstWeek.Id(d)&&e.SourceId==GuestFirstWeek.Approval)):
                    reward.SourceId.StartsWith("daily-reward-v2-",StringComparison.Ordinal)?
                        DailyGiftReceipts.Any(g=>g.RewardVersion==2&&g.EconomyRewardId==reward.SourceId):
                    reward.SourceId.StartsWith("road-reward-v2-",StringComparison.Ordinal)?
                        ProgressionClaims.Any(c=>c.RewardVersion==2&&c.EconomyRewardId==reward.SourceId):
                    reward.SourceId.StartsWith("challenge-reward-v2:",StringComparison.Ordinal)?
                        Challenges.Any(c=>c.Progress.ClaimedWins.Any(w=>GuestChallengePolicy.EconomyRewardId(c.Progress.ChallengeId,w)==reward.SourceId)):true;
                if(!bound)throw new InvalidDataException("Orphan source reward.");
            }
            if(DailyGiftPlan==null)return;
            var plan=DailyGiftPlan;
            if(plan.Ordinal!=DailyGiftClaimedCount+1||plan.Ordinal%7!=0||
                FirstWeekClaimedDays!=7||!GuestPouchRules.Timestamp(plan.PreparedUtc,out var prepared)||prepared<LastDailyGiftUtc()||
                plan.ProductId!="general"&&plan.ProductId!="faction"||
                (plan.ProductId=="faction"?!GuestProgressionCatalogue.ReachedWorldIds(this).Contains(plan.WorldId):!string.IsNullOrEmpty(plan.WorldId)))
                throw new InvalidDataException("Invalid durable daily gift plan.");
        }
    }
}
