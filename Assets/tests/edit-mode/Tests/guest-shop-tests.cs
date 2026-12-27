using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestShopTests
{
    string directory;LocalGuestProfileStore store;MatchConfig characters;GuestShopCatalogue catalogue;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    [Serializable] sealed class Envelope {public int Version=1;public string Payload,Sha256;}
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"GuestShopTests",Guid.NewGuid().ToString("N"));
#if ERONYA_OFFLINE_HARNESS
        characters=new MatchConfig{Units=GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Select(id=>new UnitDefinition{
            Id=id,IsMonster=new[]{"anuik","bugaloo","cael","kazuru","tauris","drayven","korran","serya","alveyr","popow","sepora"}.Contains(id),
            Tricks=Enumerable.Range(1,3).Select(i=>new TrickDefinition{Id=id+"-"+i}).ToArray()}).ToArray()};
#else
        characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
#endif
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(characters,"cael"));
        catalogue=new GuestShopCatalogue{Id="shop-test",Version=1,EnabledForLocalPlay=true,Offers=new[]{
            new GuestShopOffer{Id="naturalis",NameEs="Naturalis",NameEn="Naturalis",WorldId="naturalis",Kind=GuestShopOfferKind.FactionMachine,
                EarthCost=2000,SunCost=2000,SaturnCost=20,CharacterChanceBasisPoints=2000,
                CharacterIds=GuestProgressionCatalogue.Worlds.Single(w=>w.Id=="naturalis").CharacterIds,
                Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=200,Weight=5000},
                    new GuestShopResource{Currency=PermanentCurrency.Suncoins,Amount=200,Weight=5000}}},
            new GuestShopOffer{Id="earth-pack",NameEs="1000 Earthkens",NameEn="1000 Earthkens",Kind=GuestShopOfferKind.ResourcePack,
                SaturnCost=5,Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=1000,Weight=10000}}}}};
    }
    [TearDown] public void Cleanup()
    {
#if !ERONYA_OFFLINE_HARNESS
        UnityEngine.Object.DestroyImmediate(characters);
#endif
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestShopTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void Credit(long earth=10000,long sun=10000)
    {
        if(earth>0)Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("earth","test",PermanentCurrency.Earthcoins,earth).Status);
        if(sun>0)Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("sun","test",PermanentCurrency.Suncoins,sun).Status);
    }
    GuestShopQuote Quote(string offer="naturalis")=>store.PreviewShop(characters,catalogue,offer);
    GuestShopResult Buy(GuestShopRequest request,int roll=0,int selection=0)
    {int calls=0;return store.PurchaseShopCore(characters,catalogue,request,n=>calls++==0?roll:selection);}
    GuestLegacyDailySaturn[] History(int count=4)=>Enumerable.Range(1,count).Select(i=>new GuestLegacyDailySaturn{
        Day="2026-11-"+i.ToString("D2"),TableId="small-daily-gift-v2",Amount=5}).ToArray();
    void Persist(LocalGuestProfile profile)
    {
        string payload=JsonUtility.ToJson(profile);
        using(var hash=SHA256.Create())File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope{Payload=payload,
            Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","")}));
        string backup=Path.Combine(directory,"guest-profile.backup.json");if(File.Exists(backup))File.Delete(backup);
    }
    [Test] public void PreviewIsReadOnlyAndPublishesExactPoolAndOddsBeforeChoosingPayment()
    {
        string before=File.ReadAllText(Primary);var quote=Quote();
        Assert.AreEqual(GuestShopStatus.Ready,quote.Status);Assert.AreEqual(3,quote.EligibleCharacterIds.Length);
        Assert.IsFalse(quote.EligibleCharacterIds.Any(store.Reload().OwnsCharacter));
        Assert.That(quote.Odds.Sum(o=>o.Percentage),Is.EqualTo(100m).Within(.0000001m));
        Assert.That(quote.Odds.Where(o=>o.CharacterId!=null).Sum(o=>o.Percentage),Is.EqualTo(20m).Within(.0000001m));
        Assert.AreEqual(2000,quote.Offer.EarthCost);Assert.AreEqual(2000,quote.Offer.SunCost);Assert.AreEqual(20,quote.Offer.SaturnCost);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void BothSoftBalancesAreRequiredBeforeAnyRewardAndFailureDoesNotWrite()
    {
        Credit(10000,1999);string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.InsufficientFunds,Buy(Quote().Request("poor",GuestShopPayment.EarthAndSun)).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(1999,store.Reload().FreeBalance(PermanentCurrency.Suncoins));
    }
    [Test] public void CharacterDebitOwnershipAndThreeTricksCommitOnceAndSurviveRestart()
    {
        Credit();var request=Quote().Request("one",GuestShopPayment.EarthAndSun);var bought=Buy(request);
        Assert.AreEqual(GuestShopStatus.Committed,bought.Status);string id=bought.Receipt.ShopReceipt.CharacterId;
        var loaded=new LocalGuestProfileStore(directory).Reload();Assert.IsTrue(loaded.OwnsCharacter(id));
        Assert.AreEqual(3,loaded.GetOwnedAbilityIds(id).Count);Assert.AreEqual(8000,loaded.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(8000,loaded.FreeBalance(PermanentCurrency.Suncoins));
        string before=File.ReadAllText(Primary);Assert.AreEqual(GuestShopStatus.AlreadyApplied,Buy(request,9999).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsFalse(Quote().EligibleCharacterIds.Contains(id));
    }
    [Test] public void ResourceDrawDebitsBothCurrenciesAndNeverUsesAnimationAsAuthority()
    {
        Credit();var result=Buy(Quote().Request("resource",GuestShopPayment.EarthAndSun),9999,9999);
        Assert.AreEqual(GuestShopStatus.Committed,result.Status);Assert.IsTrue(string.IsNullOrEmpty(result.Receipt.ShopReceipt.CharacterId));
        Assert.AreEqual(8000,result.Profile.FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(8200,result.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(3,result.Profile.GetOwnedCharacterIds().Count);
    }
    [Test] public void SaturnAlternativeAndFixedResourcePackCannotChargeBothPaymentOptions()
    {
        var initial=store.Reload();Assert.AreEqual(0,initial.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(initial.ProfileId,History()).Status);
        var pack=Buy(Quote("earth-pack").Request("pack",GuestShopPayment.Saturn),0);
        Assert.AreEqual(GuestShopStatus.Committed,pack.Status);Assert.AreEqual(15,pack.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(1000,pack.Profile.FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(0,pack.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(GuestShopStatus.InvalidRequest,Buy(Quote("earth-pack").Request("wrong-payment",GuestShopPayment.EarthAndSun)).Status);
    }
    [Test] public void DifferentAccountOrPaymentOrStaleRevisionCannotReuseAReceipt()
    {
        Credit();var quote=Quote();var request=quote.Request("same",GuestShopPayment.EarthAndSun);Assert.AreEqual(GuestShopStatus.Committed,Buy(request).Status);
        string before=File.ReadAllText(Primary);request.Payment=GuestShopPayment.Saturn;
        Assert.AreEqual(GuestShopStatus.Conflict,Buy(request).Status);
        var stale=quote.Request("stale",GuestShopPayment.EarthAndSun);Assert.AreEqual(GuestShopStatus.Conflict,Buy(stale).Status);
        var foreign=Quote().Request("foreign",GuestShopPayment.EarthAndSun);foreign.ProfileId=Guid.NewGuid().ToString("N");
        Assert.AreEqual(GuestShopStatus.Conflict,Buy(foreign).Status);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void ChangedCatalogueRequiresFreshConfirmationAndCanceledPreviewDoesNotSpend()
    {
        Credit();var request=Quote().Request("price",GuestShopPayment.EarthAndSun);string before=File.ReadAllText(Primary);
        catalogue.Offers[0].EarthCost=3000;
        Assert.AreEqual(GuestShopStatus.Conflict,Buy(request).Status);Assert.AreEqual(before,File.ReadAllText(Primary));
        Quote();Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void SimultaneousDuplicateRequestsCommitOneReceiptAndOneDebit()
    {
        Credit();var request=Quote().Request("concurrent",GuestShopPayment.EarthAndSun);
        Func<Task<GuestShopStatus>> attempt=()=>Task.Run(()=>{
            try{return new LocalGuestProfileStore(directory).PurchaseShopCore(characters,catalogue,request,n=>0).Status;}
            catch(IOException){return GuestShopStatus.RecoveryRequired;}
        });
        var outcomes=Task.WhenAll(attempt(),attempt()).GetAwaiter().GetResult();
        Assert.IsTrue(outcomes.Contains(GuestShopStatus.Committed));
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,Buy(request).Status);
        var profile=store.Reload();Assert.AreEqual(1,profile.WalletEvents.Count(w=>w.Id=="shop-v1:concurrent"));
        Assert.AreEqual(8000,profile.FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(8000,profile.FreeBalance(PermanentCurrency.Suncoins));
    }
    [Test] public void CompleteFactionIsUnavailableWithoutChargingResourcesOrSaturn()
    {
        foreach(var id in catalogue.Offers[0].CharacterIds.Where(id=>!store.Reload().OwnsCharacter(id)).ToArray())
            Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,store.UnlockCharacter(characters,"owned-"+id,id,GuestUnlockSource.Tutorial));
        Credit();var quote=Quote();Assert.IsTrue(quote.PoolExhausted);Assert.IsEmpty(quote.EligibleCharacterIds);
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,quote.Status);string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,Buy(quote.Request("empty",GuestShopPayment.EarthAndSun)).Status);
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,Buy(quote.Request("empty-saturn",GuestShopPayment.Saturn)).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestProgressionCatalogue.Worlds.Single(w=>w.Id=="naturalis").CharacterIds.Length,store.Reload().GetOwnedCharacterIds().Count);
    }
    [Test] public void OldPreviewCannotChargeWhenLastCharacterIsAcquiredElsewhere()
    {
        Credit();var unowned=catalogue.Offers[0].CharacterIds.Where(id=>!store.Reload().OwnsCharacter(id)).ToArray();
        foreach(var id in unowned.Skip(1))store.UnlockCharacter(characters,"other-"+id,id,GuestUnlockSource.Tutorial);
        var quote=Quote();Assert.AreEqual(1,quote.EligibleCharacterIds.Length);var request=quote.Request("old-last",GuestShopPayment.EarthAndSun);
        store.UnlockCharacter(characters,"other-last",unowned[0],GuestUnlockSource.Tutorial);string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.Conflict,Buy(request).Status);Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,Quote().Status);
    }
    [Test] public void ProgressLockedMachineAndUnapprovedPityCannotSpend()
    {
        Credit();catalogue.Offers[0].RequiredTrophies=300;Assert.AreEqual(GuestShopStatus.Locked,Quote().Status);
        catalogue.Offers[0].PityEnabled=true;Assert.AreEqual(GuestShopStatus.NeedsConfiguration,Quote().Status);
        Assert.AreEqual(10000,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
    }
    [Test] public void SavedReceiptMismatchIsRejectedRatherThanReinterpreted()
    {
        Credit();Buy(Quote().Request("tamper",GuestShopPayment.EarthAndSun),9999,0);
        var saved=store.Reload();saved.WalletEvents.Single(w=>w.Id=="shop-v1:tamper").ShopReceipt.RewardAmounts[0].Amount++;
        Persist(saved);Assert.Throws<InvalidDataException>(()=>store.Reload());
    }
    [Test] public void SaveFailureLeavesNoDebitAndRetryCommitsExactlyOnce()
    {
        Credit();var request=Quote().Request("io",GuestShopPayment.EarthAndSun);string before=File.ReadAllText(Primary);
        using(var held=new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>Buy(request));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(GuestShopStatus.Committed,Buy(request).Status);
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,Buy(request).Status);
    }
    [Test] public void HistoricalSaturnSnapshotIsAtomicIdempotentAndRejectsLaterNewReceipts()
    {
        string id=store.Reload().ProfileId;string before=File.ReadAllText(Primary);
        using(var held=new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>store.ImportLegacyDailySaturn(id,History()));
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(id,History()).Status);
        before=File.ReadAllText(Primary);Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.ImportLegacyDailySaturn(id,History()).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(20,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.ImportLegacyDailySaturn(id,History(5)).Status);
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency("new-saturn","test",PermanentCurrency.Saturncoins,5).Status);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.CreditFreeCurrency("daily-gift:2026-11-01","daily-gift:small-daily-gift-v2",PermanentCurrency.Saturncoins,5).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void HistoricalImportRejectsWrongProfileTableAndAmount()
    {
        var rows=History();Assert.AreEqual(GuestVendingStatus.Conflict,store.ImportLegacyDailySaturn("other",rows).Status);
        rows[0].TableId="small-daily-gift-v3";Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.ImportLegacyDailySaturn(store.Reload().ProfileId,rows).Status);
        rows=History();rows[0].Amount=500;Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.ImportLegacyDailySaturn(store.Reload().ProfileId,rows).Status);
        Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    sealed class Platform:IShopPlatformBilling
    {
        public bool Available=>true;public int Completed;public ShopPlatformPurchase LastCompleted;
        public Task<ShopLocalizedProduct[]> LoadProductsAsync(string[] ids)=>Task.FromResult(Array.Empty<ShopLocalizedProduct>());
        public Task<ShopPlatformPurchase> PurchaseAsync(string id)=>Task.FromResult<ShopPlatformPurchase>(null);
        public Task<ShopPlatformPurchase[]> QueryUnconsumedPurchasesAsync()=>Task.FromResult(Array.Empty<ShopPlatformPurchase>());
        public Task CompleteGrantedPurchaseAsync(ShopPlatformPurchase p){LastCompleted=p;Completed++;return Task.CompletedTask;}
    }
    sealed class Authority:IShopReceiptAuthority
    {
        public bool Available=>true;public int Calls;public bool Mismatch;public ShopEntitlementState State=ShopEntitlementState.Granted;
        public Task<ShopServerVerification> VerifyAndGrantAsync(string id,ShopPlatformPurchase p)
        {Calls++;return Task.FromResult(new ShopServerVerification{AccountId=id,PackageName=p.PackageName,ProductId=Mismatch?"wrong":p.ProductId,
            PurchaseTokenSha256=ShopPaymentCoordinator.TokenHash(p.PurchaseToken),State=State,EntitlementId="server-one"});}
        public Task<ShopServerVerification[]> ReconcileAccountAsync(string id)=>Task.FromResult(Array.Empty<ShopServerVerification>());
    }
    [Test] public void PendingCanceledFailedAndReceiptMismatchNeverCompletePlatformOrCreditSaturn()
    {
        var platform=new Platform();var authority=new Authority();var coordinator=new ShopPaymentCoordinator(platform,authority,"account","package",new[]{new ShopSaturnProduct{ProductId="moe.saturn.40",Saturnkens=40}});
        var purchase=new ShopPlatformPurchase{ProductId="moe.saturn.40",PackageName="package",PurchaseToken="test-token",State=ShopPlatformPurchaseState.Pending};
        string before=File.ReadAllText(Primary);Assert.AreEqual(ShopEntitlementState.Pending,coordinator.ProcessAsync(purchase).GetAwaiter().GetResult());
        purchase.State=ShopPlatformPurchaseState.Canceled;Assert.AreEqual(ShopEntitlementState.Canceled,coordinator.ProcessAsync(purchase).GetAwaiter().GetResult());
        purchase.State=ShopPlatformPurchaseState.Failed;Assert.AreEqual(ShopEntitlementState.Failed,coordinator.ProcessAsync(purchase).GetAwaiter().GetResult());
        Assert.AreEqual(0,authority.Calls);purchase.State=ShopPlatformPurchaseState.Purchased;authority.Mismatch=true;
        Assert.AreEqual(ShopEntitlementState.ReceiptMismatch,coordinator.ProcessAsync(purchase).GetAwaiter().GetResult());
        Assert.AreEqual(0,platform.Completed);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void RetryAndRestoreAskServerAndRefundCannotBecomeACachedLocalGrant()
    {
        var platform=new Platform();var authority=new Authority();var coordinator=new ShopPaymentCoordinator(platform,authority,"account","package",new[]{new ShopSaturnProduct{ProductId="moe.saturn.40",Saturnkens=40}});
        var purchase=new ShopPlatformPurchase{ProductId="moe.saturn.40",PackageName="package",PurchaseToken="test-token",State=ShopPlatformPurchaseState.Purchased};
        Assert.AreEqual(ShopEntitlementState.Granted,coordinator.ProcessAsync(purchase).GetAwaiter().GetResult());
        authority.State=ShopEntitlementState.Refunded;Assert.AreEqual(ShopEntitlementState.Refunded,coordinator.ProcessAsync(purchase).GetAwaiter().GetResult());
        Assert.AreEqual(2,authority.Calls);Assert.AreEqual(1,platform.Completed);Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsEmpty(coordinator.RestoreAsync().GetAwaiter().GetResult());
        var disabled=new ShopPaymentCoordinator(null,null,"account","package",null);Assert.AreEqual(ShopEntitlementState.Unavailable,disabled.ProcessAsync(purchase).GetAwaiter().GetResult());
    }
    sealed class SuspendedAuthority:IShopReceiptAuthority
    {
        public bool Available=>true;
        public readonly TaskCompletionSource<ShopServerVerification> Gate=new TaskCompletionSource<ShopServerVerification>();
        public ShopPlatformPurchase Received;
        public Task<ShopServerVerification> VerifyAndGrantAsync(string id,ShopPlatformPurchase purchase){Received=purchase;return Gate.Task;}
        public Task<ShopServerVerification[]> ReconcileAccountAsync(string id)=>Task.FromResult(Array.Empty<ShopServerVerification>());
    }
    [Test] public void MutablePlatformCallbackCannotChangeAwaitedReceiptOrLeaveItsOriginalTokenVerifying()
    {
        var platform=new Platform();var authority=new SuspendedAuthority();
        var coordinator=new ShopPaymentCoordinator(platform,authority,"account","package",new[]{new ShopSaturnProduct{ProductId="moe.saturn.40",Saturnkens=40}});
        var original=new ShopPlatformPurchase{ProductId="moe.saturn.40",PackageName="package",PurchaseToken="original-token",State=ShopPlatformPurchaseState.Purchased};
        var pending=coordinator.ProcessAsync(original);Assert.IsFalse(pending.IsCompleted);
        original.ProductId="wrong-sku";original.PackageName="wrong-package";original.PurchaseToken="mutated-token";original.State=ShopPlatformPurchaseState.Canceled;
        Assert.AreEqual("original-token",authority.Received.PurchaseToken);
        // Even an adapter mutating its supplied DTO cannot mutate the private immutable snapshot.
        authority.Received.PurchaseToken="adapter-mutated-token";
        authority.Gate.SetResult(new ShopServerVerification{AccountId="account",PackageName="package",ProductId="moe.saturn.40",
            PurchaseTokenSha256=ShopPaymentCoordinator.TokenHash("original-token"),EntitlementId="same-server-entitlement",State=ShopEntitlementState.Granted});
        Assert.AreEqual(ShopEntitlementState.Granted,pending.GetAwaiter().GetResult());
        Assert.AreEqual("original-token",platform.LastCompleted.PurchaseToken);Assert.AreEqual("moe.saturn.40",platform.LastCompleted.ProductId);
        Assert.AreEqual("package",platform.LastCompleted.PackageName);Assert.AreEqual(ShopPlatformPurchaseState.Purchased,platform.LastCompleted.State);
        var retry=new ShopPlatformPurchase{ProductId="moe.saturn.40",PackageName="package",PurchaseToken="original-token",State=ShopPlatformPurchaseState.Purchased};
        Assert.AreEqual(ShopEntitlementState.Granted,coordinator.ProcessAsync(retry).GetAwaiter().GetResult());
        Assert.AreEqual(2,platform.Completed);Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }

}
