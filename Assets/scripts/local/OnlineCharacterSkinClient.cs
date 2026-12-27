using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    public sealed class OnlineCharacterSkinFault : InvalidOperationException
    {
        public string Code { get; }
        public int Status { get; }
        internal OnlineCharacterSkinFault(string code,int status=0):base(code){Code=code;Status=status;}
    }
    public sealed class OnlineCharacterSkinInventory
    {
        public string UserId { get; }
        public long Revision { get; }
        public long EarnedSaturnkens { get; }
        public IReadOnlyList<string> Entitlements { get; }
        internal string Signature { get; }
        internal OnlineCharacterSkinInventory(string user,long revision,long balance,string[] ids)
        {
            UserId=user;Revision=revision;EarnedSaturnkens=balance;Entitlements=Array.AsReadOnly(ids);
            Signature=balance.ToString(CultureInfo.InvariantCulture)+"|"+string.Join("|",ids.OrderBy(id=>id,StringComparer.Ordinal));
        }
        public bool Owns(string entitlement)=>Entitlements.Contains(entitlement);
    }
    public sealed class OnlineCharacterSkinPurchase
    {
        public string Status { get; }
        public string RequestId { get; }
        public string EntitlementId { get; }
        // Historical evidence only. Never subtract this amount from the current projection.
        public long OriginalDebit { get; }
        public OnlineCharacterSkinInventory Inventory { get; }
        internal OnlineCharacterSkinPurchase(string status,string request,string entitlement,long debit,OnlineCharacterSkinInventory inventory)
        {Status=status;RequestId=request;EntitlementId=entitlement;OriginalDebit=debit;Inventory=inventory;}
    }
    // Authenticated earned-wallet API. Paid currency is a distinct authority and is not a fallback.
    // The UI retains requestId across uncertain responses and replaces complete server projections.
    public sealed class OnlineCharacterSkinClient : IDisposable
    {
        public const int MaxResponseBytes=8192;
        readonly string origin,player,user;
        readonly IOnlineMatchResolverIdentity identity;
        readonly IOnlineAuthorityTransport transport;
        readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly Dictionary<string,string> requests=new Dictionary<string,string>(StringComparer.Ordinal);
        bool disposed;
        public OnlineCharacterSkinInventory Last { get; private set; }
        public string UserId=>user;
        public OnlineCharacterSkinClient(string endpoint,IOnlineMatchResolverIdentity identity,IOnlineAuthorityTransport transport=null)
        {
            if(endpoint==null||endpoint.Any(c=>c<=32||c>=127)||!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri)||
                uri.Scheme!=Uri.UriSchemeHttps||string.IsNullOrEmpty(uri.Host)||!string.IsNullOrEmpty(uri.UserInfo)||
                !string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment)||uri.AbsolutePath!="/")
                throw new ArgumentException("secure-skin-origin-required");
            this.identity=identity??throw new ArgumentNullException(nameof(identity));player=identity.PlayerId;
            if(!OnlineCanonicalProfileWire.Player(player))throw new ArgumentException("frozen-ugs-identity-required");
            user="ugs:"+player;origin=uri.GetLeftPart(UriPartial.Authority);this.transport=transport??new OnlineAuthorityTransport();
        }
        public async Task<OnlineCharacterSkinInventory> ReadAsync(CancellationToken cancel=default)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                await serial.WaitAsync(stop.Token);
                try
                {
                    var json=await Send("inventory","{}",stop.Token);json.Keys("schema,userId,authority,revision,earnedSaturnkens,entitlements");
                    return Adopt(ParseInventory(json));
                }
                catch(OnlineCharacterSkinFault){throw;}
                catch(OperationCanceledException){throw;}
                catch(ObjectDisposedException){throw;}
                catch(Exception){throw new OnlineCharacterSkinFault("invalid-skin-response");}
                finally{serial.Release();}
            }
        }
        public Task<OnlineCharacterSkinPurchase> PurchaseAsync(string requestId,string entitlementId,CancellationToken cancel=default)
        {
            Guard();
            if(!GuestCharacterSkins.ValidRequestId(requestId)||!GuestCharacterSkins.Known(entitlementId))
                throw new ArgumentException("known-skin-and-stable-request-required");
            string body="{\"requestId\":"+Q(requestId)+",\"entitlementId\":"+Q(entitlementId)+",\"currency\":\"Saturnkens\"}";
            return Purchase(requestId,entitlementId,body,cancel);
        }
        async Task<OnlineCharacterSkinPurchase> Purchase(string request,string entitlement,string body,CancellationToken cancel)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                await serial.WaitAsync(stop.Token);
                try
                {
                    Guard();
                    if(requests.TryGetValue(request,out var original)){if(original!=entitlement)throw new OnlineCharacterSkinFault("skin_purchase_conflict",409);}
                    var json=await Send("purchase",body,stop.Token,()=>
                    {
                        // Reserve only once authentication has succeeded and the request will dispatch.
                        // Uncertain/committed attempts stay bound to their exact original item.
                        if(!requests.ContainsKey(request))
                        {if(requests.Count>=65)throw new OnlineCharacterSkinFault("skin_request_limit",409);requests.Add(request,entitlement);}
                    });
                    json.Keys("schema,userId,authority,revision,earnedSaturnkens,entitlements,status,receipt");
                    var inventory=ParseInventory(json);string status=json.Get("status").String();
                    Require(status=="COMMITTED"||status=="ALREADY_APPLIED"||status=="ALREADY_OWNED");
                    var receipt=json.Get("receipt");receipt.Keys("schema,policy,userId,requestId,entitlementId,characterId,currency,debitedSaturnkens,profileRevision,earnedSaturnkensAfter,highestTrophiesAtPurchase,createdAt,status");
                    GuestCharacterSkins.TryGet(entitlement,out var definition);
                    string originalStatus=receipt.Get("status").String();
                    string receiptPolicy=receipt.Get("policy").String();
                    bool legacyPolicy=receiptPolicy=="eronya-character-skins-v1-2026-12-10";
                    long receiptPrice=legacyPolicy?GuestCharacterSkins.LegacyPrice:definition.Price;
                    long debit=receipt.Get("debitedSaturnkens").Integer(),revision=receipt.Get("profileRevision").Integer(),balance=receipt.Get("earnedSaturnkensAfter").Integer();
                    long highest=receipt.Get("highestTrophiesAtPurchase").Integer();receipt.Get("createdAt").Integer();
                    Require(receipt.Get("schema").Integer()==1&&(legacyPolicy||receiptPolicy==OnlineCharacterSkinSession.PurchasePolicy)&&
                        receipt.Get("userId").String()==user&&receipt.Get("requestId").String()==request&&receipt.Get("entitlementId").String()==entitlement&&
                        receipt.Get("characterId").String()==definition.CharacterId&&receipt.Get("currency").String()=="Saturnkens"&&
                        (originalStatus=="COMMITTED"||originalStatus=="ALREADY_OWNED")&&debit==(originalStatus=="COMMITTED"?receiptPrice:0)&&
                        (status=="ALREADY_APPLIED"||status==originalStatus)&&revision<=inventory.Revision&&inventory.Owns(entitlement)&&
                        (revision!=inventory.Revision||balance==inventory.EarnedSaturnkens)&&(!definition.RequiresFinalTrophies||highest>=GuestProgressionCatalogue.FinalTrophies));
                    return new OnlineCharacterSkinPurchase(status,request,entitlement,debit,Adopt(inventory));
                }
                catch(OnlineCharacterSkinFault fault)
                {
                    // These 409s are emitted only AFTER the server checked for a prior receipt,
                    // and BEFORE any receipt/debit. Network, rate and unknown failures stay bound.
                    if(fault.Status==409&&(fault.Code=="skin_insufficient_funds"||
                        fault.Code=="skin_character_required"||fault.Code=="skin_trophy_milestone_required"))requests.Remove(request);
                    throw;
                }
                catch(OperationCanceledException){throw;}
                catch(ObjectDisposedException){throw;}
                catch(Exception){throw new OnlineCharacterSkinFault("invalid-skin-response");}
                finally{serial.Release();}
            }
        }
        OnlineCharacterSkinInventory ParseInventory(OnlineAuthorityJson json)
        {
            Require(json.Get("schema").Integer()==1&&json.Get("userId").String()==user&&json.Get("authority").String()=="canonical-earned-saturnkens");
            long revision=json.Get("revision").Integer(),balance=json.Get("earnedSaturnkens").Integer();
            var entries=json.Get("entitlements").Array();Require(entries.Count<=GuestCharacterSkins.All.Count);
            var ids=new List<string>();
            foreach(var entry in entries)
            {
                entry.Keys("id,characterId,active");string id=entry.Get("id").String();
                Require(GuestCharacterSkins.TryGet(id,out var definition)&&definition.CharacterId==entry.Get("characterId").String()&&entry.Get("active").Boolean()&&!ids.Contains(id));
                ids.Add(id);
            }
            return new OnlineCharacterSkinInventory(user,revision,balance,ids.ToArray());
        }
        OnlineCharacterSkinInventory Adopt(OnlineCharacterSkinInventory value)
        {
            Guard();
            if(Last!=null&&(value.Revision<Last.Revision||value.Revision==Last.Revision&&value.Signature!=Last.Signature))throw new OnlineCharacterSkinFault("skin-revision-conflict");
            Last=value;return value;
        }
        async Task<OnlineAuthorityJson> Send(string action,string body,CancellationToken cancel,Action beforeDispatch=null)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                stop.CancelAfter(8000);string bearer=await Token(stop.Token);OnlineAuthorityResponse response;
                beforeDispatch?.Invoke();
                try {response=await transport.PostAsync(origin+"/v2/match/skins/"+action,bearer,body,MaxResponseBytes,stop.Token);}
                catch(OperationCanceledException){throw;}
                catch(Exception){throw new OnlineCharacterSkinFault("skin-transport-unavailable");}
                stop.Token.ThrowIfCancellationRequested();await Token(stop.Token);
                Require(response!=null&&response.ContentType!=null&&response.ContentType.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase)&&
                    response.Body!=null&&Encoding.UTF8.GetByteCount(response.Body)<=MaxResponseBytes);
                if(response.Status!=200)
                {
                    if(response.Status==401||response.Status==403)Last=null;
                    var error=OnlineAuthorityJson.Parse(response.Body,1024);error.Keys("error");string code=error.Get("error").String();
                    string[] known={"unauthorized","canonical_profile_migration_required","skin_purchase_conflict","skin_character_required","skin_trophy_milestone_required","skin_insufficient_funds","skin_request_limit","rate_limited","invalid_skin_purchase","skin_ledger_corrupt"};
                    throw new OnlineCharacterSkinFault(known.Contains(code)?code:"skin-server-rejected",response.Status>=400&&response.Status<=599?response.Status:0);
                }
                return OnlineAuthorityJson.Parse(response.Body,MaxResponseBytes);
            }
        }
        async Task<string> Token(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();Guard();string bearer;
            try{bearer=await identity.AccessTokenAsync(cancel);}
            catch(OperationCanceledException){throw;}
            catch(Exception){Last=null;throw new OnlineCharacterSkinFault("skin-authentication-required");}
            cancel.ThrowIfCancellationRequested();Guard();
            if(string.IsNullOrEmpty(bearer)||bearer.Length>8192||bearer.Any(c=>c<=32||c>=127)){Last=null;throw new OnlineCharacterSkinFault("skin-authentication-required");}
            return bearer;
        }
        void Guard()
        {
            if(disposed)throw new ObjectDisposedException(nameof(OnlineCharacterSkinClient));
            if(identity.PlayerId!=player){Last=null;throw new OnlineCharacterSkinFault("skin-identity-changed");}
        }
        static void Require(bool valid){if(!valid)throw new OnlineCharacterSkinFault("invalid-skin-response");}
        static string Q(string value)=>OnlineAuthorityJson.Quote(value);
        public void Dispose(){if(disposed)return;disposed=true;lifetime.Cancel();Last=null;}
    }
}
