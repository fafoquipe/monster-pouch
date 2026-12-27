using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterPouch.Local
{
    // Only the trusted composition root supplies this catalogue. A server reply cannot replace its pins.
    public sealed class OnlineCanonicalUnit
    {
        public string Id { get; }
        public bool IsMonster { get; }
        public IReadOnlyList<string> AbilityIds { get; }
        public OnlineCanonicalUnit(string id, bool isMonster, IEnumerable<string> abilityIds)
        {
            if (!OnlineCanonicalProfileWire.Identifier(id) || abilityIds == null) throw new ArgumentException("canonical-unit-required");
            var abilities = abilityIds.Take(4).ToArray();
            if (abilities.Length > 3 || abilities.Any(a => !OnlineCanonicalProfileWire.Identifier(a)) || abilities.Distinct(StringComparer.Ordinal).Count() != abilities.Length)
                throw new ArgumentException("canonical-abilities-required");
            Id = id; IsMonster = isMonster; AbilityIds = Array.AsReadOnly(abilities);
        }
    }
    public sealed class OnlineCanonicalCatalogue
    {
        public const int SelectionLimit = 7;
        public string Sha256 { get; }
        public IReadOnlyList<OnlineCanonicalUnit> Units { get; }
        readonly Dictionary<string, OnlineCanonicalUnit> units;
        public OnlineCanonicalCatalogue(string sha256, IEnumerable<OnlineCanonicalUnit> units)
        {
            if (!OnlineCanonicalProfileWire.Hash(sha256) || units == null) throw new ArgumentException("canonical-catalogue-required");
            // Keep the previous, sealed 44-entry catalogue usable for archived receipts.
            int count = sha256 == OnlineAuthorityRelease.CatalogueSha256 ? OnlineAuthorityRelease.RosterSize : 44;
            var list = units.Take(count + 1).ToArray();
            if (list.Length != count || list.Any(u => u == null) || list.Select(u => u.Id).Distinct(StringComparer.Ordinal).Count() != count || !list.Any(u => u.IsMonster) || !list.Any(u => !u.IsMonster))
                throw new ArgumentException("canonical-catalogue-required");
            Sha256 = sha256; Units = Array.AsReadOnly(list); this.units = list.ToDictionary(u => u.Id, StringComparer.Ordinal);
        }
        internal OnlineCanonicalUnit Find(string id) => id != null && units.TryGetValue(id, out var unit) ? unit : null;
    }
    public sealed class OnlineCanonicalAbilityAccess
    {
        public string CharacterId { get; }
        public IReadOnlyList<string> AbilityIds { get; }
        internal OnlineCanonicalAbilityAccess(string characterId, string[] abilityIds) { CharacterId = characterId; AbilityIds = Array.AsReadOnly(abilityIds); }
    }
    public sealed class OnlineCanonicalLoadout
    {
        public IReadOnlyList<OnlineCharacterSkinChoice> Skins { get; }
        public long SourceRevision { get; }
        public string CatalogueSha256 { get; }
        public string MonsterId { get; }
        public IReadOnlyList<string> WhelpIds { get; }
        internal OnlineCanonicalLoadout(long sourceRevision, string hash, string monster, string[] whelps, OnlineCharacterSkinChoice[] skins)
        { SourceRevision = sourceRevision; CatalogueSha256 = hash; MonsterId = monster; WhelpIds = Array.AsReadOnly(whelps); Skins = Array.AsReadOnly(skins); }
    }
    public sealed class OnlineCanonicalAward
    {
        public string UserId { get; }
        public string Outcome { get; }
        public long Delta { get; }
        public long Before { get; }
        public long After { get; }
        public long Revision { get; }
        public long EarthkensDelta { get; }
        public long SunkensDelta { get; }
        public long EarthkensAfter { get; }
        public long SunkensAfter { get; }
        internal OnlineCanonicalAward(string user, string outcome, long delta, long before, long after, long revision, long earthDelta, long sunDelta, long earthAfter, long sunAfter)
        { UserId = user; Outcome = outcome; Delta = delta; Before = before; After = after; Revision = revision; EarthkensDelta = earthDelta; SunkensDelta = sunDelta; EarthkensAfter = earthAfter; SunkensAfter = sunAfter; }
    }
    // Evidence only. Consumers replace the complete profile; they never apply this award as a local increment.
    public sealed class OnlineCanonicalReceipt
    {
        public string MatchId { get; }
        public string Epoch { get; }
        public IReadOnlyList<string> Users { get; }
        public string WinnerId { get; }
        public string Reason { get; }
        public long FinishedAt { get; }
        public long? ResultVisibleAt { get; }
        public string PolicyId { get; }
        public int PolicyVersion { get; }
        public string RewardPolicyId { get; }
        public OnlineCanonicalAward Award { get; }
        internal OnlineCanonicalReceipt(string match, string epoch, string[] users, string winner, string reason, long finished, long? visible, string policy, int version, string reward, OnlineCanonicalAward award)
        { MatchId = match; Epoch = epoch; Users = Array.AsReadOnly(users); WinnerId = winner; Reason = reason; FinishedAt = finished; ResultVisibleAt = visible; PolicyId = policy; PolicyVersion = version; RewardPolicyId = reward; Award = award; }
    }
    public sealed class OnlineCanonicalProfile
    {
        public int Schema { get; }
        public OnlineLegacyRecognition LegacyRecognition { get; }
        public OnlineCanonicalEnrollment ServerEnrollment { get; }
        public string OriginSource => ServerEnrollment == null ? "owner-approved-legacy" : "server-created";
        public string UserId { get; }
        public string CatalogueSha256 { get; }
        public long Revision { get; }
        public long Trophies { get; }
        public long HighestTrophies { get; }
        public long Earthkens { get; }
        public long Sunkens { get; }
        public long EarnedSaturnkens { get; }
        public IReadOnlyList<string> CharacterIds { get; }
        public bool UnrestrictedAbilityAccess => false;
        public IReadOnlyList<OnlineCanonicalAbilityAccess> AbilityAccess { get; }
        public int Level { get; }
        public int Experience { get; }
        public IReadOnlyList<string> Unlocks { get; }
        public IReadOnlyList<string> CompletedMatches { get; }
        public OnlineCanonicalLoadout SelectedLoadout { get; }
        public string MigrationSource => ServerEnrollment == null ? "owner-approved-legacy" : null;
        public string MigrationProposalSha256 { get; }
        public OnlineCanonicalReceipt Receipt { get; }
        internal object Binding { get; }
        internal string Signature { get; }
        internal OnlineCanonicalProfile(object binding, string signature, string user, string hash, long revision, long trophies, long highest, long earth, long sun, long saturn,
            string[] characters, OnlineCanonicalAbilityAccess[] abilities, int level, int experience, string[] unlocks, string[] matches, OnlineCanonicalLoadout selected, string migration, OnlineCanonicalReceipt receipt)
            : this(binding, signature, user, hash, revision, trophies, highest, earth, sun, saturn, characters, abilities, level, experience, unlocks, matches, selected, migration, receipt, null) { }
        internal OnlineCanonicalProfile(object binding, string signature, string user, string hash, long revision, long trophies, long highest, long earth, long sun, long saturn,
            string[] characters, OnlineCanonicalAbilityAccess[] abilities, int level, int experience, string[] unlocks, string[] matches, OnlineCanonicalLoadout selected, string migration, OnlineCanonicalReceipt receipt,
            OnlineLegacyRecognition legacyRecognition)
            : this(binding, signature, user, hash, revision, trophies, highest, earth, sun, saturn, characters, abilities, level, experience, unlocks, matches, selected, migration, receipt, legacyRecognition, null) { }
        internal OnlineCanonicalProfile(object binding, string signature, string user, string hash, long revision, long trophies, long highest, long earth, long sun, long saturn,
            string[] characters, OnlineCanonicalAbilityAccess[] abilities, int level, int experience, string[] unlocks, string[] matches, OnlineCanonicalLoadout selected, string migration, OnlineCanonicalReceipt receipt,
            OnlineLegacyRecognition legacyRecognition, OnlineCanonicalEnrollment enrollment)
        {
            Schema = enrollment != null ? 3 : legacyRecognition == null ? 1 : 2; LegacyRecognition = legacyRecognition; ServerEnrollment = enrollment;
            Binding = binding; Signature = signature; UserId = user; CatalogueSha256 = hash; Revision = revision; Trophies = trophies; HighestTrophies = highest;
            Earthkens = earth; Sunkens = sun; EarnedSaturnkens = saturn; CharacterIds = Array.AsReadOnly(characters); AbilityAccess = Array.AsReadOnly(abilities);
            Level = level; Experience = experience; Unlocks = Array.AsReadOnly(unlocks); CompletedMatches = Array.AsReadOnly(matches); SelectedLoadout = selected; MigrationProposalSha256 = migration; Receipt = receipt;
        }
    }

    internal static class OnlineCanonicalProfileWire
    {
        internal const long Max = 9007199254740991L;
        internal static void Require(bool condition) { if (!condition) throw new InvalidOperationException("invalid-canonical-profile"); }
        internal static bool Identifier(string value, int max = 160) => !string.IsNullOrEmpty(value) && value.Length <= max && value.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' || c == ':');
        internal static bool Player(string value) => !string.IsNullOrEmpty(value) && value.Length <= 96 && value.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-');
        internal static bool User(string value) => value != null && value.StartsWith("ugs:", StringComparison.Ordinal) && Player(value.Substring(4));
        internal static bool Hash(string value, int length = 64) => value != null && value.Length == length && value.All(c => c >= 'a' && c <= 'f' || c >= '0' && c <= '9');
        internal static string Text(OnlineAuthorityJson n, string key) => n.Get(key).String();
        static string[] Strings(OnlineAuthorityJson n, int max, bool sorted = false)
        {
            var a = n.Array(); Require(a.Count <= max); var values = a.Select(v => v.String()).ToArray();
            Require(values.All(v => Identifier(v)) && values.Distinct(StringComparer.Ordinal).Count() == values.Length);
            if (sorted) for (int i = 1; i < values.Length; i++) Require(string.CompareOrdinal(values[i - 1], values[i]) < 0);
            return values;
        }
        internal static void Team(OnlineCanonicalCatalogue catalogue, IEnumerable<string> owned, string monster, string[] whelps)
        {
            var ids = new HashSet<string>(owned, StringComparer.Ordinal);
            Require(catalogue.Find(monster)?.IsMonster == true && ids.Contains(monster) && whelps.Length == Math.Min(OnlineCanonicalCatalogue.SelectionLimit, ids.Count(id => catalogue.Find(id)?.IsMonster == false)) && whelps.Length > 0);
            Require(whelps.Distinct(StringComparer.Ordinal).Count() == whelps.Length && whelps.All(id => ids.Contains(id) && catalogue.Find(id)?.IsMonster == false));
        }
        // Stable semantic signature excludes the receipt context, which may differ for the same baseline revision.
        static string Stable(OnlineAuthorityJson n, bool root = false)
        {
            if (n.Fields != null) return "{" + string.Join(",", n.Fields.Keys.Where(k => !root || k != "receipt").OrderBy(k => k, StringComparer.Ordinal).Select(k => OnlineAuthorityJson.Quote(k) + ":" + Stable(n.Fields[k]))) + "}";
            if (n.Items != null) return "[" + string.Join(",", n.Items.Select(v => Stable(v))) + "]";
            return n.Kind == 's' ? OnlineAuthorityJson.Quote(n.String()) : n.Raw;
        }
        internal static OnlineCanonicalProfile Profile(OnlineAuthorityJson n, OnlineCanonicalCatalogue catalogue, string user, object binding, string match, string epoch)
        {
            long schema = n.Get("schema").Integer(1, 3);
            n.Keys("schema,userId,catalogueSha256,revision,trophies,highestTrophies,earthkens,sunkens,earnedSaturnkens,inventory,progress,selectedLoadout,receipt," + (schema == 3 ? "origin" : "migration") + (schema == 2 ? ",legacyRecognition" : ""));
            Require(Text(n, "userId") == user && Text(n, "catalogueSha256") == catalogue.Sha256);
            long revision = n.Get("revision").Integer(), trophies = n.Get("trophies").Integer(), highest = n.Get("highestTrophies").Integer(); Require(highest >= trophies);
            long earth = n.Get("earthkens").Integer(), sun = n.Get("sunkens").Integer(), saturn = n.Get("earnedSaturnkens").Integer();
            var inventory = n.Get("inventory"); inventory.Keys("characterIds,abilityAccess"); var characters = Strings(inventory.Get("characterIds"), catalogue.Units.Count, true);
            Require(characters.Length > 0 && characters.All(id => catalogue.Find(id) != null));
            var access = inventory.Get("abilityAccess"); access.Keys("unrestricted,entries"); Require(!access.Get("unrestricted").Boolean());
            var entries = access.Get("entries").Array(); Require(entries.Count <= catalogue.Units.Count); var abilities = new List<OnlineCanonicalAbilityAccess>(); string previous = "";
            foreach (var entry in entries)
            {
                entry.Keys("characterId,abilityIds"); string id = Text(entry, "characterId"); var ids = Strings(entry.Get("abilityIds"), 3, true);
                Require(string.CompareOrdinal(previous, id) < 0 && characters.Contains(id) && ids.Length > 0 && ids.All(a => catalogue.Find(id).AbilityIds.Contains(a)));
                abilities.Add(new OnlineCanonicalAbilityAccess(id, ids)); previous = id;
            }
            var p = n.Get("progress"); p.Keys("level,experience,unlocks,completedMatches");
            int level = (int)p.Get("level").Integer(1, 10000), experience = (int)p.Get("experience").Integer(0, int.MaxValue);
            var unlocks = Strings(p.Get("unlocks"), 1024); var matches = Strings(p.Get("completedMatches"), 2000);
            OnlineCanonicalLoadout selected = null; var s = n.Get("selectedLoadout");
            if (s.Kind != 'n')
            {
                s.Keys("sourceRevision,selection"); long source = s.Get("sourceRevision").Integer(); Require(source < revision);
                var selection = s.Get("selection"); selection.Keys("monsterId,whelpIds,catalogueSha256", "skins"); string monster = Text(selection, "monsterId");
                var whelps = Strings(selection.Get("whelpIds"), OnlineCanonicalCatalogue.SelectionLimit); Team(catalogue, characters, monster, whelps);
                Require(Text(selection, "catalogueSha256") == catalogue.Sha256); selected = new OnlineCanonicalLoadout(source, catalogue.Sha256, monster, whelps, selection.Has("skins") ? OnlineCharacterSkinChoices.Parse(selection.Get("skins"), new[] { monster }.Concat(whelps)) : Array.Empty<OnlineCharacterSkinChoice>());
            }
            string proposal = null; OnlineCanonicalEnrollment enrollment = null;
            if (schema == 3)
            {
                enrollment = new OnlineCanonicalEnrollment(n.Get("origin"), catalogue); Require(revision >= 1);
                var starter = new[] { "arboreo", "cael", "guarda-veterano" };
                Require(starter.All(id => characters.Contains(id) && abilities.Any(a => a.CharacterId == id && a.AbilityIds.Count == 3)));
                if (revision == 1)
                    Require(trophies == 0 && highest == 0 && earth == 0 && sun == 0 && saturn == 0 && level == 1 && experience == 0 &&
                        unlocks.Length == 0 && matches.Length == 0 && characters.SequenceEqual(starter) && abilities.Count == 3 && selected != null &&
                        selected.SourceRevision == 0 && selected.MonsterId == "cael" && selected.WhelpIds.SequenceEqual(new[] { "arboreo", "guarda-veterano" }) && selected.Skins.Count == 0);
            }
            else
            {
                var migration = n.Get("migration"); migration.Keys("source,proposalSha256"); proposal = Text(migration, "proposalSha256"); Require(Text(migration, "source") == "owner-approved-legacy" && Hash(proposal));
            }
            var recognition = schema == 2 ? OnlineLegacyRecognitionWire.Read(n.Get("legacyRecognition"), revision, proposal, catalogue) : null;
            var receiptNode = n.Get("receipt"); OnlineCanonicalReceipt receipt = null;
            if (match == null) Require(receiptNode.Kind == 'n');
            else { Require(receiptNode.Kind != 'n'); receipt = Receipt(receiptNode, user, match, epoch, revision, trophies, earth, sun); }
            return new OnlineCanonicalProfile(binding, Stable(n, true), user, catalogue.Sha256, revision, trophies, highest, earth, sun, saturn, characters, abilities.ToArray(), level, experience, unlocks, matches, selected, proposal, receipt, recognition, enrollment);
        }
        static OnlineCanonicalReceipt Receipt(OnlineAuthorityJson n, string user, string match, string epoch, long revision, long trophies, long earth, long sun)
        {
            n.Keys("contract,matchId,epoch,users,reason,winnerId,finishedAt,policyId,policyVersion,rewardPolicyId,awards", "resultVisibleAt,timing");
            Require(Text(n, "contract") == "eronya-match-admission-1" && Text(n, "matchId") == match && Text(n, "epoch") == epoch);
            var userNodes = n.Get("users").Array(); Require(userNodes.Count == 2);
            var users = userNodes.Select(v => v.String()).ToArray(); Require(users.All(User) && users[0] != users[1] && users.Contains(user));
            string winner = n.Get("winnerId").NullableString(), reason = Text(n, "reason"), policy = Text(n, "policyId"), reward = Text(n, "rewardPolicyId");
            Require((winner == null || users.Contains(winner)) && Identifier(reason) && Identifier(policy) && reward == "match-victory.20-20.v1");
            long finished = n.Get("finishedAt").Integer(); int version = (int)n.Get("policyVersion").Integer(1, int.MaxValue);
            long? visible = n.Has("resultVisibleAt") ? n.Get("resultVisibleAt").Integer() : (long?)null;
            if (n.Has("timing"))
            {
                var t = n.Get("timing"); t.Keys("round,combatStartedAt,combatEndsAt,presentationEndsAt,opensAt"); t.Get("round").Integer(1, 64);
                long start = t.Get("combatStartedAt").Integer(), end = t.Get("combatEndsAt").Integer(), presentation = t.Get("presentationEndsAt").Integer(), opens = t.Get("opensAt").Integer();
                Require(start <= end && end <= presentation && presentation <= opens && visible == opens);
            }
            var awards = n.Get("awards").Array(); Require(awards.Count == 1); var a = awards[0];
            a.Keys("userId,outcome,delta,before,after,revision,earthkensDelta,sunkensDelta,earthkensAfter,sunkensAfter");
            string outcome = Text(a, "outcome"); long delta = a.Get("delta").Integer(-Max), before = a.Get("before").Integer(), after = a.Get("after").Integer(), awardRevision = a.Get("revision").Integer();
            long earthDelta = a.Get("earthkensDelta").Integer(), sunDelta = a.Get("sunkensDelta").Integer(), earthAfter = a.Get("earthkensAfter").Integer(), sunAfter = a.Get("sunkensAfter").Integer();
            bool won = winner == user; Require(Text(a, "userId") == user && after - before == delta && awardRevision <= revision && outcome == (winner == null ? "no_contest" : won ? "victory" : "defeat"));
            Require((winner == null ? delta == 0 : won ? delta > 0 : delta <= 0) && earthDelta == (won ? 20 : 0) && sunDelta == (won ? 20 : 0) && earthAfter >= earthDelta && sunAfter >= sunDelta);
            if (awardRevision == revision) Require(after == trophies && earthAfter == earth && sunAfter == sun);
            var award = new OnlineCanonicalAward(user, outcome, delta, before, after, awardRevision, earthDelta, sunDelta, earthAfter, sunAfter);
            return new OnlineCanonicalReceipt(match, epoch, users, winner, reason, finished, visible, policy, version, reward, award);
        }
    }
}
