using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    public static class GuestPremiumMaps
    {
        public const long Price = 20;
        public const string Approval = "approved-premium-maps-2026-11-24";
        public const string Prefix = "map-buy:";
        public static bool Known(string id) => id == "lounge" || id == "casino-night";
        public static bool Reserved(string id) => id != null && id.StartsWith(Prefix, StringComparison.Ordinal);
    }
    public enum GuestMapPurchaseStatus { Purchased, AlreadyApplied, AlreadyOwned, InsufficientFunds, InvalidRequest, MissingProfile, RecoveryRequired, Conflict }
    public sealed class GuestMapPurchaseResult
    {
        public GuestMapPurchaseStatus Status;
        public LocalGuestProfile Profile;
    }
    public sealed partial class LocalGuestProfile
    {
        // Ownership is derived from the same durable receipt as the debit. Preview and trophy progress never grant it.
        public bool OwnsPremiumMap(string mapId) => GuestPremiumMaps.Known(mapId) && WalletEvents != null &&
            WalletEvents.Any(e => e.Kind == GuestWalletEventKind.MapPurchase && e.MapId == mapId);
        void ValidateMapPurchase(GuestWalletEvent entry, Dictionary<PermanentCurrency,long> balances)
        {
            balances.TryGetValue(PermanentCurrency.Saturncoins, out long available);
            if (!GuestPremiumMaps.Known(entry.MapId) || !GuestPremiumMaps.Reserved(entry.Id) ||
                entry.Id.Length <= GuestPremiumMaps.Prefix.Length || entry.SourceId != GuestPremiumMaps.Approval ||
                entry.PermanentPolicyVersion != 0 || HasMachinePayload(entry) || HasShopPayload(entry) ||
                !string.IsNullOrEmpty(entry.CharacterId) || !string.IsNullOrEmpty(entry.AbilityId) ||
                entry.Amounts.Length != 1 || entry.Amounts[0].Currency != PermanentCurrency.Saturncoins ||
                entry.Amounts[0].Amount != -GuestPremiumMaps.Price || available < GuestPremiumMaps.Price ||
                WalletEvents.Count(e => e.Kind == GuestWalletEventKind.MapPurchase && e.MapId == entry.MapId) != 1)
                throw new InvalidDataException("Premium maps require one independent Saturnkens purchase receipt.");
        }
    }
    public sealed partial class LocalGuestProfileStore
    {
        public GuestMapPurchaseResult PurchasePremiumMap(string requestId, string mapId, PermanentCurrency currency)
        {
            if (!VendingId(requestId, 100) || GuestPremiumMaps.Reserved(requestId) ||
                !GuestPremiumMaps.Known(mapId) || currency != PermanentCurrency.Saturncoins)
                return MapResult(GuestMapPurchaseStatus.InvalidRequest);
            using (Lock())
            {
                var profile = LoadExisting();
                if (NeedsRecovery) return MapResult(GuestMapPurchaseStatus.RecoveryRequired);
                if (profile == null) return MapResult(GuestMapPurchaseStatus.MissingProfile);
                string id = GuestPremiumMaps.Prefix + requestId;
                var previous = profile.WalletEvents.FirstOrDefault(e => e.Id == id);
                if (previous != null) return MapResult(previous.Kind == GuestWalletEventKind.MapPurchase && previous.MapId == mapId ?
                    GuestMapPurchaseStatus.AlreadyApplied : GuestMapPurchaseStatus.Conflict, profile);
                if (profile.OwnsPremiumMap(mapId)) return MapResult(GuestMapPurchaseStatus.AlreadyOwned, profile);
                if (profile.FreeBalance(currency) < GuestPremiumMaps.Price) return MapResult(GuestMapPurchaseStatus.InsufficientFunds, profile);
                var next = CloneVending(profile);
                next.WalletEvents.Add(new GuestWalletEvent {
                    Id = id, SourceId = GuestPremiumMaps.Approval, TimestampUtc = DateTime.UtcNow.ToString("O"),
                    Kind = GuestWalletEventKind.MapPurchase, MapId = mapId,
                    Amounts = new[] { new PlayerMachineAmount { Currency = PermanentCurrency.Saturncoins, Amount = -GuestPremiumMaps.Price } }
                });
                next.Revision = checked(next.Revision + 1);
                Save(next);
                return MapResult(GuestMapPurchaseStatus.Purchased, next);
            }
        }
        static GuestMapPurchaseResult MapResult(GuestMapPurchaseStatus status, LocalGuestProfile profile = null) =>
            new GuestMapPurchaseResult { Status = status, Profile = profile };
    }
}
