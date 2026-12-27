using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed class GuestShopGuaranteeTests
{
    string directory;
    LocalGuestProfileStore store;
    MatchConfig characters;
    GuestShopCatalogue catalogue;
    GuestPouchRoomConfiguration caseResources;
    int previousEronyaWeight,previousLegacyWeight;
    string Primary => Path.Combine(directory,"guest-profile.json");
    [Serializable] sealed class Envelope { public int Version=1;public string Payload,Sha256; }

    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"GuestShopGuaranteeTests",Guid.NewGuid().ToString("N"));
        previousEronyaWeight=GuestProgressionCatalogue.NewCharacterGroupWeight;previousLegacyWeight=GuestProgressionCatalogue.LegacyCharacterGroupWeight;
        GuestProgressionCatalogue.NewCharacterGroupWeight=3;GuestProgressionCatalogue.LegacyCharacterGroupWeight=1;
#if ERONYA_OFFLINE_HARNESS
        characters=new MatchConfig{Units=GuestEconomyLegacy.Worlds.SelectMany(w=>w.CharacterIds).Select(id=>new UnitDefinition{
            Id=id,IsMonster=new[]{"anuik","bugaloo","cael","kazuru","tauris","drayven","korran","serya","alveyr","popow","sepora"}.Contains(id),
            Tricks=Enumerable.Range(1,3).Select(i=>new TrickDefinition{Id=id+"-"+i}).ToArray()}).ToArray()};
#else
        characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
