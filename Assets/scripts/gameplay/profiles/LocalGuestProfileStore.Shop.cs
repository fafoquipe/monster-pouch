using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        public GuestShopQuote PreviewShop(MatchConfig characters,GuestShopCatalogue input,string offerId)
            =>PreviewShop(characters,input,offerId,null);
        public GuestShopQuote PreviewShop(MatchConfig characters,GuestShopCatalogue input,string offerId,GuestPouchRoomConfiguration caseResources)
        {
            if(!TryShopCatalogue(characters,input,out var catalogue,out var reason))
                return new GuestShopQuote{Status=GuestShopStatus.NeedsConfiguration,Reason=reason};
            using(CanonicalGeneralShopLock())
            {
                var profile=CanonicalGeneralShopLoad();var blocked=ShopProfileStatus(profile,characters);
                if(blocked!=GuestShopStatus.Ready)return new GuestShopQuote{Status=blocked};
                return ShopQuote(profile,catalogue,offerId,caseResources);
            }
        }
        public GuestShopResult PurchaseShop(MatchConfig characters,GuestShopCatalogue input,GuestShopRequest request)=>
            PurchaseShopCore(characters,input,request,ShopRandom);
        public GuestShopResult PurchaseShop(MatchConfig characters,GuestShopCatalogue input,GuestShopRequest request,GuestPouchRoomConfiguration caseResources)=>
            PurchaseShopCore(characters,input,request,ShopRandom,caseResources);
        internal GuestShopResult PurchaseShopCore(MatchConfig characters,GuestShopCatalogue input,GuestShopRequest request,Func<int,int> random,
            GuestPouchRoomConfiguration caseResources=null)
        {
            if(!GuestShopRules.ValidRequest(request)||random==null)return ShopResult(GuestShopStatus.InvalidRequest);
            // The catalogue is a defensive snapshot; a UI cannot change a confirmed cost mid-transaction.
            if(!TryShopCatalogue(characters,input,out var catalogue,out var reason))return ShopResult(GuestShopStatus.NeedsConfiguration,reason:reason);
            using(CanonicalGeneralShopLock())
            {
                var profile=CanonicalGeneralShopLoad();var blocked=ShopProfileStatus(profile,characters);
                if(blocked!=GuestShopStatus.Ready)return ShopResult(blocked,profile);
                if(request.ProfileId!=profile.ProfileId)return ShopResult(GuestShopStatus.Conflict,profile);
                string id=GuestShopRules.Prefix+request.RequestId;
                var previous=profile.WalletEvents.FirstOrDefault(e=>e.Id==id);
                if(previous!=null)return ShopResult(previous.Kind==GuestWalletEventKind.ShopPurchase &&
                    GuestShopRules.SameRequest(previous.ShopReceipt?.Request,request)?GuestShopStatus.AlreadyApplied:GuestShopStatus.Conflict,profile,previous);
                if(profile.WalletEvents.Any(e=>e.Id==request.RequestId) ||
                    profile.CharacterUnlocks.Any(r=>r.ReceiptId==request.RequestId||r.ReceiptId==id) ||
                    profile.AbilityUnlocks.Any(r=>r.ReceiptId==request.RequestId||r.ReceiptId==id) ||
                    request.ExpectedRevision!=profile.Revision || request.CatalogueVersion!=catalogue.Version || request.CatalogueSignature!=catalogue.Signature())
                    return ShopResult(GuestShopStatus.Conflict,profile);
                var quote=ShopQuote(profile,catalogue,request.OfferId,caseResources);
                if(quote.Status!=GuestShopStatus.Ready)return ShopResult(quote.Status,profile);
                if(!string.Equals(request.CaseRewardSignature??string.Empty,quote.CaseRewardSignature??string.Empty,StringComparison.Ordinal))
                    return ShopResult(GuestShopStatus.Conflict,profile,reason:"The case reward table changed after confirmation.");
                if(!GuestShopRules.SupportedPayment(quote.Offer,request.Payment))return ShopResult(GuestShopStatus.InvalidRequest,profile);
                if(GuestShopRules.Costs(quote.Offer,request.Payment).Any(c=>profile.FreeBalance(c.Currency)<c.Amount))
                    return ShopResult(GuestShopStatus.InsufficientFunds,profile);
                bool economy=quote.Offer.EconomyTable!=null&&!string.IsNullOrEmpty(quote.Offer.EconomyTable.Id);
                bool factionCase=quote.Offer.Kind==GuestShopOfferKind.FactionCase&&!economy;
                int roll=quote.Offer.Kind==GuestShopOfferKind.ResourcePack||factionCase?9999:ShopSample(random,10000);
                bool character=!factionCase && quote.EligibleCharacterIds.Length>0 && (quote.CharacterGuaranteed||roll<quote.Offer.CharacterChanceBasisPoints);
                int index=factionCase?0:ShopSample(random,character?quote.EligibleCharacterIds.Length:10000);
                GuestEconomyPrize economyPrize=null;int typeRoll=0;
                if(economy)
                {
                    var table=quote.Offer.EconomyTable;var pool=GuestEconomyResolver.Pool(quote.Offer);
                    int category=GuestEconomyResolver.Pick(table.Weights,roll);
                    typeRoll=ShopSample(random,table.Machine&&character?GuestEconomyResolver.AvailableWeights(table,pool,quote.EligibleCharacterIds).Sum():10000);
                    if(table.Machine&&character)category=GuestEconomyResolver.Pick(GuestEconomyResolver.AvailableWeights(table,pool,quote.EligibleCharacterIds),typeRoll);
                    var candidates=quote.EligibleCharacterIds.Where(id=>pool.Any(p=>p.Id==id&&p.Category==category)).ToArray();
                    index=ShopSample(random,candidates.Length>0?candidates.Length:10000);
                    economyPrize=GuestEconomyResolver.Resolve(table,pool,quote.EligibleCharacterIds,roll,index,typeRoll,candidates.Length>0?index:0,quote.CharacterGuaranteed);
                    character=!string.IsNullOrEmpty(economyPrize.CharacterId);
                }
                var receipt=new GuestShopReceipt{Request=JsonUtility.FromJson<GuestShopRequest>(JsonUtility.ToJson(request)),
                    Offer=quote.Offer,OfferSignature=GuestShopRules.OfferSignature(quote.Offer),EligibleCharacterIds=quote.EligibleCharacterIds,
                    RulesVersion=economy?GuestShopGuarantee.EconomyReceiptRulesVersion:GuestShopGuarantee.ReceiptRulesVersion,EconomyTypeRoll=typeRoll,MachineAttemptInCycle=quote.MachineAttemptsInCycle,
                    GuaranteedCharacter=quote.CharacterGuaranteed,CharacterRoll=roll,SelectionIndex=index,CharacterId=economy?economyPrize.CharacterId:character?quote.EligibleCharacterIds[index]:null,
                    RewardAmounts=economy||character?Array.Empty<PlayerMachineAmount>():new[]{new PlayerMachineAmount{
                        Currency=GuestShopRules.ResourceAt(quote.Offer,index).Currency,Amount=GuestShopRules.ResourceAt(quote.Offer,index).Amount}}};
                if(economy)receipt.RewardAmounts=economyPrize.Amounts;
                var next=CloneVending(profile);string timestamp=DateTime.UtcNow.ToString("O");
                if(factionCase)
                {
                    GuestShopCases.Create(receipt,quote,profile,timestamp,n=>ShopSample(random,n));
                    character=!string.IsNullOrEmpty(receipt.CharacterId);
                }
                var wallet=new GuestWalletEvent{Id=id,SourceId=request.CatalogueSignature,TimestampUtc=timestamp,
                    Kind=GuestWalletEventKind.ShopPurchase,ShopReceipt=receipt,Amounts=GuestShopRules.NetAmounts(receipt)};
                next.WalletEvents.Add(wallet);
                if(character)
                {
                    next.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{ReceiptId=GuestShopRules.UnlockId(id),
                        CharacterId=receipt.CharacterId,Source=GuestUnlockSource.Shop,TimestampUtc=timestamp});
                    EnsureCharacterTricks(next,characters,receipt.CharacterId,GuestUnlockSource.Shop,timestamp);
                }
                next.Revision=checked(next.Revision+1);
                CanonicalGeneralShopSave(next);return ShopResult(GuestShopStatus.Committed,next,wallet);
            }
        }
        GuestShopStatus ShopProfileStatus(LocalGuestProfile profile,MatchConfig characters)
        {
            if(NeedsRecovery)return GuestShopStatus.RecoveryRequired;
            if(profile==null)return GuestShopStatus.MissingProfile;
            if(profile.CollectionMode!=GuestCollectionMode.StarterInventory||profile.HasLegacyAccess)return GuestShopStatus.LegacyUnavailable;
            if(profile.Starter==null)return GuestShopStatus.StarterRequired;
            return GuestAbilityCatalogue.KnownCollection(profile,characters)?GuestShopStatus.Ready:GuestShopStatus.NeedsConfiguration;
        }
        static bool TryShopCatalogue(MatchConfig characters,GuestShopCatalogue input,out GuestShopCatalogue catalogue,out string reason)
        {
            catalogue=null;reason=null;
            try
            {
                if(characters==null||input==null||!input.EnabledForLocalPlay)throw new ArgumentException("Shop is not configured for this build.");
                catalogue=input.Snapshot();catalogue.Validate(characters);return true;
            }
            catch(ArgumentException error){reason=error.Message;return false;}
        }
        static GuestShopQuote ShopQuote(LocalGuestProfile profile,GuestShopCatalogue catalogue,string offerId,GuestPouchRoomConfiguration caseResources)
        {
            var offer=catalogue.Offers.SingleOrDefault(o=>o.Id==offerId);
            if(offer==null)return new GuestShopQuote{Status=GuestShopStatus.InvalidRequest};
            bool economy=offer.EconomyTable!=null&&!string.IsNullOrEmpty(offer.EconomyTable.Id);
            string[] eligible=offer.CharacterIds.Where(id=>!profile.OwnsCharacter(id)).Take(offer.MaximumCharacterPool).ToArray();
            bool factionCase=offer.Kind==GuestShopOfferKind.FactionCase,machine=offer.Kind==GuestShopOfferKind.FactionMachine;
            GuestPouchRoomConfiguration approved=null;int eronya=0,legacy=0;
            if(factionCase&&!economy)
            {
                try
                {
                    approved=GuestShopCases.Configuration(offer,caseResources);
                    eronya=GuestProgressionCatalogue.NewCharacterGroupWeight;legacy=GuestProgressionCatalogue.LegacyCharacterGroupWeight;
                    if(!GuestShopCases.ValidWeights(eronya,legacy))throw new ArgumentException("Invalid faction-case group weights.");
                }
                catch(ArgumentException error){return new GuestShopQuote{Status=GuestShopStatus.NeedsConfiguration,Reason=error.Message};}
            }
            int attempt=machine?GuestShopGuarantee.AttemptsInCycle(profile,offer.Id):0;
            bool guaranteed=machine&&attempt==GuestShopGuarantee.Interval-1&&eligible.Length>0;
            return new GuestShopQuote{Status=!GuestShopRules.HasAccess(profile,offer)?GuestShopStatus.Locked:
                (machine||factionCase)&&eligible.Length==0?GuestShopStatus.NoEligibleCharacters:GuestShopStatus.Ready,
                ProfileId=profile.ProfileId,Revision=profile.Revision,CatalogueVersion=catalogue.Version,CatalogueSignature=catalogue.Signature(),
                Offer=offer,EligibleCharacterIds=eligible,PoolExhausted=(machine||factionCase)&&eligible.Length==0,
                MachineAttemptsInCycle=attempt,DrawsUntilGuaranteedCharacter=machine?GuestShopGuarantee.Interval-attempt:0,
                CharacterGuaranteed=guaranteed,CaseConfiguration=approved,EronyaWeight=eronya,LegacyWeight=legacy,
                CaseRewardSignature=factionCase&&!economy?GuestShopCases.Signature(approved,eronya,legacy):null,
                NominalOdds=economy?GuestEconomyResolver.Odds(offer.EconomyTable,GuestEconomyResolver.Pool(offer),eligible,guaranteed,true):GuestShopRules.Odds(offer,offer.CharacterIds,guaranteed),
                Odds=economy?GuestEconomyResolver.Odds(offer.EconomyTable,GuestEconomyResolver.Pool(offer),eligible,guaranteed):factionCase?GuestShopCases.Odds(offer,eligible,eronya,legacy):GuestShopRules.Odds(offer,eligible,guaranteed)};
        }
        static GuestShopResult ShopResult(GuestShopStatus status,LocalGuestProfile profile=null,GuestWalletEvent receipt=null,string reason=null)=>
            new GuestShopResult{Status=status,Profile=profile,Receipt=receipt,Reason=reason};
        static int ShopSample(Func<int,int> random,int maximum)
        {int result=random(maximum);if(result<0||result>=maximum)throw new ArgumentException("Shop random provider returned an invalid sample.");return result;}
        static int ShopRandom(int maximum)
        {
            using(var random=System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                var bytes=new byte[4];ulong range=1UL<<32,limit=range-range%(uint)maximum;uint value;
                do{random.GetBytes(bytes);value=BitConverter.ToUInt32(bytes,0);}while(value>=limit);
                return (int)(value%(uint)maximum);
            }
        }
    }
}
