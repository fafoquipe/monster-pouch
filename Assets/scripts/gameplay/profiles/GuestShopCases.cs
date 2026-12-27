using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    /// <summary>Purchases and immediately opens the existing faction case; earned case slots are independent.</summary>
    internal static class GuestShopCases
    {
        internal static string Signature(GuestPouchRoomConfiguration config,int eronya,int legacy) =>
            GuestShopRules.Digest(LegacyConfigJson(config)+":"+eronya.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                ":"+legacy.ToString(System.Globalization.CultureInfo.InvariantCulture));

        static string LegacyConfigJson(GuestPouchRoomConfiguration config)
        {
            var old=Newtonsoft.Json.Linq.JObject.Parse(JsonUtility.ToJson(config));old.Remove("EconomyTable");
            return old.ToString(Newtonsoft.Json.Formatting.None);
        }

        internal static GuestPouchRoomConfiguration Configuration(GuestShopOffer offer,GuestPouchRoomConfiguration input)
        {
            if(input==null)throw new ArgumentException("The existing faction-case resource table is required.");
            var config=input.Snapshot();
            if((config.Version!=2 && config.Version!=3) || offer.CharacterChanceBasisPoints!=GuestProgressionCatalogue.FactionCharacterChance(config) || config.Resources.Any(r=>r.Currency==PermanentCurrency.Saturncoins) ||
                config.Resources.Length!=offer.Resources.Length ||
                config.Resources.Where((r,i)=>r.Currency!=offer.Resources[i].Currency || r.Amount!=offer.Resources[i].Amount ||
                    r.Chances!=offer.Resources[i].Weight).Any())
                throw new ArgumentException("Shop case resources must match the approved case-opening table.");
            return config;
        }

        internal static bool ValidWeights(int eronya,int legacy) => eronya>0 && legacy>0 && (long)eronya+legacy<=int.MaxValue;

        internal static GuestShopOddsRow[] Odds(GuestShopOffer offer,string[] eligible,int eronya,int legacy)
        {
            int chance=eligible.Length==0?0:offer.CharacterChanceBasisPoints;
            int modern=eligible.Count(GuestProgressionCatalogue.IsEronya),old=eligible.Length-modern;
            return eligible.Select(id=> {
                bool isModern=GuestProgressionCatalogue.IsEronya(id);
                // The existing GroupRoll is an integer in [0,10000). Count its exact winning samples.
                long modernSamples=modern==0?0:old==0?10000:((long)eronya*10000+eronya+legacy-1)/(eronya+legacy);
                long samples=isModern?modernSamples:10000-modernSamples;
                int count=isModern?modern:old;
                return new GuestShopOddsRow{CharacterId=id,Numerator=chance*samples,Denominator=100000000L*count};
            }).Concat(offer.Resources.Select(r=>new GuestShopOddsRow{Currency=r.Currency,Amount=r.Amount,
                Numerator=(10000L-chance)*r.Weight,Denominator=100000000})).ToArray();
        }

        internal static void Create(GuestShopReceipt receipt,GuestShopQuote quote,LocalGuestProfile profile,string timestamp,Func<int,int> roll)
        {
            var order=quote.Offer.CharacterIds.ToArray();
            for(int i=order.Length-1;i>0;i--){int j=roll(i+1);var old=order[i];order[i]=order[j];order[j]=old;}
            var pouch=new GuestPouchInstance{Id="shop-case-"+receipt.Request.RequestId,MatchId=GuestShopRules.Prefix+receipt.Request.RequestId,
                Day=timestamp.Substring(0,10),SlotIndex=-1,Kind=GuestPouchKind.Faction,WorldId=quote.Offer.WorldId,
                CharacterOrder=order,CharacterRoll=roll(10000),GroupRoll=roll(10000),ResourceRoll=roll(10000),
                EronyaWeight=quote.EronyaWeight,LegacyWeight=quote.LegacyWeight,Configuration=quote.CaseConfiguration};
            var eligible=order.Where(id=>!profile.OwnsCharacter(id)).ToArray();
            var opening=Opening(pouch,eligible,receipt.Request.RequestId,timestamp);
            receipt.Case=pouch;receipt.CaseOpening=opening;
            receipt.CharacterRoll=pouch.CharacterRoll;receipt.SelectionIndex=pouch.ResourceRoll;
            receipt.EligibleCharacterIds=eligible;receipt.CharacterId=opening.CharacterId;receipt.RewardAmounts=opening.Amounts;
        }

        // These are the same decisions and receipt schema used by OpenPouch for GuestPouchKind.Faction.
        static GuestPouchOpenReceipt Opening(GuestPouchInstance pouch,string[] eligible,string requestId,string timestamp)
        {
            bool character=GuestProgressionCatalogue.CharacterPrize(pouch.CharacterRoll,eligible.Length,pouch.Configuration);
            var opening=new GuestPouchOpenReceipt{RequestId=requestId,PouchId=pouch.Id,TimestampUtc=timestamp,
                RewardRulesVersion=2,EligibleCharacterIds=eligible,RewardKind=character?GuestPouchRewardKind.Character:GuestPouchRewardKind.Resources};
            if(character)opening.CharacterId=GuestProgressionCatalogue.SelectCharacter(eligible,pouch.GroupRoll,pouch.EronyaWeight,pouch.LegacyWeight);
            else {var resource=pouch.Configuration.At(pouch.ResourceRoll);opening.Amounts=new[]{new PlayerMachineAmount{Currency=resource.Currency,Amount=resource.Amount}};}
            return opening;
        }

        internal static bool HasPayload(GuestShopReceipt receipt) => receipt.Case!=null && !string.IsNullOrEmpty(receipt.Case.Id) ||
            receipt.CaseOpening!=null && !string.IsNullOrEmpty(receipt.CaseOpening.PouchId);

        internal static void Validate(GuestShopReceipt receipt,LocalGuestProfile profile,string timestamp)
        {
            var pouch=receipt.Case;var opening=receipt.CaseOpening;var offer=receipt.Offer;
            DateTime acquired;
            if(receipt.RulesVersion!=GuestShopGuarantee.ReceiptRulesVersion || pouch==null || opening==null ||
                !GuestPouchRules.Timestamp(timestamp,out acquired) ||
                pouch.Id!="shop-case-"+receipt.Request.RequestId || pouch.MatchId!=GuestShopRules.Prefix+receipt.Request.RequestId ||
                pouch.Day!=GuestPouchRules.Day(acquired) || pouch.SlotIndex!=-1 || pouch.Kind!=GuestPouchKind.Faction || pouch.WorldId!=offer.WorldId ||
                !string.IsNullOrEmpty(pouch.CharacterId) || pouch.BasicWorldIds==null || pouch.BasicWorldIds.Length!=0 ||
                pouch.CharacterOrder==null || !pouch.CharacterOrder.OrderBy(id=>id,StringComparer.Ordinal).SequenceEqual(offer.CharacterIds.OrderBy(id=>id,StringComparer.Ordinal)) ||
                pouch.CharacterRoll<0 || pouch.CharacterRoll>=10000 || pouch.GroupRoll<0 || pouch.GroupRoll>=10000 ||
                pouch.ResourceRoll<0 || pouch.ResourceRoll>=10000 || !ValidWeights(pouch.EronyaWeight,pouch.LegacyWeight))
                throw new InvalidDataException("Invalid purchased faction case acquisition.");
            try {Configuration(offer,pouch.Configuration);}
            catch(ArgumentException error){throw new InvalidDataException("Invalid purchased faction case resource snapshot.",error);}
            if(receipt.Request.CaseRewardSignature!=Signature(pouch.Configuration,pouch.EronyaWeight,pouch.LegacyWeight) ||
                !pouch.CharacterOrder.Where(receipt.EligibleCharacterIds.Contains).SequenceEqual(receipt.EligibleCharacterIds) ||
                pouch.CharacterOrder.Except(receipt.EligibleCharacterIds).Any(id=>!profile.OwnsCharacter(id)) ||
                receipt.CharacterRoll!=pouch.CharacterRoll || receipt.SelectionIndex!=pouch.ResourceRoll)
                throw new InvalidDataException("Purchased case differs from its confirmed table or opening inventory.");
            var expected=Opening(pouch,receipt.EligibleCharacterIds,receipt.Request.RequestId,timestamp);
            if(JsonUtility.ToJson(opening)!=JsonUtility.ToJson(expected) || receipt.CharacterId!=opening.CharacterId ||
                !LocalGuestProfile.SameAmounts(receipt.RewardAmounts,opening.Amounts))
                throw new InvalidDataException("Purchased case differs from the existing faction-case opening rules.");
        }
    }
}
