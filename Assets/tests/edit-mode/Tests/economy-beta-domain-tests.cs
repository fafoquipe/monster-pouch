using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Machines;
using NUnit.Framework;
using UnityEngine;

public sealed class EconomyBetaDomainTests
{
    string directory;
    MatchConfig characters;
    GuestEconomyConfig economy;
    GuestShopCatalogue shop;
    LocalGuestProfileStore store;
    DateTime utc=new DateTime(2026,12,2,12,0,0,DateTimeKind.Utc);
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"EconomyBetaDomainTests",Guid.NewGuid().ToString("N"));
        characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        economy=GuestEconomyConfig.LoadDefault();shop=economy.CreateShopCatalogue(characters);
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(characters,"cael"));
        store.CreditFreeCurrency("test-earth","test",PermanentCurrency.Earthcoins,100000);
        store.CreditFreeCurrency("test-sun","test",PermanentCurrency.Suncoins,100000);
    }
    [TearDown] public void Cleanup()
    {
        UnityEngine.Object.DestroyImmediate(characters);
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EconomyBetaDomainTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void AssertNativeReceiptRoundTrip(LocalGuestProfile original)
    {
        var rehydrated=JsonUtility.FromJson<LocalGuestProfile>(JsonUtility.ToJson(original));
        Assert.DoesNotThrow(rehydrated.Validate,"Native serialization must preserve accepted receipt decisions.");
        var read=typeof(LocalGuestProfileStore).GetMethod("Read",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        try{var disk=(LocalGuestProfile)read.Invoke(null,new object[]{Path.Combine(directory,"guest-profile.json")});Assert.AreEqual(original.Revision,disk.Revision);}
        catch(System.Reflection.TargetInvocationException e){Assert.Fail(e.InnerException.ToString());}
    }
    [Test] public void ConfigurationRejectsArbitrageAndWrongTotals()
    {
        var copy=economy.Snapshot();copy.ResourcePackSaturnCost=6;Assert.Throws<ArgumentException>(()=>copy.Validate());
        copy=economy.Snapshot();copy.Table("faction").EarthCost=500;Assert.Throws<ArgumentException>(()=>copy.Validate());
        copy=economy.Snapshot();copy.Table("general").Weights[0]++;Assert.Throws<ArgumentException>(()=>copy.Validate());
    }
    [Test] public void ExhaustedPouchTypeBecomesOnlyResources()
    {
        var table=economy.Table("general");var pool=new[]{new GuestEconomyCharacter{Id="eron",Category=0},new GuestEconomyCharacter{Id="monster",Category=3}};
        var prize=GuestEconomyResolver.Resolve(table,pool,new[]{"monster"},0,9999,9999,0);
        Assert.IsNull(prize.CharacterId);Assert.AreEqual(PermanentCurrency.Suncoins,prize.Amounts.Single().Currency);
        Assert.AreEqual(300,prize.Amounts.Single().Amount);
        var odds=GuestEconomyResolver.Odds(table,pool,new[]{"monster"});
        Assert.AreEqual(.08m,odds.Where(r=>r.CharacterId!=null).Sum(r=>r.Percentage));
        Assert.AreEqual(100m,odds.Sum(r=>r.Percentage));
    }
    [Test] public void FifthRemainsGuaranteedAfterCharactersOnFirstAndThird()
    {
        for(int i=0;i<5;i++)
        {
            var quote=store.PreviewShop(characters,shop,"faction-naturalis");
            Assert.AreEqual(GuestShopStatus.Ready,quote.Status);
            if(i==4)Assert.IsTrue(quote.CharacterGuaranteed);
            var result=store.PurchaseShopCore(characters,shop,quote.Request("spin-"+i,GuestShopPayment.EarthAndSun),
                bound=>i==0||i==2?0:bound-1);
            Assert.AreEqual(GuestShopStatus.Committed,result.Status);
            AssertNativeReceiptRoundTrip(result.Profile);
            if(i==0||i==2||i==4)Assert.IsNotNull(result.Receipt.ShopReceipt.CharacterId);
        }
        Assert.AreEqual(0,GuestShopGuarantee.AttemptsInCycle(store.Reload(),"faction-naturalis"));
    }
    [Test] public void CaseEarthPaymentDoesNotDebitSunAndRetryDoesNotSpend()
    {
        var quote=store.PreviewShop(characters,shop,"case-naturalis");var before=store.Reload();
        var request=quote.Request("case-one",GuestShopPayment.Earth);
        var result=store.PurchaseShopCore(characters,shop,request,bound=>bound-1);
        Assert.AreEqual(GuestShopStatus.Committed,result.Status);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)-750,result.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+750,result.Profile.FreeBalance(PermanentCurrency.Suncoins));
        AssertNativeReceiptRoundTrip(result.Profile);
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,store.PurchaseShop(characters,shop,request).Status);
        Assert.AreEqual(result.Profile.Revision,store.Reload().Revision);
    }
    [Test] public void FixedRewardAndClosedPouchAreIndependentAndOpeningRetriesAreReadOnly()
    {
        var grant=store.GrantEconomyReward(characters,economy,"test-challenge-3",new[]{
            new PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=100},
            new PlayerMachineAmount{Currency=PermanentCurrency.Suncoins,Amount=100}},
            new[]{new GuestEconomyPouchSpec{ProductId="general"}},utc);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,grant.Status);Assert.AreEqual(1,grant.Profile.EconomyPouches.Count);
        Assert.AreEqual(0,grant.Profile.EconomyOpenings.Count);
        string id=grant.Profile.EconomyPouches.Single().Instance.Id;
        var opening=store.OpenEconomyPouch(characters,id,"opening-one",utc);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,opening.Status);
        AssertNativeReceiptRoundTrip(opening.Profile);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,store.OpenEconomyPouch(characters,id,"different-id",utc).Status);
        Assert.AreEqual(opening.Profile.Revision,store.Reload().Revision);
    }
    [Test] public void FailedPurchaseLeavesWalletCounterAndRevisionUnchanged()
    {
        var expensive=shop.Snapshot();var offer=expensive.Offers.Single(o=>o.Id=="faction-naturalis");
        // A stale quote is rejected before a random provider can run.
        var quote=store.PreviewShop(characters,shop,offer.Id);var req=quote.Request("stale",GuestShopPayment.EarthAndSun);
        req.ExpectedRevision++;string before=JsonUtility.ToJson(store.Reload());
        Assert.AreEqual(GuestShopStatus.Conflict,store.PurchaseShopCore(characters,shop,req,_=>throw new Exception("RNG must not run")).Status);
        Assert.AreEqual(before,JsonUtility.ToJson(store.Reload()));
    }
}
