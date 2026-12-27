using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;

public sealed class GuestPremiumMapStorageTests
{
    [Test] public void BlockedAtomicReplaceLeavesBalanceIntactAndRetryCommitsOnlyOnce()
    {
        string directory=Path.Combine(Path.GetTempPath(),"GuestPremiumMapStorageTests",Guid.NewGuid().ToString("N"));
        try
        {
            var store=new LocalGuestProfileStore(directory);var profile=store.OpenOrCreate(false);
            var history=Enumerable.Range(1,8).Select(i=>new GuestLegacyDailySaturn {
                Day="2026-11-"+i.ToString("D2"),TableId="small-daily-gift-v2",Amount=5 }).ToArray();
            Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(profile.ProfileId,history).Status);
            string primary=Path.Combine(directory,"guest-profile.json");string before=File.ReadAllText(primary);
            // Permit loading the account but reject replacing the primary file during commit.
            using(var blocked=new FileStream(primary,FileMode.Open,FileAccess.Read,FileShare.Read))
                Assert.Throws<IOException>(()=>store.PurchasePremiumMap("retry-io","lounge",PermanentCurrency.Saturncoins));
            Assert.AreEqual(before,File.ReadAllText(primary));
            Assert.IsFalse(store.Reload().OwnsPremiumMap("lounge"));
            Assert.AreEqual(40,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
            Assert.IsEmpty(Directory.GetFiles(directory,"*.tmp"));
            Assert.AreEqual(GuestMapPurchaseStatus.Purchased,store.PurchasePremiumMap("retry-io","lounge",PermanentCurrency.Saturncoins).Status);
            // A fresh store repeats the same receipt, as after losing the successful response.
            store=new LocalGuestProfileStore(directory);
            Assert.AreEqual(GuestMapPurchaseStatus.AlreadyApplied,store.PurchasePremiumMap("retry-io","lounge",PermanentCurrency.Saturncoins).Status);
            Assert.AreEqual(20,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
            Assert.AreEqual(1,store.Reload().WalletEvents.Count(e=>e.Kind==GuestWalletEventKind.MapPurchase));
        }
        finally
        {
            string root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestPremiumMapStorageTests"))+Path.DirectorySeparatorChar;
            Assert.IsTrue(Path.GetFullPath(directory).StartsWith(root,StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
    }
}
