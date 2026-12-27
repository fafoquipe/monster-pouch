using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestShopCatalogue
    {
        public string Id;
        public int Version;
        public bool EnabledForLocalPlay;
        public GuestShopOffer[] Offers;
        public void Validate(MatchConfig characters = null)
        {
            if (!GuestShopRules.ValidId(Id) || Version < 1 || Offers == null || Offers.Length == 0 || Offers.Length > 40 ||
                Offers.Any(o=>o==null) || Offers.Select(o=>o.Id).Distinct(StringComparer.Ordinal).Count()!=Offers.Length)
                throw new ArgumentException("Invalid shop catalogue.");
            foreach (var offer in Offers)
            {
                ValidateOffer(offer, characters);
                if(Version>=5)
                {
                    if(offer.Kind==GuestShopOfferKind.ResourcePack)
                    {if(offer.SaturnCost*100<=offer.Resources[0].Amount)throw new ArgumentException("Resource pack creates arbitrage.");}
                    else if(offer.EconomyTable==null||string.IsNullOrEmpty(offer.EconomyTable.Id))throw new ArgumentException("Economy table required for current offers.");
                }
                if(Version>=3&&offer.Kind==GuestShopOfferKind.FactionCase&&offer.CharacterChanceBasisPoints!=GuestProgressionCatalogue.CharacterChanceBasisPoints)
                    throw new ArgumentException("Current faction cases must use current odds.");
            }
        }
        internal static void ValidateOffer(GuestShopOffer offer, MatchConfig characters = null)
        {
            if (offer == null || !GuestShopRules.ValidId(offer.Id) || string.IsNullOrWhiteSpace(offer.NameEs) ||
                string.IsNullOrWhiteSpace(offer.NameEn) || offer.NameEs.Length>80 || offer.NameEn.Length>80 ||
                !Enum.IsDefined(typeof(GuestShopOfferKind),offer.Kind) || offer.RequiredTrophies<0 ||
                offer.EarthCost<0 || offer.SunCost<0 || offer.SaturnCost<1 || offer.EarthCost>1000000000 ||
                offer.SunCost>1000000000 || offer.SaturnCost>1000000000 || offer.CharacterIds==null ||
                offer.Resources==null || offer.Resources.Length==0 || offer.Resources.Length>40 ||
                offer.Resources.Any(r=>r==null || (r.Currency==PermanentCurrency.Saturncoins && offer.Kind!=GuestShopOfferKind.FactionMachine) ||
                    !Enum.IsDefined(typeof(PermanentCurrency),r.Currency) || r.Amount<1 || r.Amount>1000000000 || r.Weight<1 || r.Weight>10000) ||
                offer.Resources.Sum(r=>(long)r.Weight)!=10000 || offer.MaximumCharacterPool<1 ||
                offer.MaximumCharacterPool>(offer.EconomyTable!=null&& !string.IsNullOrEmpty(offer.EconomyTable.Id)||offer.Kind==GuestShopOfferKind.FactionCase?44:3) ||
                offer.ProposedPityAfterAttempts<1 || offer.PityEnabled &&
                    (offer.Kind!=GuestShopOfferKind.FactionMachine || offer.ProposedPityAfterAttempts!=GuestShopGuarantee.Interval))
                throw new ArgumentException("Shop costs/rewards must be explicit; only faction machines may award Saturnkens.");
            if (offer.Kind==GuestShopOfferKind.ResourcePack)
            {
                if (offer.SaturnCost*100<=offer.Resources[0].Amount && offer.EconomyTable!=null&&!string.IsNullOrEmpty(offer.EconomyTable.Id))throw new ArgumentException("Resource arbitrage.");
                if (offer.EarthCost!=0 || offer.SunCost!=0 || offer.CharacterChanceBasisPoints!=0 ||
                    offer.CharacterIds.Length!=0 || offer.Resources.Length!=1 || !string.IsNullOrEmpty(offer.WorldId))
                    throw new ArgumentException("Resource packs use Saturnkens and a fixed resource reward.");
            }
            else
            {
                bool economy=offer.EconomyTable!=null&&!string.IsNullOrEmpty(offer.EconomyTable.Id);
                var world=(economy?EconomyCharacterCatalog.Worlds:GuestEconomyLegacy.Worlds).SingleOrDefault(w=>w.Id==offer.WorldId);
                if (world==null || offer.RequiredTrophies<world.StartTrophies || offer.EarthCost<1 || offer.SunCost<1 ||
                    offer.CharacterChanceBasisPoints<1 || offer.CharacterChanceBasisPoints>10000 || offer.CharacterIds.Length==0 ||
                    offer.CharacterIds.Distinct(StringComparer.Ordinal).Count()!=offer.CharacterIds.Length ||
                    offer.CharacterIds.Any(id=>!world.CharacterIds.Contains(id,StringComparer.Ordinal)))
                    throw new ArgumentException("A faction machine needs its faction pool, unlock progress and both soft costs.");
                if(offer.Kind==GuestShopOfferKind.FactionCase &&
                    (offer.RequiredTrophies!=world.StartTrophies || (offer.CharacterChanceBasisPoints!=GuestProgressionCatalogue.CharacterChanceBasisPoints && offer.CharacterChanceBasisPoints!=GuestProgressionCatalogue.HistoricalFactionCharacterChanceBasisPoints) ||
                    offer.MaximumCharacterPool!=world.CharacterIds.Length ||
                    !offer.CharacterIds.OrderBy(id=>id,StringComparer.Ordinal).SequenceEqual(world.CharacterIds)))
                    throw new ArgumentException("A faction case must use the existing complete faction pool and case character chance.");
                if (characters!=null && offer.CharacterIds.Any(id=>!GuestAbilityCatalogue.KnownCharacter(characters,id) ||
                    characters.Get(id).Tricks==null || characters.Get(id).Tricks.Count()!=3 ||
                    characters.Get(id).Tricks.Any(t=>t==null || string.IsNullOrWhiteSpace(t.Id)) ||
                    characters.Get(id).Tricks.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count()!=3))
                    throw new ArgumentException("Shop characters require three valid Tricks.");
                if(economy)
                {
                    offer.EconomyTable.Validate();
                    if(offer.CharacterCategories==null||offer.CharacterCategories.Length!=offer.CharacterIds.Length||offer.CharacterCategories.Any(c=>c<0||c>3)||
                        offer.MaximumCharacterPool!=offer.CharacterIds.Length||offer.CharacterChanceBasisPoints!=offer.EconomyTable.CharacterBasisPoints||
                        offer.EarthCost!=offer.EconomyTable.EarthCost||offer.SunCost!=offer.EconomyTable.SunCost||offer.SaturnCost!=offer.EconomyTable.SaturnCost||
                        offer.EconomyTable.Machine!=(offer.Kind==GuestShopOfferKind.FactionMachine)||
                        !offer.CharacterIds.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(world.CharacterIds)||
                        characters!=null&&offer.CharacterIds.Where((id,i)=>(int)EconomyCharacterCatalog.CategoryOf(characters.Get(id))!=offer.CharacterCategories[i]).Any())
                        throw new ArgumentException("Economy offer differs from its versioned table or roster.");
                }
            }
        }
        public GuestShopCatalogue Snapshot() => JsonUtility.FromJson<GuestShopCatalogue>(JsonUtility.ToJson(this));
        public string Signature() => GuestShopRules.Digest(JsonUtility.ToJson(this));
    }
    public static class GuestShopRules
    {
        public static bool HasAccess(LocalGuestProfile profile, GuestShopOffer offer)
        {
            if(profile==null||offer==null)return false;
            if(profile.HighestTrophies>=offer.RequiredTrophies)return true;
            if(offer.EconomyTable==null||string.IsNullOrEmpty(offer.EconomyTable.Id)||
                (offer.Kind!=GuestShopOfferKind.FactionCase&&offer.Kind!=GuestShopOfferKind.FactionMachine))return false;
            var world=EconomyCharacterCatalog.Worlds.SingleOrDefault(w=>w.Id==offer.WorldId);
            // A preserved faction right waives its new threshold, never an additional offer restriction.
            return world!=null&&offer.RequiredTrophies==world.StartTrophies&&
                GuestProgressionCatalogue.ReachedWorldIds(profile).Contains(world.Id);
        }
        public const string Prefix="shop-v1:";
        public static bool Reserved(string id)=>id!=null && id.StartsWith(Prefix,StringComparison.Ordinal);
        internal static bool ValidId(string id)=>!string.IsNullOrWhiteSpace(id) && id.Length<=64 &&
            id.All(c=>c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c=='-'||c=='_');
        internal static string Digest(string value)
        {
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","");
        }
        internal static string OfferSignature(GuestShopOffer offer)
        {
            string json=JsonUtility.ToJson(offer);
            if(offer.EconomyTable==null||string.IsNullOrEmpty(offer.EconomyTable.Id))
            {
                var old=Newtonsoft.Json.Linq.JObject.Parse(json);old.Remove("CharacterCategories");old.Remove("EconomyTable");
                json=old.ToString(Newtonsoft.Json.Formatting.None);
            }
            return Digest(json);
        }
        internal static string UnlockId(string walletId)=>walletId+":character";
        internal static bool SameRequest(GuestShopRequest a,GuestShopRequest b)=>a!=null&&b!=null&&a.RequestId==b.RequestId&&
            a.ProfileId==b.ProfileId&&a.OfferId==b.OfferId&&a.CatalogueSignature==b.CatalogueSignature&&
            a.CatalogueVersion==b.CatalogueVersion&&a.ExpectedRevision==b.ExpectedRevision&&a.Payment==b.Payment&&
            string.Equals(a.CaseRewardSignature??string.Empty,b.CaseRewardSignature??string.Empty,StringComparison.Ordinal);
        internal static bool ValidRequest(GuestShopRequest request)=>request!=null&&ValidId(request.RequestId)&&
            !string.IsNullOrWhiteSpace(request.ProfileId)&&request.ProfileId.Length<=64&&ValidId(request.OfferId)&&
            request.CatalogueSignature!=null&&request.CatalogueSignature.Length==64&&request.CatalogueVersion>0&&
            request.ExpectedRevision>=0&&Enum.IsDefined(typeof(GuestShopPayment),request.Payment)&&
            (string.IsNullOrEmpty(request.CaseRewardSignature)||request.CaseRewardSignature.Length==64);
        internal static GuestShopOddsRow[] Odds(GuestShopOffer offer,string[] eligible,bool guaranteed=false)
        {
            int chance=eligible.Length==0?0:guaranteed?10000:offer.CharacterChanceBasisPoints;
            return eligible.Select(id=>new GuestShopOddsRow{CharacterId=id,Numerator=chance,Denominator=10000L*eligible.Length})
                .Concat(offer.Resources.Select(r=>new GuestShopOddsRow{Currency=r.Currency,Amount=r.Amount,
                    Numerator=(10000L-chance)*r.Weight,Denominator=100000000})).ToArray();
        }
        internal static bool SupportedPayment(GuestShopOffer offer,GuestShopPayment payment)=>
            payment==GuestShopPayment.Saturn || payment==GuestShopPayment.EarthAndSun&&offer.Kind==GuestShopOfferKind.FactionMachine ||
            offer.Kind==GuestShopOfferKind.FactionCase&&(payment==GuestShopPayment.Earth||payment==GuestShopPayment.Sun);
        internal static Machines.PlayerMachineAmount[] Costs(GuestShopOffer offer,GuestShopPayment payment)=>
            payment==GuestShopPayment.Saturn?new[]{new Machines.PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=offer.SaturnCost}}:
            payment==GuestShopPayment.Earth?new[]{new Machines.PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=offer.EarthCost}}:
            payment==GuestShopPayment.Sun?new[]{new Machines.PlayerMachineAmount{Currency=PermanentCurrency.Suncoins,Amount=offer.SunCost}}:
            new[]{new Machines.PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=offer.EarthCost},
                new Machines.PlayerMachineAmount{Currency=PermanentCurrency.Suncoins,Amount=offer.SunCost}};
        internal static Machines.PlayerMachineAmount[] NetAmounts(GuestShopReceipt receipt)=>
            Costs(receipt.Offer,receipt.Request.Payment).Select(a=>new Machines.PlayerMachineAmount{Currency=a.Currency,Amount=-a.Amount})
                .Concat(receipt.RewardAmounts).GroupBy(a=>a.Currency).OrderBy(g=>g.Key)
                .Select(g=>new Machines.PlayerMachineAmount{Currency=g.Key,Amount=g.Aggregate(0L,(sum,a)=>checked(sum+a.Amount))}).ToArray();
        internal static GuestShopResource ResourceAt(GuestShopOffer offer,int index)
        {
            if(index<0||index>=10000)throw new ArgumentException("Resource sample is outside its bound.");
            foreach(var resource in offer.Resources){if(index<resource.Weight)return resource;index-=resource.Weight;}
            throw new ArgumentException("Incomplete shop resource distribution.");
        }
    }
}
