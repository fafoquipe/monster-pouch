using System;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class CommerceInventoryProjectionTests
    {
        static readonly DateTime Now = new DateTime(2026,11,27,12,0,0,DateTimeKind.Utc);
        static CommerceInventorySnapshot Snapshot() => new CommerceInventorySnapshot {
            paidSaturnkens=20, entitlements=new[]{new CommerceEntitlement{id="map:lounge",active=true}}
        };
        [Test] public void OwnerAndExpiryMustMatchAndCannotSpendBeyondServerBalance()
        {
            var view=new CommerceInventoryProjection();view.Apply("owner",Snapshot(),Now);
            Assert.That(view.Owns("owner","map:lounge",Now),Is.True);
            Assert.That(view.Owns("other","map:lounge",Now),Is.False);
            Assert.That(view.Owns("owner","map:lounge",Now.AddSeconds(60)),Is.False);
            Assert.That(view.CanSpend("owner",20,Now),Is.True);
            Assert.That(view.CanSpend("owner",21,Now),Is.False);
            Assert.That(view.CanSpend("owner",0,Now),Is.False);
        }
        [Test] public void RefundDebtBlocksSpendingAndPaidEntitlements()
        {
            var snapshot=Snapshot();snapshot.spendingLocked=true;snapshot.debtSaturnkens=20;snapshot.entitlements[0].active=false;
            var view=new CommerceInventoryProjection();view.Apply("owner",snapshot,Now);
            Assert.That(view.Owns("owner","map:lounge",Now),Is.False);
            Assert.That(view.CanSpend("owner",1,Now),Is.False);
        }
        [Test] public void SnapshotIsCopiedAndClearRemovesAllOwnership()
        {
            var input=Snapshot();var view=new CommerceInventoryProjection();view.Apply("owner",input,Now);
            input.paidSaturnkens=9999;input.entitlements[0].id="map:casino-night";
            Assert.That(view.Owns("owner","map:lounge",Now),Is.True);
            Assert.That(view.CanSpend("owner",21,Now),Is.False);
            view.Clear();Assert.That(view.Owns("owner","map:lounge",Now),Is.False);
        }
        [Test] public void UnknownExpiredOtherOwnerAndSuspendedOwnershipNeverAllowLocalRepurchase()
        {
            var view=new CommerceInventoryProjection();
            Assert.That(view.CanPurchaseLocally("owner","map:lounge",Now),Is.False);
            view.Apply("owner",Snapshot(),Now);
            Assert.That(view.CanPurchaseLocally("owner","map:lounge",Now),Is.False);
            Assert.That(view.CanPurchaseLocally("owner","map:casino-night",Now),Is.True);
            Assert.That(view.CanPurchaseLocally("other","map:casino-night",Now),Is.False);
            Assert.That(view.CanPurchaseLocally("owner","map:casino-night",Now.AddSeconds(60)),Is.False);
            var refunded=Snapshot();refunded.spendingLocked=true;refunded.debtSaturnkens=20;refunded.entitlements[0].active=false;
            view.Apply("owner",refunded,Now);
            Assert.That(view.Known("owner",Now),Is.True);
            Assert.That(view.CanPurchaseLocally("owner","map:lounge",Now),Is.False);
            view.Clear();Assert.That(view.Known("owner",Now),Is.False);
        }
        [Test] public void UnknownDuplicateNegativeAndInconsistentInventoryFailsClosed()
        {
            var view=new CommerceInventoryProjection();
            var value=Snapshot();value.entitlements[0].id="grant:anything";
            Assert.Throws<InvalidOperationException>(()=>view.Apply("owner",value,Now));
            value=Snapshot();value.entitlements=new[]{value.entitlements[0],value.entitlements[0]};
            Assert.Throws<InvalidOperationException>(()=>view.Apply("owner",value,Now));
            value=Snapshot();value.paidSaturnkens=-1;
            Assert.Throws<InvalidOperationException>(()=>view.Apply("owner",value,Now));
            value=Snapshot();value.spendingLocked=true;value.debtSaturnkens=1;
            Assert.Throws<InvalidOperationException>(()=>view.Apply("owner",value,Now));
        }
    }
}
