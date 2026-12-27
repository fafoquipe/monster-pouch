using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
    // Test creatives only, bound to the existing private QA lane. The player
    // build has no API for client-confirmed online ad rewards.
    public interface ICaseResetTrial
    {
        Task<(string status,int remaining)> TrialResetAsync(string action,string requestId,CancellationToken cancel);
    }
    public sealed partial class ExistingCanonicalLobbyProfileBinding : ICaseResetTrial
    {
        public Task<(string status,int remaining)> TrialResetAsync(string action,string requestId,CancellationToken cancel)
            => reader.TrialResetAsync(action,requestId,cancel);
    }
    public sealed partial class OnlineCanonicalProfileClient
    {
        internal async Task<(string status,int remaining)> TrialResetAsync(string action,string requestId,CancellationToken cancel)
        {
            Guard();
            CaseCheck(OnlineCanonicalProfileWire.Hash(requestId,32) &&
                (action=="status"||action=="prepare"||action=="complete"));
            await serial.WaitAsync(cancel);
            try
            {
                Guard();
                string payload="{\"action\":"+Q(action)+",\"requestId\":"+Q(requestId)+"}";
                return await SendCheckedAsync("test/case-reset",payload,cancel,body=>{
                    var data=OnlineAuthorityJson.Parse(body,1024);
                    data.Keys("schema,authority,userId,requestId,status,remaining");
                    CaseCheck(data.Get("schema").Integer()==1&&data.Get("authority").String()=="qa-case-reset-v1"&&
                        data.Get("requestId").String()==requestId&&data.Get("userId").String()==userId);
                    string status=data.Get("status").String();
                    int remaining=(int)data.Get("remaining").Integer(0,10);
                    CaseCheck(action=="status"?status=="BLOCKED"||status=="AVAILABLE"&&remaining>0:
                        action=="prepare"?status=="BLOCKED"||status=="READY"&&remaining>0:
                        status=="COMMITTED"||status=="ALREADY_APPLIED"||status=="STALE");
                    return (status,remaining);
                });
            }
            finally { serial.Release(); }
        }
    }
