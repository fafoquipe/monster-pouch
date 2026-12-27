using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Local.Tests
{
    public sealed class SchemaBackupTrophyMigrationTests
    {
        string directory,primary;LocalGuestProfileStore store;
        [SetUp]public void SetUp()
        {
            directory=Path.Combine(Path.GetTempPath(),"EronyaSchemaBackupTests",Guid.NewGuid().ToString("N"));
            store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);primary=Path.Combine(directory,"guest-profile.json");
        }
        [TearDown]public void TearDown()
        {
            string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaSchemaBackupTests"))+Path.DirectorySeparatorChar;
            Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
        JObject Historical(int wins)
        {
            var profile=store.Reload();
            var engine=(TrophyLadderEngine)typeof(GuestTrophyLadder).GetMethod("CreateRoadV4Engine",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
            var state=engine.CreateState(profile.ProfileId);
            for(int i=0;i<wins+(wins>0?1:0);i++)
            {
                bool won=i<wins;string id=Guid.NewGuid().ToString("N");
                var receipt=new TrophyMatchReceipt{PlayerId=state.PlayerId,OpponentPlayerId="other",MatchId=id,SourceModeId="online",
                    PlayerTrophiesBefore=state.CurrentTrophies,OpponentTrophiesBefore=0,Outcome=won?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,
                    Eligibility=TrophyMatchEligibility.ApprovedCompetitive,EligibilityEvidenceId="local-online:"+id+":"+(won?"3:0":"0:3")+":"+new string('A',64)};
                var applied=engine.Record(state,receipt,state.Revision);Assert.AreEqual(TrophyLadderStatus.Applied,applied.Status,applied.Reason);state=applied.State;
            }
            profile.Version=16;profile.TrophyLadder=state;profile.Revision=state.Revision;
            return JObject.Parse(JsonUtility.ToJson(profile));
        }
        void Write(JObject profile)
        {
            string payload=profile.ToString(Formatting.None),hash;
            using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","");
            File.WriteAllText(primary,new JObject{{"Version",1},{"Payload",payload},{"Sha256",hash}}.ToString(Formatting.None));
        }
        [TestCase(0)][TestCase(12)]public void ApprovedPredecessorChangesOnlyPolicyMetadataAndKeepsEveryHistoricalAdjustment(int wins)
        {
            var old=Historical(wins);Write(old);byte[] raw=File.ReadAllBytes(primary);
            var before=store.Reload();Assert.IsFalse(store.NeedsRecovery);
            Assert.AreNotEqual((string)old["TrophyLadder"]["PolicySignature"],before.TrophyLadder.PolicySignature);
            Assert.IsTrue(store.PersistVersion17ForBackup(before.ProfileId,before.Revision));
            var after=store.Reload();var current=JObject.Parse(JsonUtility.ToJson(after));
            Assert.AreEqual(17,after.Version);Assert.AreEqual(before.Revision,after.Revision);
            foreach(string key in new[]{"PlayerId","Revision","CurrentTrophies","HighestTrophies","Matches"})Assert.IsTrue(JToken.DeepEquals(old["TrophyLadder"][key],current["TrophyLadder"][key]),key);
            Assert.IsTrue(JToken.DeepEquals(old["WalletEvents"],current["WalletEvents"]));
            Assert.AreEqual(wins>0?1:0,after.TrophyLadder.HistoricalSegments.Length);
            if(wins>0){Assert.Greater(after.HighestTrophies,after.Trophies);Assert.AreEqual(wins+1,after.TrophyLadder.HistoricalSegments[0].EndMatchIndex);}
            Assert.IsTrue(Directory.GetFiles(directory,"*.pre-schema-v17-*.bak").Any(f=>File.ReadAllBytes(f).SequenceEqual(raw)));
            Assert.IsFalse(store.PersistVersion17ForBackup(after.ProfileId,after.Revision));
        }
        [Test]public void BackupPreservationWorksWithLongButSupportedWindowsPaths()
        {
            string nested=Path.Combine(directory,new string('x',35));
            Directory.CreateDirectory(nested);
            store=new LocalGuestProfileStore(nested);store.OpenOrCreate(false);
            primary=Path.Combine(nested,"guest-profile.json");
            var old=Historical(0);Write(old);byte[] raw=File.ReadAllBytes(primary);
            string backup=Path.Combine(nested,"guest-profile.backup.json");
            File.WriteAllBytes(backup,raw);
            Assert.Less(backup.Length+84,260,"Retained file stays within Windows MAX_PATH");
            Assert.Greater(backup.Length+84+41,260,"Old temporary name would exceed MAX_PATH");
            var before=store.Reload();
            Assert.IsTrue(store.PersistVersion17ForBackup(before.ProfileId,before.Revision));
            var retained=Directory.GetFiles(nested,"*.pre-schema-v17-*.bak");
            Assert.AreEqual(2,retained.Length);
            foreach(var file in retained)CollectionAssert.AreEqual(raw,File.ReadAllBytes(file));
            Assert.IsEmpty(Directory.GetFiles(nested,".schema-*.tmp"));
        }
        [Test]public void UnknownHistoricalFieldStillRejectsAndPreservesExactSource()
        {
            var old=Historical(0);old["TrophyLadder"]["FutureReceiptMetadata"]="must-not-drop";Write(old);
            byte[] raw=File.ReadAllBytes(primary);var before=store.Reload();
            Assert.Throws<InvalidDataException>(()=>store.PersistVersion17ForBackup(before.ProfileId,before.Revision));
            CollectionAssert.AreEqual(raw,File.ReadAllBytes(primary));
        }
    }
}
