using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MonsterPouch.Local.Accounts
{
    // A review artifact only. This never grants authority, imports, activates or calls a service.
    public sealed class EronyaLegacyProposal
    {
        readonly byte[] archive;
        public string ProposalJson { get; }
        public string ReviewJson { get; }
        public string ArchiveSha256 { get; }
        public string ProposalSha256 { get; }
        public byte[] CopyOriginalArchive() => (byte[])archive.Clone();
        internal EronyaLegacyProposal(byte[] bytes, JObject proposal, JObject review)
        {
            archive = (byte[])bytes.Clone(); ProposalJson = proposal.ToString(Formatting.None);
            ReviewJson = review.ToString(Formatting.Indented); ArchiveSha256 = (string)proposal["archiveSha256"];
            ProposalSha256 = (int)proposal["schema"] == 2 ? EronyaLegacyProposalCanonicalV2.Hash(proposal) :
                EronyaLegacyProposalBuilder.Hash(Encoding.UTF8.GetBytes(EronyaLegacyProposalBuilder.Stable(proposal).ToString(Formatting.None)));
        }
    }
    public static class EronyaLegacyProposalBuilder
    {
        const long MaxSafe = 9007199254740991L;
        // The caller verified both IDs through the account services; backup checksums do not verify ownership.
        public static EronyaLegacyProposal Build(byte[] completeArchive, string verifiedUgsPlayerId,
            string verifiedPlayGamesPlayerId, MatchConfig nativeCatalogue, OnlineCanonicalCatalogue pinnedCanonicalCatalogue) =>
            BuildCore(completeArchive,verifiedUgsPlayerId,verifiedPlayGamesPlayerId,nativeCatalogue,pinnedCanonicalCatalogue,false);
        public static EronyaLegacyProposal BuildV2(byte[] completeArchive,string verifiedUgsPlayerId,
            string verifiedPlayGamesPlayerId,MatchConfig nativeCatalogue,OnlineCanonicalCatalogue pinnedCanonicalCatalogue) =>
            BuildCore(completeArchive,verifiedUgsPlayerId,verifiedPlayGamesPlayerId,nativeCatalogue,pinnedCanonicalCatalogue,true);
        static EronyaLegacyProposal BuildCore(byte[] completeArchive,string verifiedUgsPlayerId,
            string verifiedPlayGamesPlayerId,MatchConfig nativeCatalogue,OnlineCanonicalCatalogue pinnedCanonicalCatalogue,bool fullState)
        {
            Require(nativeCatalogue != null && pinnedCanonicalCatalogue != null, "catalogue-required");
            Require(OnlineCanonicalProfileWire.Player(verifiedUgsPlayerId) && !string.IsNullOrEmpty(verifiedPlayGamesPlayerId), "verified-account-required");
            Require(completeArchive != null && completeArchive.Length > 0 && completeArchive.Length <= EronyaGoogleBackup.MaxBytes, "complete-archive-required");
            var bytes = (byte[])completeArchive.Clone();
            // Reject duplicate JSON keys before the legacy Unity parser could hide them.
            var outer = Parse(new UTF8Encoding(false, true).GetString(bytes), fullState);
            var rawBackup = Parse(Text(outer, "Payload"), fullState);
            Require(Integer(rawBackup["Version"]) == 1 && Text(rawBackup, "Kind") == "eronya-untrusted-offline-backup" && rawBackup["Files"] is JArray && rawBackup["Preferences"] is JArray, "complete-backup-metadata-required");
            // Preflight every structured layer before any JsonUtility/store replay.
            if (fullState) ValidateV2Files(rawBackup);
            var backup = fullState ? ReadV2Backup(outer, rawBackup, verifiedUgsPlayerId, verifiedPlayGamesPlayerId) :
                EronyaGoogleBackup.Decode(bytes, verifiedUgsPlayerId, verifiedPlayGamesPlayerId);
            foreach (var file in backup.Files) Parse(file.Text, fullState);
            var guest = Envelope(backup, EronyaGoogleBackup.AllowedFiles[0], fullState);
            var progressRecord = Envelope(backup, EronyaGoogleBackup.AllowedFiles[1], fullState);
            var deckRecord = Envelope(backup, EronyaGoogleBackup.AllowedFiles[2], fullState);
            if(fullState)ValidateOriginalDeckMetadata(deckRecord);
            long sourceRevision = Safe(guest, "Revision");
            long progressRevision = Safe(progressRecord, "Revision"), deckRevision = Safe(deckRecord, "Revision");
            Require(guest["ProfileKind"]?.Value<string>() == "local-guest" && Text(guest, "ProfileId") == backup.LocalProfileId, "guest-identity-mismatch");
            Require(guest["DevelopmentMode"] == null || Integer(guest["DevelopmentMode"]) == 0, "development-account-rejected");
            // Never infer the entire catalogue from an old unrestricted account.
            Require(Integer(guest["CollectionMode"]) == (int)GuestCollectionMode.StarterInventory && guest["HasLegacyAccess"]?.Type == JTokenType.Boolean && !guest["HasLegacyAccess"].Value<bool>(), "unrestricted-legacy-requires-explicit-review");
            foreach (string collection in new[] { "CharacterUnlocks", "AbilityUnlocks" })
                if (guest[collection] is JArray grants)
                    foreach (var grant in grants)
                    {
                        long source = Integer(grant["Source"]);
                        Require(source >= int.MinValue && source <= int.MaxValue && Enum.IsDefined(typeof(GuestUnlockSource), (int)source), "unknown-or-development-grant-rejected");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        Require((GuestUnlockSource)(int)source != GuestUnlockSource.DeveloperBuild, "developer-grant-rejected");
#endif
                    }
            var progress = Parse(Text(progressRecord, "ProgressJson"), fullState);
            var decks = Parse(Text(deckRecord, "DecksJson"), fullState);
            Require(deckRecord["InventoryProfileId"]?.Type == JTokenType.String && Text(deckRecord, "InventoryProfileId") == backup.LocalProfileId, "deck-identity-unconfirmed");
            Require(progress["Version"]?.Type == JTokenType.Integer && Integer(progress["Version"]) == 1, "progress-version-required");
            // Required sentinels prevent omitted fields being materialized as zero/defaults.
            long level = Safe(progress, "Level"), xp = Safe(progress, "Experience");
            Require(level >= 1 && level <= 10000 && xp <= int.MaxValue, "invalid-progress-range");
            var unlocks = Identifiers(progress["Unlocks"], 1024); var completed = Identifiers(progress["CompletedMatches"], 2000);
            Require(guest["TrophyLadder"] is JObject, "trophy-history-required");
            var ladder = (JObject)guest["TrophyLadder"];
            Safe(ladder, "CurrentTrophies"); Safe(ladder, "HighestTrophies");
            // Validate all local receipts with the real stores, on a private disposable copy only.
            string scratch = Path.Combine(Path.GetTempPath(), "eronya-legacy-proposal-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                foreach (var file in backup.Files)
                {
                    string target = Path.Combine(scratch, file.Path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { var encoded = Encoding.UTF8.GetBytes(file.Text); output.Write(encoded, 0, encoded.Length); }
                }
                EronyaGoogleLocalSaves.ValidateGameStores(scratch, backup, nativeCatalogue);
                var store = new LocalGuestProfileStore(Path.Combine(scratch, "GuestProfile"));
                var profile = store.Reload();
                Require(!store.NeedsRecovery && profile.Revision == sourceRevision, "guest-recovery-required");
                Require(profile.HasAuthoritativeWhelpRoster && !profile.HasLegacyAccess, "explicit-inventory-required");
                // The current canonical baseline has no cosmetic-skin field. Preserve the
                // original archive and require the extended recognition flow before conversion.
                Require(fullState || !profile.WalletEvents.Any(e => e.Kind == GuestWalletEventKind.CharacterSkinPurchase),
                    "legacy-skin-entitlements-preservation-required");
                if (backup.Files.Any(f => f.Path == EronyaGoogleBackup.GiftPath(profile.ProfileId)))
                {
                    var giftStore = new LocalDailyGiftStore(Path.Combine(scratch, "PlayerDailyGifts"));
                    var gifts = giftStore.Read(profile.ProfileId);
                    Require(!giftStore.NeedsRecovery, "legacy-gifts-recovery-required");
                    foreach (var gift in gifts.Receipts)
                    {
                        PermanentCurrency currency;
                        switch (gift.Currency)
                        {
                            case DailyGiftCurrency.Earthkens: currency = PermanentCurrency.Earthcoins; break;
                            case DailyGiftCurrency.Sunkens: currency = PermanentCurrency.Suncoins; break;
                            case DailyGiftCurrency.Saturnkens: currency = PermanentCurrency.Saturncoins; break;
                            default: throw new InvalidDataException("unknown-legacy-gift-currency");
                        }
                        var wallet = profile.WalletEvents.SingleOrDefault(w => w.Id == "daily-gift:" + gift.Day);
                        Require(wallet != null && wallet.Kind == GuestWalletEventKind.FreeCredit && wallet.SourceId == "daily-gift:" + gift.TableId &&
                            wallet.Amounts.Length == 1 && wallet.Amounts[0].Currency == currency && wallet.Amounts[0].Amount == gift.Amount,
                            "legacy-gifts-pending-wallet-sync-review-required");
                    }
                }
                var characters = profile.GetOwnedCharacterIds().Where(id=>id!="miko").OrderBy(id => id, StringComparer.Ordinal).ToArray();
                Require(characters.Length > 0 && characters.Length <= 44 && characters.Distinct(StringComparer.Ordinal).Count() == characters.Length, "duplicate-or-empty-inventory");
                var units = pinnedCanonicalCatalogue.Units.ToDictionary(u => u.Id, StringComparer.Ordinal);
                Require(characters.All(id => units.ContainsKey(id)), "canonical-character-missing");
                var entries = new JArray();
                foreach (string id in characters)
                {
                    var abilities = profile.GetOwnedAbilityIds(id).OrderBy(a => a, StringComparer.Ordinal).ToArray();
                    Require(abilities.Length <= 3 && abilities.Distinct(StringComparer.Ordinal).Count() == abilities.Length && abilities.All(a => units[id].AbilityIds.Contains(a)), "canonical-ability-missing");
                    if (abilities.Length > 0) entries.Add(new JObject { ["characterId"] = id, ["abilityIds"] = new JArray(abilities) });
                }
                long trophies = Safe(profile.Trophies), highest = Safe(profile.HighestTrophies);
                Require(highest >= trophies, "invalid-highest-trophies");
                // FreeBalance contains earned local receipts only; paid commerce is deliberately separate.
                long earth = Safe(profile.FreeBalance(PermanentCurrency.Earthcoins));
                long sun = Safe(profile.FreeBalance(PermanentCurrency.Suncoins));
                long saturn = Safe(profile.FreeBalance(PermanentCurrency.Saturncoins));
                var baseline = new JObject {
                    ["trophies"] = trophies, ["highestTrophies"] = highest, ["earthkens"] = earth, ["sunkens"] = sun,
                    ["earnedSaturnkens"] = saturn, ["revision"] = sourceRevision,
                    ["inventory"] = new JObject { ["characterIds"] = new JArray(characters), ["abilityAccess"] = new JObject { ["unrestricted"] = false, ["entries"] = entries } },
                    ["progress"] = new JObject { ["level"] = level, ["experience"] = xp, ["unlocks"] = unlocks, ["completedMatches"] = completed }
                };
                var proposal = new JObject { ["schema"] = fullState ? 2 : 1, ["source"] = "owner-approved-legacy", ["userId"] = "ugs:" + verifiedUgsPlayerId,
                    ["profileId"] = backup.LocalProfileId, ["sourceRevision"] = sourceRevision, ["archiveSha256"] = Hash(bytes),
                    ["archiveBytes"] = bytes.Length, ["catalogueSha256"] = pinnedCanonicalCatalogue.Sha256, ["baseline"] = baseline };
                if(fullState)proposal["legacyState"]=FullState(backup,guest,progressRecord,deckRecord);
                Require(Encoding.UTF8.GetByteCount(proposal.ToString(Formatting.None)) <= (fullState ? 229376 : 49152), "proposal-capacity-exceeded");
                var review = new JObject { ["schema"] = 1, ["status"] = "unapproved-client-legacy-proposal", ["accountBinding"] = "caller-verified-ugs-and-playgames",
                    ["checksumTrust"] = "corruption-check-only-not-server-authority", ["archiveSha256"] = Hash(bytes),
                    ["sourceGuestVersion"] = Integer(guest["Version"]), ["sourceProgressRevision"] = progressRevision, ["sourceDeckRevision"] = deckRevision,
                    ["originalDecks"] = decks.DeepClone(), ["originalBackup"] = rawBackup.DeepClone(),
                    ["preservation"] = "Complete original encoded archive retained byte-for-byte; receipts, GUIDs, policy history, preferences and deck ordering remain in that archive. No approval or import performed." };
                return new EronyaLegacyProposal(bytes, proposal, review);
            }
            finally { Directory.Delete(scratch, true); }
        }
        static JObject FullState(EronyaGoogleBackup backup,JObject guest,JObject progress,JObject decks)
        {
            // Upgrade old files through the real game first; never silently label
            // an old serialized record as current or fill missing fields with zero.
            Require(Integer(guest["Version"])==17,"legacy-v2-native-upgrade-required");
            var state=new JObject {
                ["schema"]=1,["guest"]=PreserveTicks(guest),
                ["dailyGifts"]=backup.Files.Any(f=>f.Path==EronyaGoogleBackup.GiftPath(backup.LocalProfileId))?
                    Envelope(backup,EronyaGoogleBackup.GiftPath(backup.LocalProfileId),true):(JToken)JValue.CreateNull(),
                ["progressRecord"]=progress.DeepClone(),["deckRecord"]=decks.DeepClone(),
                ["preferences"]=new JArray(backup.Preferences.Select(preference=>new JObject{["Key"]=preference.Key,["Value"]=preference.Value}))
            };
            Require(Encoding.UTF8.GetByteCount(state.ToString(Formatting.None))<=196608,"legacy-v2-state-capacity-exceeded");return state;
        }
        static JToken PreserveTicks(JToken token)
        {
            if(token is JObject obj)
            {
                var result=new JObject();
                foreach(var property in obj.Properties())
                {
                    bool ticks=property.Name=="StartsUtcTicks"||property.Name=="LastMutationUtcTicks"||property.Name=="EnteredUtcTicks"||
                        property.Name=="StartedUtcTicks"||property.Name=="CompletedUtcTicks"||property.Name=="PreparedUtcTicks";
                    if(ticks)
                    {
                        long value=Integer(property.Value);Require(value>=0&&value<=DateTime.MaxValue.Ticks,"legacy-v2-ticks-out-of-range");
                        result[property.Name]=value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                    else result[property.Name]=PreserveTicks(property.Value);
                }
                return result;
            }
            return token is JArray array?new JArray(array.Select(PreserveTicks)):token.DeepClone();
        }
        static void ValidateOriginalDeckMetadata(JObject decks)
        {
            // Preserve exactly or reject before the Unity parser and disposable store replay.
            bool NullableString(JToken value) => value != null && (value.Type == JTokenType.Null ||
                value.Type == JTokenType.String && value.Value<string>().Length <= 4096 &&
                !value.Value<string>().Any(c => c < 32 || c == 127));
            Require(NullableString(decks["OriginalLegacyMonster"]), "invalid-legacy-original-deck-metadata");
            var whelps = decks["OriginalLegacyWhelps"];
            Require(whelps != null && (whelps.Type == JTokenType.Null || whelps is JArray list &&
                list.Count <= 2000 && list.All(NullableString)), "invalid-legacy-original-deck-metadata");
        }
        static JObject Envelope(EronyaGoogleBackup backup, string path, bool fullState = false)
        {
            var envelope = Parse(backup.Files.Single(f => f.Path == path).Text, fullState);
            Require(Integer(envelope["Version"]) == 1, "unsupported-store-envelope");
            string payload = Text(envelope, "Payload");
            Require(Text(envelope, "Sha256") == EronyaGoogleBackup.Hash(payload), "store-checksum-mismatch");
            return Parse(payload, fullState);
        }
        static JArray Identifiers(JToken token, int max)
        {
            Require(token is JArray, "missing-progress-list"); var list = (JArray)token;
            Require(list.Count <= max && list.All(v => v.Type == JTokenType.String && OnlineCanonicalProfileWire.Identifier(v.Value<string>())) && list.Select(v => v.Value<string>()).Distinct(StringComparer.Ordinal).Count() == list.Count, "invalid-progress-list");
            return (JArray)list.DeepClone();
        }
        // PrepareV2 uses this lossless inspection before retaining an original. It checks
        // identity/format/checksums without claiming that its text is proposal-safe.
        // BuildV2 performs the Unicode gate before native replay or proposal creation.
        internal static EronyaGoogleBackup InspectV2Archive(byte[] bytes, string ugs, string play)
        {
            Require(bytes != null && bytes.Length > 0 && bytes.Length <= EronyaGoogleBackup.MaxBytes, "complete-archive-required");
            var outer = ParseV2(new UTF8Encoding(false, true).GetString(bytes), false);
            return ReadV2Backup(outer, ParseV2(Text(outer, "Payload"), false), ugs, play);
        }
        static EronyaGoogleBackup ReadV2Backup(JObject outer, JObject raw, string ugs, string play)
        {
            Require(Integer(outer["Version"]) == 1 && Text(outer, "Sha256") == EronyaGoogleBackup.Hash(Text(outer, "Payload")), "backup-checksum-mismatch");
            Require(Integer(raw["Version"]) == 1 && raw["Files"] is JArray && raw["Preferences"] is JArray, "complete-backup-metadata-required");
            var backup = new EronyaGoogleBackup { Version = 1, Kind = Text(raw, "Kind"), UgsPlayerId = Text(raw, "UgsPlayerId"),
                PlayGamesPlayerId = Text(raw, "PlayGamesPlayerId"), LocalProfileId = Text(raw, "LocalProfileId"), CreatedUtc = Text(raw, "CreatedUtc") };
            foreach (var item in (JArray)raw["Files"])
            {
                Require(item is JObject, "invalid-backup-file"); var file = (JObject)item;
                backup.Files.Add(new EronyaBackupFile { Path = Text(file, "Path"), Text = Text(file, "Text"), Sha256 = Text(file, "Sha256") });
            }
            foreach (var item in (JArray)raw["Preferences"])
            {
                Require(item is JObject, "invalid-backup-preference"); var preference = (JObject)item;
                backup.Preferences.Add(new EronyaBackupPreference { Key = Text(preference, "Key"), Value = Text(preference, "Value") });
            }
            backup.Validate(ugs, play); return backup;
        }
        static void ValidateV2Files(JObject raw)
        {
            foreach (var item in (JArray)raw["Files"])
            {
                Require(item is JObject, "invalid-backup-file"); var file = (JObject)item;
                var envelope = Parse(Text(file, "Text"), true);
                var record = Parse(Text(envelope, "Payload"), true);
                string path = Text(file, "Path");
                if (path == EronyaGoogleBackup.AllowedFiles[1]) Parse(Text(record, "ProgressJson"), true);
                if (path == EronyaGoogleBackup.AllowedFiles[2]) Parse(Text(record, "DecksJson"), true);
            }
        }
        static JToken WireToken(OnlineAuthorityJson node)
        {
            if (node.Kind == 'o') return new JObject(node.Fields.Select(p => new JProperty(p.Key, WireToken(p.Value))));
            if (node.Kind == 'a') return new JArray(node.Items.Select(WireToken));
            if (node.Kind == 's') return new JValue(node.Text);
            if (node.Kind == 'n') return JValue.CreateNull();
            if (node.Kind == 'b') return new JValue(node.Boolean());
            // Numeric tokens alone cannot contain strings, dates or property names.
            return JToken.Parse(node.Raw);
        }
        static JObject ParseV2(string text, bool validate = true)
        {
            try
            {
                var token = WireToken(OnlineLegacyUnicode.Parse(text, EronyaGoogleBackup.MaxBytes, validate));
                Require(token is JObject, "invalid-legacy-json"); return (JObject)token;
            }
            catch (InvalidOperationException e) { throw new InvalidDataException(e.Message == "invalid-legacy-unicode" ? e.Message : "invalid-legacy-json", e); }
            catch (JsonException e) { throw new InvalidDataException("invalid-legacy-json", e); }
        }
        static JObject Parse(string text, bool fullState = false)
        {
            if (fullState) return ParseV2(text);
            try { using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, MaxDepth = 128 })
            { var obj = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }); Require(!reader.Read(), "trailing-json-content"); return obj; } }
            catch (JsonException e) { throw new InvalidDataException("invalid-legacy-json", e); }
        }
        static string Text(JObject obj, string key) { Require(obj[key]?.Type == JTokenType.String, "missing-legacy-field:" + key); return obj[key].Value<string>(); }
        static long Integer(JToken token) { Require(token?.Type == JTokenType.Integer, "integer-required"); try { return token.Value<long>(); } catch (Exception e) when (e is OverflowException || e is FormatException || e is InvalidCastException) { throw new InvalidDataException("integer-out-of-range", e); } }
        static long Safe(JObject obj, string key) => Safe(Integer(obj[key]));
        static long Safe(long value) { Require(value >= 0 && value <= MaxSafe, "legacy-number-not-js-safe"); return value; }
        static void Require(bool condition, string reason) { if (!condition) throw new InvalidDataException(reason); }
        internal static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        internal static JToken Stable(JToken token) => token is JObject obj ? new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new JProperty(p.Name, Stable(p.Value)))) : token is JArray arr ? new JArray(arr.Select(Stable)) : token.DeepClone();
    }
}
