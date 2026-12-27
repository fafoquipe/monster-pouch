using System;
using System.Linq;

namespace MonsterPouch.Local
{
    [Serializable] public sealed class CommerceEntitlement { public string id; public bool active; }
    [Serializable] public class CommerceInventorySnapshot
    {
        public string authority, userId;
        public long paidSaturnkens, earnedSaturnkens, debtSaturnkens;
        public bool spendingLocked;
        public CommerceEntitlement[] entitlements;
    }
    [Serializable] public sealed class CommerceSpendRequest { public string requestId, offerId; }
    [Serializable] public sealed class CommerceSpendResult : CommerceInventorySnapshot
    {
        public string status, requestId, offerId, entitlementId;
        public long debitedSaturnkens;
    }
    // A short-lived view only. Never serialized into the local progression wallet.
    public sealed class CommerceInventoryProjection
    {
        string owner;
        DateTime expires;
        CommerceInventorySnapshot snapshot;
        public void Apply(string account, CommerceInventorySnapshot value, DateTime now)
        {
            if (string.IsNullOrEmpty(account) || value == null || value.paidSaturnkens < 0 || value.debtSaturnkens < 0 ||
                value.entitlements == null || value.entitlements.Length > 100 ||
                value.entitlements.Any(e => e == null || (e.id != "map:lounge" && e.id != "map:casino-night")) ||
                value.spendingLocked != (value.debtSaturnkens > 0) ||
                value.entitlements.Select(e => e.id).Distinct(StringComparer.Ordinal).Count() != value.entitlements.Length ||
                value.spendingLocked && value.entitlements.Any(e => e.active))
                { Clear(); throw new InvalidOperationException("Invalid commerce inventory."); }
            owner = account;
            snapshot = new CommerceInventorySnapshot { paidSaturnkens = value.paidSaturnkens,
                debtSaturnkens = value.debtSaturnkens, spendingLocked = value.spendingLocked,
                entitlements = value.entitlements.Select(e => new CommerceEntitlement { id = e.id, active = e.active }).ToArray() };
            expires = now.AddSeconds(60);
        }
        public bool Known(string account, DateTime now) => snapshot != null && owner == account && now < expires;
        public bool CanPurchaseLocally(string account, string id, DateTime now) => Known(account, now) &&
            !snapshot.entitlements.Any(e => e.id == id);
        bool Valid(string account, DateTime now) => Known(account, now) && !snapshot.spendingLocked;
        public bool Owns(string account, string id, DateTime now) => Valid(account, now) && snapshot.entitlements.Any(e => e.id == id && e.active);
        public bool CanSpend(string account, long amount, DateTime now) => amount > 0 && Valid(account, now) && snapshot.paidSaturnkens >= amount;
        public void Clear() { owner = null; snapshot = null; expires = default(DateTime); }
    }
}
