#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

// Serializer regression only: no clock/RNG seam, disk profile or catalog mutation.
public sealed class CanonicalGeneralShopTimestampSerializationTests
{
    static JObject Literal(string json)
    {
        using(var reader=new JsonTextReader(new StringReader(json)){DateParseHandling=DateParseHandling.None})
            return JObject.Load(reader);
    }
    static JObject Serialize(CanonicalGeneralShopEvaluation value)
    {
        var method=typeof(CanonicalGeneralShopNative).GetMethod("Serialize",BindingFlags.Static|BindingFlags.NonPublic);
        Assert.IsNotNull(method,"Exercise the actual private production serializer.");
        return Literal((string)method.Invoke(null,new object[]{value}));
    }
    static GuestShopOffer Offer()=>new GuestShopOffer{
        Id="case-naturalis",NameEs="2026-12-11T08:51:39.1234000+02:30",NameEn="literal ISO-shaped text",
        EconomyTable=new GuestEconomyTable{Id="synthetic",Weights=new[]{1000,2000,3000,400,3600,0,0},
            AmountWeights=new[]{2500,2500,2500,2500},SoftAmounts=new long[]{1,2,3,4},SaturnAmounts=new long[]{0,0,0,0}}};
    static CanonicalGeneralShopEvaluation Evaluation(string timestamp)
    {
        return new CanonicalGeneralShopEvaluation{inputSha256=new string('a',64),status="Committed",
            enginePin=new CanonicalGeneralShopEnginePin{id="synthetic",sourceSha256=new string('b',64),characterCatalogueSha256=new string('c',64)},
            walletReceipt=new GuestWalletEvent{Id="shop-v1:synthetic_request",SourceId="2026-12-11T08:51:39.1000000Z",TimestampUtc=timestamp,
                ShopReceipt=new GuestShopReceipt{Offer=Offer(),CharacterId="cael",
                    CaseOpening=new GuestPouchOpenReceipt{TimestampUtc=timestamp}}},
            characterUnlocks=new[]{new GuestCharacterUnlockReceipt{ReceiptId="synthetic:character",CharacterId="cael",TimestampUtc=timestamp}},
            abilityUnlocks=Enumerable.Range(1,3).Select(i=>new GuestAbilityUnlockReceipt{
                ReceiptId="synthetic:ability:"+i,CharacterId="cael",AbilityId="trick"+i,TimestampUtc=timestamp}).ToArray()};
    }
    [TestCase("2026-12-11T08:51:39.1234567Z")]
    [TestCase("2026-12-11T08:51:39.1234560Z")]
    [TestCase("2026-12-11T08:51:39.1234500Z")]
    [TestCase("2026-12-11T08:51:39.1234000Z")]
    [TestCase("2026-12-11T08:51:39.1230000Z")]
    [TestCase("2026-12-11T08:51:39.1200000Z")]
    [TestCase("2026-12-11T08:51:39.1000000Z")]
    [TestCase("2026-12-11T08:51:39.0000000Z")]
    [TestCase("2026-12-11T08:51:39Z")]
    public void NativeRoundtripTimestampsStayExactAcrossWalletAndAllUnlocks(string timestamp)
    {
        var value=Evaluation(timestamp);var output=Serialize(value);
        Assert.AreEqual(JTokenType.String,output["walletReceipt"]["TimestampUtc"].Type);
        Assert.AreEqual(timestamp,(string)output["walletReceipt"]["TimestampUtc"],"Never trim trailing zeros in the wallet.");
        Assert.AreEqual(timestamp,(string)output["walletReceipt"]["ShopReceipt"]["CaseOpening"]["TimestampUtc"],"Nested case timestamp remains literal.");
        Assert.AreEqual(timestamp,(string)output["characterUnlocks"][0]["TimestampUtc"]);
        foreach(var unlock in output["abilityUnlocks"])Assert.AreEqual(timestamp,(string)unlock["TimestampUtc"]);
    }
    [TestCase("2026-12-11T08:51:39.0Z")]
    [TestCase("2026-12-11T08:51:39.10Z")]
    [TestCase("2026-12-11T08:51:39.120Z")]
    [TestCase("2026-12-11T08:51:39.1230Z")]
    [TestCase("2026-12-11T08:51:39.12340Z")]
    [TestCase("2026-12-11T08:51:39.123450Z")]
    [TestCase("2026-12-11T08:51:39.1234560Z")]
    public void FractionalWidthsAreStringsRatherThanDates(string timestamp)
    {
        Assert.AreEqual(timestamp,(string)Serialize(Evaluation(timestamp))["walletReceipt"]["TimestampUtc"]);
    }
    [Test] public void WalletRemainsTheCompleteFieldOnlyWireIncludingNestedLiteralStrings()
    {
        var value=Evaluation("2026-12-11T08:51:39.4598360Z");string before=JsonUtility.ToJson(value.walletReceipt);
        var expected=Literal(before);var actual=Serialize(value)["walletReceipt"];
        Assert.IsTrue(JToken.DeepEquals(expected,actual),"Whole wallet JSON must retain the JsonUtility field-only values.");
        Assert.AreEqual(before,JsonUtility.ToJson(value.walletReceipt),"Serialization must not mutate the receipt.");
        Assert.AreEqual("2026-12-11T08:51:39.1000000Z",(string)actual["SourceId"]);
        Assert.AreEqual(value.walletReceipt.ShopReceipt.Offer.NameEs,(string)actual["ShopReceipt"]["Offer"]["NameEs"]);
        Assert.IsFalse(((JContainer)actual).DescendantsAndSelf().OfType<JProperty>().Any(p=>p.Name=="CharacterBasisPoints"),"Derived properties must stay out of committed wallet wire.");
    }
    [Test] public void QuoteKeepsItsExistingJsonNetDerivedProperties()
    {
        var quote=new GuestShopQuote{Status=GuestShopStatus.Ready,Offer=Offer(),Odds=new[]{new GuestShopOddsRow{Numerator=1,Denominator=4}}};
        var value=Evaluation("2026-12-11T08:51:39.1000000Z");value.walletReceipt=null;value.quote=quote;
        var actual=Serialize(value);
        Assert.AreEqual(JTokenType.Null,actual["walletReceipt"].Type);
        Assert.IsTrue(JToken.DeepEquals(JObject.FromObject(quote),actual["quote"]),"Quote must keep its full existing Json.NET wire.");
        Assert.AreEqual(6400,(int)actual["quote"]["Offer"]["EconomyTable"]["CharacterBasisPoints"]);
        Assert.AreEqual(25m,(decimal)actual["quote"]["Odds"][0]["Percentage"]);
    }
    [Test] public void NullWalletAndQuoteKeepTheirEnvelopeShape()
    {
        var value=Evaluation("2026-12-11T08:51:39.0000000Z");value.walletReceipt=null;
        value.characterUnlocks=Array.Empty<GuestCharacterUnlockReceipt>();value.abilityUnlocks=Array.Empty<GuestAbilityUnlockReceipt>();
        var actual=Serialize(value);
        Assert.AreEqual(JTokenType.Null,actual["walletReceipt"].Type);Assert.AreEqual(JTokenType.Null,actual["quote"].Type);
        Assert.AreEqual(0,((JArray)actual["characterUnlocks"]).Count);Assert.AreEqual(0,((JArray)actual["abilityUnlocks"]).Count);
        CollectionAssert.AreEquivalent(new[]{"schema","inputSha256","enginePin","status","walletReceipt","characterUnlocks","abilityUnlocks","quote"},actual.Properties().Select(p=>p.Name));
    }
}
#endif
