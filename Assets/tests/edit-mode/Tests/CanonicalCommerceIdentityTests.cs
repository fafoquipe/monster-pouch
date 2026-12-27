using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    // Prepared synthetic wire guards. This fixture does not exercise Android IAP,
    // signatures, Google credentials, provider grants or a production account.
    public sealed class CanonicalCommerceIdentityTests
    {
        [TestCase(false,true,true,false,false)] // guest ownership cannot override remote absence/debt
        [TestCase(false,true,true,true,true)]
        [TestCase(false,true,false,true,true)] // includes legacy rights recognized by the server
        [TestCase(false,false,true,false,true)] // legitimate local guest
        [TestCase(false,false,false,true,false)] // another authority never grants guest ownership
        [TestCase(true,true,false,false,true)] // caller supplies isolated DEV preview only
        public void PremiumMapAuthority(bool preview,bool canonical,bool guestOwned,bool remoteOwned,bool expected)
        {
            var method=typeof(LocalGameUI).GetMethod("PremiumMapAccess",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null);
            Assert.That(method.Invoke(null,new object[]{preview,canonical,guestOwned,remoteOwned}),Is.EqualTo(expected));
        }
        [TestCase(true,false,false)] // purchase switch closed in canonical context
        [TestCase(true,true,false)]
        [TestCase(false,true,false)]
        [TestCase(false,false,true)]
        public void GuestSpendingRequiresLocalContext(bool canonical,bool configured,bool expected)
        {
            var method=typeof(LocalGameUI).GetMethod("GuestMapPurchaseAllowed",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null);
            Assert.That(method.Invoke(null,new object[]{canonical,configured}),Is.EqualTo(expected));
        }
        [TestCase(false,false,false,false,true)]
        [TestCase(true,false,false,false,false)] // a debt-suspended grant cannot be rescued by guest ownership
        [TestCase(false,true,false,false,false)] // account switch
        [TestCase(false,false,true,false,false)] // expired projection
        [TestCase(false,false,false,true,false)] // grant absent in canonical snapshot
        public void GuestOwnershipCannotRescueUnavailableRemoteMap(bool debt,bool otherAccount,bool expired,bool absent,bool expected)
        {
            var projection=new CommerceInventoryProjection();
            var now=new System.DateTime(2026,12,10,0,0,0,System.DateTimeKind.Utc);
            projection.Apply("playerA",new CommerceInventorySnapshot{
                paidSaturnkens=40,earnedSaturnkens=40,debtSaturnkens=debt?20:0,spendingLocked=debt,
                entitlements=absent?new CommerceEntitlement[0]:new[]{new CommerceEntitlement{id="map:lounge",active=!debt}}
            },now);
            bool remote=projection.Owns(otherAccount?"playerB":"playerA","map:lounge",expired?now.AddSeconds(61):now);
            var method=typeof(LocalGameUI).GetMethod("PremiumMapAccess",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method.Invoke(null,new object[]{false,true,true,remote}),Is.EqualTo(expected));
        }
        [TestCase("canonical-saturnkens-v1", "ugs:playerA", 40L, 40L, "playerA", true)]
        [TestCase("canonical-saturnkens-v1", "ugs:playerA", 0L, 0L, "playerA", true)]
        [TestCase(null, "ugs:playerA", 40L, 40L, "playerA", false)]
        [TestCase("paid-wallet", "ugs:playerA", 40L, 40L, "playerA", false)]
        [TestCase("canonical-saturnkens-v1", "ugs:playerB", 40L, 40L, "playerA", false)]
        [TestCase("canonical-saturnkens-v1", "ugs:playerA", 40L, 80L, "playerA", false)]
        [TestCase("canonical-saturnkens-v1", "ugs:playerA", -1L, -1L, "playerA", false)]
        [TestCase("canonical-saturnkens-v1", "ugs:playerA", 40L, 40L, null, false)]
        [TestCase("canonical-saturnkens-v1", "ugs:playerA", long.MaxValue, long.MaxValue, "playerA", false)]
        public void SnapshotRequiresSameCanonicalAccountAndOneSafeBalance(string authority, string userId, long displayed, long canonical, string owner, bool expected)
        {
            var method = typeof(GooglePlayShopService).GetMethod("IsCanonicalSnapshot", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            Assert.That(method.Invoke(null, new object[] {authority, userId, displayed, canonical, owner}), Is.EqualTo(expected));
        }
    }
}
