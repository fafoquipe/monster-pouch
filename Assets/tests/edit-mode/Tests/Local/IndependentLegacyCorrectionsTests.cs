// Independent regressions, integrated by root. Fixtures are synthetic; no real save access.
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using MonsterPouch.Local.Accounts;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests
{
    public sealed class IndependentLegacyCorrectionsTests
    {
        static string NullMetadataFixture()
        {
            using(var input=new MemoryStream(Convert.FromBase64String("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")))
            using(var gzip=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress))
            using(var reader=new StreamReader(gzip,Encoding.UTF8))return reader.ReadToEnd();
        }
        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId => "SyntheticUser1";
            public Task<string> AccessTokenAsync(CancellationToken cancel) => Task.FromResult("synthetic-bearer");
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            public string Body;
            public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string json,int max,CancellationToken cancel)
                => Task.FromResult(new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=Body});
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string bearer,CancellationToken cancel)
                => throw new AssertionException("No sockets in this test.");
        }
        [Test]
        public async Task ApprovedBackendNullMetadataListRemainsReadable()
        {
            var transport=new Transport{Body=NullMetadataFixture()};
            using(var client=new OnlineCanonicalProfileClient("https://fixture.invalid",new Identity(),OnlineLegacyRecognitionFixtures.Catalogue(),transport))
            {
                var profile=await client.ReadProgressAsync();
                Assert.IsNull(profile.LegacyRecognition.Selections.DeckRecord.OriginalLegacyWhelps);
                Assert.IsFalse(profile.LegacyRecognition.CompetitiveHistoryVerified);
            }
        }
        [Test]
        public void NewtonsoftR2ReproIsDocumentedAndSchema2ReaderRejectsBeforeReplacement()
        {
            // Native71 confirmed this substitution. Keep the repro visible; the
            // previous preservation expectation was impossible with this parser.
            JObject parsed;
            using(var reader=new JsonTextReader(new StringReader("{\"value\":\"\\ud800X\\udc00\"}")){DateParseHandling=DateParseHandling.None})
                parsed=JObject.Load(reader);
            Assert.AreEqual("\ufffdX\ufffd",(string)parsed["value"],"Pinned Newtonsoft R2 evidence");
            string json=OnlineLegacyRecognitionFixtures.V2.Replace("\"OriginalLegacyMonster\":\"bugaloo\"","\"OriginalLegacyMonster\":\"\\ud800X\\udc00\"");
            Assert.AreNotEqual(OnlineLegacyRecognitionFixtures.V2,json);
            using(var client=new OnlineCanonicalProfileClient("https://fixture.invalid",new Identity(),OnlineLegacyRecognitionFixtures.Catalogue(),new Transport{Body=json}))
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await client.ReadProgressAsync());
            // Complete BuildV2/PrepareV2 rejection and valid UTF8 transport are
            // exercised by EronyaLegacyProposalBuilderTests, not a helper-only test.
        }
        static string Sha(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
        [Test]
        public void ExplicitUpgradeRetainsDifferentPrimaryAndSecondaryByteForByteAndAllNonTrophyFields()
        {
            string parent=Path.Combine(Path.GetTempPath(),"EronyaIndependentReview"),root=Path.Combine(parent,Guid.NewGuid().ToString("N"));
            try
            {
                var store=new LocalGuestProfileStore(root);store.OpenOrCreate(false);
                string primary=Path.Combine(root,"guest-profile.json"),backup=Path.Combine(root,"guest-profile.backup.json");
                var envelope=JObject.Parse(File.ReadAllText(primary));var old=JObject.Parse((string)envelope["Payload"]);old["Version"]=16;
                string payload=old.ToString(Formatting.None);envelope["Payload"]=payload;envelope["Sha256"]=Sha(Encoding.UTF8.GetBytes(payload)).ToUpperInvariant();
                byte[] a=Encoding.UTF8.GetBytes(envelope.ToString(Formatting.None)),b=Encoding.UTF8.GetBytes(envelope.ToString(Formatting.Indented)+"\n");
                Assert.IsFalse(a.SequenceEqual(b));File.WriteAllBytes(primary,a);File.WriteAllBytes(backup,b);
                var before=store.Reload();Assert.IsFalse(store.NeedsRecovery);
                Assert.IsTrue(store.PersistVersion17ForBackup(before.ProfileId,before.Revision));
                CollectionAssert.AreEqual(a,File.ReadAllBytes(primary+".pre-schema-v17-"+Sha(a)+".bak"));
                CollectionAssert.AreEqual(b,File.ReadAllBytes(backup+".pre-schema-v17-"+Sha(b)+".bak"));
                var current=JObject.Parse(JsonUtility.ToJson(store.Reload()));
                foreach(var property in old.Properties())
                    if(property.Name!="Version"&&property.Name!="TrophyLadder")Assert.IsTrue(JToken.DeepEquals(property.Value,current[property.Name]),property.Name);
                foreach(string key in new[]{"PlayerId","Revision","CurrentTrophies","HighestTrophies","Matches"})
                    Assert.IsTrue(JToken.DeepEquals(old["TrophyLadder"][key],current["TrophyLadder"][key]),key);
            }
            finally
            {
                string target=Path.GetFullPath(root),prefix=Path.GetFullPath(parent)+Path.DirectorySeparatorChar;
                Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
                if(Directory.Exists(target))Directory.Delete(target,true);
            }
        }
    }
}
