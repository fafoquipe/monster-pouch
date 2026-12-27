using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    public sealed class OnlineAuthorityTiming
    {
        public int Round { get; internal set; }
        public long CombatStartedAt { get; internal set; }
        public long CombatEndsAt { get; internal set; }
        public long PresentationEndsAt { get; internal set; }
        public long OpensAt { get; internal set; }
    }
    public sealed class OnlineAuthorityRoundResult
    {
        public string MatchId { get; internal set; }
        public string Epoch { get; internal set; }
        public string InputId { get; internal set; }
        public string ReceiptHash { get; internal set; }
        public string RoundWinner { get; internal set; }
        public string Winner { get; internal set; }
        public string WinnerId { get; internal set; }
        public string Reason { get; internal set; }
        public int Round { get; internal set; }
        public int BlueWins { get; internal set; }
        public int RedWins { get; internal set; }
        public int CombatTicks { get; internal set; }
        public int ResultTicks { get; internal set; }
        public bool Terminal { get; internal set; }
        // Null means old server did not provide masks. The controller MUST require masks before competitive replay.
        public int[] AcceptedBlue { get; internal set; }
        public int[] AcceptedRed { get; internal set; }
    }
    public sealed class OnlineAuthorityState
    {
        public string MatchId { get; internal set; }
        public string Epoch { get; internal set; }
        public string Phase { get; internal set; }
        public string StartToken { get; internal set; }
        public int Seed { get; internal set; }
        public int LocalSeat { get; internal set; }
        // Wire order is Blue, Red; the native enum is Red, Blue.
        public MonsterPouch.Gameplay.Board.BoardSide LocalBoardSide => LocalSeat==0
            ? MonsterPouch.Gameplay.Board.BoardSide.Blue : LocalSeat==1
            ? MonsterPouch.Gameplay.Board.BoardSide.Red : throw new InvalidOperationException("invalid-authority-seat");
        public long ServerTime { get; internal set; }
        public long NextSequence { get; internal set; }
        public bool Available { get; internal set; }
        public bool BothReady { get; internal set; }
        public bool SettlementPending { get; internal set; }
        public bool ArchivedReceipt { get; internal set; }
        public long? StartedAt { get; internal set; }
        public int? Round { get; internal set; }
        public long? RoundOpenedAt { get; internal set; }
        public long? CombatStartedAt { get; internal set; }
        public long? ResultVisibleAt { get; internal set; }
        public OnlineAuthorityTiming LastTiming { get; internal set; }
        public OnlineAuthorityRoundResult RoundResult { get; internal set; }
        public OnlineServerResult Result { get; internal set; }
        // A verified result can arrive while playback is still running. Never Leave() merely because Result exists.
        public bool CanPresentResult(long estimatedServerNow) => Result != null && ResultVisibleAt.HasValue && estimatedServerNow >= ResultVisibleAt.Value;
        public bool PreparationOpen(long estimatedServerNow) => Phase == "active" && Available && RoundOpenedAt.HasValue && estimatedServerNow >= RoundOpenedAt.Value;
    }
    public sealed class OnlineAuthoritySealedJournal
    {
        public int Round { get; internal set; }
        public int Side { get; internal set; }
        public string ClockPolicy { get; internal set; }
        public int PreparationTicks { get; internal set; }
        public PreparationCommand[] Commands { get; internal set; }
        public int[] CommandTicks { get; internal set; }
        // Exact server text; do not reserialize this to calculate authoritative input hashes.
        public string Json { get; internal set; }
    }
    public sealed class OnlineAuthorityBootstrap
    {
        public OnlineVerifiedCharacterSkins CharacterSkins { get; internal set; }
        public string ReservationJson { get; internal set; }
        public string PreparationJson { get; internal set; }
    }
    public sealed class OnlineAuthorityRound
    {
        public int Round { get; internal set; }
        public string InputId { get; internal set; }
        public string ReservationJson { get; internal set; }
        public string PreparationJson { get; internal set; }
        public OnlineAuthoritySealedJournal Blue { get; internal set; }
        public OnlineAuthoritySealedJournal Red { get; internal set; }
        public OnlineAuthorityRoundResult Result { get; internal set; }
    }
    public sealed class OnlineAuthorityCommandReceipt
    {
        public long Sequence { get; internal set; }
        public int Tick { get; internal set; }
        public int RawIndex { get; internal set; }
    }
    public sealed class OnlineAuthorityJournalReceipt
    {
        public int Round { get; internal set; }
        public string InputId { get; internal set; }
    }
    public sealed class OnlineAuthorityDraft
    {
        public int Round { get; internal set; }
        public int Side { get; internal set; }
        public PreparationCommand[] Commands { get; internal set; }
        public int[] CommandTicks { get; internal set; }
        public long[] Sequences { get; internal set; }
        public long LastSequence { get; internal set; }
        public long? RoundOpenedAt { get; internal set; }
        public bool Sealed { get; internal set; }
        public long? JournalSequence { get; internal set; }
        public string InputId { get; internal set; }
        public int? PreparationTicks { get; internal set; }
        // A recovered acknowledgement is reported once by RecoverDraftAsync; it is never a second proposal.
        public OnlineAuthorityCommandReceipt RecoveredCommand { get; internal set; }
        public OnlineAuthorityJournalReceipt RecoveredJournal { get; internal set; }
        internal string[] CommandJson;
    }
    public sealed class OnlineAuthorityFault : InvalidOperationException
    {
        public int Status { get; }
        public string Code { get; }
        public OnlineAuthorityFault(int status, string code) : base(code) { Status = status; Code = code; }
    }
    internal static class OnlineAuthorityProtocol
    {
        internal const string Contract = "eronya-match-admission-1";
        internal static bool Id(string s, int max = 96) => !string.IsNullOrEmpty(s) && s.Length <= max && s.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-');
        internal static bool Hash(string s, int length = 64) => s != null && s.Length == length && s.All(c => c >= 'a' && c <= 'f' || c >= '0' && c <= '9');
        internal static bool User(string s) => s != null && s.StartsWith("ugs:", StringComparison.Ordinal) && Id(s.Substring(4));
        internal static void Require(bool ok) { if (!ok) throw new InvalidOperationException("invalid-authority-response"); }
        static string Text(OnlineAuthorityJson n, string key) => n.Get(key).String();
        internal static void Context(OnlineAuthorityJson n, OnlineMatchReservation r) => Require(Text(n, "matchId") == r.MatchId && Text(n, "epoch") == r.Epoch);
        internal static OnlineAuthorityState State(OnlineAuthorityJson n, OnlineMatchReservation r, string user)
        {
            // Archived receipts lack live context fields. They remain authenticated and bound by receipt match/epoch/users.
            if (!n.Has("matchId"))
            {
                n.Keys("contract,phase,result,available"); Require(Text(n, "contract") == Contract && Text(n, "phase") == "finished" && !n.Get("available").Boolean());
                long? visible; var receipt = Receipt(n.Get("result"), r, user, out visible);
                return new OnlineAuthorityState { MatchId = r.MatchId, Epoch = r.Epoch, Phase = "finished", Result = receipt, ResultVisibleAt = visible ?? receipt.finishedAt, LocalSeat = Array.IndexOf(receipt.users, user), ArchivedReceipt = true };
            }
            n.Keys("contract,matchId,epoch,protocol,content,rules,seed,localSeat,phase,serverTime,available,nextSequence,bothReady,startToken,startedAt,result",
                "settlementPending,round,roundOpenedAt,combatStartedAt,lastTiming,roundResult");
            Context(n, r); Require(Text(n, "contract") == Contract && Text(n, "protocol") == r.Protocol && Text(n, "content") == r.Content && Text(n, "rules") == r.Rules);
            var s = new OnlineAuthorityState { MatchId = r.MatchId, Epoch = r.Epoch, Phase = Text(n, "phase"), Seed = (int)n.Get("seed").Integer(int.MinValue, int.MaxValue),
                LocalSeat = (int)n.Get("localSeat").Integer(0, 1), ServerTime = n.Get("serverTime").Integer(), NextSequence = n.Get("nextSequence").Integer(1),
                Available = n.Get("available").Boolean(), BothReady = n.Get("bothReady").Boolean(), StartToken = n.Get("startToken").NullableString(), StartedAt = n.Get("startedAt").NullableInteger() };
            Require(s.Seed != 0 && new[] { "loading", "armed", "active", "recovering", "finished" }.Contains(s.Phase));
            Require(s.StartToken == null || Hash(s.StartToken, 32));
            s.SettlementPending = n.Has("settlementPending") && n.Get("settlementPending").Boolean();
            if (n.Has("round") && n.Get("round").Kind != 'n') s.Round = (int)n.Get("round").Integer(1, 64);
            if (n.Has("roundOpenedAt")) s.RoundOpenedAt = n.Get("roundOpenedAt").NullableInteger();
            if (n.Has("combatStartedAt")) s.CombatStartedAt = n.Get("combatStartedAt").NullableInteger();
            if (n.Has("lastTiming") && n.Get("lastTiming").Kind != 'n') s.LastTiming = Timing(n.Get("lastTiming"));
            if (n.Has("roundResult") && n.Get("roundResult").Kind != 'n') s.RoundResult = RoundResult(n.Get("roundResult"), r);
            if (n.Get("result").Kind != 'n') { long? visible; s.Result = Receipt(n.Get("result"), r, user, out visible); s.ResultVisibleAt = visible ?? s.Result.finishedAt; }
            Require(s.Result == null || s.Phase == "finished");
            if (s.LastTiming != null && s.RoundResult != null)
            { Require(s.LastTiming.Round == s.RoundResult.Round && s.LastTiming.CombatEndsAt - s.LastTiming.CombatStartedAt == s.RoundResult.CombatTicks * 10L && s.LastTiming.PresentationEndsAt - s.LastTiming.CombatEndsAt == s.RoundResult.ResultTicks * 10L); }
            return s;
        }
        static OnlineAuthorityTiming Timing(OnlineAuthorityJson n)
        {
            n.Keys("round,combatStartedAt,combatEndsAt,presentationEndsAt,opensAt");
            var t = new OnlineAuthorityTiming { Round = (int)n.Get("round").Integer(1, 64), CombatStartedAt = n.Get("combatStartedAt").Integer(), CombatEndsAt = n.Get("combatEndsAt").Integer(), PresentationEndsAt = n.Get("presentationEndsAt").Integer(), OpensAt = n.Get("opensAt").Integer() };
            Require(t.CombatStartedAt <= t.CombatEndsAt && t.CombatEndsAt <= t.PresentationEndsAt && t.PresentationEndsAt <= t.OpensAt); return t;
        }
        internal static OnlineAuthorityRoundResult RoundResult(OnlineAuthorityJson n, OnlineMatchReservation r)
        {
            n.Keys("schema,matchId,epoch,inputId,round,blueWins,redWins,terminal,winner,roundWinner,reason,receiptHash,combatTicks,resultTicks", "winnerId,acceptedBlue,acceptedRed");
            Context(n, r); Require(n.Get("schema").Integer() == 1);
            var v = new OnlineAuthorityRoundResult { MatchId = r.MatchId, Epoch = r.Epoch, InputId = Text(n, "inputId"), ReceiptHash = Text(n, "receiptHash"), Round = (int)n.Get("round").Integer(1, 64),
                BlueWins = (int)n.Get("blueWins").Integer(0, 3), RedWins = (int)n.Get("redWins").Integer(0, 3), Terminal = n.Get("terminal").Boolean(),
                Winner = n.Get("winner").NullableString(), RoundWinner = n.Get("roundWinner").NullableString(), Reason = Text(n, "reason"),
                CombatTicks = (int)n.Get("combatTicks").Integer(1, 120000), ResultTicks = (int)n.Get("resultTicks").Integer(0, 12000),
                WinnerId = n.Has("winnerId") ? n.Get("winnerId").NullableString() : null };
            Require(Hash(v.InputId) && Hash(v.ReceiptHash) && Id(v.Reason) && (v.RoundWinner == null || v.RoundWinner == "blue" || v.RoundWinner == "red"));
            Require(v.Terminal == (v.BlueWins == 3 || v.RedWins == 3) && !(v.BlueWins == 3 && v.RedWins == 3) && v.Winner == (v.Terminal ? v.BlueWins == 3 ? "blue" : "red" : null));
            Require(v.WinnerId == null || v.Terminal && User(v.WinnerId));
            Require(n.Has("acceptedBlue") == n.Has("acceptedRed"));
            if (n.Has("acceptedBlue")) { v.AcceptedBlue = Mask(n.Get("acceptedBlue")); v.AcceptedRed = Mask(n.Get("acceptedRed")); }
            return v;
        }
        static int[] Mask(OnlineAuthorityJson n)
        {
            var a = n.Array(); Require(a.Count <= 256); var v = a.Select(x => (int)x.Integer(0, 255)).ToArray();
            for (int i = 1; i < v.Length; i++) Require(v[i] > v[i - 1]); return v;
        }
        static OnlineServerResult Receipt(OnlineAuthorityJson n, OnlineMatchReservation r, string user, out long? visible)
        {
            n.Keys("contract,matchId,epoch,users,reason,winnerId,finishedAt,policyId,policyVersion,rewardPolicyId,awards", "resultVisibleAt,timing");
            Context(n, r); Require(Text(n, "contract") == Contract); var users = n.Get("users").Array().Select(x => x.String()).ToArray();
            Require(users.Length == 2 && users.All(User) && users[0] != users[1] && users.Contains(user));
            string winner = n.Get("winnerId").NullableString(); Require(winner == null || users.Contains(winner));
            var result = new OnlineServerResult { contract = Contract, matchId = r.MatchId, epoch = r.Epoch, users = users, winnerId = winner, reason = Text(n, "reason"),
                finishedAt = n.Get("finishedAt").Integer(), policyId = Text(n, "policyId"), policyVersion = (int)n.Get("policyVersion").Integer(1, int.MaxValue), rewardPolicyId = Text(n, "rewardPolicyId") };
            Require(Id(result.reason) && !string.IsNullOrEmpty(result.policyId) && !string.IsNullOrEmpty(result.rewardPolicyId));
            var awards = n.Get("awards").Array(); Require(awards.Count == 1);
            result.awards = awards.Select(a => {
                a.Keys("userId,outcome,delta,before,after,revision,earthkensDelta,sunkensDelta,earthkensAfter,sunkensAfter");
                var award = new OnlineServerAward { userId = Text(a, "userId"), outcome = Text(a, "outcome"), delta = a.Get("delta").Integer(-9007199254740991L), before = a.Get("before").Integer(), after = a.Get("after").Integer(), revision = a.Get("revision").Integer(),
                    earthkensDelta = a.Get("earthkensDelta").Integer(), sunkensDelta = a.Get("sunkensDelta").Integer(), earthkensAfter = a.Get("earthkensAfter").Integer(), sunkensAfter = a.Get("sunkensAfter").Integer() };
                Require(award.userId == user && award.after - award.before == award.delta && award.outcome == (winner == null ? "no_contest" : winner == user ? "victory" : "defeat")); return award;
            }).ToArray();
            visible = n.Has("resultVisibleAt") ? n.Get("resultVisibleAt").Integer() : (long?)null;
            if (n.Has("timing")) { var t = Timing(n.Get("timing")); Require(visible == t.OpensAt); }
            return result;
        }
        internal static string Command(PreparationCommand c)
        {
            Require(c != null && new[] { "buy", "buy-place", "reroll", "upgrade", "choose", "trick", "place", "store", "sell" }.Contains(c.kind) && (c.unit == null || Id(c.unit, 64)));
            return "{\"kind\":" + OnlineAuthorityJson.Quote(c.kind) + ",\"unit\":" + OnlineAuthorityJson.Quote(c.unit) + ",\"slot\":" + c.slot + ",\"index\":" + c.index + ",\"x\":" + c.x + ",\"y\":" + c.y + ",\"bench\":" + (c.bench ? "true" : "false") + ",\"sourceBench\":" + (c.sourceBench ? "true" : "false") + "}";
        }
        static PreparationCommand ReadCommand(OnlineAuthorityJson n)
        {
            n.Keys("kind", "unit,slot,index,x,y,bench,sourceBench");
            var c = new PreparationCommand { kind = Text(n, "kind"), unit = n.Has("unit") ? n.Get("unit").NullableString() : null,
                slot = n.Has("slot") ? (int)n.Get("slot").Integer(int.MinValue, int.MaxValue) : 0, index = n.Has("index") ? (int)n.Get("index").Integer(int.MinValue, int.MaxValue) : 0,
                x = n.Has("x") ? (int)n.Get("x").Integer(int.MinValue, int.MaxValue) : 0, y = n.Has("y") ? (int)n.Get("y").Integer(int.MinValue, int.MaxValue) : 0,
                bench = n.Has("bench") && n.Get("bench").Boolean(), sourceBench = n.Has("sourceBench") && n.Get("sourceBench").Boolean() };
            Command(c); return c;
        }
        internal static OnlineAuthorityDraft Draft(OnlineAuthorityJson n, OnlineMatchReservation r, int round)
        {
            n.Keys("schema,matchId,epoch,round,side,commands,commandTicks,sequences,lastSequence,roundOpenedAt,sealed,journalSeq,inputId,preparationTicks"); Context(n, r);
            Require(n.Get("schema").Integer() == 1 && n.Get("round").Integer() == round);
            var commands = n.Get("commands").Array();
            var d = new OnlineAuthorityDraft { Round = round, Side = (int)n.Get("side").Integer(0, 1), Commands = commands.Select(ReadCommand).ToArray(), CommandJson = commands.Select(x => x.Raw).ToArray(),
                CommandTicks = n.Get("commandTicks").Array().Select(x => (int)x.Integer(0, 3999)).ToArray(), Sequences = n.Get("sequences").Array().Select(x => x.Integer(1)).ToArray(),
                LastSequence = n.Get("lastSequence").Integer(), RoundOpenedAt = n.Get("roundOpenedAt").NullableInteger(), Sealed = n.Get("sealed").Boolean(), JournalSequence = n.Get("journalSeq").NullableInteger(), InputId = n.Get("inputId").NullableString() };
            if (n.Get("preparationTicks").Kind != 'n') d.PreparationTicks = (int)n.Get("preparationTicks").Integer(0, 12000);
            Require(commands.Count <= 256 && commands.Count == d.CommandTicks.Length && commands.Count == d.Sequences.Length);
            Require(d.Sealed ? d.JournalSequence.HasValue && d.JournalSequence > 0 && d.JournalSequence <= d.LastSequence && Hash(d.InputId) && d.PreparationTicks.HasValue : !d.JournalSequence.HasValue && d.InputId == null && !d.PreparationTicks.HasValue);
            for (int i = 0; i < commands.Count; i++)
                Require(d.Sequences[i] <= d.LastSequence && (i == 0 || d.Sequences[i] > d.Sequences[i - 1] && d.CommandTicks[i] >= d.CommandTicks[i - 1]) && (!d.Sealed || d.Sequences[i] < d.JournalSequence && d.CommandTicks[i] <= d.PreparationTicks));
            return d;
        }
        static OnlineAuthoritySealedJournal Journal(OnlineAuthorityJson n, OnlineMatchReservation r, int round, int side)
        {
            n.Keys("schema,matchId,epoch,round,side,commands,commandTicks,preparationTicks,clockPolicy"); Context(n, r);
            Require(n.Get("schema").Integer() == 1 && n.Get("round").Integer() == round && n.Get("side").Integer() == side);
            var j = new OnlineAuthoritySealedJournal { Round = round, Side = side, Commands = n.Get("commands").Array().Select(ReadCommand).ToArray(), CommandTicks = n.Get("commandTicks").Array().Select(x => (int)x.Integer(0, 3999)).ToArray(),
                PreparationTicks = (int)n.Get("preparationTicks").Integer(0, 12000), ClockPolicy = Text(n, "clockPolicy"), Json = n.Raw };
            Require(j.Commands.Length <= 256 && j.Commands.Length == j.CommandTicks.Length && Id(j.ClockPolicy) && System.Text.Encoding.UTF8.GetByteCount(j.Json) <= 32768);
            for (int i = 0; i < j.CommandTicks.Length; i++) Require(j.CommandTicks[i] <= j.PreparationTicks && (i == 0 || j.CommandTicks[i] >= j.CommandTicks[i - 1]));
            return j;
        }
        internal static OnlineAuthorityBootstrap Bootstrap(OnlineAuthorityJson n, OnlineMatchReservation r, string user)
        {
            n.Keys("schema,matchId,epoch,reservation,preparation", "cosmetics"); Context(n,r); Require(n.Get("schema").Integer()==1);
            Material(n,r,user);
            return new OnlineAuthorityBootstrap { ReservationJson=n.Get("reservation").Raw, PreparationJson=n.Get("preparation").Raw, CharacterSkins=OnlineVerifiedCharacterSkins.Parse(n,r.MatchId,r.Epoch) };
        }
        static void Material(OnlineAuthorityJson n,OnlineMatchReservation r,string user)
        {
            var reservation = n.Get("reservation"); reservation.Keys("matchId,epoch,users,protocol,content,rules,seed"); Context(reservation, r);
            Require(Text(reservation, "protocol") == r.Protocol && Text(reservation, "content") == r.Content && Text(reservation, "rules") == r.Rules && reservation.Get("seed").Integer(int.MinValue, int.MaxValue) != 0);
            var users = reservation.Get("users").Array().Select(x => x.String()).ToArray(); Require(users.Length == 2 && users.All(User) && users[0] != users[1] && users.Contains(user));
            var prep = n.Get("preparation"); prep.Keys("schema,loadouts,mechanicsVersion,catalogueSha256,abilitySignature,clockPolicy"); string mechanics = Text(prep, "mechanicsVersion");
            Require(prep.Fields != null && prep.Get("schema").Integer() == 1 && Text(prep, "catalogueSha256") == r.Content && mechanics.Length <= 128 && Id(mechanics.Replace(".", ""), 128) && !string.IsNullOrEmpty(Text(prep, "abilitySignature")) && Id(Text(prep, "clockPolicy")));
            var loadouts = prep.Get("loadouts").Array(); Require(loadouts.Count == 2 && Text(loadouts[0], "userId") == users[0] && Text(loadouts[1], "userId") == users[1]);
            foreach (var loadout in loadouts)
            {
                loadout.Keys("userId,monsterId,whelpIds,abilityAccess"); Require(Id(Text(loadout, "monsterId"), 64));
                var whelps = loadout.Get("whelpIds").Array(); Require(whelps.Count <= 64 && whelps.All(x => Id(x.String(), 64)));
                var access = loadout.Get("abilityAccess"); access.Keys("unrestricted,entries"); Require(!access.Get("unrestricted").Boolean());
                var entries = access.Get("entries").Array(); Require(entries.Count <= 256);
                foreach (var entry in entries)
                {
                    entry.Keys("characterId,abilityIds"); Require(Id(Text(entry, "characterId"), 64));
                    var abilities = entry.Get("abilityIds").Array(); Require(abilities.Count <= 256 && abilities.All(x => x.String().Length > 0 && x.String().Length <= 128));
                }
            }
        }
        internal static OnlineAuthorityRound Round(OnlineAuthorityJson n, OnlineMatchReservation r, string user, int round)
        {
            n.Keys("schema,matchId,epoch,round,reservation,preparation,blue,red,inputId,roundResult"); Context(n, r);
            Require(n.Get("schema").Integer() == 1 && n.Get("round").Integer() == round);
            Material(n,r,user);
            var reservation=n.Get("reservation"); var prep=n.Get("preparation");
            var users=reservation.Get("users").Array().Select(x=>x.String()).ToArray();
            // Preparation is a versioned shared-core document, preserved verbatim rather than reinterpreted here.
            var result = new OnlineAuthorityRound { Round = round, InputId = Text(n, "inputId"), ReservationJson = reservation.Raw, PreparationJson = prep.Raw, Blue = Journal(n.Get("blue"), r, round, 0), Red = Journal(n.Get("red"), r, round, 1) };
            Require(Hash(result.InputId) && result.Blue.ClockPolicy == Text(prep, "clockPolicy") && result.Red.ClockPolicy == result.Blue.ClockPolicy);
            if (n.Get("roundResult").Kind != 'n')
            {
                result.Result = RoundResult(n.Get("roundResult"), r); Require(result.Result.Round == round && result.Result.InputId == result.InputId);
                Require(result.Result.AcceptedBlue == null || result.Result.AcceptedBlue.All(i => i < result.Blue.Commands.Length) && result.Result.AcceptedRed.All(i => i < result.Red.Commands.Length));
                Require(result.Result.WinnerId == null || result.Result.WinnerId == users[result.Result.Winner == "blue" ? 0 : 1]);
            }
            return result;
        }
    }
}
