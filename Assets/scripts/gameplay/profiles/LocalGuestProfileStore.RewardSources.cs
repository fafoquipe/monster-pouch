using System;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Challenges;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        public GuestChallengeResult ClaimChallenge(string expectedProfileId,string challengeId,int wins,DateTime utc) =>
            ClaimChallenge(Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"),expectedProfileId,challengeId,wins,utc);
        public GuestChallengeResult ClaimChallenge(MatchConfig catalogue,string expectedProfileId,string challengeId,int wins,DateTime utc)
        {
            if(!GuestChallengePolicy.Id(challengeId,120))return ChallengeResult(GuestChallengeStatus.InvalidRequest);
            using(Lock()) {
                var gate=ChallengeGate(expectedProfileId,challengeId,utc,out var profile,out var window,out var cycle);
                if(gate!=GuestChallengeStatus.Ready)return ChallengeResult(gate,profile,window,cycle);
                var transition=ChallengeEngine.Claim(cycle?.Progress,expectedProfileId,window,utc,wins);
                if(transition.Status!=ChallengeActionStatus.Applied) {
                    var replay=ChallengeResult(ChallengeStatus(transition.Status),profile,window,cycle);
                    if(transition.Status==ChallengeActionStatus.AlreadyApplied) {
                        replay.EconomyRewardId=profile.EconomyRewardReceipts.FirstOrDefault(r=>r.SourceId==GuestChallengePolicy.EconomyRewardId(challengeId,wins))?.SourceId;
                        replay.Reward=replay.EconomyRewardId==null?ScheduledChallenge.LegacyReward(wins):ScheduledChallenge.Reward(wins);
                    }
                    return replay;
                }
                var next=CloneVending(profile);string source=GuestChallengePolicy.EconomyRewardId(challengeId,wins);
                var reward=ScheduledChallenge.Reward(wins);
                // Pre-inventory legacy accounts have no authoritative character ownership.
                // Preserve their deterministic earned bundle without inventing ownership or RNG.
                if(profile.CollectionMode==GuestCollectionMode.Legacy) {
                    reward=ScheduledChallenge.LegacyReward(wins);
                    FindChallengeCycle(next,challengeId).Progress=transition.Progress;
                    next.WalletEvents.Add(new GuestWalletEvent {Id=GuestChallengePolicy.ClaimReceiptId(challengeId,wins),
                        SourceId=GuestChallengePolicy.ApprovalId,TimestampUtc=utc.ToString("O",CultureInfo.InvariantCulture),
                        Kind=GuestWalletEventKind.FreeCredit,Amounts=GuestChallengePolicy.Amounts(reward)});
                    var legacy=CommitChallenge(profile,next,window,GuestChallengeStatus.Applied);
                    if(legacy.Status==GuestChallengeStatus.Applied)legacy.Reward=reward;
                    return legacy;
                }
                try {
                    GuestEconomyRewards.Apply(next,catalogue,GuestEconomyConfig.LoadDefault(),source,GuestChallengePolicy.Amounts(reward),
                        reward.GeneralPouches==1?new[]{new GuestEconomyPouchSpec{ProductId="general",Count=1}}:Array.Empty<GuestEconomyPouchSpec>(),utc,PouchRoll);
                } catch(ArgumentException error) { return ChallengeResult(GuestChallengeStatus.InvalidRequest,profile,window,cycle,reason:error.Message); }
                  catch(InvalidOperationException error) { return ChallengeResult(GuestChallengeStatus.Ineligible,profile,window,cycle,reason:error.Message); }
                FindChallengeCycle(next,challengeId).Progress=transition.Progress;
                var result=CommitChallenge(profile,next,window,GuestChallengeStatus.Applied);
                if(result.Status==GuestChallengeStatus.Applied){result.Reward=reward;result.EconomyRewardId=source;}
                return result;
            }
        }
        internal GuestProgressionResult ClaimProgressionMilestoneCore(MatchConfig catalogue,GuestPouchRoomConfiguration resources,
            string milestoneId,DateTime utc,Func<int,int> roll)
        {
            if(utc.Kind!=DateTimeKind.Utc||roll==null)return RoadResult(GuestProgressionStatus.InvalidRequest);
            using(Lock()) {
                var profile=LoadExisting();
                if(NeedsRecovery)return RoadResult(GuestProgressionStatus.RecoveryRequired,profile);
                if(profile==null)return RoadResult(GuestProgressionStatus.MissingProfile);
                var prior=profile.ProgressionClaims.FirstOrDefault(c=>c.MilestoneId==milestoneId);
                if(prior!=null)return RoadResult(GuestProgressionStatus.AlreadyApplied,profile,claim:prior);
                var status=RoadStatus(profile,catalogue);
                if(status!=GuestProgressionStatus.Ready)return RoadResult(status,profile);
                GuestProgressionMilestone milestone;
                try { milestone=GuestProgressionCatalogue.Milestone(milestoneId); }
                catch(ArgumentException error) { return RoadResult(GuestProgressionStatus.NeedsConfiguration,profile,reason:error.Message); }
                if(milestone==null)return RoadResult(GuestProgressionStatus.InvalidRequest,profile);
                if(profile.Trophies<milestone.RequiredTrophies)return RoadResult(GuestProgressionStatus.Locked,profile);
                var next=CloneVending(profile);
                string product=milestone.Reward.Kind==GuestRoadRewardKind.Currency?null:
                    milestone.Reward.Kind==GuestRoadRewardKind.BasicPouch?"general":milestone.Reward.Kind==GuestRoadRewardKind.RoyalPouch?"royal":"faction";
                var claim=new GuestProgressionClaim {MilestoneId=milestoneId,RewardVersion=2,EconomyRewardId="road-reward-v2-"+milestoneId,
                    TimestampUtc=utc.ToString("O",CultureInfo.InvariantCulture),RewardAmounts=product==null?
                        new[]{new PlayerMachineAmount{Currency=milestone.Reward.Currency,
                            Amount=milestone.Reward.Amount}}:Array.Empty<PlayerMachineAmount>()};
                try {
                    var spec=product==null?Array.Empty<GuestEconomyPouchSpec>():new[]{new GuestEconomyPouchSpec {
                        ProductId=product,WorldId=product=="faction"?milestone.WorldId:null,Count=1}};
                    var reward=GuestEconomyRewards.Apply(next,catalogue,GuestEconomyConfig.LoadDefault(),claim.EconomyRewardId,claim.RewardAmounts,spec,utc,roll);
                    claim.PouchId=reward.PouchIds.FirstOrDefault();
                } catch(ArgumentException error) { return RoadResult(GuestProgressionStatus.NeedsConfiguration,profile,reason:error.Message); }
                  catch(InvalidOperationException error) { return RoadResult(GuestProgressionStatus.NeedsConfiguration,profile,reason:error.Message); }
                next.ProgressionClaims.Add(claim);next.Revision=checked(next.Revision+1);Save(next);
                return RoadResult(GuestProgressionStatus.Claimed,next,claim:claim);
            }
        }
        // Persist the faction before presenting day seven. Subsequent previews are read-only.
        public GuestDailyGiftResult PrepareDailyGift(MatchConfig catalogue,string expectedProfileId,int ordinal,DateTime utc) =>
            PrepareDailyGiftCore(catalogue,expectedProfileId,ordinal,utc,PouchRoll);
        internal GuestDailyGiftResult PrepareDailyGiftCore(MatchConfig catalogue,string expectedProfileId,int ordinal,DateTime utc,Func<int,int> roll)
        {
            if(!Guid.TryParseExact(expectedProfileId,"N",out _)||ordinal<1||utc.Kind!=DateTimeKind.Utc||roll==null)
                return DailyGiftResult(GuestDailyGiftStatus.InvalidRequest);
            using(Lock()) {
                var profile=LoadExisting();var status=DailySourceGate(profile,expectedProfileId,ordinal,utc);
                if(status!=GuestDailyGiftStatus.Claimed)return DailyGiftResult(status,profile);
                if(ordinal%7!=0||profile.DailyGiftPlan!=null)return DailyGiftResult(GuestDailyGiftStatus.AlreadyApplied,profile);
                var next=CloneVending(profile);
                try { next.DailyGiftPlan=PlanDailyCase(next,catalogue,ordinal,utc,roll); }
                catch(ArgumentException) { return DailyGiftResult(GuestDailyGiftStatus.NeedsConfiguration,profile); }
                next.Revision=checked(next.Revision+1);Save(next);
                return DailyGiftResult(GuestDailyGiftStatus.Claimed,next);
            }
        }
        internal GuestDailyGiftResult ClaimDailyGiftCore(MatchConfig catalogue,GuestPouchRoomConfiguration resources,
            string expectedProfileId,int ordinal,DateTime utc,Func<int,int> roll)
        {
            if(!Guid.TryParseExact(expectedProfileId,"N",out _)||ordinal<1||utc.Kind!=DateTimeKind.Utc||roll==null)
                return DailyGiftResult(GuestDailyGiftStatus.InvalidRequest);
            using(Lock()) {
                var profile=LoadExisting();
                if(NeedsRecovery)return DailyGiftResult(GuestDailyGiftStatus.RecoveryRequired,profile);
                if(profile==null)return DailyGiftResult(GuestDailyGiftStatus.MissingProfile);
                if(profile.ProfileId!=expectedProfileId)return DailyGiftResult(GuestDailyGiftStatus.Conflict,profile);
                var prior=profile.DailyGiftReceipts.FirstOrDefault(g=>g.Ordinal==ordinal);
                if(prior!=null)return DailyGiftResult(GuestDailyGiftStatus.AlreadyApplied,profile,prior);
                var status=DailySourceGate(profile,expectedProfileId,ordinal,utc);
                if(status!=GuestDailyGiftStatus.Claimed)return DailyGiftResult(status,profile);
                var next=CloneVending(profile);GuestDailyGiftReceipt gift;
                try {
                    var reward=GuestRewardSourceConfig.LoadDefault().Daily(ordinal);
                    var plan=ordinal%7==0?(next.DailyGiftPlan??PlanDailyCase(next,catalogue,ordinal,utc,roll)):null;
                    if(plan!=null&&LocalGuestProfile.DailyGiftTimestamp(plan.PreparedUtc)>utc)
                        return DailyGiftResult(GuestDailyGiftStatus.ClockRollback,profile);
                    if(plan!=null)reward.ProductId=plan.ProductId;
                    gift=new GuestDailyGiftReceipt {Ordinal=ordinal,RewardVersion=2,TimestampUtc=utc.ToString("O",CultureInfo.InvariantCulture),
                        EconomyRewardId=GuestDailyGifts.RewardId(ordinal),ReachedWorldIds=GuestProgressionCatalogue.ReachedWorldIds(next),
                        Amounts=reward.Amounts,ProductId=reward.ProductId,WorldId=plan?.WorldId};
                    GuestEconomyRewards.Apply(next,catalogue,GuestEconomyConfig.LoadDefault(),gift.EconomyRewardId,
                        gift.Amounts,reward.Pouches(gift.WorldId),utc,roll);
                } catch(ArgumentException) { return DailyGiftResult(GuestDailyGiftStatus.NeedsConfiguration,profile); }
                  catch(InvalidOperationException) { return DailyGiftResult(GuestDailyGiftStatus.NeedsConfiguration,profile); }
                next.DailyGiftReceipts.Add(gift);next.DailyGiftPlan=null;
                next.Revision=checked(next.Revision+1);Save(next);
                return DailyGiftResult(GuestDailyGiftStatus.Claimed,next,gift);
            }
        }
        GuestDailyGiftStatus DailySourceGate(LocalGuestProfile profile,string expected,int ordinal,DateTime utc)
        {
            if(NeedsRecovery)return GuestDailyGiftStatus.RecoveryRequired;
            if(profile==null)return GuestDailyGiftStatus.MissingProfile;
            if(profile.ProfileId!=expected)return GuestDailyGiftStatus.Conflict;
            if(profile.FirstWeekClaimedDays!=7)return GuestDailyGiftStatus.FirstWeekRequired;
            if(ordinal!=profile.DailyGiftClaimedCount+1)return GuestDailyGiftStatus.Conflict;
            if(profile.CollectionMode!=GuestCollectionMode.StarterInventory)return GuestDailyGiftStatus.LegacyUnavailable;
            if(profile.Starter==null)return GuestDailyGiftStatus.StarterRequired;
            if(utc<profile.LastDailyGiftUtc())return GuestDailyGiftStatus.ClockRollback;
            return profile.CanClaimDailyGift(utc)?GuestDailyGiftStatus.Claimed:GuestDailyGiftStatus.WaitForNextDay;
        }
        static GuestDailyGiftPlan PlanDailyCase(LocalGuestProfile profile,MatchConfig catalogue,int ordinal,DateTime utc,Func<int,int> roll)
        {
            EconomyCharacterCatalog.Validate(catalogue);
            var reached=GuestProgressionCatalogue.ReachedWorldIds(profile);
            var candidates=EconomyCharacterCatalog.Worlds.Where(w=>reached.Contains(w.Id)&&w.CharacterIds.Any(id=>!profile.OwnsCharacter(id))).ToArray();
            var world=candidates.Length==0?null:candidates[GuestEconomyRewards.Sample(roll,candidates.Length)].Id;
            return new GuestDailyGiftPlan {Ordinal=ordinal,ProductId=world==null?"general":"faction",WorldId=world,
                PreparedUtc=utc.ToString("O",CultureInfo.InvariantCulture)};
        }
    }
}
