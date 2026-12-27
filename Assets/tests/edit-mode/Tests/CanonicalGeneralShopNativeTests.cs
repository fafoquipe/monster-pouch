#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

// Editor-only native verification; Android never includes the server projection.
// Uses the live editable catalog; no alternative production economic table.
public sealed class CanonicalGeneralShopNativeTests
{
    string directory;LocalGuestProfileStore store;MatchConfig characters;GuestShopCatalogue catalogue;
    CanonicalGeneralShopNative adapter;CanonicalGeneralShopEnginePin pin;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"CanonicalGeneralShopNativeTests",Guid.NewGuid().ToString("N"));
        characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        catalogue=JsonUtility.FromJson<GuestShopCatalogue>(Resources.Load<TextAsset>("MonsterPouch/Economy/ShopCatalogue").text);
        catalogue.Validate(characters);
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(characters,"cael"));
        Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("synthetic-earth","synthetic-native-tests",PermanentCurrency.Earthcoins,200000).Status);
        Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("synthetic-sun","synthetic-native-tests",PermanentCurrency.Suncoins,200000).Status);
        pin=new CanonicalGeneralShopEnginePin{id="synthetic-native-test",sourceSha256=new string('a',64),characterCatalogueSha256=new string('b',64),
            catalogueVersion=catalogue.Version,catalogueSignature=catalogue.Signature()};
        adapter=new CanonicalGeneralShopNative(characters,catalogue,null,pin,pin.characterCatalogueSha256);
    }
    [TearDown] public void Cleanup()
    {
        UnityEngine.Object.DestroyImmediate(characters);
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"CanonicalGeneralShopNativeTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    JObject Input(string offer,GuestShopPayment payment,string id="synthetic_native_0001",bool quote=false)
    {
        var p=store.Reload();var q=store.PreviewShop(characters,catalogue,offer);
        var entries=p.AbilityUnlocks.GroupBy(b=>b.CharacterId).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>new{
            characterId=g.Key,abilityIds=g.Select(b=>b.AbilityId).OrderBy(b=>b,StringComparer.Ordinal).ToArray()}).ToArray();
        return JObject.FromObject(new{schema=1,operation=quote?"quote":"purchase",userId="ugs:SYNTHETIC_NATIVE",enginePin=pin,offerId=offer,
            request=quote?null:new{requestId=id,expectedRevision=p.Revision,offerId=offer,payment=(int)payment,
                catalogueVersion=catalogue.Version,catalogueSignature=catalogue.Signature(),caseRewardSignature=q.CaseRewardSignature},
            account=new{revision=p.Revision,trophies=p.Trophies,highestTrophies=p.HighestTrophies,
                earthkens=p.FreeBalance(PermanentCurrency.Earthcoins),sunkens=p.FreeBalance(PermanentCurrency.Suncoins),earnedSaturnkens=p.FreeBalance(PermanentCurrency.Saturncoins),
                inventory=new{characterIds=p.GetOwnedCharacterIds().OrderBy(x=>x,StringComparer.Ordinal).ToArray(),abilityAccess=new{unrestricted=false,entries}}},
            legacyGuest=JObject.Parse(JsonUtility.ToJson(p)),history=new object[0],state=new{schema=1,requests=new string[0]}});
    }
    static JToken WithoutTimestamps(JToken value)
    {
        value=value.DeepClone();
        foreach(var property in ((JContainer)value).DescendantsAndSelf().OfType<JProperty>().Where(p=>p.Name=="TimestampUtc").ToArray())property.Value="TIMESTAMP";
        return value;
    }
    void Equivalent(string offer,GuestShopPayment payment,int firstRoll)
    {
        var input=Input(offer,payment);string before=File.ReadAllText(Primary);int samples=0;
        var evaluated=JObject.Parse(adapter.EvaluateForTests(input.ToString(Formatting.None),n=>samples++==0?firstRoll:0));
        Assert.AreEqual(before,File.ReadAllText(Primary),"Server evaluation must never save the guest file.");
        string output=Environment.GetEnvironmentVariable("MOE_GENERAL_SHOP_OUTPUT");
        if(!string.IsNullOrEmpty(output))
        {
            Directory.CreateDirectory(output);
            string name=offer+"-"+payment+"-"+firstRoll+"-revision-"+input["account"]["revision"];
            File.WriteAllText(Path.Combine(output,name+".json"),new JObject{
                ["schema"]=1,["synthetic"]=true,["firstRoll"]=firstRoll,
                ["input"]=input.DeepClone(),["evaluated"]=evaluated.DeepClone()
            }.ToString(Formatting.Indented));
        }
        var q=store.PreviewShop(characters,catalogue,offer);samples=0;
        var direct=store.PurchaseShopCore(characters,catalogue,q.Request((string)input["request"]["requestId"],payment),n=>samples++==0?firstRoll:0);
        Assert.AreEqual(direct.Status.ToString(),(string)evaluated["status"]);
        Assert.AreEqual(GuestShopStatus.Committed,direct.Status);
        Assert.IsTrue(JToken.DeepEquals(WithoutTimestamps(JObject.Parse(JsonUtility.ToJson(direct.Receipt))),WithoutTimestamps(evaluated["walletReceipt"])),
            "Adapter and original disk core must produce identical native receipt apart from clock timestamps.");
    }
    [TestCase(0)] [TestCase(9999)]
    public void CurrentMachineCharacterAndResourceReceiptsMatchTheOriginalCore(int roll)
        =>Equivalent("faction-naturalis",GuestShopPayment.EarthAndSun,roll);
    [TestCase(GuestShopPayment.Earth,0)] [TestCase(GuestShopPayment.Earth,9999)]
    [TestCase(GuestShopPayment.Sun,0)] [TestCase(GuestShopPayment.Sun,9999)]
    public void CurrentCasePaymentAndOutcomesMatchTheOriginalCore(GuestShopPayment payment,int roll)
        =>Equivalent("case-naturalis",payment,roll);
    [Test] public void CurrentResourcePackAndSaturnCostMatchTheOriginalCore()
    {
        // Existing historical fixture helper, not paid money or a new policy.
        var history=Enumerable.Range(1,20).Select(i=>new GuestLegacyDailySaturn{Day="2026-11-"+i.ToString("D2"),TableId="small-daily-gift-v2",Amount=5}).ToArray();
        Assert.AreEqual(GuestVendingStatus.Committed,store.ImportLegacyDailySaturn(store.Reload().ProfileId,history).Status);
        var pack=catalogue.Offers.First(o=>o.Kind==GuestShopOfferKind.ResourcePack);
        Equivalent(pack.Id,GuestShopPayment.Saturn,9999);
    }
    [Test] public void FifthCommittedAttemptUsesTheSameNativePityAndAcquisition()
    {
        for(int i=0;i<4;i++)
        {
            int calls=0;var q=store.PreviewShop(characters,catalogue,"faction-naturalis");
            Assert.AreEqual(GuestShopStatus.Committed,store.PurchaseShopCore(characters,catalogue,q.Request("synthetic_prior_"+i,GuestShopPayment.EarthAndSun),n=>calls++==0?9999:0).Status);
        }
        Assert.IsTrue(store.PreviewShop(characters,catalogue,"faction-naturalis").CharacterGuaranteed);
        Equivalent("faction-naturalis",GuestShopPayment.EarthAndSun,9999);
    }
    [Test] public void CanonicalBalanceReadThroughOverridesLocalFundsWithoutSavingACredit()
    {
        var input=Input("faction-naturalis",GuestShopPayment.EarthAndSun);input["account"]["earthkens"]=0;input["account"]["sunkens"]=0;
        string before=File.ReadAllText(Primary);var r=JObject.Parse(adapter.EvaluateForTests(input.ToString(Formatting.None),n=>0));
        Assert.AreEqual("InsufficientFunds",(string)r["status"]);Assert.AreEqual(JTokenType.Null,r["walletReceipt"].Type);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void PaidCanonicalFundsCanPurchaseResourcePackWithoutEnteringGuestLedger()
    {
        var pack=catalogue.Offers.First(o=>o.Kind==GuestShopOfferKind.ResourcePack);var input=Input(pack.Id,GuestShopPayment.Saturn);
        Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        input["account"]["earnedSaturnkens"]=100;string before=File.ReadAllText(Primary);
        var r=JObject.Parse(adapter.EvaluateForTests(input.ToString(Formatting.None),n=>0));Assert.AreEqual("Committed",(string)r["status"]);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsFalse(r.Descendants().OfType<JProperty>().Any(p=>p.Name=="CanonicalGeneralShopBalances"));
    }
    [Test] public void CanonicalTrophyReadThroughDoesNotRewriteNativeHistoricalTrophies()
    {
        var offer=catalogue.Offers.First(o=>o.Kind==GuestShopOfferKind.FactionMachine&&o.RequiredTrophies>0);
        var input=Input(offer.Id,GuestShopPayment.EarthAndSun,quote:true);input["account"]["highestTrophies"]=offer.RequiredTrophies;
        string before=File.ReadAllText(Primary);var r=JObject.Parse(adapter.QuoteJson(input.ToString(Formatting.None)));
        Assert.AreEqual("Ready",(string)r["status"]);Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,store.Reload().HighestTrophies);
    }
    [Test] public void RecoveredCanonicalReceiptFeedsTheOriginalMachineCycleWithoutLocalWrite()
    {
        var input=Input("faction-naturalis",GuestShopPayment.EarthAndSun);int calls=0;
        var r=JObject.Parse(adapter.EvaluateForTests(input.ToString(Formatting.None),n=>calls++==0?9999:0));Assert.AreEqual("Committed",(string)r["status"]);
        input["history"]=new JArray(new JObject{["walletReceipt"]=r["walletReceipt"].DeepClone(),["characterUnlocks"]=r["characterUnlocks"].DeepClone(),["abilityUnlocks"]=r["abilityUnlocks"].DeepClone()});
        input["account"]["revision"]=(long)input["account"]["revision"]+1;
        input["operation"]="quote";input["request"]=JValue.CreateNull();
        var quote=JObject.Parse(adapter.QuoteJson(input.ToString(Formatting.None)));
        Assert.AreEqual(1,(int)quote["quote"]["MachineAttemptsInCycle"]);Assert.AreEqual(0,GuestShopGuarantee.AttemptsInCycle(store.Reload(),"faction-naturalis"));
    }
    [Test] public void ChangedNativePinOrInputIdentityIsRejected()
    {
        var input=Input("faction-naturalis",GuestShopPayment.EarthAndSun);input["enginePin"]["catalogueSignature"]=new string('C',64);
        Assert.Throws<ArgumentException>(()=>adapter.EvaluateJson(input.ToString(Formatting.None)));
        input=Input("faction-naturalis",GuestShopPayment.EarthAndSun);input["userId"]="client:wrong";
        Assert.Throws<ArgumentException>(()=>adapter.EvaluateJson(input.ToString(Formatting.None)));
    }
    [Test] public void ServerCreatedOriginUsesApprovedStarterAndCurrentRevisionWithoutGenesisReset()
    {
        var input=Input("faction-naturalis",GuestShopPayment.EarthAndSun);input["legacyGuest"]=JValue.CreateNull();
        input["account"]["serverEnrollment"]=new JObject{["schema"]=1,["source"]="server-created",["starterId"]="cael",
            ["policyId"]=StarterRoster.QuickReceiptId,["createdAt"]=100000};
        input["account"]["revision"]=9;input["request"]["expectedRevision"]=9;string before=File.ReadAllText(Primary);int calls=0;
        var result=JObject.Parse(adapter.EvaluateForTests(input.ToString(Formatting.None),n=>calls++==0?9999:0));
        Assert.AreEqual("Committed",(string)result["status"]);
        Assert.AreEqual(9,(long)result["walletReceipt"]["ShopReceipt"]["Request"]["ExpectedRevision"]);
        Assert.IsTrue(Guid.TryParseExact((string)result["walletReceipt"]["ShopReceipt"]["Request"]["ProfileId"],"N",out _));
        Assert.AreEqual(0,((JArray)result["characterUnlocks"]).Count);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void LegacyDecimalTickStringsRestoreExactInt64WithoutTouchingTheArchive()
    {
        var input=Input("faction-naturalis",GuestShopPayment.EarthAndSun);
        input["legacyGuest"]["Challenges"]=new JArray(new JObject{["StartsUtcTicks"]="639009668961234567"});
        string original=input["legacyGuest"].ToString(Formatting.None);
        var method=typeof(CanonicalGeneralShopNative).GetMethod("Project",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var projection=(LocalGuestProfile)method.Invoke(adapter,new object[]{input,"ugs:SYNTHETIC_NATIVE"});
        Assert.AreEqual(639009668961234567L,projection.Challenges[0].StartsUtcTicks);
        Assert.AreEqual(original,input["legacyGuest"].ToString(Formatting.None));
    }
}
#endif
