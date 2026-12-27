using System;
using System.Linq;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class EconomyDiagnosticsTests
{
    [TearDown] public void Cleanup()=>GuestEconomyDiagnostics.ResetSession();
    [Test] public void DiagnosticExportDoesNotExposeIdentityOrRawReceiptAndIdsAreStable()
    {
        var p=new LocalGuestProfile {ProfileId="3ab1c47c02ad4353a87b22cb9982a734",Revision=1};
        p.WalletEvents.Add(new GuestWalletEvent {Id="private-receipt-marker",SourceId="private-source-marker",Kind=GuestWalletEventKind.FreeCredit,
            Amounts=new[]{new PlayerMachineAmount {Currency=PermanentCurrency.Earthcoins,Amount=100}}});
        var first=GuestEconomyDiagnostics.Snapshot(p);var second=GuestEconomyDiagnostics.Snapshot(p);
        CollectionAssert.AreEqual(first.Select(r=>r.EventId),second.Select(r=>r.EventId));
        foreach(var row in first) {
            string json=JsonUtility.ToJson(row);
            Assert.That(json,Does.Not.Contain(p.ProfileId));Assert.That(json,Does.Not.Contain("private-receipt-marker"));Assert.That(json,Does.Not.Contain("private-source-marker"));
        }
        p.ProfileId=Guid.NewGuid().ToString("N");
        CollectionAssert.AreNotEqual(first.Select(r=>r.EventId),GuestEconomyDiagnostics.Snapshot(p).Select(r=>r.EventId));
    }
    [Test] public void DiagnosticsAreOptInAndCannotPreventACommit()
    {
        GuestEconomyDiagnostics.ResetSession();Assert.IsFalse(GuestEconomyDiagnostics.Enabled);
        Assert.DoesNotThrow(()=>GuestEconomyDiagnostics.Committed(null));
    }
}
