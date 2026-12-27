using System;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    // Main-thread binding. Implementations reuse an existing authorized identity; they never sign in.
    public interface ICanonicalLobbyProfileBinding : IDisposable
    {
        string UserId { get; }
        bool IsCurrent { get; }
        event Action Revoked;
        Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel);
    }

    public enum CanonicalLobbyProfileState { Local, Loading, Ready, MigrationRequired, Unavailable, SignInRequired }

    // An ephemeral presentation projection, never a wallet, import source or spending permission.
    // All entry points, including event publishers, run on Unity's main thread.
    public sealed class CanonicalLobbyProfileController : IDisposable
    {
        readonly Func<CancellationToken, Task<ICanonicalLobbyProfileBinding>> factory;
        readonly string catalogueHash;
        ICanonicalLobbyProfileBinding binding;
        Action revoked;
        CancellationTokenSource operation;
        Task refresh;
        int generation;
        bool disposed;
        OnlineCanonicalProfile profile;
        OnlineCharacterSkinView skinView;
        LobbyAccountSummary summary;
        public bool Busy { get; private set; }
        public CanonicalLobbyProfileState State { get; private set; }
        public event Action Changed;
        public event Action<string> IdentityRevoked;
        public OnlineCanonicalProfile Profile { get { ValidateCurrent(); return profile; } }
        public OnlineCharacterSkinView SkinView { get { ValidateCurrent(); return skinView; } }
        public LobbyAccountSummary Summary { get { ValidateCurrent(); return summary; } }
        internal ICanonicalRoadBinding RoadBinding
        {
            get { ValidateCurrent(); return !disposed && profile!=null && Current(binding) && binding.UserId==profile.UserId
                ? binding as ICanonicalRoadBinding : null; }
        }
        internal IPlayerNameBinding NameBinding
        {
            get { ValidateCurrent(); return !disposed && profile!=null && Current(binding) && binding.UserId==profile.UserId
                ? binding as IPlayerNameBinding : null; }
        }
        internal IGlobalStandingsBinding GlobalBinding
        {
            get { ValidateCurrent(); return !disposed && profile!=null && Current(binding) && binding.UserId==profile.UserId
                ? binding as IGlobalStandingsBinding : null; }
        }
        internal IPlazaBinding PlazaBinding
        {
            get { ValidateCurrent(); return !disposed && profile!=null && Current(binding) && binding.UserId==profile.UserId
                ? binding as IPlazaBinding : null; }
        }
        internal ICanonicalCasesBinding CasesBinding
        {
            get { ValidateCurrent(); return !disposed && profile!=null && Current(binding) && binding.UserId==profile.UserId
                ? binding as ICanonicalCasesBinding : null; }
        }
        public bool UsesCanonicalProfile { get { ValidateCurrent(); return profile != null; } }

        public CanonicalLobbyProfileController(string catalogueHash,
            Func<CancellationToken, Task<ICanonicalLobbyProfileBinding>> factory)
        {
            if (!OnlineCanonicalProfileWire.Hash(catalogueHash)) throw new ArgumentException("pinned-catalogue-required");
            this.catalogueHash = catalogueHash;
            this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }
        static bool Current(ICanonicalLobbyProfileBinding candidate)
        { try { return candidate != null && candidate.IsCurrent; } catch (Exception) { return false; } }
        public void ValidateCurrent()
        {
            if (!disposed && binding != null && !Current(binding)) InvalidateIdentity();
        }
        public Task RefreshAsync()
        {
            if (disposed) return Task.CompletedTask;
            ValidateCurrent();
            if (Busy) return refresh ?? Task.CompletedTask;
            refresh = ReadAsync(); return refresh;
        }
        // A post-link refresh must not reuse a read issued before Google linked.
        // Wait for that request, then recheck the frozen caller identity before
        // starting one fresh read. An old 403 may have disposed its binding.
        public async Task RefreshAfterPendingAsync(Func<bool> stillCurrent)
        {
            if (stillCurrent == null) throw new ArgumentNullException(nameof(stillCurrent));
            if (disposed || !stillCurrent()) return;
            var pending = Busy ? refresh : null;
            if (pending != null) await pending;
            if (disposed || !stillCurrent()) return;
            await RefreshAsync();
        }
        // A token can expire and be renewed for the very same player while
        // suspended. There need not be a change of user ID for the UI to see.
        internal async Task ObserveDuelProfileAsync(OnlineCanonicalProfile value)
        {
            if(disposed||value==null||value.CatalogueSha256!=catalogueHash||!OnlineCanonicalProfileWire.User(value.UserId))return;
            ValidateCurrent();
            if(Current(binding)){ObserveProfile(value);return;}
            if(Busy)
            {
                var pending=refresh;int ticket=generation;
                if(pending==null)return;
                await pending;
                if(disposed||generation!=ticket)return;
                if(Current(binding)){ObserveProfile(value);return;}
            }
            // A detached projection cannot trust an old receipt. Reopen the
            // existing authenticated reader and fetch its full current state.
            if(!disposed&&!Busy&&binding==null)
            {
                refresh=ReadAsync(value.UserId);
                await refresh;
            }
        }
        async Task ReadAsync(string expectedUser=null)
        {
            int ticket = ++generation;
            var stop = new CancellationTokenSource(); operation = stop;
            Busy = true; State = CanonicalLobbyProfileState.Loading; Changed?.Invoke();
            ICanonicalLobbyProfileBinding current = binding;
            try
            {
                if (current == null)
                {
                    var candidate = await factory(stop.Token);
                    if (!Live(ticket, stop)) { candidate?.Dispose(); return; }
                    if (candidate == null) { State = CanonicalLobbyProfileState.SignInRequired; return; }
                    if (!Current(candidate) || !OnlineCanonicalProfileWire.User(candidate.UserId) ||
                        (expectedUser!=null && expectedUser!=candidate.UserId))
                    { candidate.Dispose(); State = CanonicalLobbyProfileState.SignInRequired; return; }
                    binding = current = candidate;
                    revoked = () => { if (ReferenceEquals(binding, candidate)) InvalidateIdentity(); };
                    candidate.Revoked += revoked;
                }
                if (!Accept(ticket, stop, current)) return;
                var result = await current.ReadAsync(stop.Token);
                if (!Accept(ticket, stop, current)) return;
                if (result == null || result.UserId != current.UserId || result.CatalogueSha256 != catalogueHash)
                { State = CanonicalLobbyProfileState.Unavailable; return; }
                if (profile != null && result.Revision < profile.Revision)
                    State = CanonicalLobbyProfileState.Ready; // Another stream already supplied a newer complete snapshot.
                else Adopt(result, null);
            }
            catch (Exception error)
            {
                if (!Live(ticket, stop)) return;
                if (current != null && !Current(current) || AuthenticationFailure(error))
                { InvalidateIdentity(); return; }
                State = error is OnlineCanonicalProfileFault fault && fault.Code == "canonical_profile_migration_required" ?
                    CanonicalLobbyProfileState.MigrationRequired : CanonicalLobbyProfileState.Unavailable;
                // Keep the last complete projection for THIS binding. A transient failure is not a local-wallet fallback.
            }
            finally
            {
                if (!disposed && ticket == generation)
                { operation = null; Busy = false; Changed?.Invoke(); }
                stop.Dispose();
            }
        }
        bool Live(int ticket, CancellationTokenSource stop) => !disposed && ticket == generation && !stop.IsCancellationRequested;
        bool Accept(int ticket, CancellationTokenSource stop, ICanonicalLobbyProfileBinding current)
        {
            if (!Live(ticket, stop)) return false;
            if (!ReferenceEquals(current, binding) || !Current(current)) { InvalidateIdentity(); return false; }
            return true;
        }
        static bool AuthenticationFailure(Exception error) => error is OnlineCanonicalProfileFault fault &&
            (fault.Status == 401 || fault.Status == 403 || fault.Code.Contains("authentication") || fault.Code.Contains("identity"));

        // These are complete snapshots from already validating clients, not remote JSON or caller-made summaries.
        public bool ObserveProfile(OnlineCanonicalProfile value)
        {
            ValidateCurrent();
            if (disposed || value == null || !Current(binding)) return false;
            return Adopt(value, null);
        }
        public bool ObserveSkinView(OnlineCharacterSkinView value)
        {
            ValidateCurrent();
            // Skin commerce withdraws its view while refreshing/cancelling. Only the identity binding may revoke us.
            if (disposed || value == null || !Current(binding)) return false;
            if (value.Skins == null || value.Profile == null || value.Skins.UserId != value.UserId ||
                value.Skins.Revision != value.Revision || value.Skins.EarnedSaturnkens != value.Profile.EarnedSaturnkens)
                return false;
            return Adopt(value.Profile, value);
        }
        bool Adopt(OnlineCanonicalProfile value, OnlineCharacterSkinView pair)
        {
            if (value.UserId != binding.UserId || value.CatalogueSha256 != catalogueHash) return false;
            if (profile != null && value.Revision < profile.Revision) return false;
            if ((profile != null && value.Revision == profile.Revision && value.Signature != profile.Signature) ||
                (pair != null && skinView != null && value.Revision == skinView.Revision && pair.Skins.Signature != skinView.Skins.Signature))
            {
                State = CanonicalLobbyProfileState.Unavailable; Changed?.Invoke(); return false;
            }
            bool changed = profile == null || value.Revision != profile.Revision || pair != null && skinView == null;
            if (skinView != null && skinView.Revision != value.Revision) skinView = null;
            if (pair != null) skinView = pair;
            // Preserve receipt evidence when an equivalent context-free read arrives at the same revision.
            if (profile == null || value.Revision != profile.Revision || value.Receipt != null) profile = value;
            if (summary == null || changed)
                summary = new LobbyAccountSummary(value.UserId, value.Earthkens, value.Sunkens, value.Trophies);
            bool stateChanged = State != CanonicalLobbyProfileState.Ready;
            State = CanonicalLobbyProfileState.Ready;
            if (changed || stateChanged) Changed?.Invoke();
            return true;
        }
        // Cancelling a refresh cannot erase a confirmed server balance or let an ignored cancellation publish.
        public void CancelRefresh()
        {
            if (disposed || !Busy) return;
            ++generation; var stop = operation; operation = null; Busy = false;
            State = CanonicalLobbyProfileState.Unavailable; stop?.Cancel(); Changed?.Invoke();
        }
        public void InvalidateIdentity(string userId)
        {
            if (!disposed && userId != null && binding?.UserId == userId) InvalidateIdentity();
        }
        public void InvalidateIdentity() => InvalidateIdentity(true);
        void InvalidateIdentity(bool notify)
        {
            if (disposed) return;
            ++generation; var stop = operation; operation = null; Busy = false;
            var old = binding; string userId = old?.UserId; binding = null;
            if (old != null && revoked != null) old.Revoked -= revoked;
            revoked = null; profile = null; skinView = null; summary = null;
            State = CanonicalLobbyProfileState.SignInRequired;
            stop?.Cancel(); old?.Dispose(); Changed?.Invoke();
            if (notify && userId != null) IdentityRevoked?.Invoke(userId);
        }
        public void Dispose()
        {
            if (disposed) return;
            InvalidateIdentity(false); disposed = true; Changed = null; IdentityRevoked = null;
        }
    }
}
