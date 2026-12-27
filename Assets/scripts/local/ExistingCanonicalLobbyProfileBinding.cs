using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local.Accounts;
using Unity.Services.Authentication;

namespace MonsterPouch.Local
{
    // Owns only its reader/listeners. No auth initialization, sign-in, EnsureGuest, disk or token cache.
    public sealed partial class ExistingCanonicalLobbyProfileBinding : ICanonicalLobbyProfileBinding, ICanonicalRoadBinding, ICanonicalCasesBinding
    {
        readonly EronyaOnlineUgsSession identity;
        readonly OnlineCanonicalProfileClient reader;
        readonly IAuthenticationService authentication;
        bool revoked, disposed;
        public string UserId => reader.UserId;
        public bool IsCurrent => !disposed && !revoked && identity.IsCurrent;
        public event Action Revoked;
        public ExistingCanonicalLobbyProfileBinding(EronyaOnlineUgsSession identity, OnlineCanonicalCatalogue catalogue,
            IOnlineAuthorityTransport transport = null)
        {
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            reader = new OnlineCanonicalProfileClient(OnlineAuthorityRelease.Endpoint, identity, catalogue, transport);
            authentication = AuthenticationService.Instance;
            authentication.SignedOut += Invalidate; authentication.Expired += Invalidate;
        }
        void Invalidate() { if (revoked || disposed) return; revoked = true; Revoked?.Invoke(); }
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => reader.ReadProgressAsync(cancel);
        public Task<CanonicalRoadState> ReadRoadAsync(CancellationToken cancel) => reader.ReadRoadAsync(cancel);
        public Task<CanonicalRoadClaim> ClaimRoadAsync(string milestoneId,CancellationToken cancel) => reader.ClaimRoadAsync(milestoneId,cancel);
        public Task<CanonicalCasesState> ReadCasesAsync(CancellationToken cancel) => reader.ReadCasesAsync(cancel);
        public Task<CanonicalCaseClaim> OpenCaseAsync(string caseId, CancellationToken cancel) => reader.OpenCaseAsync(caseId, cancel);
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            authentication.SignedOut -= Invalidate; authentication.Expired -= Invalidate;
            Revoked = null; reader.Dispose();
        }
    }
}
