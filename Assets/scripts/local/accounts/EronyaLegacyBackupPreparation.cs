using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;

namespace MonsterPouch.Local.Accounts
{
    public static class EronyaLegacyBackupPreparation
    {
        // Called only from the existing manually requested, verified backup flow.
        public static EronyaGoogleBackup Capture(string accountRoot,string exportRoot,string verifiedUgs,string verifiedPlayGames,
            MatchConfig config,OnlineCanonicalCatalogue catalogue,Func<string,string> readPreference,Action<Exception> exportFailed=null)
            => CaptureWithCatalogueFactory(accountRoot,exportRoot,verifiedUgs,verifiedPlayGames,config,()=>catalogue,readPreference,exportFailed);

        // Keep Capture's existing signature (including null catalogue calls) unambiguous.
        public static EronyaGoogleBackup CaptureWithCatalogueFactory(string accountRoot,string exportRoot,string verifiedUgs,string verifiedPlayGames,
            MatchConfig config,Func<OnlineCanonicalCatalogue> catalogueFactory,Func<string,string> readPreference,Action<Exception> exportFailed=null)
        {
            var captured=EronyaGoogleLocalSaves.Capture(accountRoot,verifiedUgs,verifiedPlayGames,config,readPreference);
            try
            {
                var catalogue=catalogueFactory();
                // PrepareV2 retains the complete original before returning false for v16.
                var retained=EronyaLegacyExportStore.PrepareV2(exportRoot,captured.Encode(),verifiedUgs,verifiedPlayGames,config,catalogue);
                if(!retained.ProposalReady)
                {
                    var record=JObject.Parse((string)JObject.Parse(captured.Files.Single(f=>f.Path=="GuestProfile/guest-profile.json").Text)["Payload"]);
                    long capturedRevision=record["Revision"].Value<long>();
                    var store=new LocalGuestProfileStore(Path.Combine(accountRoot,"GuestProfile"));
                    if(store.PersistVersion17ForBackup(captured.LocalProfileId,capturedRevision))
                    {
                        captured=EronyaGoogleLocalSaves.Capture(accountRoot,verifiedUgs,verifiedPlayGames,config,readPreference);
                        EronyaLegacyExportStore.PrepareV2(exportRoot,captured.Encode(),verifiedUgs,verifiedPlayGames,config,catalogue);
                    }
                }
            }
            catch(Exception error){exportFailed?.Invoke(error);}
            // Review-copy failure does not prevent the original Google backup.
            return captured;
        }
    }
}