#endif

    public interface ICanonicalCasesBinding
    {
        Task<CanonicalCasesState> ReadCasesAsync(CancellationToken cancel);
        Task<CanonicalCaseClaim> OpenCaseAsync(string caseId, CancellationToken cancel);
    }

    public sealed class CanonicalCaseSlot
    {
        public string CaseId { get; }
        public int SlotIndex { get; }
        public bool Opened { get; }
        internal CanonicalCaseSlot(string id, int index, bool opened)
        { CaseId = id; SlotIndex = index; Opened = opened; }
    }

    public sealed class CanonicalCasesState
    {
        public string UserId { get; }
        public long Revision { get; }
        public long ServerNow { get; }
        public long ResetAt { get; }
        public IReadOnlyList<CanonicalCaseSlot> Slots { get; }
        public bool HasUnopened { get; }
        internal CanonicalCasesState(string user, long revision, long now, long reset, CanonicalCaseSlot[] slots)
        {
            UserId = user; Revision = revision; ServerNow = now; ResetAt = reset;
            Slots = Array.AsReadOnly(slots.OrderBy(s => s.SlotIndex).ToArray());
            HasUnopened = slots.Any(s => !s.Opened);
        }
    }

    public sealed class CanonicalCaseClaim
    {
        public OnlineCanonicalProfile Profile { get; }
        public string CaseId { get; }
        public string CharacterId { get; }
        public long Earthkens { get; }
        public long Sunkens { get; }
        public bool Committed { get; }

        internal CanonicalCaseClaim(OnlineCanonicalProfile profile, string id, string character, long earth, long sun, bool committed)
        {
            Profile = profile; CaseId = id; CharacterId = character;
            Earthkens = earth; Sunkens = sun; Committed = committed;
        }
    }

    // Shares the authenticated reader, cancellation, bounded JSON and serialization used by profile and road.
    public sealed partial class OnlineCanonicalProfileClient
    {
        const string CaseAuthority = "canonical-cases-v1";
        static void CaseCheck(bool valid)
        {
            if (!valid) throw new OnlineCanonicalProfileFault("invalid-cases-response");
        }
        public async Task<CanonicalCasesState> ReadCasesAsync(CancellationToken cancel = default)
        {
            Guard();
            await serial.WaitAsync(cancel);
            try
            {
                return await SendCheckedAsync("cases/list", "{}", cancel, body => {
                    var root = OnlineAuthorityJson.Parse(body, 8192);
                    root.Keys("schema,authority,userId,revision,serverNow,resetAt,slots");
                    CaseCheck(root.Get("schema").Integer() == 1 && root.Get("authority").String() == CaseAuthority &&
                        root.Get("userId").String() == userId);
                    long revision = root.Get("revision").Integer(1), now = root.Get("serverNow").Integer(),
                        reset = root.Get("resetAt").Integer();
                    const long day = 86400000;
                    CaseCheck((Last == null || revision >= Last.Revision) && reset > now && reset - now <= day && reset % day == 0);
                    var entries = root.Get("slots").Array();
                    const int capacity = GuestPouchRoomPolicy.Capacity;
                    CaseCheck(entries.Count <= capacity);
                    var result = new List<CanonicalCaseSlot>(entries.Count);
                    foreach (var entry in entries)
                    {
                        entry.Keys("caseId,slotIndex,productId,worldId,opened");
                        string id = entry.Get("caseId").String();
                        int index = (int)entry.Get("slotIndex").Integer(0, capacity - 1);
                        CaseCheck(OnlineCanonicalProfileWire.Hash(id, 32) && entry.Get("productId").String() == "general" &&
                            entry.Get("worldId").Kind == 'n' && !result.Any(s => s.CaseId == id || s.SlotIndex == index));
                        result.Add(new CanonicalCaseSlot(id, index, entry.Get("opened").Boolean()));
                    }
                    return new CanonicalCasesState(userId, revision, now, reset, result.ToArray());
                });
            }
            finally { serial.Release(); }
        }

        public async Task<CanonicalCaseClaim> OpenCaseAsync(string caseId, CancellationToken cancel = default)
        {
            Guard();
            if (!OnlineCanonicalProfileWire.Hash(caseId, 32)) throw new ArgumentException("case-id-required", nameof(caseId));
            await serial.WaitAsync(cancel);
            try
            {
                var claim = await SendCheckedAsync("cases/open", "{\"caseId\":" + Q(caseId) + "}", cancel, body => {
                    var root = OnlineAuthorityJson.Parse(body, MaxResponseBytes, 100000, 64);
                    root.Keys("schema,authority,status,receipt,profile");
                    string status = root.Get("status").String();
                    bool committed = status == "COMMITTED";
                    CaseCheck(root.Get("schema").Integer() == 1 && root.Get("authority").String() == CaseAuthority &&
                        (committed || status == "ALREADY_APPLIED"));
                    var receipt = root.Get("receipt");
                    receipt.Keys("userId,caseId,profileRevision,characterId,amounts");
                    CaseCheck(receipt.Get("userId").String() == userId && receipt.Get("caseId").String() == caseId);
                    var profile = OnlineCanonicalProfileWire.Profile(OnlineLegacyRecognitionWire.ParseResponse(root.Get("profile").Raw,
                        MaxResponseBytes), catalogue, userId, binding, null, null);
                    long revision = receipt.Get("profileRevision").Integer(1);
                    CaseCheck(revision <= profile.Revision && (!committed || revision == profile.Revision &&
                        (Last == null || revision > Last.Revision)));
                    string character = receipt.Get("characterId").NullableString();
                    var amounts = receipt.Get("amounts").Array();
                    CaseCheck(character == null ? amounts.Count >= 1 && amounts.Count <= 2 :
                        amounts.Count == 0 && catalogue.Find(character) != null && profile.CharacterIds.Contains(character));
                    long earth = 0, sun = 0;
                    foreach (var item in amounts)
                    {
                        item.Keys("currency,amount");
                        long amount = item.Get("amount").Integer(1, int.MaxValue);
                        string currency = item.Get("currency").String();
                        if (currency == "earthkens" && earth == 0) earth = amount;
                        else if (currency == "sunkens" && sun == 0) sun = amount;
                        else CaseCheck(false);
                    }
                    // A replay can include a newer balance after spending. Only compare adjacent commits.
                    if (committed && Last != null && Last.Revision + 1 == revision)
                        CaseCheck(profile.Earthkens - Last.Earthkens == earth && profile.Sunkens - Last.Sunkens == sun);
                    return new CanonicalCaseClaim(profile, caseId, character, earth, sun, committed);
                });
                // Publish only after the complete envelope has passed the post-await session guards.
                Adopt(claim.Profile);
                return claim;
            }
            finally { serial.Release(); }
        }
    }
}
