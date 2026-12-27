using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed class GuestCharacterSkinDefinition
    {
        public string EntitlementId { get; }
        public string CharacterId { get; }
        public bool RequiresFinalTrophies { get; }
        public long Price { get; }
        internal GuestCharacterSkinDefinition(string entitlementId,string characterId,bool requiresFinalTrophies=false,long price=40)
        { EntitlementId=entitlementId;CharacterId=characterId;RequiresFinalTrophies=requiresFinalTrophies;Price=price; }
    }
    public enum GuestCharacterSkinEligibility { Eligible, UnknownSkin, CharacterRequired, TrophyMilestoneRequired }

    /// <summary>Closed, pure policy shared by presentation and the local earned-wallet adapter.</summary>
    public static class GuestCharacterSkins
    {
        public const long LegacyPrice=40;
        public const string LegacyApproval="approved-character-skins-v1-2026-12-10";
        public const string Approval="approved-character-skins-v2-2026-12-10";
        public static bool KnownApproval(string source)=>source==Approval||source==LegacyApproval;
        public static long ReceiptPrice(string source,GuestCharacterSkinDefinition definition)=>source==LegacyApproval?LegacyPrice:definition.Price;
        public const string Prefix="skin-buy:";
        public static IReadOnlyList<GuestCharacterSkinDefinition> All { get; }=Array.AsReadOnly(new[]{
            new GuestCharacterSkinDefinition("skin:pombu-dragon","popow",true,60),
            new GuestCharacterSkinDefinition("skin:bugrum-santa-claus","bugaloo"),
            new GuestCharacterSkinDefinition("skin:floru-christmas-tree","flo"),
            new GuestCharacterSkinDefinition("skin:brol-decorated","arboreo"),
            new GuestCharacterSkinDefinition("skin:wudo-nutcracker","kayon",false,60)
        });
        public static bool TryGet(string entitlementId,out GuestCharacterSkinDefinition definition)
        { definition=All.FirstOrDefault(d=>d.EntitlementId==entitlementId);return definition!=null; }
        public static bool Known(string entitlementId)=>TryGet(entitlementId,out _);
        public static bool Reserved(string id)=>id!=null&&id.StartsWith(Prefix,StringComparison.Ordinal);
        public static bool ValidRequestId(string id)=>id!=null&&id.Length>=16&&id.Length<=100&&
            id.All(c=>c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c=='_'||c=='-');
        public static GuestCharacterSkinEligibility Evaluate(string entitlementId,bool characterOwned,long highestTrophies)
        {
            if(!TryGet(entitlementId,out var definition))return GuestCharacterSkinEligibility.UnknownSkin;
            if(!characterOwned)return GuestCharacterSkinEligibility.CharacterRequired;
            return definition.RequiresFinalTrophies&&highestTrophies<GuestProgressionCatalogue.FinalTrophies?
                GuestCharacterSkinEligibility.TrophyMilestoneRequired:GuestCharacterSkinEligibility.Eligible;
        }
    }
    public enum GuestCharacterSkinPurchaseStatus
    { Purchased, AlreadyApplied, AlreadyOwned, InsufficientFunds, InvalidRequest, MissingProfile, RecoveryRequired, Conflict, ProfileMismatch, CharacterRequired, TrophyMilestoneRequired }
    public sealed class GuestCharacterSkinPurchaseResult
    {
        public GuestCharacterSkinPurchaseStatus Status;
        public LocalGuestProfile Profile;
    }
    public sealed partial class LocalGuestProfile
    {
        // No separate ownership flag. The debit and entitlement are one durable local receipt.
        // This device-local evidence must never authorize a remote economic operation.
        public bool OwnsCharacterSkin(string entitlementId)=>GuestCharacterSkins.TryGet(entitlementId,out var definition)&&
            OwnsCharacter(definition.CharacterId)&&WalletEvents!=null&&WalletEvents.Any(e=>e!=null&&
                e.Kind==GuestWalletEventKind.CharacterSkinPurchase&&e.SkinId==entitlementId&&e.SkinProfileId==ProfileId);

        void UpgradeCharacterSkinSchema(int originalVersion)
        {
            if(originalVersion>=1&&originalVersion<=16&&WalletEvents!=null&&WalletEvents.Any(e=>e!=null&&
                (e.Kind==GuestWalletEventKind.CharacterSkinPurchase||!string.IsNullOrEmpty(e.SkinId)||
                !string.IsNullOrEmpty(e.SkinProfileId)||GuestCharacterSkins.Reserved(e.Id)||GuestCharacterSkins.KnownApproval(e.SourceId))))
                throw new InvalidDataException("An older guest cannot contain character skin purchase metadata.");
        }
        void ValidateCharacterSkinPurchase(GuestWalletEvent entry,Dictionary<PermanentCurrency,long> balances)
        {
            balances.TryGetValue(PermanentCurrency.Saturncoins,out long available);
            if(!GuestCharacterSkins.TryGet(entry.SkinId,out var definition)||
                !GuestCharacterSkins.Reserved(entry.Id)||!GuestCharacterSkins.ValidRequestId(entry.Id.Substring(GuestCharacterSkins.Prefix.Length))||
                !GuestCharacterSkins.KnownApproval(entry.SourceId)||entry.SkinProfileId!=ProfileId||entry.CharacterId!=definition.CharacterId||
                GuestCharacterSkins.Evaluate(entry.SkinId,OwnsCharacter(definition.CharacterId),HighestTrophies)!=GuestCharacterSkinEligibility.Eligible||
                entry.PermanentPolicyVersion!=0||HasMachinePayload(entry)||HasShopPayload(entry)||
                !string.IsNullOrEmpty(entry.MapId)||!string.IsNullOrEmpty(entry.AbilityId)||
                entry.Amounts.Length!=1||entry.Amounts[0].Currency!=PermanentCurrency.Saturncoins||
                entry.Amounts[0].Amount!=-GuestCharacterSkins.ReceiptPrice(entry.SourceId,definition)||available<GuestCharacterSkins.ReceiptPrice(entry.SourceId,definition)||
                WalletEvents.Count(e=>e!=null&&e.Kind==GuestWalletEventKind.CharacterSkinPurchase&&e.SkinId==entry.SkinId)!=1)
                throw new InvalidDataException("Character skins require one owned-character Saturnkens purchase receipt.");
        }
    }
    public sealed partial class LocalGuestProfileStore
    {
        /// <summary>Spends historical earned/local Saturnkens only. IO failures propagate; retry the same request after reloading.</summary>
        public GuestCharacterSkinPurchaseResult PurchaseCharacterSkin(string expectedProfileId,string requestId,string entitlementId,PermanentCurrency currency)
        {
            if(!Guid.TryParseExact(expectedProfileId,"N",out _)||!GuestCharacterSkins.ValidRequestId(requestId)||
                !GuestCharacterSkins.TryGet(entitlementId,out var definition)||currency!=PermanentCurrency.Saturncoins)
                return SkinResult(GuestCharacterSkinPurchaseStatus.InvalidRequest);
            using(Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery)return SkinResult(GuestCharacterSkinPurchaseStatus.RecoveryRequired);
                if(profile==null)return SkinResult(GuestCharacterSkinPurchaseStatus.MissingProfile);
                // Bind the confirmation to the identity shown when it was opened.
                if(profile.ProfileId!=expectedProfileId)return SkinResult(GuestCharacterSkinPurchaseStatus.ProfileMismatch);
                string id=GuestCharacterSkins.Prefix+requestId;
                var previous=profile.WalletEvents.FirstOrDefault(e=>e.Id==id);
                if(previous!=null)return SkinResult(previous.Kind==GuestWalletEventKind.CharacterSkinPurchase&&previous.SkinId==entitlementId?
                    GuestCharacterSkinPurchaseStatus.AlreadyApplied:GuestCharacterSkinPurchaseStatus.Conflict,profile);
                if(profile.OwnsCharacterSkin(entitlementId))return SkinResult(GuestCharacterSkinPurchaseStatus.AlreadyOwned,profile);
                var eligibility=GuestCharacterSkins.Evaluate(entitlementId,profile.OwnsCharacter(definition.CharacterId),profile.HighestTrophies);
                if(eligibility!=GuestCharacterSkinEligibility.Eligible)return SkinResult(eligibility==GuestCharacterSkinEligibility.CharacterRequired?
                    GuestCharacterSkinPurchaseStatus.CharacterRequired:GuestCharacterSkinPurchaseStatus.TrophyMilestoneRequired,profile);
                if(profile.FreeBalance(currency)<definition.Price)return SkinResult(GuestCharacterSkinPurchaseStatus.InsufficientFunds,profile);
                var next=CloneVending(profile);
                next.WalletEvents.Add(new GuestWalletEvent {
                    Id=id,SourceId=GuestCharacterSkins.Approval,TimestampUtc=DateTime.UtcNow.ToString("O"),
                    Kind=GuestWalletEventKind.CharacterSkinPurchase,SkinId=entitlementId,SkinProfileId=profile.ProfileId,CharacterId=definition.CharacterId,
                    Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=-definition.Price}}
                });
                next.Revision=checked(next.Revision+1);
                Save(next);
                return SkinResult(GuestCharacterSkinPurchaseStatus.Purchased,next);
            }
        }
        static GuestCharacterSkinPurchaseResult SkinResult(GuestCharacterSkinPurchaseStatus status,LocalGuestProfile profile=null)=>
            new GuestCharacterSkinPurchaseResult{Status=status,Profile=profile};
    }
}
