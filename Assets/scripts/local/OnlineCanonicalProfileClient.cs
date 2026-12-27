using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    // Read-only receipts and complete snapshots. No balance is derived from a local click.
    public interface ICanonicalRoadBinding
    {
        Task<CanonicalRoadState> ReadRoadAsync(CancellationToken cancel);
        Task<CanonicalRoadClaim> ClaimRoadAsync(string milestoneId,CancellationToken cancel);
    }
    public sealed class CanonicalRoadState
    {
        public string UserId{get;}
        public long Revision{get;}
        public long Highest{get;}
        public System.Collections.Generic.IReadOnlyList<string> Collected{get;}
        internal CanonicalRoadState(string user,long revision,long highest,string[] claims)
        {
            UserId=user;Revision=revision;Highest=highest;Collected=Array.AsReadOnly((string[])claims.Clone());
        }
    }
    public sealed class CanonicalRoadClaim
    {
        public OnlineCanonicalProfile Profile{get;}
        public string MilestoneId{get;}
        public string CharacterId{get;}
        public string Currency{get;}
        public long Amount{get;}
        public bool Committed{get;}
        internal CanonicalRoadClaim(OnlineCanonicalProfile profile,string id,string character,string currency,long amount,bool committed)
        {
            Profile=profile;MilestoneId=id;CharacterId=character;Currency=currency;Amount=amount;Committed=committed;
        }
    }

    public sealed class OnlineCanonicalProfileFault : InvalidOperationException
    {
        public int Status { get; }
        public string Code { get; }
        internal OnlineCanonicalProfileFault(string code, int status = 0) : base(code) { Code = code; Status = status; }
    }

    // Per-account HTTPS client. Enrollment is explicit only. No automatic retry,
    // local awards, guest saves or migration; no caller automatically invokes it.
    public sealed partial class OnlineCanonicalProfileClient : IDisposable
    {
        // Covers the backend's bounded 45-unit inventory, 1024 unlocks and 2000 completed-match IDs.
        public const int MaxResponseBytes = 589824, MaxRequestBytes = 4096;
        readonly string endpoint, playerId, userId;
        readonly IOnlineMatchResolverIdentity identity;
        readonly IOnlineAuthorityTransport transport;
        readonly OnlineCanonicalCatalogue catalogue;
        readonly object binding = new object();
        readonly SemaphoreSlim serial = new SemaphoreSlim(1, 1);
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        bool disposed;
        public OnlineCanonicalProfile Last { get; private set; }
        public string UserId => userId;
        public OnlineCanonicalProfileClient(string endpoint, IOnlineMatchResolverIdentity identity, OnlineCanonicalCatalogue catalogue, IOnlineAuthorityTransport transport = null)
        {
            if (endpoint == null || endpoint.Any(c => c <= 32 || c >= 127) || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || uri.AbsolutePath != "/")
                throw new ArgumentException("secure-canonical-origin-required", nameof(endpoint));
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            this.catalogue = catalogue ?? throw new ArgumentNullException(nameof(catalogue));
            playerId = identity.PlayerId;
            if (!OnlineCanonicalProfileWire.Player(playerId)) throw new ArgumentException("frozen-ugs-identity-required", nameof(identity));
            userId = "ugs:" + playerId; this.endpoint = uri.GetLeftPart(UriPartial.Authority); this.transport = transport ?? new OnlineAuthorityTransport();
        }
        public Task<OnlineCanonicalProfile> ReadProgressAsync(CancellationToken cancel = default) => ReadAsync(null, null, cancel);
        public Task<OnlineCanonicalProfile> EnrollNewPlayerAsync(OnlineCanonicalEnrollmentRequest request, CancellationToken cancel = default)
        {
            Guard(); if (request == null) throw new ArgumentNullException(nameof(request));
            try { OnlineCanonicalEnrollment.ValidateCatalogue(catalogue); }
            catch (InvalidOperationException) { throw new ArgumentException("new-player-catalogue-required"); }
            return EnrollAsync(request, cancel);
        }
        async Task<OnlineCanonicalProfile> EnrollAsync(OnlineCanonicalEnrollmentRequest request, CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                string body = "{\"requestId\":" + Q(request.RequestId) + ",\"catalogueSha256\":" + Q(catalogue.Sha256) + ",\"starterId\":" + Q(request.StarterId) + "}";
                var profile = await SendAsync("enroll", body, null, null, cancel); var e = profile.ServerEnrollment;
                if (profile.Schema != 3 || e == null || e.RequestId != request.RequestId || e.StarterId != request.StarterId || !OnlineAuthorityRelease.RecognizedEnrollment(e.CatalogueSha256, catalogue.Sha256))
                    throw new OnlineCanonicalProfileFault("canonical-enrollment-response-mismatch");
                return Adopt(profile);
            }
            finally { serial.Release(); }
        }
        public Task<OnlineCanonicalProfile> ReadProgressAsync(string matchId, string epoch, CancellationToken cancel = default)
        {
            if (!OnlineCanonicalProfileWire.Hash(matchId, 32) || !OnlineCanonicalProfileWire.Player(epoch)) throw new ArgumentException("exact-canonical-match-context-required");
            return ReadAsync(matchId, epoch, cancel);
        }
        async Task<OnlineCanonicalProfile> ReadAsync(string match, string epoch, CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                string json = match == null ? "{}" : "{\"matchId\":" + Q(match) + ",\"epoch\":" + Q(epoch) + "}";
                var profile = await SendAsync("progress", json, match, epoch, cancel); return Adopt(profile);
            }
            finally { serial.Release(); }
        }
        public Task<OnlineCanonicalProfile> SelectLoadoutAsync(OnlineCanonicalProfile baseline, string monsterId, System.Collections.Generic.IEnumerable<string> whelpIds, CancellationToken cancel = default)
            => SelectLoadoutCore(baseline, monsterId, whelpIds, null, cancel);
        public Task<OnlineCanonicalProfile> SelectLoadoutAsync(OnlineCanonicalProfile baseline, string monsterId, System.Collections.Generic.IEnumerable<string> whelpIds,
            System.Collections.Generic.IEnumerable<OnlineCharacterSkinChoice> skins, CancellationToken cancel = default)
            => SelectLoadoutCore(baseline, monsterId, whelpIds, skins ?? throw new ArgumentNullException(nameof(skins)), cancel);
        Task<OnlineCanonicalProfile> SelectLoadoutCore(OnlineCanonicalProfile baseline, string monsterId, System.Collections.Generic.IEnumerable<string> whelpIds,
            System.Collections.Generic.IEnumerable<OnlineCharacterSkinChoice> skins, CancellationToken cancel)
        {
            Guard();
            if (baseline == null || !ReferenceEquals(baseline.Binding, binding) || baseline.UserId != userId || baseline.CatalogueSha256 != catalogue.Sha256 || whelpIds == null)
                throw new ArgumentException("verified-canonical-baseline-required");
            // Freeze UI-owned order before the first await; this order is part of server idempotency.
            var whelps = whelpIds.Take(OnlineCanonicalCatalogue.SelectionLimit + 1).ToArray();
            try { OnlineCanonicalProfileWire.Team(catalogue, baseline.CharacterIds, monsterId, whelps); }
            catch (InvalidOperationException) { throw new ArgumentException("owned-complete-canonical-loadout-required"); }
            var frozenSkins = skins == null ? Array.Empty<OnlineCharacterSkinChoice>() : OnlineCharacterSkinChoices.Freeze(skins, new[] { monsterId }.Concat(whelps));
            string body = "{\"revision\":" + baseline.Revision.ToString(CultureInfo.InvariantCulture) + ",\"catalogueSha256\":" + Q(catalogue.Sha256) + ",\"monsterId\":" + Q(monsterId) + ",\"whelpIds\":[" + string.Join(",", whelps.Select(Q)) + "]" + (skins == null ? "" : ",\"skins\":" + OnlineCharacterSkinChoices.Json(frozenSkins)) + "}";
            return SelectAsync(baseline, monsterId, whelps, frozenSkins, body, cancel);
        }
        async Task<OnlineCanonicalProfile> SelectAsync(OnlineCanonicalProfile baseline, string monster, string[] whelps, OnlineCharacterSkinChoice[] skins, string json, CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                var profile = await SendAsync("loadout", json, null, null, cancel);
                var selected = profile.SelectedLoadout;
                if (profile.Revision <= baseline.Revision || selected == null || selected.SourceRevision != baseline.Revision || selected.MonsterId != monster || !selected.WhelpIds.SequenceEqual(whelps) || !OnlineCharacterSkinChoices.Equal(selected.Skins, skins))
                    throw new OnlineCanonicalProfileFault("canonical-selection-response-mismatch");
                return Adopt(profile);
            }
            finally { serial.Release(); }
        }
        OnlineCanonicalProfile Adopt(OnlineCanonicalProfile value)
        {
            Guard();
            if (Last != null && (Last.ServerEnrollment != null || value.ServerEnrollment != null))
            {
                var old = Last.ServerEnrollment; var next = value.ServerEnrollment;
                if (old == null || next == null || old.RequestId != next.RequestId || old.StarterId != next.StarterId || old.PolicyId != next.PolicyId || old.CreatedAt != next.CreatedAt || old.CatalogueSha256 != next.CatalogueSha256)
                    throw new OnlineCanonicalProfileFault("canonical-enrollment-origin-conflict");
            }
            if (Last != null && value.Revision < Last.Revision) throw new OnlineCanonicalProfileFault("canonical-revision-rollback");
            if (Last != null && value.Revision == Last.Revision && value.Signature != Last.Signature) throw new OnlineCanonicalProfileFault("canonical-revision-conflict");
            Last = value; return value;
        }
        // Reward tiers have a versioned digest separate from the unit roster.
        const string RoadCatalogueSha256="6cc3721e6dda280752b245df004a30703ce7be11000ec054699f53a936362f0b";
        static void RoadCheck(bool valid)
        {
            if(!valid)throw new OnlineCanonicalProfileFault("invalid-road-response");
        }
        static int RoadStep(string id)
        {
            if(id==null || id.Length!=12 || !id.StartsWith("road-v1-",StringComparison.Ordinal) ||
               !int.TryParse(id.Substring(8),NumberStyles.None,CultureInfo.InvariantCulture,out int step) ||
               step<50 || step>1800 || step%50!=0 || id!="road-v1-"+step.ToString("D4",CultureInfo.InvariantCulture))
                throw new ArgumentException("road-milestone-required");
            return step;
        }
        public async Task<CanonicalRoadState> ReadRoadAsync(CancellationToken cancel=default)
        {
            Guard();await serial.WaitAsync(cancel);
            try
            {
                return await SendCheckedAsync("road/claims","{}",cancel,body=>{
                    var root=OnlineAuthorityJson.Parse(body,32768);
                    root.Keys("schema,authority,userId,catalogueSha256,revision,highestTrophies,claims");
                    RoadCheck(root.Get("schema").Integer()==1 && root.Get("authority").String()=="canonical-trophy-road-v1" &&
                        root.Get("userId").String()==userId && root.Get("catalogueSha256").String()==RoadCatalogueSha256);
                    long revision=root.Get("revision").Integer(1),highest=root.Get("highestTrophies").Integer();
                    RoadCheck(Last==null || revision>=Last.Revision && highest>=Last.HighestTrophies);
                    var claims=root.Get("claims").Array();
                    RoadCheck(claims.Count==36);
                    var seen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                    var collected=new System.Collections.Generic.List<string>();
                    foreach(var entry in claims)
                    {
                        entry.Keys("milestoneId,requiredTrophies,status,legacy,pending");
                        var id=entry.Get("milestoneId").String();int step=RoadStep(id);
                        RoadCheck(seen.Add(id) && entry.Get("requiredTrophies").Integer()==step);
                        bool legacy=entry.Get("legacy").Boolean(),pending=entry.Get("pending").Boolean();
                        string status=entry.Get("status").String();
                        RoadCheck(!pending||legacy);
                        if(status=="CLAIMED"){RoadCheck(step<=highest||legacy);collected.Add(id);}
                        else
                        {
                            // A newer list can precede a wallet refresh. Its peak bounds
                            // availability but never authorizes a reward on this device.
                            RoadCheck(!legacy&&!pending && (status=="LOCKED" || status=="AVAILABLE" && step<=highest));
                            if(Last!=null && revision==Last.Revision)
                                RoadCheck(status==(step<=Last.Trophies?"AVAILABLE":"LOCKED"));
                        }
                    }
                    return new CanonicalRoadState(userId,revision,highest,collected.ToArray());
                });
            }
            finally{serial.Release();}
        }
        public async Task<CanonicalRoadClaim> ClaimRoadAsync(string id,CancellationToken cancel=default)
        {
            Guard();int threshold=RoadStep(id);
            await serial.WaitAsync(cancel);
            try
            {
                return await SendCheckedAsync("road/claim","{\"milestoneId\":"+Q(id)+"}",cancel,body=>{
                    var root=OnlineAuthorityJson.Parse(body,MaxResponseBytes,100000,64);
                    root.Keys("schema,authority,status,receipt,profile");
                    string status=root.Get("status").String();
                    RoadCheck(root.Get("schema").Integer()==1 && root.Get("authority").String()=="canonical-trophy-road-v1" &&
                        (status=="COMMITTED" || status=="ALREADY_APPLIED"));
                    var receipt=root.Get("receipt");
                    receipt.Keys("schema,userId,milestoneId,catalogueSha256,highestTrophiesAtClaim,profileRevision,createdAt,reward");
                    RoadCheck(receipt.Get("schema").Integer()==1 && receipt.Get("userId").String()==userId &&
                        receipt.Get("milestoneId").String()==id && receipt.Get("catalogueSha256").String()==RoadCatalogueSha256);
                    receipt.Get("createdAt").Integer();
                    var profile=OnlineCanonicalProfileWire.Profile(OnlineLegacyRecognitionWire.ParseResponse(root.Get("profile").Raw,MaxResponseBytes),
                        catalogue,userId,binding,null,null);
                    long applied=receipt.Get("profileRevision").Integer(1);
                    RoadCheck(applied<=profile.Revision && (status!="COMMITTED"||applied==profile.Revision) &&
                        receipt.Get("highestTrophiesAtClaim").Integer(threshold)<=profile.HighestTrophies);
                    var reward=receipt.Get("reward");
                    reward.Keys("schema,milestoneId,worldId,kind,productId,prizeKind,characterId,amounts,eligibleCharacterIds,rolls");
                    var milestone=MonsterPouch.Gameplay.Profiles.GuestProgressionCatalogue.Milestones[threshold/50-1];
                    bool currency=milestone.Reward.Kind==MonsterPouch.Gameplay.Profiles.GuestRoadRewardKind.Currency;
                    var product=currency?null:milestone.Reward.Kind==MonsterPouch.Gameplay.Profiles.GuestRoadRewardKind.BasicPouch?"general":
                        milestone.Reward.Kind==MonsterPouch.Gameplay.Profiles.GuestRoadRewardKind.RoyalPouch?"royal":"faction";
                    RoadCheck(milestone.Id==id && reward.Get("schema").Integer()==1 && reward.Get("milestoneId").String()==id &&
                        reward.Get("worldId").String()==milestone.WorldId && reward.Get("kind").String()==(currency?"currency":"pouch") &&
                        reward.Get("productId").NullableString()==product);
                    var eligible=reward.Get("eligibleCharacterIds").Array();
                    RoadCheck(eligible.Count<=44 && eligible.All(x=>x.String()!="miko"&&catalogue.Find(x.String())!=null) &&
                        eligible.Select(x=>x.String()).Distinct(StringComparer.Ordinal).Count()==eligible.Count);
                    var rolls=reward.Get("rolls");
                    if(currency)RoadCheck(rolls.Kind=='n');
                    else
                    {
                        rolls.Keys("categoryRoll,amountRoll,typeRoll,selectionIndex");
                        foreach(var value in rolls.Fields.Values)value.NullableInteger();
                    }
                    var amounts=reward.Get("amounts").Array();
                    string character=reward.Get("characterId").NullableString(),denomination=null;
                    long amount=0;
                    if(character!=null)
                    {
                        RoadCheck(!currency && reward.Get("prizeKind").String()=="character" && amounts.Count==0 &&
                            eligible.Any(x=>x.String()==character) && profile.CharacterIds.Contains(character));
                    }
                    else
                    {
                        RoadCheck(reward.Get("prizeKind").String()=="resources"&&amounts.Count==1);
                        var prize=amounts[0];prize.Keys("currency,amount");
                        denomination=prize.Get("currency").String();amount=prize.Get("amount").Integer(1,int.MaxValue);
                        RoadCheck(denomination=="earthkens"||denomination=="sunkens"||denomination=="earnedSaturnkens");
                        if(currency)
                        {
                            var c=milestone.Reward.Currency;
                            string expected=c==MonsterPouch.Gameplay.Profiles.PermanentCurrency.Earthcoins?"earthkens":
                                c==MonsterPouch.Gameplay.Profiles.PermanentCurrency.Suncoins?"sunkens":"earnedSaturnkens";
                            RoadCheck(amount==milestone.Reward.Amount && denomination==expected);
                        }
                    }
                    Guard();cancel.ThrowIfCancellationRequested();
                    return new CanonicalRoadClaim(Adopt(profile),id,character,denomination,amount,status=="COMMITTED");
                });
            }
            finally{serial.Release();}
        }
        Task<OnlineCanonicalProfile> SendAsync(string action, string body, string match, string epoch, CancellationToken cancel) =>
            SendCheckedAsync(action,body,cancel,text=>OnlineCanonicalProfileWire.Profile(
                OnlineLegacyRecognitionWire.ParseResponse(text,MaxResponseBytes),catalogue,userId,binding,match,epoch));
        async Task<T> SendCheckedAsync<T>(string action,string body,CancellationToken cancel,Func<string,T> decode)
        {
            Guard(); if (Encoding.UTF8.GetByteCount(body) > MaxRequestBytes) throw new OnlineCanonicalProfileFault("canonical-request-too-large");
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, lifetime.Token))
            {
                stop.CancelAfter(8000); string token = await TokenAsync(stop.Token); OnlineAuthorityResponse response;
                try { response = await transport.PostAsync(endpoint + "/v2/match/" + action, token, body, MaxResponseBytes, stop.Token); }
                catch (OperationCanceledException) { throw new OperationCanceledException("canonical-request-canceled", stop.Token); }
                catch (Exception) { throw new OnlineCanonicalProfileFault("canonical-transport-unavailable"); }
                // Recheck the binding and its authentication profile after the transport await.
                stop.Token.ThrowIfCancellationRequested(); await TokenAsync(stop.Token);
                if (response == null || response.ContentType == null || !response.ContentType.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                    response.Body == null || Encoding.UTF8.GetByteCount(response.Body) > MaxResponseBytes)
                    throw new OnlineCanonicalProfileFault("invalid-canonical-response");
                try
                {
                    // Rejected bodies are tiny and never reflected into errors/logs. No remote string can carry a bearer back out.
                    if (response.Status != 200)
                    {
                        var error = OnlineAuthorityJson.Parse(response.Body, 1024); error.Keys("error"); string code = error.Get("error").String();
                        string[] known = { "account_exists", "enrollment_conflict", "invalid_enrollment_fields", "enrollment_catalogue_mismatch", "invalid_enrollment_starter", "enrollment_policy_unavailable", "rate_limited", "rate_limit_capacity", "canonical_profile_migration_required", "profile_revision_conflict", "loadout_locked", "unauthorized", "receipt_not_found", "unowned_or_invalid_loadout", "incomplete_loadout", "canonical_loadout_required", "invalid_skin_selection", "skin_not_owned", "canonical_trophy_road_provider_required" };
                        throw new OnlineCanonicalProfileFault((known.Contains(code) || (response.Status == 403 && code == "play_games_link_required")) ? code : "canonical-server-rejected", response.Status >= 400 && response.Status <= 599 ? response.Status : 0);
                    }
                    var profile=decode(response.Body);
                    stop.Token.ThrowIfCancellationRequested(); Guard(); return profile;
                }
                catch (OnlineCanonicalProfileFault) { throw; }
                catch (OperationCanceledException) { throw new OperationCanceledException("canonical-request-canceled", stop.Token); }
                catch (Exception) { throw new OnlineCanonicalProfileFault("invalid-canonical-response"); }
            }
        }
        async Task<string> TokenAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested(); Guard(); string token;
            try { token = await identity.AccessTokenAsync(cancel); }
            catch (OperationCanceledException) { throw new OperationCanceledException("canonical-request-canceled", cancel); }
            catch (Exception) { throw new OnlineCanonicalProfileFault("canonical-authentication-required"); }
            cancel.ThrowIfCancellationRequested(); Guard();
            if (string.IsNullOrEmpty(token) || token.Length > 8192 || token.Any(c => c <= 32 || c >= 127)) throw new OnlineCanonicalProfileFault("canonical-authentication-required");
            return token;
        }
        void Guard()
        {
            if (disposed) throw new ObjectDisposedException(nameof(OnlineCanonicalProfileClient));
            if (identity.PlayerId != playerId) throw new OnlineCanonicalProfileFault("canonical-identity-changed");
        }
        static string Q(string value) => OnlineAuthorityJson.Quote(value);
        public void Dispose() { if (disposed) return; disposed = true; lifetime.Cancel(); }
    }
}
