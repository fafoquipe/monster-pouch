using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        public GuestPouchRoomResult ReadPouchRoom(MatchConfig catalogue, GuestPouchRoomConfiguration configuration, DateTime utc)
        {
            if (!PouchInputs(catalogue, configuration, utc, out _, out string day, out string error))
                return PouchResult(GuestPouchRoomStatus.NeedsConfiguration, reason: error);
            using (Lock())
            {
                var profile = LoadExisting();
                var status = PouchProfileStatus(profile, catalogue, day);
                if(status==GuestPouchRoomStatus.Ready&&PouchClockRolledBack(profile,utc))status=GuestPouchRoomStatus.ClockRollback;
                if (status != GuestPouchRoomStatus.Ready) return PouchResult(status);
                if (AdvancePouchDay(profile, day)) CommitPouchProfile(profile);
                return PouchResult(GuestPouchRoomStatus.Ready, profile);
            }
        }

        public GuestPouchRoomResult RecordPouchVictory(MatchConfig catalogue, GuestPouchRoomConfiguration configuration,
            GuestPouchVictoryRequest request, DateTime utc) => RecordPouchVictoryCore(catalogue, configuration, request, utc, PouchRoll);

        internal GuestPouchRoomResult RecordPouchVictoryCore(MatchConfig catalogue, GuestPouchRoomConfiguration configuration,
            GuestPouchVictoryRequest request, DateTime utc, Func<int, int> roll)
#if ERONYA_BOT_BETA
            => RecordPouchVictoryCore(catalogue,configuration,request,utc,roll,null);

        // Only the match journal may supply its private working copy under the profile lock.
        // It owns the single revision and Save for trophies, currency and the case receipt.
        GuestPouchRoomResult RecordPouchVictoryCore(MatchConfig catalogue, GuestPouchRoomConfiguration configuration,
            GuestPouchVictoryRequest request, DateTime utc, Func<int, int> roll, LocalGuestProfile staged)
