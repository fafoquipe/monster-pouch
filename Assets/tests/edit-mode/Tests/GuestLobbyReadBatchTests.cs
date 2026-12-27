#if !ERONYA_BOT_BETA && !ERONYA_CANONICAL_SHOP_SERVER
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestLobbyReadBatchTests
{
    string directory;
    LocalGuestProfileStore store;
    MatchConfig characters;
    GuestShopCatalogue catalogue;
    string profileId;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    string Backup=>Path.Combine(directory,"guest-profile.backup.json");
    [Serializable] sealed class Envelope { public int Version=1;public string Payload,Sha256; }

    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"GuestLobbyReadBatchTests",Guid.NewGuid().ToString("N"));
        characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        store=new LocalGuestProfileStore(directory);profileId=store.OpenOrCreate(false).ProfileId;
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(characters,"cael"));
        var pool=GuestEconomyLegacy.Worlds.Single(w=>w.Id=="naturalis").CharacterIds;
        catalogue=new GuestShopCatalogue{Id="batch-shop",Version=2,EnabledForLocalPlay=true,Offers=new[]{
            new GuestShopOffer{Id="machine",NameEs="Máquina",NameEn="Machine",WorldId="naturalis",
                Kind=GuestShopOfferKind.FactionMachine,EarthCost=2000,SunCost=2000,SaturnCost=20,
                CharacterChanceBasisPoints=2000,PityEnabled=true,ProposedPityAfterAttempts=5,CharacterIds=pool,
                Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=200,Weight=5000},
                    new GuestShopResource{Currency=PermanentCurrency.Suncoins,Amount=200,Weight=5000}}},
            Pack("earth",PermanentCurrency.Earthcoins),Pack("sun",PermanentCurrency.Suncoins)}};
        catalogue.Validate(characters);
    }
    static GuestShopOffer Pack(string id,PermanentCurrency currency)=>new GuestShopOffer{Id=id,NameEs=id,NameEn=id,
        Kind=GuestShopOfferKind.ResourcePack,SaturnCost=5,
        Resources=new[]{new GuestShopResource{Currency=currency,Amount=1000,Weight=10000}}};
    [TearDown] public void Cleanup()
    {
        if(characters!=null)UnityEngine.Object.DestroyImmediate(characters);
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestLobbyReadBatchTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    static GuestWalletEvent Daily(string day="2026-12-01",string source="small-daily-gift-v3-purchased-saturn-only",
        PermanentCurrency currency=PermanentCurrency.Earthcoins,long amount=10)=>new GuestWalletEvent{
            Id="daily-gift:"+day,SourceId="daily-gift:"+source,Kind=GuestWalletEventKind.FreeCredit,
            Amounts=new[]{new PlayerMachineAmount{Currency=currency,Amount=amount}}};
    void Commit(GuestWalletEvent receipt)=>Assert.AreEqual(GuestVendingStatus.Committed,
        store.CreditFreeCurrency(receipt.Id,receipt.SourceId,receipt.Amounts[0].Currency,receipt.Amounts[0].Amount).Status);
    void InitializeMigration()=>Assert.That(store.ImportLegacyDailySaturn(profileId,Array.Empty<GuestLegacyDailySaturn>()).Status,
        Is.EqualTo(GuestVendingStatus.Committed));
    bool Synced(GuestWalletEvent[] expected,out LocalGuestProfile p)=>store.TryReloadAppliedDailyWallet(profileId,
        Array.Empty<GuestLegacyDailySaturn>(),expected,out p);
    void Persist(JObject payload)
    {
        string json=payload.ToString(Newtonsoft.Json.Formatting.None);
        using(var hash=SHA256.Create())File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope{Payload=json,
            Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-","")}));
        if(File.Exists(Backup))File.Delete(Backup);
    }
    JObject Payload()=>JObject.Parse(JsonUtility.ToJson(store.Reload()));
    static void EqualQuote(GuestShopQuote expected,GuestShopQuote actual)
    {
        Assert.AreEqual(Newtonsoft.Json.JsonConvert.SerializeObject(expected),Newtonsoft.Json.JsonConvert.SerializeObject(actual));
        if(expected.Odds!=null)CollectionAssert.AreEqual(expected.Odds.Select(o=>o.Percentage),actual.Odds.Select(o=>o.Percentage));
        if(expected.NominalOdds!=null)CollectionAssert.AreEqual(expected.NominalOdds.Select(o=>o.Percentage),actual.NominalOdds.Select(o=>o.Percentage));
    }
    [Test] public void BatchMatchesIndividualPreviewsIncludingOrderUnknownAndRepeatedOffers()
    {
        var ids=new[]{"sun","machine","earth","missing","machine"};string before=File.ReadAllText(Primary);
        var batch=store.PreviewShopBatch(characters,catalogue,ids);
        Assert.AreEqual(GuestShopStatus.Ready,batch[0].Status);Assert.AreEqual(GuestShopStatus.Ready,batch[1].Status);
        Assert.AreEqual(GuestShopStatus.InvalidRequest,batch[3].Status);
        for(int i=0;i<ids.Length;i++)EqualQuote(store.PreviewShop(characters,catalogue,ids[i]),batch[i]);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(ids.Length,batch.Length);
    }
    [Test] public void BatchMatchesIndividualBlockedOffersAndInvalidCatalogue()
    {
        catalogue.Offers[0].RequiredTrophies=300;
        EqualQuote(store.PreviewShop(characters,catalogue,"machine"),store.PreviewShopBatch(characters,catalogue,new[]{"machine"})[0]);
        catalogue.EnabledForLocalPlay=false;
        var batch=store.PreviewShopBatch(characters,catalogue,new[]{"earth","machine"});
        Assert.That(batch.All(q=>q.Status==GuestShopStatus.NeedsConfiguration));
        EqualQuote(store.PreviewShop(characters,catalogue,"earth"),batch[0]);
    }
    [Test] public void BatchMatchesEveryOfferInCurrentEconomyCatalogue()
    {
        var current=GuestEconomyConfig.LoadDefault().CreateShopCatalogue(characters);
        var ids=current.Offers.Select(o=>o.Id).ToArray();
        var batch=store.PreviewShopBatch(characters,current,ids);
        Assert.IsTrue(batch.Any(q=>q.Offer.Kind==GuestShopOfferKind.FactionMachine));
        Assert.IsTrue(batch.Any(q=>q.Offer.Kind==GuestShopOfferKind.FactionCase));
        Assert.IsTrue(batch.Any(q=>q.Offer.Kind==GuestShopOfferKind.ResourcePack));
        for(int i=0;i<ids.Length;i++)EqualQuote(store.PreviewShop(characters,current,ids[i]),batch[i]);
    }
    [Test] public void BatchMatchesHistoricalFactionCaseResourceConfiguration()
    {
        var resources=new GuestPouchRoomConfiguration{Version=2,BasicCharacterChanceBasisPoints=200,
            ApprovalId="approved-pouch-room-2026-10-24",ResourceTableId="small-daily-gift-v3-purchased-saturn-only",
            Resources=new[]{0,1}.SelectMany(c=>new[]{new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=10,Chances=1250},
                new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=20,Chances=1500},
                new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=30,Chances=1500},
                new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=50,Chances=750}}).ToArray()};
        var pool=GuestEconomyLegacy.Worlds.Single(w=>w.Id=="naturalis").CharacterIds;
        var historical=new GuestShopCatalogue{Id="historical",Version=2,EnabledForLocalPlay=true,Offers=new[]{
            new GuestShopOffer{Id="case-naturalis",NameEs="Estuche",NameEn="Case",WorldId="naturalis",
                Kind=GuestShopOfferKind.FactionCase,EarthCost=20000,SunCost=20000,SaturnCost=15,CharacterChanceBasisPoints=2000,
                MaximumCharacterPool=pool.Length,CharacterIds=pool,Resources=resources.Resources.Select(r=>new GuestShopResource{
                    Currency=r.Currency,Amount=r.Amount,Weight=r.Chances}).ToArray()}}};
        var quote=store.PreviewShopBatch(characters,historical,new[]{"case-naturalis"},resources)[0];
        Assert.AreEqual(GuestShopStatus.Ready,quote.Status);
        EqualQuote(store.PreviewShop(characters,historical,"case-naturalis",resources),quote);
        EqualQuote(store.PreviewShop(characters,historical,"case-naturalis",null),
            store.PreviewShopBatch(characters,historical,new[]{"case-naturalis"},null)[0]);
    }
    [Test] public void BatchDoesNotCacheCatalogueOrProfileAndOldConfirmationStillConflicts()
    {
        var first=store.PreviewShopBatch(characters,catalogue,new[]{"earth","machine"});
        Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("unrelated","test",PermanentCurrency.Earthcoins,10).Status);
        var refreshed=store.PreviewShopBatch(characters,catalogue,new[]{"earth","machine"});
        Assert.Greater(refreshed[0].Revision,first[0].Revision);
        Assert.AreEqual(GuestShopStatus.Conflict,store.PurchaseShop(characters,catalogue,
            first[0].Request("stale",GuestShopPayment.Saturn)).Status);
        catalogue.Offers[1].SaturnCost=6;
        var changed=store.PreviewShopBatch(characters,catalogue,new[]{"earth"})[0];
        Assert.AreNotEqual(first[0].CatalogueSignature,changed.CatalogueSignature);
        Assert.AreEqual(5,first[0].Offer.SaturnCost);Assert.AreEqual(6,changed.Offer.SaturnCost);
        EqualQuote(store.PreviewShop(characters,catalogue,"earth"),changed);
    }
    [Test] public void BatchRefreshesMachinePityAfterRealTransactionalPurchase()
    {
        Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("earth","test",PermanentCurrency.Earthcoins,20000).Status);
        Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("sun","test",PermanentCurrency.Suncoins,20000).Status);
        var first=store.PreviewShopBatch(characters,catalogue,new[]{"machine"})[0];
        Assert.AreEqual(GuestShopStatus.Committed,store.PurchaseShopCore(characters,catalogue,
            first.Request("draw",GuestShopPayment.EarthAndSun),n=>n-1).Status);
        var refreshed=store.PreviewShopBatch(characters,catalogue,new[]{"machine"})[0];
        Assert.AreEqual(0,first.MachineAttemptsInCycle);Assert.AreEqual(1,refreshed.MachineAttemptsInCycle);
        EqualQuote(store.PreviewShop(characters,catalogue,"machine"),refreshed);
    }
    [Test] public void MissingAndStarterlessProfileRemainBlocked()
    {
        var missing=new LocalGuestProfileStore(Path.Combine(directory,"missing"));
        Assert.AreEqual(GuestShopStatus.MissingProfile,missing.PreviewShopBatch(characters,catalogue,new[]{"earth"})[0].Status);
        var starterless=new LocalGuestProfileStore(Path.Combine(directory,"starterless"));starterless.OpenOrCreate(false);
        Assert.AreEqual(GuestShopStatus.StarterRequired,starterless.PreviewShopBatch(characters,catalogue,new[]{"earth"})[0].Status);
        Assert.IsFalse(missing.TryReloadAppliedDailyWallet(profileId,Array.Empty<GuestLegacyDailySaturn>(),Array.Empty<GuestWalletEvent>(),out var p));
        Assert.IsNull(p);
    }
    [Test] public void ExactHistoricalRetriesAreReadOnlyAndIncludeFreshUnrelatedMutation()
    {
        InitializeMigration();var receipt=Daily();Commit(receipt);string before=File.ReadAllText(Primary);
        Assert.IsTrue(Synced(new[]{receipt},out var first));Assert.AreEqual(before,File.ReadAllText(Primary));
        var other=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.Committed,other.CreditFreeCurrency("other","test",PermanentCurrency.Suncoins,17).Status);
        Assert.IsTrue(Synced(new[]{receipt},out var fresh));Assert.Greater(fresh.Revision,first.Revision);
        Assert.AreEqual(other.Reload().FreeBalance(PermanentCurrency.Suncoins),fresh.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(1,fresh.WalletEvents.Count(w=>w.Id==receipt.Id));
    }
    [Test] public void MissingMigrationOrReceiptNeverTakesFastPathAndExistingCreditStaysIdempotent()
    {
        var receipt=Daily();Assert.IsFalse(Synced(new[]{receipt},out _));InitializeMigration();
        Assert.IsFalse(Synced(new[]{receipt},out _));Commit(receipt);Assert.IsTrue(Synced(new[]{receipt},out _));
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.CreditFreeCurrency(receipt.Id,receipt.SourceId,
            receipt.Amounts[0].Currency,receipt.Amounts[0].Amount).Status);
        Assert.IsFalse(Synced(new[]{receipt,Daily("2026-12-02")},out var incomplete));Assert.IsNull(incomplete);
    }
    [TestCase("amount")][TestCase("source")][TestCase("currency")][TestCase("kind")]
    public void ConflictingReceiptNeverTakesFastPath(string change)
    {
        InitializeMigration();var saved=Daily();Commit(saved);var expected=Daily();
        if(change=="amount")expected.Amounts[0].Amount++;
        if(change=="source")expected.SourceId="daily-gift:other-table";
        if(change=="currency")expected.Amounts[0].Currency=PermanentCurrency.Suncoins;
        if(change=="kind")expected.Kind=GuestWalletEventKind.ShopPurchase;
        string before=File.ReadAllText(Primary);Assert.IsFalse(Synced(new[]{expected},out var p));Assert.IsNull(p);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        if(change!="kind")Assert.AreEqual(GuestVendingStatus.Conflict,store.CreditFreeCurrency(expected.Id,expected.SourceId,
            expected.Amounts[0].Currency,expected.Amounts[0].Amount).Status);
    }
    [Test] public void DuplicateIncomingReceiptsAndForeignIdentityNeverTakeFastPath()
    {
        InitializeMigration();var receipt=Daily();Commit(receipt);
        Assert.IsFalse(Synced(new[]{receipt,receipt},out _));
        Assert.IsFalse(store.TryReloadAppliedDailyWallet(Guid.NewGuid().ToString("N"),Array.Empty<GuestLegacyDailySaturn>(),new[]{receipt},out _));
    }
    [Test] public void HistoricalSaturnRequiresExactFrozenSnapshotAndWallet()
    {
        var row=new GuestLegacyDailySaturn{Day="2026-10-01",TableId="small-daily-gift-v2",Amount=5};
        Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(profileId,new[]{row}).Status);
        var expected=Daily(row.Day,row.TableId,PermanentCurrency.Saturncoins,row.Amount);
        Assert.IsTrue(store.TryReloadAppliedDailyWallet(profileId,new[]{row},new[]{expected},out var p));
        Assert.AreEqual(5,p.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsFalse(store.TryReloadAppliedDailyWallet(profileId,new[]{row,row},new[]{expected},out _));
        var absent=new GuestLegacyDailySaturn{Day="2026-10-02",TableId=row.TableId,Amount=5};
        Assert.IsFalse(store.TryReloadAppliedDailyWallet(profileId,new[]{row,absent},new[]{expected},out _));
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.ImportLegacyDailySaturn(profileId,new[]{row,absent}).Status);
    }
    [Test] public void BackupRecoveryBlocksBothReadsAndPreservesCorruptPrimary()
    {
        InitializeMigration();var receipt=Daily();Commit(receipt);
        File.WriteAllText(Primary,"corrupt");
        Assert.IsFalse(Synced(new[]{receipt},out var p));Assert.IsNull(p);Assert.IsTrue(store.NeedsRecovery);
        Assert.AreEqual(GuestShopStatus.RecoveryRequired,store.PreviewShopBatch(characters,catalogue,new[]{"earth"})[0].Status);
        Assert.AreEqual("corrupt",File.ReadAllText(Primary));
    }
    [Test] public void CorruptionWithoutBackupStillThrowsAndIsPreserved()
    {
        File.WriteAllText(Primary,"corrupt");if(File.Exists(Backup))File.Delete(Backup);
        Assert.Throws<InvalidDataException>(()=>Synced(Array.Empty<GuestWalletEvent>(),out _));
        Assert.Throws<InvalidDataException>(()=>store.PreviewShopBatch(characters,catalogue,new[]{"earth"}));
        Assert.AreEqual("corrupt",File.ReadAllText(Primary));
    }
    [TestCase("missing")][TestCase("duplicate")]
    public void IncompleteOrDuplicatePersistedWalletIsStillRejected(string change)
    {
        InitializeMigration();Commit(Daily());var payload=Payload();
        if(change=="missing")payload.Remove("WalletEvents");
        else ((JArray)payload["WalletEvents"]).Add(payload["WalletEvents"].Last.DeepClone());
        Persist(payload);string before=File.ReadAllText(Primary);
        Assert.Throws<InvalidDataException>(()=>Synced(new[]{Daily()},out _));
        Assert.Throws<InvalidDataException>(()=>store.PreviewShopBatch(characters,catalogue,new[]{"earth"}));
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
}
#endif
