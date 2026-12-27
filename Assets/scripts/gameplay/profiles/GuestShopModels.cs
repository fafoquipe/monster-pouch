using System;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    public enum GuestShopOfferKind { FactionMachine = 0, ResourcePack = 1, FactionCase = 2 }
    public enum GuestShopPayment { EarthAndSun = 0, Saturn = 1, Earth = 2, Sun = 3 }
    public enum GuestShopStatus { Ready, Committed, AlreadyApplied, Conflict, InsufficientFunds, Locked,
        InvalidRequest, NeedsConfiguration, MissingProfile, StarterRequired, LegacyUnavailable, RecoveryRequired, NoEligibleCharacters }
    [Serializable] public sealed class GuestShopResource
    {
        public PermanentCurrency Currency;
        public long Amount;
        public int Weight;
    }
    [Serializable] public sealed class GuestShopOffer
    {
        public string Id, NameEs, NameEn, WorldId;
        public GuestShopOfferKind Kind;
        public int RequiredTrophies, CharacterChanceBasisPoints, MaximumCharacterPool=3, ProposedPityAfterAttempts=10;
        public bool PityEnabled;
        public long EarthCost, SunCost, SaturnCost;
        public string[] CharacterIds = Array.Empty<string>();
        public int[] CharacterCategories = Array.Empty<int>();
        public GuestEconomyTable EconomyTable;
        public GuestShopResource[] Resources = Array.Empty<GuestShopResource>();
    }
    [Serializable] public sealed class GuestShopRequest
    {
        public string RequestId, ProfileId, OfferId, CatalogueSignature, CaseRewardSignature;
        public int CatalogueVersion;
        public long ExpectedRevision;
        public GuestShopPayment Payment;
    }
    [Serializable] public sealed class GuestShopReceipt
    {
        public GuestShopRequest Request;
        public GuestShopOffer Offer;
        public string OfferSignature;
        public string[] EligibleCharacterIds;
        public int CharacterRoll, SelectionIndex;
        public string CharacterId;
        public PlayerMachineAmount[] RewardAmounts;
        // Zero preserves historical random-only receipts. New transactions use V1.
        public int RulesVersion, MachineAttemptInCycle;
        public int EconomyTypeRoll;
        public bool GuaranteedCharacter;
        public GuestPouchInstance Case;
        public GuestPouchOpenReceipt CaseOpening;
    }
    public sealed class GuestShopOddsRow
    {
        public string CharacterId;
        public PermanentCurrency Currency;
        public long Amount;
        public long Numerator, Denominator;
        public decimal Percentage => Denominator == 0 ? 0 : 100m * Numerator / Denominator;
    }
    public sealed class GuestShopQuote
    {
        public GuestShopStatus Status;
        public string Reason, ProfileId, CatalogueSignature;
        public int CatalogueVersion;
        public long Revision;
        public GuestShopOffer Offer;
        public string[] EligibleCharacterIds;
        public GuestShopOddsRow[] Odds = Array.Empty<GuestShopOddsRow>();
        public GuestShopOddsRow[] NominalOdds = Array.Empty<GuestShopOddsRow>();
        public bool PoolExhausted;
        public int MachineAttemptsInCycle, DrawsUntilGuaranteedCharacter;
        public bool CharacterGuaranteed;
        public string CaseRewardSignature;
        public GuestPouchRoomConfiguration CaseConfiguration;
        public int EronyaWeight, LegacyWeight;
        public GuestShopRequest Request(string requestId, GuestShopPayment payment) => new GuestShopRequest {
            RequestId=requestId, ProfileId=ProfileId, OfferId=Offer.Id, CatalogueSignature=CatalogueSignature,
            CatalogueVersion=CatalogueVersion, ExpectedRevision=Revision, Payment=payment, CaseRewardSignature=CaseRewardSignature
        };
    }
    public sealed class GuestShopResult
    {
        public GuestShopStatus Status;
        public string Reason;
        public LocalGuestProfile Profile;
        public GuestWalletEvent Receipt;
    }
}