#endif
        {
            if (request == null || !GuestPouchRules.Id(request.MatchId) || !GuestPouchRules.Id(request.SourceModeId, 64) ||
                request.CompletedUtc.Kind != DateTimeKind.Utc || utc.Kind != DateTimeKind.Utc || request.CompletedUtc > utc || roll == null)
                return PouchResult(GuestPouchRoomStatus.InvalidRequest);
            if(request.SourceModeId!="bot"&&request.SourceModeId!="challenge-practice")return PouchResult(GuestPouchRoomStatus.Ineligible);
            if (!request.Completed || !request.Won) return PouchResult(GuestPouchRoomStatus.Ineligible);
            if (!PouchInputs(catalogue, configuration, utc, out var approved, out string day, out string error))
                return PouchResult(GuestPouchRoomStatus.NeedsConfiguration, reason: error);
#if ERONYA_BOT_BETA
            using (staged == null ? Lock() : null)
            {
                var profile = staged ?? LoadExisting();
#else
            using (Lock())
            {
                var profile = LoadExisting();
#endif
                var status = PouchProfileStatus(profile, catalogue, day);
                if(status==GuestPouchRoomStatus.Ready&&PouchClockRolledBack(profile,utc))status=GuestPouchRoomStatus.ClockRollback;
                if (status != GuestPouchRoomStatus.Ready) return PouchResult(status);
                string completed = request.CompletedUtc.ToString("O", CultureInfo.InvariantCulture);
                var prior = profile.PouchVictories.FirstOrDefault(r => r.MatchId == request.MatchId);
                if (prior != null)
                {
#if ERONYA_BOT_BETA
                    if (staged != null) return PouchResult(GuestPouchRoomStatus.Conflict);
#endif
                    if (prior.SourceModeId != request.SourceModeId || prior.CompletedUtc != completed)
                        return PouchResult(GuestPouchRoomStatus.Conflict, profile);
                    if (AdvancePouchDay(profile, day)) CommitPouchProfile(profile);
                    return PouchResult(GuestPouchRoomStatus.AlreadyApplied, profile, victory: prior);
                }
#if ERONYA_BOT_BETA
                var next = staged ?? ClonePouchProfile(profile);
#else
                var next = ClonePouchProfile(profile);
#endif
                AdvancePouchDay(next, day);
                int slot = next.Pouches.Count(p => p.Day == day);
                int freeLimit = GuestPouchRoomPolicy.FreePouchesPerUtcDay;
                string completedDay = GuestPouchRules.Day(request.CompletedUtc);
                var receipt = new GuestPouchVictoryReceipt {
                    MatchId = request.MatchId, SourceModeId = request.SourceModeId, CompletedUtc = completed,
                    RecordedUtc = utc.ToString("O", CultureInfo.InvariantCulture), Day = completedDay,
                    Status = completedDay != day ? GuestPouchRoomStatus.Expired :
                        slot>=freeLimit+ResetCount(next,day)*GuestPouchRoomPolicy.Capacity?GuestPouchRoomStatus.DailyLimitReached:
                        next.PouchRoomActiveIds.Count>=GuestPouchRoomPolicy.Capacity || next.PouchRoomLegacyPendingIds.Count>0 ?
                        GuestPouchRoomStatus.CapacityReached : GuestPouchRoomStatus.Granted
                };
#if ERONYA_BOT_BETA
                if (receipt.Status == GuestPouchRoomStatus.DailyLimitReached && freeLimit < GuestPouchRoomPolicy.Capacity)
                    receipt.ReducedFreeDailyLimit = freeLimit;
#endif
                if (receipt.Status == GuestPouchRoomStatus.Granted)
                {
                    GuestPouchInstance pouch;
                    try { pouch = CreatePouch(catalogue, next, approved, request.MatchId, day, slot, roll); }
                    catch (ArgumentOutOfRangeException invalidRoll) { return PouchResult(GuestPouchRoomStatus.InvalidRequest, reason: invalidRoll.Message); }
                    receipt.PouchId = pouch.Id;
                    next.Pouches.Add(pouch);
                    next.PouchRoomActiveIds.Add(pouch.Id);
                }
                // Late victories keep a receipt too: a retry on another day
                // must never convert an already handled match into a new opportunity.
                next.PouchVictories.Add(receipt);
                next.PouchRoomLastMutationUtc=utc.ToString("O",CultureInfo.InvariantCulture);
#if ERONYA_BOT_BETA
                if (staged == null) CommitPouchProfile(next);
                return PouchResult(receipt.Status, next, victory: receipt);
#else
                CommitPouchProfile(next);
                return PouchResult(receipt.Status, next, victory: receipt);
#endif
            }
        }

        public GuestPouchRoomResult OpenPouch(MatchConfig catalogue, GuestPouchRoomConfiguration configuration,
            string pouchId, string requestId, DateTime utc)
        {
            if (!GuestPouchRules.Id(pouchId) || !GuestPouchRules.Id(requestId, GuestPouchRules.OpenRequestIdMaximum))
                return PouchResult(GuestPouchRoomStatus.InvalidRequest);
            if (!PouchInputs(catalogue, configuration, utc, out _, out string day, out string error))
                return PouchResult(GuestPouchRoomStatus.NeedsConfiguration, reason: error);
            using (Lock())
            {
                var profile = LoadExisting();
                var status = PouchProfileStatus(profile, catalogue, day);
                if(status==GuestPouchRoomStatus.Ready&&PouchClockRolledBack(profile,utc))status=GuestPouchRoomStatus.ClockRollback;
                if (status != GuestPouchRoomStatus.Ready) return PouchResult(status);
                var previousRequest = profile.PouchOpenings.FirstOrDefault(r => r.RequestId == requestId);
                if (previousRequest != null && previousRequest.PouchId != pouchId)
                    return PouchResult(GuestPouchRoomStatus.Conflict, profile);
                var pouch = profile.Pouches.FirstOrDefault(p => p.Id == pouchId);
                if (pouch == null) return PouchResult(GuestPouchRoomStatus.InvalidRequest, profile);
                var previous = profile.PouchOpenings.FirstOrDefault(r => r.PouchId == pouchId);
                if (previous != null)
                {
                    if (AdvancePouchDay(profile, day)) CommitPouchProfile(profile);
                    return PouchResult(GuestPouchRoomStatus.AlreadyApplied, profile, opening: previous);
                }
                var next = ClonePouchProfile(profile);
                AdvancePouchDay(next, day);
                if(!next.PouchRoomActiveIds.Contains(pouchId))
                    return PouchResult(GuestPouchRoomStatus.Ineligible,profile,reason:"This historical prize is waiting for an active position.");
                string unlockId = GuestPouchRules.UnlockId(requestId);
                if (next.WalletEvents.Any(e => e.Id == unlockId) || next.CharacterUnlocks.Any(r => r.ReceiptId == unlockId) ||
                    next.AbilityUnlocks.Any(r => r.ReceiptId == unlockId))
                    return PouchResult(GuestPouchRoomStatus.Conflict, profile);
                bool owned = pouch.Kind == GuestPouchKind.Character && next.OwnsCharacter(pouch.CharacterId);
                var eligible=pouch.Kind==GuestPouchKind.Faction||pouch.Kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.Enabled(pouch.Configuration)?pouch.CharacterOrder.Where(id=>!next.OwnsCharacter(id)).ToArray():Array.Empty<string>();
                GuestEconomyPrize economyPrize=pouch.Configuration.Version==4?GuestEconomyPouchRules.Resolve(pouch,eligible):null;
                var receipt = new GuestPouchOpenReceipt {
                    RequestId = requestId, PouchId = pouchId, TimestampUtc = utc.ToString("O", CultureInfo.InvariantCulture),
                    CharacterOwnedBefore = owned, RewardRulesVersion = economyPrize!=null?4:pouch.Kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.Enabled(pouch.Configuration)?3:2,
                    EligibleCharacterIds=eligible,
                    RewardKind = economyPrize!=null?(economyPrize.CharacterId!=null?GuestPouchRewardKind.Character:GuestPouchRewardKind.Resources):(pouch.Kind == GuestPouchKind.Character && !owned && pouch.CharacterRoll < GuestPouchRules.CharacterChances)||
                        (pouch.Kind==GuestPouchKind.Faction&&GuestProgressionCatalogue.CharacterPrize(pouch.CharacterRoll,eligible.Length,pouch.Configuration)) ||
                        (pouch.Kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.CharacterPrize(pouch.Configuration,pouch.CharacterRoll,eligible.Length)) ?
                        GuestPouchRewardKind.Character : GuestPouchRewardKind.Resources
                };
                if (receipt.RewardKind == GuestPouchRewardKind.Character)
                {
                    receipt.CharacterId = economyPrize!=null?economyPrize.CharacterId:pouch.Kind==GuestPouchKind.Faction?
                        GuestProgressionCatalogue.SelectCharacter(eligible,pouch.GroupRoll,pouch.EronyaWeight,pouch.LegacyWeight):
                        pouch.Kind==GuestPouchKind.Blue?eligible[0]:pouch.CharacterId;
                    next.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt {
                        ReceiptId = unlockId, CharacterId = receipt.CharacterId, Source = GuestUnlockSource.NormalPouch, TimestampUtc = receipt.TimestampUtc
                    });
                }
                else
                {
                    // Each acquired pouch owns its immutable prize table snapshot.
                    // Live table updates cannot alter an already earned consumable.
                    var resource = economyPrize!=null?new GuestPouchResourceReward{Currency=economyPrize.Amounts[0].Currency,Amount=economyPrize.Amounts[0].Amount}:pouch.Configuration.At(pouch.ResourceRoll);
                    receipt.Amounts = new[] { new PlayerMachineAmount { Currency = resource.Currency, Amount = resource.Amount } };
                    next.WalletEvents.Add(new GuestWalletEvent {
                        Id = unlockId, SourceId = pouch.Configuration.ApprovalId, TimestampUtc = receipt.TimestampUtc,
                        Kind = GuestWalletEventKind.FreeCredit,
                        Amounts = new[] { new PlayerMachineAmount { Currency = resource.Currency, Amount = resource.Amount } }
                    });
                }
                if(receipt.RewardKind==GuestPouchRewardKind.Character)
                    EnsureCharacterTricks(next,catalogue,receipt.CharacterId,GuestUnlockSource.NormalPouch,receipt.TimestampUtc);
                next.PouchOpenings.Add(receipt);
                next.PouchRoomLastMutationUtc=utc.ToString("O",CultureInfo.InvariantCulture);
                CommitPouchProfile(next);
                return PouchResult(GuestPouchRoomStatus.Opened, next, opening: receipt);
            }
        }

        static GuestPouchInstance CreatePouch(MatchConfig catalogue, LocalGuestProfile profile,
            GuestPouchRoomConfiguration configuration, string matchId, string day, int slot, Func<int, int> roll)
        {
            var kind = configuration.Version==4?GuestPouchKind.Blue:CheckedPouchRoll(roll,10000)<7000?GuestPouchKind.Blue:GuestPouchKind.Faction;
            string worldId=null;var order=Array.Empty<string>();
            if(kind==GuestPouchKind.Faction) {
                var reached=GuestProgressionCatalogue.ReachedWorldIds(profile);
                // Only pre-v4 wins can roll faction cases. Their validation uses the frozen acquisition pool.
                var worlds=GuestProgressionCatalogue.LegacyWorlds.Where(w=>reached.Contains(w.Id)).ToArray();
                var world=worlds[CheckedPouchRoll(roll,worlds.Length)];worldId=world.Id;order=world.CharacterIds;
                for(int i=order.Length-1;i>0;i--){int j=CheckedPouchRoll(roll,i+1);var old=order[i];order[i]=order[j];order[j]=old;}
            }
            var basicWorlds=kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.Enabled(configuration)?
                GuestNormalPouchPolicy.WorldsAtAcquisition(profile):Array.Empty<string>();
            if(basicWorlds.Length>0){order=configuration.Version==4?basicWorlds.SelectMany(id=>EconomyCharacterCatalog.Worlds.Single(w=>w.Id==id).CharacterIds).OrderBy(id=>id,StringComparer.Ordinal).ToArray():GuestNormalPouchPolicy.Pool(basicWorlds);
                for(int i=order.Length-1;i>0;i--){int j=CheckedPouchRoll(roll,i+1);var old=order[i];order[i]=order[j];order[j]=old;}}
            return new GuestPouchInstance {
                Id = Guid.NewGuid().ToString("N"), MatchId = matchId, Day = day, SlotIndex = slot, Kind = kind, CharacterId = string.Empty,
                EconomyPool=configuration.Version==4?order.Select(id=>new GuestEconomyCharacter{Id=id,Category=(int)EconomyCharacterCatalog.CategoryOf(catalogue.Get(id))}).ToArray():Array.Empty<GuestEconomyCharacter>(),
                WorldId=worldId,CharacterOrder=order,BasicWorldIds=basicWorlds,GroupRoll=CheckedPouchRoll(roll,10000),
                EronyaWeight=GuestProgressionCatalogue.NewCharacterGroupWeight,LegacyWeight=GuestProgressionCatalogue.LegacyCharacterGroupWeight,
                CharacterRoll = kind == GuestPouchKind.Faction || kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.Enabled(configuration) ? CheckedPouchRoll(roll, 10000) : -1,
                ResourceRoll = CheckedPouchRoll(roll, 10000), Configuration = configuration.Snapshot()
            };
        }
        static int CheckedPouchRoll(Func<int, int> roll, int maximum)
        {
            int sample = roll(maximum);
            if (sample < 0 || sample >= maximum) throw new ArgumentOutOfRangeException(nameof(roll));
            return sample;
        }
        static int PouchRoll(int maximum)
        {
            using (var random = RandomNumberGenerator.Create())
            {
                var bytes = new byte[4]; uint sample;
                ulong range = 1UL << 32, limit = range - range % (uint)maximum;
                do { random.GetBytes(bytes); sample = BitConverter.ToUInt32(bytes, 0); } while ((ulong)sample >= limit);
                return (int)(sample % maximum);
            }
        }
        static bool PouchInputs(MatchConfig catalogue, GuestPouchRoomConfiguration input, DateTime utc,
            out GuestPouchRoomConfiguration configuration, out string day, out string reason)
        {
            configuration = null; day = null; reason = null;
            try
            {
                day = GuestPouchRules.Day(utc);
                if (input == null || catalogue?.Units == null || catalogue.Units.Length == 0 ||
                    catalogue.Units.Any(u => u == null || !GuestPouchRules.Id(u.Id)) ||
                    catalogue.Units.Select(u => u.Id).Distinct(StringComparer.Ordinal).Count() != catalogue.Units.Length)
                    throw new ArgumentException("The approved table and current unique character catalogue are required.");
                configuration = input.Snapshot(); return true;
            }
            catch (ArgumentException error) { reason = error.Message; return false; }
        }
        GuestPouchRoomStatus PouchProfileStatus(LocalGuestProfile profile, MatchConfig catalogue, string day)
        {
            if (NeedsRecovery) return GuestPouchRoomStatus.RecoveryRequired;
            if (profile == null) return GuestPouchRoomStatus.MissingProfile;
            if (profile.CollectionMode != GuestCollectionMode.StarterInventory) return GuestPouchRoomStatus.LegacyUnavailable;
            if (profile.Starter == null) return GuestPouchRoomStatus.StarterRequired;
            if (!GuestAbilityCatalogue.KnownCollection(profile, catalogue) ||
                GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Any(id=>catalogue.Get(id)==null)||
                GuestProgressionCatalogue.NewCharacterGroupWeight<=0||GuestProgressionCatalogue.LegacyCharacterGroupWeight<=0||
                (long)GuestProgressionCatalogue.NewCharacterGroupWeight+GuestProgressionCatalogue.LegacyCharacterGroupWeight>int.MaxValue||
                profile.Pouches.Any(p => p.Kind == GuestPouchKind.Character && !GuestAbilityCatalogue.KnownCharacter(catalogue, p.CharacterId)))
                return GuestPouchRoomStatus.NeedsConfiguration;
            if (string.CompareOrdinal(day, profile.PouchRoomDay) < 0) return GuestPouchRoomStatus.ClockRollback;
            return GuestPouchRoomStatus.Ready;
        }
        static bool AdvancePouchDay(LocalGuestProfile profile, string day)
        {
            if (profile.PouchRoomDay == day) return false;
            // Midnight replenishes the quota and clears opened slots only. Closed
            // prizes stay available, including those waiting in the historical reserve.
            profile.PouchRoomActiveIds.RemoveAll(id=>profile.PouchOpenings.Any(o=>o.PouchId==id));
            int promote=Math.Min(GuestPouchRoomPolicy.Capacity-profile.PouchRoomActiveIds.Count,profile.PouchRoomLegacyPendingIds.Count);
            profile.PouchRoomActiveIds.AddRange(profile.PouchRoomLegacyPendingIds.Take(promote));profile.PouchRoomLegacyPendingIds.RemoveRange(0,promote);
            profile.PouchRoomDay = day; return true;
        }
        void CommitPouchProfile(LocalGuestProfile profile)
        {
            profile.Revision = checked(profile.Revision + 1); Save(profile);
        }
        static LocalGuestProfile ClonePouchProfile(LocalGuestProfile profile) =>
            JsonUtility.FromJson<LocalGuestProfile>(JsonUtility.ToJson(profile));
        static GuestPouchRoomResult PouchResult(GuestPouchRoomStatus status, LocalGuestProfile profile = null,
            GuestPouchVictoryReceipt victory = null, GuestPouchOpenReceipt opening = null, string reason = null)
        {
            var result = new GuestPouchRoomResult {
                Status = status, Profile = profile, VictoryReceipt = victory, OpenReceipt = opening, Reason = reason
            };
            if (profile == null) return result;
            var active=profile.PouchRoomActiveIds.Select(id=>profile.Pouches.Single(p=>p.Id==id)).ToArray();
            var openedIds = new HashSet<string>(profile.PouchOpenings.Select(r => r.PouchId), StringComparer.Ordinal);
            int used=profile.PouchRoomResets.Count(r=>GuestPouchRules.Timestamp(r.TimestampUtc,out var time)&&GuestPouchRules.Day(time)==profile.PouchRoomDay);
            int limit=Math.Max(0,GuestPouchRoomPolicy.ResetsPerUtcDay);
            result.Snapshot = new GuestPouchRoomSnapshot {
                Day = profile.PouchRoomDay, EarnedCount = active.Length,
                FreeDailyLimit=GuestPouchRoomPolicy.FreePouchesPerUtcDay,
                FreePouchesClaimed=Math.Min(GuestPouchRoomPolicy.FreePouchesPerUtcDay,profile.Pouches.Count(p=>p.Day==profile.PouchRoomDay)),
                DailyTheoreticalMaximum=GuestPouchRoomPolicy.FreePouchesPerUtcDay+limit*GuestPouchRoomPolicy.Capacity,
                AdOpportunityMode=GuestPouchRoomPolicy.AdOpportunityMode,
                LegacyPendingCount=profile.PouchRoomLegacyPendingIds.Count,ResetDailyLimit=limit,ResetsUsed=used,
                ResetsRemaining=Math.Max(0,limit-used),CanReset=used<limit&&active.Any(p=>openedIds.Contains(p.Id)),
                Slots = Enumerable.Range(0, GuestPouchRoomPolicy.Capacity).Select(index => {
                    var pouch=index<active.Length?active[index]:null;
                    bool opened = pouch != null && openedIds.Contains(pouch.Id);
                    return new GuestPouchSlotSnapshot {
                        Index = index, PouchId = pouch?.Id, CharacterId = pouch?.CharacterId,
                        Kind = pouch?.Kind ?? GuestPouchKind.Empty, Opened = opened, CanOpen = pouch != null && !opened,
                        WorldId=pouch?.WorldId,CanReceiveNewCharacter=pouch!=null&&(pouch.Kind==GuestPouchKind.Faction||pouch.Kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.Enabled(pouch.Configuration))&&pouch.CharacterOrder.Any(id=>!profile.OwnsCharacter(id)),
                        CharacterChanceBasisPoints=pouch?.Configuration?.Version==4?GuestEconomyPouchRules.EffectiveChance(profile,pouch):pouch!=null&&(pouch.Kind==GuestPouchKind.Faction||pouch.Kind==GuestPouchKind.Blue&&GuestNormalPouchPolicy.Enabled(pouch.Configuration))&&pouch.CharacterOrder.Any(id=>!profile.OwnsCharacter(id))?(pouch.Kind==GuestPouchKind.Blue?pouch.Configuration.BasicCharacterChanceBasisPoints:GuestProgressionCatalogue.FactionCharacterChance(pouch.Configuration)):0
                    };
                }).ToArray()
            };
            return result;
        }
    }
}