#endif
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(characters,"cael"));
        var pool=GuestEconomyLegacy.Worlds.Single(w=>w.Id=="naturalis").CharacterIds;
        caseResources=new GuestPouchRoomConfiguration{Version=2,BasicCharacterChanceBasisPoints=200,
            ApprovalId="approved-pouch-room-2026-10-24",ResourceTableId="small-daily-gift-v3-purchased-saturn-only",
            Resources=new[]{0,1}.SelectMany(c=>new[]{new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=10,Chances=1250},
                new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=20,Chances=1500},
                new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=30,Chances=1500},
                new GuestPouchResourceReward{Currency=(PermanentCurrency)c,Amount=50,Chances=750}}).ToArray()};
        catalogue=new GuestShopCatalogue{Id="guarantee-shop",Version=2,EnabledForLocalPlay=true,Offers=new[]{
            Machine("machine-one",pool),Machine("machine-two",pool),
            new GuestShopOffer{Id="case-naturalis",NameEs="Estuche Naturalis",NameEn="Naturalis case",WorldId="naturalis",
                Kind=GuestShopOfferKind.FactionCase,EarthCost=20000,SunCost=20000,SaturnCost=15,CharacterChanceBasisPoints=2000,
                MaximumCharacterPool=pool.Length,CharacterIds=pool,Resources=caseResources.Resources.Select(r=>new GuestShopResource{
                    Currency=r.Currency,Amount=r.Amount,Weight=r.Chances}).ToArray()},
            new GuestShopOffer{Id="earth-pack",NameEs="Earthkens",NameEn="Earthkens",Kind=GuestShopOfferKind.ResourcePack,
                SaturnCost=5,Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=1000,Weight=10000}}}}};
    }
    static GuestShopOffer Machine(string id,string[] pool) => new GuestShopOffer{Id=id,NameEs=id,NameEn=id,WorldId="naturalis",
        Kind=GuestShopOfferKind.FactionMachine,EarthCost=2000,SunCost=2000,SaturnCost=20,CharacterChanceBasisPoints=2000,
        PityEnabled=true,ProposedPityAfterAttempts=5,CharacterIds=pool,Resources=new[]{
            new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=200,Weight=5000},
            new GuestShopResource{Currency=PermanentCurrency.Suncoins,Amount=200,Weight=5000}}};
    [TearDown] public void Cleanup()
    {
        GuestProgressionCatalogue.NewCharacterGroupWeight=previousEronyaWeight;GuestProgressionCatalogue.LegacyCharacterGroupWeight=previousLegacyWeight;
#if !ERONYA_OFFLINE_HARNESS
        UnityEngine.Object.DestroyImmediate(characters);
#endif
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestShopGuaranteeTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void Credit(long earth=200000,long sun=200000)
    {
        if(earth>0)Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("earth","test",PermanentCurrency.Earthcoins,earth).Status);
        if(sun>0)Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("sun","test",PermanentCurrency.Suncoins,sun).Status);
    }
    GuestShopQuote Quote(string id="machine-one") => store.PreviewShop(characters,catalogue,id,caseResources);
    GuestShopResult Buy(string request,string offer="machine-one",int roll=9999,GuestShopPayment payment=GuestShopPayment.EarthAndSun)
    {
        var q=Quote(offer);int calls=0;
        return store.PurchaseShopCore(characters,catalogue,q.Request(request,payment),n=>calls++==0?roll:0,caseResources);
    }
    GuestShopResult BuyCase(string request,GuestShopPayment payment,int characterRoll=0,int groupRoll=0,int resourceRoll=0)
    {
        var q=Quote("case-naturalis");int decisions=0,shuffle=q.Offer.CharacterIds.Length-1;
        return store.PurchaseShopCore(characters,catalogue,q.Request(request,payment),n=> {
            if(decisions++<shuffle)return n-1;
            int decision=decisions-shuffle;
            return decision==1?characterRoll:decision==2?groupRoll:resourceRoll;
        },caseResources);
    }
    void Persist(LocalGuestProfile profile)
    {
        string payload=JsonUtility.ToJson(profile);
        using(var hash=SHA256.Create())File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope{Payload=payload,
            Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","")}));
        string backup=Path.Combine(directory,"guest-profile.backup.json");if(File.Exists(backup))File.Delete(backup);
    }
    [Test] public void FifthAttemptGuaranteesCharacterEvenAfterAnEarlierRandomSuccess()
    {
        Credit();Assert.IsNotEmpty(Buy("first",roll:0).Receipt.ShopReceipt.CharacterId);
        for(int i=2;i<=4;i++)Assert.IsTrue(string.IsNullOrEmpty(Buy("draw"+i).Receipt.ShopReceipt.CharacterId));
        var q=Quote();Assert.AreEqual(4,q.MachineAttemptsInCycle);Assert.AreEqual(1,q.DrawsUntilGuaranteedCharacter);
        Assert.IsTrue(q.CharacterGuaranteed);Assert.That(q.Odds.Where(o=>o.CharacterId!=null).Sum(o=>o.Percentage),Is.EqualTo(100m).Within(.000001m));
        var fifth=Buy("fifth");Assert.AreEqual(GuestShopStatus.Committed,fifth.Status);
        Assert.IsNotEmpty(fifth.Receipt.ShopReceipt.CharacterId);Assert.IsTrue(fifth.Receipt.ShopReceipt.GuaranteedCharacter);
        Assert.AreEqual(9999,fifth.Receipt.ShopReceipt.CharacterRoll);Assert.AreEqual(0,Quote().MachineAttemptsInCycle);
        Assert.AreEqual(5,Quote().DrawsUntilGuaranteedCharacter);Assert.IsTrue(string.IsNullOrEmpty(Buy("sixth").Receipt.ShopReceipt.CharacterId));
    }
    [Test] public void ReloadAndOtherMachineDoNotResetOrShareTheCycle()
    {
        Credit();for(int i=0;i<3;i++)Buy("a"+i);
        Buy("b",offer:"machine-two");store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(3,Quote().MachineAttemptsInCycle);Assert.AreEqual(1,Quote("machine-two").MachineAttemptsInCycle);
        Buy("fourth");store=new LocalGuestProfileStore(directory);
        Assert.IsNotEmpty(Buy("fifth").Receipt.ShopReceipt.CharacterId);Assert.AreEqual(1,Quote("machine-two").MachineAttemptsInCycle);
    }
    [Test] public void DuplicateReceiptAndPreviewDoNotSpendOrAdvanceAgain()
    {
        Credit();var q=Quote();var request=q.Request("once",GuestShopPayment.EarthAndSun);
        Assert.AreEqual(GuestShopStatus.Committed,store.PurchaseShopCore(characters,catalogue,request,n=>9999,caseResources).Status);
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,new LocalGuestProfileStore(directory).PurchaseShopCore(characters,catalogue,request,n=>0,caseResources).Status);
        Assert.AreEqual(1,Quote().MachineAttemptsInCycle);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void InsufficientBalanceLockedFactionAndInvalidPaymentDoNotAdvanceOrSave()
    {
        Credit(1000,1000);string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.InsufficientFunds,Buy("poor").Status);
        catalogue.Offers[0].RequiredTrophies=300;Assert.AreEqual(GuestShopStatus.Locked,Buy("locked").Status);
        catalogue.Offers[0].RequiredTrophies=0;Assert.AreEqual(GuestShopStatus.InvalidRequest,Buy("single",payment:GuestShopPayment.Earth).Status);
        Assert.AreEqual(0,Quote().MachineAttemptsInCycle);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void FailedFifthSaveRollsBackDebitPrizeAndCycleAndRetryCommitsOnce()
    {
        Credit();for(int i=0;i<4;i++)Buy("pre"+i);
        var request=Quote().Request("fifth-io",GuestShopPayment.EarthAndSun);string before=File.ReadAllText(Primary);
        using(var held=new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>store.PurchaseShopCore(characters,catalogue,request,n=>n-1,caseResources));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(4,Quote().MachineAttemptsInCycle);
        var bought=store.PurchaseShopCore(characters,catalogue,request,n=>n-1,caseResources);
        Assert.AreEqual(GuestShopStatus.Committed,bought.Status);Assert.IsNotEmpty(bought.Receipt.ShopReceipt.CharacterId);
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,store.PurchaseShopCore(characters,catalogue,request,n=>0,caseResources).Status);
        Assert.AreEqual(0,Quote().MachineAttemptsInCycle);
    }
    [Test] public void HistoricalReceiptsRemainValidAndCountTowardsTheNextFifth()
    {
        Credit();for(int i=0;i<4;i++)Buy("old"+i);
        var profile=store.Reload();foreach(var w in profile.WalletEvents.Where(w=>w.Kind==GuestWalletEventKind.ShopPurchase))
        {w.ShopReceipt.RulesVersion=0;w.ShopReceipt.MachineAttemptInCycle=0;w.ShopReceipt.GuaranteedCharacter=false;}
        Persist(profile);store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(4,Quote().MachineAttemptsInCycle);Assert.IsNotEmpty(Buy("new-fifth").Receipt.ShopReceipt.CharacterId);
    }
    [Test] public void CounterMetadataTamperingIsRejectedOnReload()
    {
        Credit();Buy("tamper");var profile=store.Reload();
        profile.WalletEvents.Single(w=>w.Id=="shop-v1:tamper").ShopReceipt.MachineAttemptInCycle=4;
        Persist(profile);Assert.Throws<InvalidDataException>(()=>store.Reload());
    }
    [Test] public void CaseUsesWholeFactionGroupWeightsAndRealResourceTableWithoutAdvancingMachines()
    {
        Credit();var q=Quote("case-naturalis");var missing=q.EligibleCharacterIds;
        Assert.Greater(missing.Length,3);Assert.That(q.Odds.Where(o=>o.CharacterId!=null).Sum(o=>o.Percentage),Is.EqualTo(20m).Within(.000001m));
        decimal modern=q.Odds.Where(o=>o.CharacterId!=null&&GuestProgressionCatalogue.IsEronya(o.CharacterId)).Sum(o=>o.Percentage);
        Assert.That(modern,Is.EqualTo(15m).Within(.000001m));
        var before=store.Reload();int slots=before.Pouches.Count;var active=before.PouchRoomActiveIds.ToArray();
        var bought=BuyCase("case",GuestShopPayment.Earth,groupRoll:9999);var receipt=bought.Receipt.ShopReceipt;
        Assert.AreEqual(GuestShopStatus.Committed,bought.Status);Assert.IsFalse(GuestProgressionCatalogue.IsEronya(receipt.CharacterId));
        Assert.AreEqual(GuestPouchKind.Faction,receipt.Case.Kind);Assert.AreEqual(2,receipt.CaseOpening.RewardRulesVersion);
        Assert.AreEqual(receipt.CharacterId,receipt.CaseOpening.CharacterId);Assert.AreEqual(3,bought.Profile.GetOwnedAbilityIds(receipt.CharacterId).Count);
        Assert.AreEqual(180000,bought.Profile.FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(200000,bought.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(slots,bought.Profile.Pouches.Count);CollectionAssert.AreEqual(active,bought.Profile.PouchRoomActiveIds);
        Assert.AreEqual(0,Quote().MachineAttemptsInCycle);Assert.IsNotNull(new LocalGuestProfileStore(directory).Reload());
    }
    [TestCase(GuestShopPayment.Earth)] [TestCase(GuestShopPayment.Sun)] [TestCase(GuestShopPayment.Saturn)]
    public void CaseChargesOnlyChosenCurrencyAndRetryIsIdempotent(GuestShopPayment payment)
    {
        Credit();var profile=store.Reload();
        Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(profile.ProfileId,Enumerable.Range(1,6).Select(i=>
            new GuestLegacyDailySaturn{Day="2026-11-"+i.ToString("D2"),TableId="small-daily-gift-v2",Amount=5}).ToArray()).Status);
        var q=Quote("case-naturalis");var request=q.Request("case-once",payment);
        var bought=store.PurchaseShopCore(characters,catalogue,request,n=>0,caseResources);
        Assert.AreEqual(GuestShopStatus.Committed,bought.Status);
        Assert.AreEqual(payment==GuestShopPayment.Earth?180000:200000,bought.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(payment==GuestShopPayment.Sun?180000:200000,bought.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(payment==GuestShopPayment.Saturn?15:30,bought.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,store.PurchaseShopCore(characters,catalogue,request,n=>n-1,caseResources).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void CaseResourceBranchCommitsAndExhaustedPoolRefusesWithoutSpending()
    {
        Credit();var resource=BuyCase("resource",GuestShopPayment.Sun,9999,0,9999);
        Assert.AreEqual(GuestShopStatus.Committed,resource.Status);Assert.IsTrue(string.IsNullOrEmpty(resource.Receipt.ShopReceipt.CharacterId));
        Assert.AreEqual(50,resource.Receipt.ShopReceipt.RewardAmounts.Single().Amount);
        Assert.AreEqual(PermanentCurrency.Suncoins,resource.Receipt.ShopReceipt.RewardAmounts.Single().Currency);
        foreach(var id in catalogue.Offers[2].CharacterIds.Where(id=>!store.Reload().OwnsCharacter(id)).ToArray())
            store.UnlockCharacter(characters,"own-"+id,id,GuestUnlockSource.Tutorial);
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,Quote().Status);
        var q=Quote("case-naturalis");Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,q.Status);Assert.IsTrue(q.PoolExhausted);
        Assert.AreEqual(100m,q.Odds.Where(o=>o.CharacterId==null).Sum(o=>o.Percentage));
        string before=File.ReadAllText(Primary);int samples=0;
        var refused=store.PurchaseShopCore(characters,catalogue,q.Request("complete",GuestShopPayment.Earth),
            n=>{samples++;return 0;},caseResources);
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,refused.Status);Assert.IsNull(refused.Receipt);
        Assert.AreEqual(0,samples,"A completed faction cannot consume RNG or buy another case.");
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestShopStatus.NoEligibleCharacters,Quote("case-naturalis").Status);
    }
    [Test] public void CaseFailsAtomicallyAndChangedResourceConfigurationRequiresNewConfirmation()
    {
        Credit();var q=Quote("case-naturalis");var request=q.Request("case-io",GuestShopPayment.Earth);string before=File.ReadAllText(Primary);
        using(var held=new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>store.PurchaseShopCore(characters,catalogue,request,n=>0,caseResources));
        Assert.AreEqual(before,File.ReadAllText(Primary));
        caseResources.ResourceTableId="changed-case-table";
        Assert.AreEqual(GuestShopStatus.Conflict,store.PurchaseShopCore(characters,catalogue,request,n=>0,caseResources).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        caseResources.ResourceTableId="small-daily-gift-v3-purchased-saturn-only";
        Assert.AreEqual(GuestShopStatus.Committed,store.PurchaseShopCore(characters,catalogue,request,n=>0,caseResources).Status);
    }
    [Test] public void CaseInsufficientSingleBalanceAndLockedFactionNeverDebitOtherBalances()
    {
        Credit(19999,200000);string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestShopStatus.InsufficientFunds,BuyCase("poor-case",GuestShopPayment.Earth).Status);
        Assert.AreEqual(GuestShopStatus.InvalidRequest,BuyCase("mixed-case",GuestShopPayment.EarthAndSun).Status);
        // Existing faction unlock threshold remains authoritative; unrelated balances cannot bypass it.
        var aquarion=GuestEconomyLegacy.Worlds.Single(w=>w.Id=="aquarion");
        catalogue.Offers[2].WorldId=aquarion.Id;catalogue.Offers[2].RequiredTrophies=aquarion.StartTrophies;
        catalogue.Offers[2].CharacterIds=aquarion.CharacterIds;catalogue.Offers[2].MaximumCharacterPool=aquarion.CharacterIds.Length;
        Assert.AreEqual(GuestShopStatus.Locked,Quote("case-naturalis").Status);
        Assert.AreEqual(GuestShopStatus.Locked,BuyCase("locked-case",GuestShopPayment.Sun).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }

    [TestCase(399,true)] [TestCase(400,false)]
    public void RevisedFactionOddsBoundaryAndHistoricalReceiptsSurviveReload(int roll,bool won)
    {
        Credit();var historical=BuyCase("historical-20",GuestShopPayment.Earth,1999);
        Assert.AreEqual(GuestShopStatus.Committed,historical.Status);
        Assert.IsNotEmpty(historical.Receipt.ShopReceipt.CharacterId);
        catalogue.Version=3;caseResources.Version=3;
        var offer=catalogue.Offers.Single(o=>o.Kind==GuestShopOfferKind.FactionCase);
        offer.CharacterChanceBasisPoints=400;offer.EarthCost=offer.SunCost=500;offer.SaturnCost=3;
        var quote=Quote("case-naturalis");
        Assert.That(quote.Odds.Where(o=>o.CharacterId!=null).Sum(o=>o.Percentage),Is.EqualTo(4m).Within(.000001m));
        long before=store.Reload().FreeBalance(PermanentCurrency.Earthcoins);
        var result=BuyCase("revised-4",GuestShopPayment.Earth,roll);
        Assert.AreEqual(GuestShopStatus.Committed,result.Status);
        Assert.AreEqual(won,!string.IsNullOrEmpty(result.Receipt.ShopReceipt.CharacterId));
        long refund=won?0:result.Receipt.ShopReceipt.RewardAmounts.Where(a=>a.Currency==PermanentCurrency.Earthcoins).Sum(a=>a.Amount);
        Assert.AreEqual(before-500+refund,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
        store=new LocalGuestProfileStore(directory);
        Assert.IsNotNull(store.Reload());
        Assert.IsFalse(store.NeedsRecovery);
        Assert.AreEqual(0,Quote().MachineAttemptsInCycle);
    }
    void UseHistoricalV4Catalogue()
    {
        // Frozen test catalogue from the former 20/35/35/10 distribution. Never
        // interpret the current editable V5 economy as a historical receipt.
        caseResources.Version=3;
        catalogue=new GuestShopCatalogue{Id="historical-v4-fixture",Version=4,EnabledForLocalPlay=true,
            Offers=GuestEconomyLegacy.Worlds.SelectMany(w=>new[]{
                new GuestShopOffer{Id="faction-"+w.Id,NameEs=w.Id,NameEn=w.Id,WorldId=w.Id,
                    Kind=GuestShopOfferKind.FactionMachine,RequiredTrophies=w.StartTrophies,
                    EarthCost=2000,SunCost=2000,SaturnCost=20,CharacterChanceBasisPoints=2000,
                    MaximumCharacterPool=3,PityEnabled=true,ProposedPityAfterAttempts=5,CharacterIds=w.CharacterIds,
                    Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=200,Weight=4375},
                        new GuestShopResource{Currency=PermanentCurrency.Suncoins,Amount=200,Weight=4375},
                        new GuestShopResource{Currency=PermanentCurrency.Saturncoins,Amount=3,Weight=1250}}},
                new GuestShopOffer{Id="case-"+w.Id,NameEs=w.Id,NameEn=w.Id,WorldId=w.Id,
                    Kind=GuestShopOfferKind.FactionCase,RequiredTrophies=w.StartTrophies,
                    EarthCost=500,SunCost=500,SaturnCost=3,CharacterChanceBasisPoints=400,
                    MaximumCharacterPool=w.CharacterIds.Length,CharacterIds=w.CharacterIds,
                    Resources=caseResources.Resources.Select(r=>new GuestShopResource{Currency=r.Currency,Amount=r.Amount,Weight=r.Chances}).ToArray()}
            }).Concat(new[]{new GuestShopOffer{Id="earth-pack",NameEs="Earthkens",NameEn="Earthkens",
                Kind=GuestShopOfferKind.ResourcePack,SaturnCost=6,
                Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=1000,Weight=10000}}}}).ToArray()};
        catalogue.Validate(characters);
    }
    GuestShopResult DrawHistoricalV4Machine(string request,int resourceRoll,GuestShopPayment payment=GuestShopPayment.EarthAndSun)
    {
        var quote=Quote("faction-naturalis");int calls=0;
        return store.PurchaseShopCore(characters,catalogue,quote.Request(request,payment),
            maximum=>calls++==0?9999:resourceRoll%maximum,caseResources);
    }
    [Test] public void HistoricalV4MachinesRetainTenPercentForThreeSaturnkens()
    {
        UseHistoricalV4Catalogue();Assert.GreaterOrEqual(catalogue.Version,4);
        foreach(var machine in catalogue.Offers.Where(o=>o.Kind==GuestShopOfferKind.FactionMachine))
        {
            var odds=Quote(machine.Id).Odds;
            Assert.That(odds.Where(o=>o.CharacterId!=null).Sum(o=>o.Percentage),Is.EqualTo(20m).Within(.000001m));
            Assert.AreEqual(35m,odds.Single(o=>string.IsNullOrEmpty(o.CharacterId)&&o.Currency==PermanentCurrency.Earthcoins).Percentage);
            Assert.AreEqual(35m,odds.Single(o=>string.IsNullOrEmpty(o.CharacterId)&&o.Currency==PermanentCurrency.Suncoins).Percentage);
            var saturn=odds.Single(o=>string.IsNullOrEmpty(o.CharacterId)&&o.Currency==PermanentCurrency.Saturncoins);
            Assert.AreEqual(3,saturn.Amount);Assert.AreEqual(10m,saturn.Percentage);
            Assert.That(odds.Sum(o=>o.Percentage),Is.EqualTo(100m).Within(.000001m));
        }
    }
    [TestCase(0,PermanentCurrency.Earthcoins,200)]
    [TestCase(4374,PermanentCurrency.Earthcoins,200)]
    [TestCase(4375,PermanentCurrency.Suncoins,200)]
    [TestCase(8749,PermanentCurrency.Suncoins,200)]
    [TestCase(8750,PermanentCurrency.Saturncoins,3)]
    [TestCase(9999,PermanentCurrency.Saturncoins,3)]
    public void HistoricalV4MachineResourceBoundariesCommitTheDisplayedReward(int roll,PermanentCurrency currency,int amount)
    {
        Credit();UseHistoricalV4Catalogue();var result=DrawHistoricalV4Machine("boundary",roll);
        Assert.AreEqual(GuestShopStatus.Committed,result.Status);
        var reward=result.Receipt.ShopReceipt.RewardAmounts.Single();
        Assert.AreEqual(currency,reward.Currency);Assert.AreEqual(amount,reward.Amount);
        Assert.AreEqual(198000+(currency==PermanentCurrency.Earthcoins?amount:0),result.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(198000+(currency==PermanentCurrency.Suncoins?amount:0),result.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(currency==PermanentCurrency.Saturncoins?amount:0,result.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsNotNull(new LocalGuestProfileStore(directory).Reload());
    }
    [TestCase(GuestShopPayment.EarthAndSun)] [TestCase(GuestShopPayment.Saturn)]
    public void ThreeSaturnRewardSurvivesReloadAndCannotBeCreditedTwice(GuestShopPayment payment)
    {
        Credit();UseHistoricalV4Catalogue();
        if(payment==GuestShopPayment.Saturn)
            Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(store.Reload().ProfileId,
                Enumerable.Range(1,4).Select(i=>new GuestLegacyDailySaturn{Day="2026-11-"+i.ToString("D2"),TableId="small-daily-gift-v2",Amount=5}).ToArray()).Status);
        var quote=Quote("faction-naturalis");var request=quote.Request("saturn-once",payment);
        var bought=store.PurchaseShopCore(characters,catalogue,request,n=>9999,caseResources);
        Assert.AreEqual(GuestShopStatus.Committed,bought.Status);
        Assert.AreEqual(3,bought.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        string before=File.ReadAllText(Primary);store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(3,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(GuestShopStatus.AlreadyApplied,store.PurchaseShopCore(characters,catalogue,request,n=>0,caseResources).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestShopStatus.InsufficientFunds,DrawHistoricalV4Machine("cannot-spend-future-reward",9999,GuestShopPayment.Saturn).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void OldMachineReceiptsKeepTheirOddsAndFifthDrawStillGuaranteesACharacter()
    {
        Credit();UseHistoricalV4Catalogue();var current=catalogue.Snapshot();catalogue.Version=3;
        foreach(var offer in catalogue.Offers.Where(o=>o.Kind==GuestShopOfferKind.FactionMachine))
            offer.Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Earthcoins,Amount=200,Weight=5000},
                new GuestShopResource{Currency=PermanentCurrency.Suncoins,Amount=200,Weight=5000}};
        Assert.AreEqual(PermanentCurrency.Suncoins,DrawHistoricalV4Machine("old-draw",9999).Receipt.ShopReceipt.RewardAmounts.Single().Currency);
        catalogue=current;store=new LocalGuestProfileStore(directory);
        Assert.IsNotNull(store.Reload());Assert.AreEqual(1,Quote("faction-naturalis").MachineAttemptsInCycle);
        for(int i=2;i<=4;i++)Assert.AreEqual(3,DrawHistoricalV4Machine("new-draw-"+i,9999).Receipt.ShopReceipt.RewardAmounts.Single().Amount);
        var fifthQuote=Quote("faction-naturalis");Assert.IsTrue(fifthQuote.CharacterGuaranteed);
        Assert.That(fifthQuote.Odds.Where(o=>o.CharacterId!=null).Sum(o=>o.Percentage),Is.EqualTo(100m).Within(.000001m));
        Assert.AreEqual(0m,fifthQuote.Odds.Where(o=>o.Currency==PermanentCurrency.Saturncoins).Sum(o=>o.Percentage));
        var fifth=DrawHistoricalV4Machine("fifth",9999);
        Assert.IsNotEmpty(fifth.Receipt.ShopReceipt.CharacterId);Assert.IsEmpty(fifth.Receipt.ShopReceipt.RewardAmounts);
        Assert.AreEqual(9,fifth.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsNotNull(new LocalGuestProfileStore(directory).Reload());
    }
    [Test] public void SaturnRewardPermissionDoesNotExtendToCasesOrResourcePacks()
    {
        UseHistoricalV4Catalogue();
        foreach(var kind in new[]{GuestShopOfferKind.FactionCase,GuestShopOfferKind.ResourcePack})
        {
            var invalid=catalogue.Snapshot();
            invalid.Offers.First(o=>o.Kind==kind).Resources=new[]{new GuestShopResource{Currency=PermanentCurrency.Saturncoins,Amount=3,Weight=10000}};
            Assert.Throws<ArgumentException>(()=>invalid.Validate(characters));
        }
    }
    [Test] public void HistoricalV4CatalogueRetainsConversionAndGuarantees()
    {
        UseHistoricalV4Catalogue();var live=catalogue;
        live.Validate(characters);
        foreach(var offer in live.Offers)
        {
            if(offer.Kind==GuestShopOfferKind.FactionCase)
            {Assert.AreEqual(400,offer.CharacterChanceBasisPoints);Assert.AreEqual(500,offer.EarthCost);Assert.AreEqual(500,offer.SunCost);Assert.AreEqual(3,offer.SaturnCost);}
            else if(offer.Kind==GuestShopOfferKind.ResourcePack)
            {Assert.AreEqual(6,offer.SaturnCost);Assert.AreEqual(1000,offer.Resources.Single().Amount);}
            else
            {Assert.AreEqual(2000,offer.CharacterChanceBasisPoints);Assert.IsTrue(offer.PityEnabled);Assert.AreEqual(5,offer.ProposedPityAfterAttempts);}
        }
    }
    [Test] public void CurrentCatalogueMatchesApprovedEditableEconomyAndPreservesGuarantees()
    {
        var current=JsonUtility.FromJson<GuestShopCatalogue>(Resources.Load<TextAsset>("MonsterPouch/Economy/ShopCatalogue").text);
        var generated=GuestEconomyConfig.LoadDefault().CreateShopCatalogue(characters);
        Assert.GreaterOrEqual(current.Version,5);current.Validate(characters);
        Assert.AreEqual(generated.Signature(),current.Signature());
        Assert.IsTrue(current.Offers.Where(o=>o.Kind==GuestShopOfferKind.FactionMachine)
            .All(o=>o.PityEnabled&&o.ProposedPityAfterAttempts==5));
    }
    [TestCase("machine",0)] [TestCase("machine",1)]
    [TestCase("case",0)] [TestCase("case",9999)]
    public void NativeHistoricalReceiptWireSurvivesValidationAndExports(string kind,int variant)
    {
        Credit();var before=store.Reload();
        var result=kind=="machine"?Buy("synthetic_legacy_machine_"+variant):
            BuyCase("synthetic_legacy_case_"+variant,GuestShopPayment.Earth,characterRoll:variant);
        Assert.AreEqual(GuestShopStatus.Committed,result.Status);
        if(kind=="machine"&&variant==0)
        {
            // Recreate the supported pre-counter historical format, then require
            // the real persistent-profile validator to accept the round trip.
            var profile=store.Reload();var receipt=profile.WalletEvents.Single(w=>w.Id==result.Receipt.Id).ShopReceipt;
            receipt.RulesVersion=0;receipt.MachineAttemptInCycle=0;receipt.GuaranteedCharacter=false;Persist(profile);
        }
        var restored=new LocalGuestProfileStore(directory).Reload();Assert.IsNotNull(restored);
        var wallet=restored.WalletEvents.Single(w=>w.Id==result.Receipt.Id);
        string output=Environment.GetEnvironmentVariable("MOE_GENERAL_SHOP_OUTPUT");
        if(string.IsNullOrEmpty(output))return;
        string folder=Path.Combine(output,"legacy");Directory.CreateDirectory(folder);
        var oldCharacters=before.CharacterUnlocks.Select(x=>x.ReceiptId).ToArray();
        var oldAbilities=before.AbilityUnlocks.Select(x=>x.ReceiptId).ToArray();
        File.WriteAllText(Path.Combine(folder,kind+"-"+variant+".json"),new JObject{
            ["synthetic"]=true,["origin"]="native-historical-profile-round-trip",
            ["walletReceipt"]=JObject.Parse(JsonUtility.ToJson(wallet)),
            ["characterUnlocks"]=JArray.FromObject(restored.CharacterUnlocks.Where(x=>!oldCharacters.Contains(x.ReceiptId))),
            ["abilityUnlocks"]=JArray.FromObject(restored.AbilityUnlocks.Where(x=>!oldAbilities.Contains(x.ReceiptId)))
        }.ToString(Newtonsoft.Json.Formatting.Indented));
    }

}
