// Native adapter is also compiled for Editor verification. It is excluded from Android.
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class CanonicalGeneralShopEnginePin
    {
        public string id,sourceSha256,characterCatalogueSha256;
        public int catalogueVersion;
        public string catalogueSignature;
    }
    [Serializable] public sealed class CanonicalGeneralShopEvaluation
    {
        public int schema=1;
        public string inputSha256,status;
        public CanonicalGeneralShopEnginePin enginePin;
        public GuestWalletEvent walletReceipt;
        public GuestCharacterUnlockReceipt[] characterUnlocks=Array.Empty<GuestCharacterUnlockReceipt>();
        public GuestAbilityUnlockReceipt[] abilityUnlocks=Array.Empty<GuestAbilityUnlockReceipt>();
        public GuestShopQuote quote;
    }

    /// <summary>Private server adapter; not a CloudCode/public request handler.
    /// The host supplies frozen native catalogs and identity-verified canonical
    /// snapshots from its private binding. Never deserialize a phone's result.</summary>
    public sealed class CanonicalGeneralShopNative
    {
        readonly MatchConfig characters;
        readonly GuestShopCatalogue catalogue;
        readonly GuestPouchRoomConfiguration cases;
        readonly CanonicalGeneralShopEnginePin pin;
        readonly string characterJsonSha256;
        readonly int eronyaWeight,legacyWeight;
        public static CanonicalGeneralShopEnginePin Describe(MatchConfig characters,GuestShopCatalogue catalogue,
            string buildId,string sourceSha256,string characterCatalogueSha256)
        {
            if(characters==null||catalogue==null)throw new ArgumentException("Native catalogues required.");
            catalogue.Validate(characters);
            return new CanonicalGeneralShopEnginePin{id=buildId,sourceSha256=sourceSha256,characterCatalogueSha256=characterCatalogueSha256,
                catalogueVersion=catalogue.Version,catalogueSignature=catalogue.Signature()};
        }
        public string EnginePinJson=>JObject.FromObject(pin).ToString(Formatting.None);
        public CanonicalGeneralShopNative(MatchConfig characters,GuestShopCatalogue catalogue,
            GuestPouchRoomConfiguration cases,CanonicalGeneralShopEnginePin pin,string loadedCharacterCatalogueSha256)
        {
            if(characters==null||catalogue==null||pin==null||string.IsNullOrEmpty(pin.id)||
                !Hex(pin.sourceSha256,false)||!Hex(pin.characterCatalogueSha256,false)||
                pin.characterCatalogueSha256!=loadedCharacterCatalogueSha256)
                throw new ArgumentException("Frozen native source and character catalogue pins required.");
            this.characters=characters;this.catalogue=catalogue.Snapshot();this.catalogue.Validate(characters);
            this.cases=cases?.Snapshot();this.pin=JObject.FromObject(pin).ToObject<CanonicalGeneralShopEnginePin>();
            if(!this.catalogue.EnabledForLocalPlay||this.catalogue.Version!=pin.catalogueVersion||
                this.catalogue.Signature()!=pin.catalogueSignature)throw new ArgumentException("Native shop catalogue pin differs.");
            characterJsonSha256=Hash(JsonUtility.ToJson(characters));
            eronyaWeight=GuestProgressionCatalogue.NewCharacterGroupWeight;legacyWeight=GuestProgressionCatalogue.LegacyCharacterGroupWeight;
        }
        public string EvaluateJson(string inputJson)=>Serialize(Evaluate(inputJson,null));
        public string QuoteJson(string inputJson)=>Serialize(Evaluate(inputJson,null,true));
#if UNITY_INCLUDE_TESTS || UNITY_EDITOR || ERONYA_OFFLINE_HARNESS
        // Test-only seam. Never installed as a public method on a deployed host.
        public string EvaluateForTests(string inputJson,Func<int,int> samples)=>Serialize(Evaluate(inputJson,samples));
#endif
        CanonicalGeneralShopEvaluation Evaluate(string inputJson,Func<int,int> samples,bool quoteOnly=false)
        {
            if(inputJson==null||Encoding.UTF8.GetByteCount(inputJson)>1048576)throw new ArgumentException("Native shop input capacity.");
            if(Hash(JsonUtility.ToJson(characters))!=characterJsonSha256)throw new InvalidOperationException("Character catalogue changed after pinning.");
            if(GuestProgressionCatalogue.NewCharacterGroupWeight!=eronyaWeight||GuestProgressionCatalogue.LegacyCharacterGroupWeight!=legacyWeight)
                throw new InvalidOperationException("Native case group weights changed after pinning.");
            JObject input;
            using(var reader=new JsonTextReader(new StringReader(inputJson)){DateParseHandling=DateParseHandling.None,MaxDepth=64})
                input=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            if((int?)input["schema"]!=1||(string)input["operation"]!=(quoteOnly?"quote":"purchase")||
                !JToken.DeepEquals(input["enginePin"],JObject.FromObject(pin)))throw new ArgumentException("Private shop operation or pin differs.");
            string user=(string)input["userId"];
            if(string.IsNullOrEmpty(user)||!System.Text.RegularExpressions.Regex.IsMatch(user,@"\Augs:[A-Za-z0-9_-]{1,96}\z"))throw new ArgumentException("Authenticated UGS identity required.");
            var profile=Project(input,user);
            var output=new CanonicalGeneralShopEvaluation{inputSha256=Hash(inputJson),enginePin=JObject.FromObject(pin).ToObject<CanonicalGeneralShopEnginePin>()};
            if(quoteOnly)
            {
                output.quote=LocalGuestProfileStore.QuoteCanonicalGeneralShop(profile,characters,catalogue,(string)input["offerId"],cases);
                output.status=output.quote.Status.ToString();return output;
            }
            var q=input["request"] as JObject??throw new ArgumentException("Purchase request required.");
            var request=new GuestShopRequest{RequestId=(string)q["requestId"],ProfileId=profile.ProfileId,OfferId=(string)q["offerId"],
                ExpectedRevision=(long)q["expectedRevision"],Payment=(GuestShopPayment)(int)q["payment"],
                CatalogueVersion=(int)q["catalogueVersion"],CatalogueSignature=(string)q["catalogueSignature"],CaseRewardSignature=(string)q["caseRewardSignature"]};
            // Full original core handles access, RNG/pity, costs, eligibility,
            // cases, resource replacements and native acquisition/Trick receipts.
            var result=LocalGuestProfileStore.EvaluateCanonicalGeneralShop(profile,characters,catalogue,request,cases,samples);
            output.status=result.Status.ToString();
            if(result.Status!=GuestShopStatus.Committed)return output;
            output.walletReceipt=result.Receipt;
            var oldCharacters=new HashSet<string>(profile.CharacterUnlocks.Select(r=>r.ReceiptId),StringComparer.Ordinal);
            var oldAbilities=new HashSet<string>(profile.AbilityUnlocks.Select(r=>r.ReceiptId),StringComparer.Ordinal);
            output.characterUnlocks=result.Profile.CharacterUnlocks.Where(r=>!oldCharacters.Contains(r.ReceiptId)).ToArray();
            output.abilityUnlocks=result.Profile.AbilityUnlocks.Where(r=>!oldAbilities.Contains(r.ReceiptId)).ToArray();
            if(result.Profile.Revision!=checked(profile.Revision+1))throw new InvalidDataException("Native shop revision differs.");
            return output;
        }
        LocalGuestProfile Project(JObject input,string user)
        {
            var a=input["account"] as JObject??throw new ArgumentException("Canonical account required.");
            LocalGuestProfile p;
            if(input["legacyGuest"]?.Type!=JTokenType.Null&&input["legacyGuest"]!=null)
            {
                var legacy=input["legacyGuest"] as JObject??throw new InvalidDataException("Native legacy object required.");
                var release=(JObject)legacy.DeepClone();
                // The recognized legacy schema permits the editor-only marker only
                // when it is the integer zero. Release binaries have no such field.
                // Reject development profiles in every build; never enable dev code
                // on the server or ignore unknown fields to deserialize this marker.
                var development=release.Property("DevelopmentMode");
                if(development!=null)
                {
                    if(development.Value.Type!=JTokenType.Integer||development.Value.ToString(Formatting.None)!="0")
                        throw new InvalidDataException("Development legacy profiles are not accepted.");
                    development.Remove();
                }
                // Preserve the original input/archive and exact Int64 *UtcTicks.
                // All other fields still use the strict typed native schema.
                p=release.ToObject<LocalGuestProfile>(JsonSerializer.Create(new JsonSerializerSettings{
                    DateParseHandling=DateParseHandling.None,MissingMemberHandling=MissingMemberHandling.Error}));
            }
            else
            {
                var origin=a["serverEnrollment"] as JObject;
                if(origin==null||(string)origin["policyId"]!=StarterRoster.QuickReceiptId||
                    !StarterRoster.TryBuildQuick((string)origin["starterId"],characters,out var deck))throw new InvalidDataException("Native starter provenance required.");
                p=new LocalGuestProfile{ProfileId=Hash(user).Substring(0,32),CollectionMode=GuestCollectionMode.StarterInventory,
                    OnboardingStage=GuestOnboardingStage.Tutorial};
                p.InitializeTrophyLadder();
                string timestamp=DateTimeOffset.FromUnixTimeMilliseconds((long)origin["createdAt"]).UtcDateTime.ToString("O",CultureInfo.InvariantCulture);
                p.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.QuickReceiptId,Deck=deck,TimestampUtc=timestamp});
                foreach(var id in p.GetOwnedCharacterIds())LocalGuestProfileStore.EnsureCharacterTricks(p,characters,id,GuestUnlockSource.Tutorial,timestamp);
            }
            if(p==null||p.WalletEvents==null||p.CharacterUnlocks==null||p.AbilityUnlocks==null)throw new InvalidDataException("Missing native state.");
            var history=input["history"] as JArray??throw new ArgumentException("Native committed history required.");
            if(history.Count>512)throw new ArgumentException("Native history capacity.");
            foreach(var entry in history)
            {
                p.WalletEvents.Add(JsonUtility.FromJson<GuestWalletEvent>(entry["walletReceipt"].ToString(Formatting.None)));
                p.CharacterUnlocks.AddRange(entry["characterUnlocks"].ToObject<GuestCharacterUnlockReceipt[]>());
                p.AbilityUnlocks.AddRange(entry["abilityUnlocks"].ToObject<GuestAbilityUnlockReceipt[]>());
            }
            // Preserve the native historical trophy ladder for grandfathered
            // faction access. HighestTrophies reads the current canonical value;
            // no invented trophy match or edited historical receipt is necessary.
            p.Revision=(long)a["revision"];
            p.CanonicalGeneralShopHighest=(long)a["highestTrophies"];
            p.CanonicalGeneralShopBalances=new[]{(long)a["earthkens"],(long)a["sunkens"],(long)a["earnedSaturnkens"]};
            // Let the original ShopProfileStatus return the original refusal.
            // Never manufacture a starter or rights for an incompatible legacy.
            if(p.CollectionMode!=GuestCollectionMode.StarterInventory||p.HasLegacyAccess||p.Starter==null)return p;
            var inventory=a["inventory"];
            var owned=inventory["characterIds"].ToObject<string[]>();
            if(!p.GetOwnedCharacterIds().OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(owned.OrderBy(x=>x,StringComparer.Ordinal)))
                throw new InvalidDataException("Canonical inventory lacks matching native provenance.");
            var access=inventory["abilityAccess"];
            if((bool)access["unrestricted"])throw new InvalidDataException("Unrestricted inventory is not a native shop account.");
            var expected=((JArray)access["entries"]).SelectMany(e=>e["abilityIds"].Select(b=>(string)e["characterId"]+"\n"+(string)b)).OrderBy(x=>x,StringComparer.Ordinal);
            var actual=p.AbilityUnlocks.Select(b=>b.CharacterId+"\n"+b.AbilityId).OrderBy(x=>x,StringComparer.Ordinal);
            if(!actual.SequenceEqual(expected)||p.WalletEvents.Select(w=>w.Id).Distinct(StringComparer.Ordinal).Count()!=p.WalletEvents.Count||
                p.CharacterUnlocks.Select(c=>c.ReceiptId).Distinct(StringComparer.Ordinal).Count()!=p.CharacterUnlocks.Count||
                p.AbilityUnlocks.Select(b=>b.ReceiptId).Distinct(StringComparer.Ordinal).Count()!=p.AbilityUnlocks.Count)
                throw new InvalidDataException("Native history and canonical rights differ.");
            return p;
        }
        static string Serialize(CanonicalGeneralShopEvaluation value)
        {
            // Native receipts must retain the EXACT field-only JsonUtility wire.
            // Json.NET would add derived properties such as CharacterBasisPoints
            // inside EconomyTable and silently change historical source hashes.
            var envelope=new JObject{["schema"]=1,["inputSha256"]=value.inputSha256,["enginePin"]=JObject.FromObject(value.enginePin),["status"]=value.status,
                ["walletReceipt"]=WalletReceiptJson(value.walletReceipt),
                ["characterUnlocks"]=JArray.FromObject(value.characterUnlocks),["abilityUnlocks"]=JArray.FromObject(value.abilityUnlocks),
                ["quote"]=value.quote==null?JValue.CreateNull():(JToken)JObject.FromObject(value.quote)};
            return envelope.ToString(Formatting.None);
        }
        static JToken WalletReceiptJson(GuestWalletEvent value)
        {
            if(value==null)return JValue.CreateNull();
            // JsonUtility supplies the field-only wire. Treat every string as
            // text: parsing ISO timestamps as dates would trim trailing zeros,
            // breaking exact equality with unlocks and historical receipt hashes.
            using(var reader=new JsonTextReader(new StringReader(JsonUtility.ToJson(value))){DateParseHandling=DateParseHandling.None,MaxDepth=64})
                return JObject.Load(reader);
        }
        static bool Hex(string value,bool upper)=>value!=null&&value.Length==64&&value.All(c=>c>='0'&&c<='9'||(upper?c>='A'&&c<='F':c>='a'&&c<='f'));
        // Node uses lowercase SHA256 for the exact UTF-8 input bytes.
        static string Hash(string value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
