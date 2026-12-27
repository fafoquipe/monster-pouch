using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using MonsterPouch.Gameplay.Progression;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        // Explicit backup preparation only. Reload remains read-only; this never
        // changes economic revision, rewards, inventory or competitive history.
        public bool PersistVersion17ForBackup(string expectedProfileId, long expectedRevision)
        {
            using (Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery||profile==null||profile.ProfileId!=expectedProfileId||profile.Revision!=expectedRevision)
                    throw new InvalidDataException("backup-schema-profile-changed");
                byte[] original=File.ReadAllBytes(primary);
                var envelope=ParseSchemaBackup(Encoding.UTF8.GetString(original));
                var previous=ParseSchemaBackup((string)envelope["Payload"]);
                int version=(int)previous["Version"];
                if(version==LocalGuestProfile.CurrentVersion)return false;
                if(version!=16||LocalGuestProfile.CurrentVersion!=17)
                    throw new InvalidDataException("backup-schema-upgrade-review-required");
                var current=ParseSchemaBackup(JsonUtility.ToJson(profile));
                var comparable=(JObject)previous.DeepClone();
                comparable["TrophyLadder"]=ValidatedTrophyUpgrade(previous["TrophyLadder"],current["TrophyLadder"]);
                PreserveSourceFields(comparable,current,true);
                PreserveSchemaBackup(primary,original);
                if(File.Exists(backup))PreserveSchemaBackup(backup,File.ReadAllBytes(backup));
                Save(profile);
                return true;
            }
        }
        static JToken ValidatedTrophyUpgrade(JToken previous,JToken current)
        {
            if(!(previous is JObject)||!(current is JObject))throw new InvalidDataException("backup-schema-trophy-required");
            var original=JsonUtility.FromJson<TrophyLadderState>(previous.ToString(Formatting.None));
            // Confirm every old field is represented before using the typed engine.
            // Unknown metadata or changes outside its approved migration remain errors.
            PreserveSourceFields(previous,ParseSchemaBackup(JsonUtility.ToJson(original)));
            var migration=GuestTrophyLadder.CreateEngine().UpgradeState(original);
            if(migration.Status!=TrophyLadderStatus.Ready)throw new InvalidDataException("backup-schema-trophy-migration-rejected");
            var expected=ParseSchemaBackup(JsonUtility.ToJson(migration.State));
            foreach(string key in new[]{"PlayerId","Revision","CurrentTrophies","HighestTrophies","Matches"})
                if(!JToken.DeepEquals(previous[key],expected[key]))throw new InvalidDataException("backup-schema-trophy-progress-changed");
            if(!JToken.DeepEquals(expected,current))throw new InvalidDataException("backup-schema-trophy-upgrade-mismatch");
            return expected;
        }
        static JObject ParseSchemaBackup(string json)
        {
            using(var reader=new JsonTextReader(new StringReader(json)){DateParseHandling=DateParseHandling.None,MaxDepth=128})
            {
                var value=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                if(reader.Read())throw new InvalidDataException("backup-schema-trailing-json");
                return value;
            }
        }
        static void PreserveSourceFields(JToken original,JToken current,bool root=false)
        {
            if(original is JObject obj&&current is JObject upgraded)
            {
                foreach(var property in obj.Properties())
                {
                    if(root&&property.Name=="Version")continue;
                    if(!upgraded.TryGetValue(property.Name,StringComparison.Ordinal,out var value))
                        throw new InvalidDataException("backup-schema-unknown-field");
                    PreserveSourceFields(property.Value,value);
                }
            }
            else if(original is JArray items&&current is JArray values)
            {
                if(items.Count!=values.Count)throw new InvalidDataException("backup-schema-array-changed");
                for(int i=0;i<items.Count;i++)PreserveSourceFields(items[i],values[i]);
            }
            else if(!JToken.DeepEquals(original,current))throw new InvalidDataException("backup-schema-value-changed:"+original.Path+":"+original.Type+"->"+current.Type);
        }
        static void PreserveSchemaBackup(string path,byte[] bytes)
        {
            string hash;using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            string retained=path+".pre-schema-v17-"+hash+".bak";
            if(File.Exists(retained))
            {
                if(!File.ReadAllBytes(retained).SequenceEqual(bytes))throw new IOException("backup-schema-copy-conflict");
                return;
            }
            string pending=Path.Combine(Path.GetDirectoryName(path),".schema-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
                File.Move(pending,retained);
            }
            finally{if(File.Exists(pending))File.Delete(pending);}
        }
    }
}
