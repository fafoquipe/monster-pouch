using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    // One bound session, one operation at a time. The store also prevents competing sessions
    // from replacing an unresolved intent. Opening this object never signs in or creates a player.
    public sealed class OnlineGeneralShopSession : IDisposable
    {
        public const int OperationTimeoutMilliseconds=30000;
        readonly OnlineGeneralShopClient shop;
        readonly OnlineCanonicalProfileClient profiles;
        readonly IOnlineGeneralShopIntentStore store;
        readonly object quoteBinding=new object();
        readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        OnlineCanonicalProfile last;
        bool disposed;
        public string UserId=>shop.UserId;
        public OnlineGeneralShopSession(string endpoint,IOnlineMatchResolverIdentity identity,OnlineCanonicalCatalogue catalogue,
            IOnlineGeneralShopIntentStore store,IOnlineAuthorityTransport transport=null)
        {
            this.store=store??throw new ArgumentNullException(nameof(store));
            shop=new OnlineGeneralShopClient(endpoint,identity,catalogue,transport);
            profiles=new OnlineCanonicalProfileClient(endpoint,identity,catalogue,transport);
        }
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel=default)=>RunAsync(async token=>
        {
            var state=ReadState();var profile=await profiles.ReadProgressAsync(token);
            await shop.ValidateIdentityAsync(token);GuardProfile(profile,state);
            Persist(state,state.Pending,profile);last=profile;return profile;
        },cancel);
        public Task<OnlineGeneralShopIntent> GetPendingAsync(CancellationToken cancel=default)=>RunAsync(token=>Task.FromResult(ReadState().Pending),cancel);
        public Task<OnlineGeneralShopQuote> QuoteAsync(string offerId,CancellationToken cancel=default)
        {
            if(!OnlineGeneralShopWire.Id(offerId))throw new ArgumentException("general-shop-offer-required");
            return RunAsync(async token=>
            {
                var state=ReadState();if(state.Pending!=null)throw new OnlineGeneralShopFault("general-shop-pending-purchase");
                var profile=await profiles.ReadProgressAsync(token);await shop.ValidateIdentityAsync(token);GuardProfile(profile,state);
                state=Persist(state,null,profile);last=profile;
                var quote=await shop.QuoteAsync(offerId,quoteBinding,token);
                await shop.ValidateIdentityAsync(token);
                if(quote.Revision!=profile.Revision)throw new OnlineGeneralShopFault("general-shop-quote-revision-changed");
                return quote;
            },cancel);
        }
        public Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopQuote quote,GuestShopPayment payment,CancellationToken cancel=default)
        {
            if(quote==null||!ReferenceEquals(quote.Binding,quoteBinding)||quote.UserId!=UserId)
                throw new ArgumentException("session-general-shop-quote-required");
            if(!Enum.IsDefined(typeof(GuestShopPayment),payment))throw new ArgumentException("general-shop-payment-required");
            return RunAsync(async token=>
            {
                var state=ReadState();
                if(state.Pending!=null)throw new OnlineGeneralShopFault("general-shop-pending-purchase");
                if(quote.Consumed)throw new OnlineGeneralShopFault("general-shop-quote-already-used");
                if(quote.Status!=GuestShopStatus.Ready||quote.Revision!=state.FloorRevision)
                    throw new OnlineGeneralShopFault("general-shop-fresh-quote-required");
                var snapshot=quote.Snapshot;var pin=OnlineAuthorityJson.Parse(quote.Pin,2048);
                var intent=new OnlineGeneralShopIntent(UserId,shop.Origin,"shop_"+Guid.NewGuid().ToString("N"),quote.OfferId,quote.Revision,payment,
                    quote.ProfileId,quote.Pin,quote.OfferSignature,(int)pin.Get("catalogueVersion").Integer(1,int.MaxValue),pin.Get("catalogueSignature").String(),
                    string.IsNullOrEmpty(snapshot.CaseRewardSignature)?null:snapshot.CaseRewardSignature);
                OnlineGeneralShopWire.Intent(intent);token.ThrowIfCancellationRequested();
                // There is no await between the last identity validation and durable preparation.
                // Only an actual click reaches here. Save failure dispatches no purchase HTTP.
                quote.Consumed=true;
                state=store.Write(UserId,shop.Origin,state,intent,state.FloorRevision,state.ProfileSha256);
                return await DispatchAsync(state,token);
            },cancel);
        }
        public Task<OnlineGeneralShopPurchase> RecoverAsync(CancellationToken cancel=default)=>RunAsync(token=>
        {
            var state=ReadState();return state.Pending==null?Task.FromResult<OnlineGeneralShopPurchase>(null):DispatchAsync(state,token);
        },cancel);
        async Task<OnlineGeneralShopPurchase> DispatchAsync(OnlineGeneralShopStoreState state,CancellationToken cancel)
        {
            try
            {
                // In particular, do not fetch a new quote or test today's balance before replay.
                var result=await shop.PurchaseAsync(state.Pending,cancel);
                await shop.ValidateIdentityAsync(cancel);GuardProfile(result.Profile,state);
                Persist(state,null,result.Profile);last=result.Profile;return result;
            }
            catch(OnlineGeneralShopFault fault)
            {
                if(fault.Definitive)
                {
                    await shop.ValidateIdentityAsync(cancel);cancel.ThrowIfCancellationRequested();
                    store.Write(UserId,shop.Origin,state,null,state.FloorRevision,state.ProfileSha256);
                }
                throw;
            }
        }
        OnlineGeneralShopStoreState ReadState()
        {
            var state=store.Read(UserId,shop.Origin);
            if(state==null||state.FloorRevision< -1||state.Generation<0)throw new OnlineGeneralShopFault("general-shop-store-corrupt");
            if(state.Pending!=null)
            {
                OnlineGeneralShopWire.Intent(state.Pending);
                if(state.Pending.UserId!=UserId||state.Pending.Origin!=shop.Origin||state.Pending.ExpectedRevision>state.FloorRevision)
                    throw new OnlineGeneralShopFault("general-shop-store-binding-invalid");
            }
            return state;
        }
        void GuardProfile(OnlineCanonicalProfile profile,OnlineGeneralShopStoreState state)
        {
            if(profile==null||profile.UserId!=UserId||profile.Revision<state.FloorRevision||
                profile.Revision==state.FloorRevision&&state.ProfileSha256!=null&&OnlineGeneralShopWire.Digest(profile.Signature)!=state.ProfileSha256||
                last!=null&&(profile.Revision<last.Revision||profile.Revision==last.Revision&&profile.Signature!=last.Signature))
                throw new OnlineGeneralShopFault("general-shop-revision-conflict");
            if(last!=null&&(last.ServerEnrollment!=null||profile.ServerEnrollment!=null))
            {
                var a=last.ServerEnrollment;var b=profile.ServerEnrollment;
                if(a==null||b==null||a.RequestId!=b.RequestId||a.StarterId!=b.StarterId||a.PolicyId!=b.PolicyId||a.CreatedAt!=b.CreatedAt||a.CatalogueSha256!=b.CatalogueSha256)
                    throw new OnlineGeneralShopFault("general-shop-profile-origin-conflict");
            }
        }
        OnlineGeneralShopStoreState Persist(OnlineGeneralShopStoreState state,OnlineGeneralShopIntent pending,OnlineCanonicalProfile profile)=>
            store.Write(UserId,shop.Origin,state,pending,profile.Revision,OnlineGeneralShopWire.Digest(profile.Signature));
        async Task<T> RunAsync<T>(Func<CancellationToken,Task<T>> action,CancellationToken cancel)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                bool held=false;
                try
                {
                    if(disposed)throw new ObjectDisposedException(nameof(OnlineGeneralShopSession));
                    await serial.WaitAsync(stop.Token);held=true;stop.CancelAfter(OperationTimeoutMilliseconds);
                    await shop.ValidateIdentityAsync(stop.Token);var result=await action(stop.Token);
                    await shop.ValidateIdentityAsync(stop.Token);stop.Token.ThrowIfCancellationRequested();return result;
                }
                catch(OperationCanceledException){last=null;throw new OperationCanceledException("general-shop-operation-canceled",stop.Token);}
                catch(OnlineGeneralShopFault){last=null;throw;}
                catch(OnlineCanonicalProfileFault fault){last=null;throw new OnlineGeneralShopFault(fault.Code,fault.Status);}
                catch(ObjectDisposedException){last=null;throw new ObjectDisposedException(nameof(OnlineGeneralShopSession));}
                catch(Exception){last=null;throw new OnlineGeneralShopFault("general-shop-unavailable");}
                finally{if(held)serial.Release();}
            }
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;last=null;lifetime.Cancel();shop.Dispose();profiles.Dispose();
            // Never clear the disk intention on close/cancel. Queued continuations retire using serial.
        }
    }
}
