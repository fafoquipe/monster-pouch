using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local.Accounts;
using Unity.Services.Authentication;

namespace MonsterPouch.Local
{
    // Owns listeners and one shop session, never the account or any authentication cache.
    public sealed class ExistingGeneralShopCommerceBinding : IGeneralShopCommerceBinding
    {
        readonly EronyaOnlineUgsSession identity;
        readonly OnlineGeneralShopSession session;
        readonly IAuthenticationService authentication;
        bool revoked, disposed;
        public string UserId => session.UserId;
        public bool IsCurrent => !disposed && !revoked && identity.IsCurrent;
        public event Action Revoked;
        public ExistingGeneralShopCommerceBinding(EronyaOnlineUgsSession identity, OnlineCanonicalCatalogue catalogue,
            IOnlineGeneralShopIntentStore store, IOnlineAuthorityTransport transport = null)
        {
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            session = new OnlineGeneralShopSession(OnlineAuthorityRelease.Endpoint, identity, catalogue, store, transport);
            authentication = AuthenticationService.Instance;
            authentication.SignedOut += Invalidate; authentication.Expired += Invalidate;
        }
        void Invalidate() { if (disposed || revoked) return; revoked = true; Revoked?.Invoke(); }
        public Task<OnlineGeneralShopIntent> GetPendingAsync(CancellationToken cancel) => session.GetPendingAsync(cancel);
        public Task<OnlineGeneralShopQuote> QuoteAsync(string offerId, CancellationToken cancel) => session.QuoteAsync(offerId, cancel);
        public Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopQuote quote, GuestShopPayment payment, CancellationToken cancel) => session.PurchaseAsync(quote, payment, cancel);
        public Task<OnlineGeneralShopPurchase> RecoverAsync(CancellationToken cancel) => session.RecoverAsync(cancel);
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            authentication.SignedOut -= Invalidate; authentication.Expired -= Invalidate;
            Revoked = null; session.Dispose();
        }
    }
}
