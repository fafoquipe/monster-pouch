using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfile
    {
        // Unity may materialize an absent inline object; only actual shop data counts.
        static bool HasShopPayload(GuestWalletEvent wallet)
        {
            var r=wallet.ShopReceipt;var q=r?.Request;
            return r!=null && (r.RulesVersion!=0 || r.MachineAttemptInCycle!=0 || r.GuaranteedCharacter || GuestShopCases.HasPayload(r) ||
                !string.IsNullOrEmpty(r.OfferSignature)||!string.IsNullOrEmpty(r.CharacterId)||
                r.Offer!=null&&!string.IsNullOrEmpty(r.Offer.Id)||r.EligibleCharacterIds!=null&&r.EligibleCharacterIds.Length>0||
                r.RewardAmounts!=null&&r.RewardAmounts.Length>0||q!=null&&(!string.IsNullOrEmpty(q.RequestId)||
                !string.IsNullOrEmpty(q.ProfileId)||!string.IsNullOrEmpty(q.OfferId)||!string.IsNullOrEmpty(q.CatalogueSignature)||
                q.CatalogueVersion!=0||q.ExpectedRevision!=0||!string.IsNullOrEmpty(q.CaseRewardSignature)));
        }
        void ValidateShopReceipt(GuestWalletEvent wallet,Dictionary<PermanentCurrency,long> balances)
        {
            var receipt=wallet.ShopReceipt;
            if (CollectionMode!=GuestCollectionMode.StarterInventory || Starter==null || receipt==null ||
                !GuestShopRules.ValidRequest(receipt.Request) || receipt.Request.ProfileId!=ProfileId ||
                wallet.Id!=GuestShopRules.Prefix+receipt.Request.RequestId || wallet.SourceId!=receipt.Request.CatalogueSignature ||
                receipt.Request.ExpectedRevision>=Revision || wallet.PermanentPolicyVersion!=0 || HasMachinePayload(wallet) ||
                !string.IsNullOrEmpty(wallet.CharacterId) || !string.IsNullOrEmpty(wallet.AbilityId) ||
                receipt.Offer==null || receipt.Offer.Id!=receipt.Request.OfferId ||
                receipt.OfferSignature!=GuestShopRules.OfferSignature(receipt.Offer) ||
                !GuestShopRules.SupportedPayment(receipt.Offer,receipt.Request.Payment) ||
                !GuestShopRules.HasAccess(this,receipt.Offer) || receipt.EligibleCharacterIds==null || receipt.RewardAmounts==null ||
                receipt.RewardAmounts.Any(a=>a==null))
                throw new InvalidDataException("Invalid shop transaction binding.");
            try {GuestShopCatalogue.ValidateOffer(receipt.Offer);}
            catch(ArgumentException error){throw new InvalidDataException("Invalid saved shop offer.",error);}
            var offer=receipt.Offer;var eligible=receipt.EligibleCharacterIds;
            bool economy=receipt.RulesVersion==GuestShopGuarantee.EconomyReceiptRulesVersion;
            bool factionCase=offer.Kind==GuestShopOfferKind.FactionCase&&!economy;
            if (eligible.Length>offer.MaximumCharacterPool || eligible.Distinct(StringComparer.Ordinal).Count()!=eligible.Length ||
                eligible.Any(id=>!offer.CharacterIds.Contains(id,StringComparer.Ordinal)) ||
                !factionCase&&!eligible.SequenceEqual(offer.CharacterIds.Where(id=>eligible.Contains(id,StringComparer.Ordinal)),StringComparer.Ordinal) ||
                receipt.CharacterRoll<0 || receipt.CharacterRoll>=10000)
                throw new InvalidDataException("Invalid shop eligibility or draw.");
            if(economy)ValidateEconomyShopReceipt(receipt);
            if(factionCase)GuestShopCases.Validate(receipt,this,wallet.TimestampUtc);
            else if(GuestShopCases.HasPayload(receipt)||!string.IsNullOrEmpty(receipt.Request.CaseRewardSignature))
                throw new InvalidDataException("Only purchased faction cases may contain case-opening data.");
            foreach(var cost in GuestShopRules.Costs(offer,receipt.Request.Payment))
            {
                balances.TryGetValue(cost.Currency,out long available);
                if (available<cost.Amount)throw new InvalidDataException("Both required shop balances must exist before the reward.");
            }
            bool character=economy?!string.IsNullOrEmpty(receipt.CharacterId):factionCase?receipt.CaseOpening.RewardKind==GuestPouchRewardKind.Character:
                eligible.Length>0 && (receipt.GuaranteedCharacter||receipt.CharacterRoll<offer.CharacterChanceBasisPoints);
            if (character)
            {
                if (!factionCase&&!economy&&(receipt.SelectionIndex<0 || receipt.SelectionIndex>=eligible.Length ||
                    receipt.CharacterId!=eligible[receipt.SelectionIndex]) || receipt.RewardAmounts.Length!=0)
                    throw new InvalidDataException("Shop character differs from the saved draw.");
                var unlock=CharacterUnlocks.SingleOrDefault(r=>r.ReceiptId==GuestShopRules.UnlockId(wallet.Id));
                if (unlock==null || unlock.Source!=GuestUnlockSource.Shop || unlock.CharacterId!=receipt.CharacterId || unlock.TimestampUtc!=wallet.TimestampUtc)
                    throw new InvalidDataException("Shop character and wallet must commit together.");
            }
            else if(!factionCase&&!economy)
            {
                GuestShopResource resource;
                try{resource=GuestShopRules.ResourceAt(offer,receipt.SelectionIndex);}
                catch(ArgumentException error){throw new InvalidDataException("Invalid resource draw.",error);}
                if (!string.IsNullOrEmpty(receipt.CharacterId) || receipt.RewardAmounts.Length!=1 ||
                    receipt.RewardAmounts[0]==null || receipt.RewardAmounts[0].Currency!=resource.Currency ||
                    receipt.RewardAmounts[0].Amount!=resource.Amount)
                    throw new InvalidDataException("Shop reward differs from its saved resource result.");
            }
            if (!SameAmounts(wallet.Amounts,GuestShopRules.NetAmounts(receipt)))
                throw new InvalidDataException("Shop debit/reward differs from its receipt.");
        }
        void ValidateShopLedger()
        {
            ValidateLegacySaturnMigration();
            GuestShopGuarantee.ValidateLedger(WalletEvents);
            foreach(var wallet in WalletEvents)
            {
                if (GuestShopRules.Reserved(wallet.Id) && wallet.Kind!=GuestWalletEventKind.ShopPurchase ||
                    wallet.Kind!=GuestWalletEventKind.ShopPurchase && HasShopPayload(wallet))
                    throw new InvalidDataException("Shop identifiers cannot authorize a free credit or retired draw.");
            }
            foreach(var unlock in CharacterUnlocks.Where(r=>r.Source==GuestUnlockSource.Shop || GuestShopRules.Reserved(r.ReceiptId)))
                if (unlock.Source!=GuestUnlockSource.Shop || !WalletEvents.Any(e=>e.Kind==GuestWalletEventKind.ShopPurchase &&
                    GuestShopRules.UnlockId(e.Id)==unlock.ReceiptId && e.ShopReceipt.CharacterId==unlock.CharacterId && e.TimestampUtc==unlock.TimestampUtc))
                    throw new InvalidDataException("Orphaned shop character receipt.");
        }
    }
}
