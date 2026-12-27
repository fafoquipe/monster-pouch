#if UNITY_EDITOR
using System;
using System.IO;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Local.Tests
{
    public sealed class CanonicalGeneralShopDevelopmentMarkerTests
    {
        MatchConfig characters;
        CanonicalGeneralShopNative engine;
        JObject input;
        [SetUp] public void Setup()
        {
            characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            input=(JObject)JObject.Parse(OnlineGeneralShopRootFixtures.Json[0])["input"].DeepClone();
            var catalogue=JsonUtility.FromJson<GuestShopCatalogue>(Resources.Load<TextAsset>("MonsterPouch/Economy/ShopCatalogue").text);
            var native=OnlineAuthorityRelease.CreateCatalogue(characters);
            var pin=(JObject)input["enginePin"].DeepClone();pin["characterCatalogueSha256"]=native.Sha256;
            engine=new CanonicalGeneralShopNative(characters,catalogue,null,pin.ToObject<CanonicalGeneralShopEnginePin>(),native.Sha256);
            input["enginePin"]=pin;
        }
        [TearDown] public void Cleanup(){if(characters!=null)UnityEngine.Object.DestroyImmediate(characters);}
        [TestCase(false)] [TestCase(true)]
        public void ReleaseAbsentAndRecognizedIntegerZeroProduceNativeResults(bool includeZero)
        {
            var legacy=(JObject)input["legacyGuest"];
            if(includeZero)legacy["DevelopmentMode"]=0;else legacy.Remove("DevelopmentMode");
            string original=input.ToString(Formatting.None);
            var quote=(JObject)input.DeepClone();quote["operation"]="quote";quote["request"]=null;
            Assert.AreEqual("Ready",(string)JObject.Parse(engine.QuoteJson(quote.ToString(Formatting.None)))["status"]);
            Assert.AreEqual("Committed",(string)JObject.Parse(engine.EvaluateForTests(original,_=>0))["status"]);
            Assert.AreEqual(original,input.ToString(Formatting.None),"The recognized archive remains intact.");
        }
        [TestCase("1")] [TestCase("2")] [TestCase("-1")] [TestCase("null")]
        [TestCase("\"0\"")] [TestCase("false")] [TestCase("{}")] [TestCase("[]")] [TestCase("0.0")]
        public void NonzeroOrMistypedDevelopmentMarkerIsRejectedBeforeAnyRoll(string json)
        {
            ((JObject)input["legacyGuest"])["DevelopmentMode"]=JToken.Parse(json);
            int rolls=0;
            Assert.Throws<InvalidDataException>(()=>engine.EvaluateForTests(input.ToString(Formatting.None),_=>{rolls++;return 0;}));
            Assert.AreEqual(0,rolls);
            input["operation"]="quote";input["request"]=null;
            Assert.Throws<InvalidDataException>(()=>engine.QuoteJson(input.ToString(Formatting.None)));
        }
        [Test] public void OtherUnknownLegacyFieldsRemainStrictlyRejected()
        {
            ((JObject)input["legacyGuest"])["DevelopmentMode"]=0;
            ((JObject)input["legacyGuest"])["UnrecognizedBalanceOverride"]=100;
            Assert.Throws<JsonSerializationException>(()=>engine.EvaluateForTests(input.ToString(Formatting.None),_=>0));
        }
    }
}
#endif
