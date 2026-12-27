using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Machines;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestPremiumMapTests
{
    string directory; LocalGuestProfileStore store;
    [Serializable] sealed class Envelope { public int Version=1; public string Payload,Sha256; }
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"GuestPremiumMapTests",Guid.NewGuid().ToString("N"));
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
    }
    [TearDown] public void Cleanup()
    {
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestPremiumMapTests"))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    string Primary=>Path.Combine(directory,"guest-profile.json");
    void Persist(LocalGuestProfile p)
    {
        p.Validate();string payload=JsonUtility.ToJson(p);
        using(var hash=SHA256.Create())File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope{Payload=payload,Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","")}));
    }
    void Credit(long amount)
    {
        // Historical positive balance fixture only; production offers no new free Saturnkens grant.
        var p=store.Reload();p.WalletEvents.Add(new GuestWalletEvent{Id="historical-credit",SourceId="historical",TimestampUtc=DateTime.UtcNow.ToString("O"),Kind=GuestWalletEventKind.FreeCredit,
            Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=amount}}});p.Revision++;Persist(p);
    }
    [Test] public void MapsAreIndependentAndOwnershipDebitAndRetryPersist()
    {
        Credit(50);Assert.IsFalse(store.Reload().OwnsPremiumMap("lounge"));
        Assert.AreEqual(GuestMapPurchaseStatus.Purchased,store.PurchasePremiumMap("one","lounge",PermanentCurrency.Saturncoins).Status);
        var p=new LocalGuestProfileStore(directory).Reload();Assert.IsTrue(p.OwnsPremiumMap("lounge"));Assert.IsFalse(p.OwnsPremiumMap("casino-night"));Assert.AreEqual(30,p.FreeBalance(PermanentCurrency.Saturncoins));
        string saved=File.ReadAllText(Primary);
        Assert.AreEqual(GuestMapPurchaseStatus.AlreadyApplied,store.PurchasePremiumMap("one","lounge",PermanentCurrency.Saturncoins).Status);
        Assert.AreEqual(GuestMapPurchaseStatus.AlreadyOwned,store.PurchasePremiumMap("another","lounge",PermanentCurrency.Saturncoins).Status);Assert.AreEqual(saved,File.ReadAllText(Primary));
        Assert.AreEqual(GuestMapPurchaseStatus.Conflict,store.PurchasePremiumMap("one","casino-night",PermanentCurrency.Saturncoins).Status);
        Assert.AreEqual(GuestMapPurchaseStatus.Purchased,store.PurchasePremiumMap("two","casino-night",PermanentCurrency.Saturncoins).Status);Assert.AreEqual(10,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    [TestCase(PermanentCurrency.Earthcoins)] [TestCase(PermanentCurrency.Suncoins)]
    public void WrongCurrencyNeverWrites(PermanentCurrency currency)
    {
        Credit(50);string before=File.ReadAllText(Primary);Assert.AreEqual(GuestMapPurchaseStatus.InvalidRequest,store.PurchasePremiumMap("bad","lounge",currency).Status);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void InsufficientBalanceAndFreeRewardCannotGrantMap()
    {
        Credit(19);string before=File.ReadAllText(Primary);Assert.AreEqual(GuestMapPurchaseStatus.InsufficientFunds,store.PurchasePremiumMap("poor","lounge",PermanentCurrency.Saturncoins).Status);Assert.AreEqual(before,File.ReadAllText(Primary));
        var p=store.Reload();p.WalletEvents[0].MapId="lounge";Assert.Throws<InvalidDataException>(()=>p.Validate());
    }
    [Test] public void TamperedMapCurrencyPriceAndDuplicatesAreRejected()
    {
        Credit(60);store.PurchasePremiumMap("one","lounge",PermanentCurrency.Saturncoins);
        var p=store.Reload();var e=p.WalletEvents.Last();e.Amounts[0].Amount=-1;Assert.Throws<InvalidDataException>(()=>p.Validate());e.Amounts[0].Amount=-20;
        e.Amounts[0].Currency=PermanentCurrency.Earthcoins;Assert.Throws<InvalidDataException>(()=>p.Validate());e.Amounts[0].Currency=PermanentCurrency.Saturncoins;
        var duplicate=JsonUtility.FromJson<GuestWalletEvent>(JsonUtility.ToJson(e));duplicate.Id="map-buy:duplicate";p.WalletEvents.Add(duplicate);Assert.Throws<InvalidDataException>(()=>p.Validate());
    }
}
