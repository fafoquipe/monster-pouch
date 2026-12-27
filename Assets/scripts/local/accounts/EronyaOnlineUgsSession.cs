using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;

namespace MonsterPouch.Local.Accounts
{
    // A binding to the authenticated UGS account, not a token cache or a new identity.
    // Use on Unity's main thread, like the existing Google/UGS identity adapter.
    public sealed class EronyaOnlineUgsSession : IOnlineMatchResolverIdentity
    {
        public string PlayerId { get; }
        public string AuthenticationProfile { get; }

        EronyaOnlineUgsSession(string playerId, string profile)
        {
            PlayerId = playerId;
            AuthenticationProfile = profile;
        }

        public static async Task<EronyaOnlineUgsSession> OpenAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            await new EronyaGoogleUgsIdentity().EnsureGuestAsync();
            cancel.ThrowIfCancellationRequested();
            var auth = AuthenticationService.Instance;
            var session = new EronyaOnlineUgsSession(auth.PlayerId, auth.Profile);
            // Validate the initial binding with the same rule used on subsequent calls.
            await session.AccessTokenAsync(cancel);
            return session;
        }

        // In UGS an expired access token still counts as signed in. Only the
        // SDK's cached credential may resume that subject.
        internal static bool CanResumeCachedSession(bool signedIn, bool expired, bool cached)
            => cached && (!signedIn || expired);

        // A deliberate duel request can restore a cached session. A missing or expired
        // credential must never create a replacement identity, even after switching profiles.
        public static async Task<EronyaOnlineUgsSession> ResumeExistingAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string selected=EronyaGoogleSelection.AuthenticationProfile;
            string expected=EronyaGoogleSelection.ExpectedUgsPlayerId;
            if ((selected==null)!=(expected==null)) return null;
            if (selected!=null) EronyaGoogleRecoveryStore.ValidateAuthenticationProfile(selected);
            if (UnityServices.State!=ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();
            cancel.ThrowIfCancellationRequested();
            if (selected!=EronyaGoogleSelection.AuthenticationProfile || expected!=EronyaGoogleSelection.ExpectedUgsPlayerId)
                return null;
            var auth=AuthenticationService.Instance;
            string profile=selected ?? "default";
            if (auth.Profile!=profile)
            {
                if (auth.IsSignedIn || selected==null) return null;
                auth.SwitchProfile(profile);
            }
            var previous=auth.PlayerId;
            if (!string.IsNullOrEmpty(previous) && expected!=null && previous!=expected) return null;
            if (CanResumeCachedSession(auth.IsSignedIn,auth.IsExpired,auth.SessionTokenExists))
            {
                await auth.SignInAnonymouslyAsync(new SignInOptions { CreateAccount=false });
            }
            cancel.ThrowIfCancellationRequested();
            if (!string.IsNullOrEmpty(previous) && previous!=auth.PlayerId) return null;
            if (profile!=auth.Profile || selected!=EronyaGoogleSelection.AuthenticationProfile ||
                expected!=EronyaGoogleSelection.ExpectedUgsPlayerId || expected!=null && expected!=auth.PlayerId) return null;
            return await OpenExistingAsync(cancel);
        }

        // Browsing cosmetics must never initialize services or create/sign in an anonymous account.
        // No HTTP, token refresh or EnsureGuestAsync here: reuse only the current authorized session.
        public static async Task<EronyaOnlineUgsSession> OpenExistingAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (UnityServices.State != ServicesInitializationState.Initialized) return null;
            var auth = AuthenticationService.Instance;
            var session = new EronyaOnlineUgsSession(auth.PlayerId, auth.Profile);
            if (!session.IsCurrent) return null;
            await session.AccessTokenAsync(cancel);
            cancel.ThrowIfCancellationRequested();
            return session.IsCurrent ? session : null;
        }

        public bool IsCurrent
        {
            get
            {
                try { CurrentAccessToken(); return true; }
                catch (Exception) { return false; }
            }
        }

        public Task<string> AccessTokenAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult(CurrentAccessToken());
        }

        string CurrentAccessToken()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                throw new EronyaAccountException("online-authentication-required");
            var auth = AuthenticationService.Instance;
            if (!auth.IsSignedIn || !auth.IsAuthorized || auth.IsExpired ||
                string.IsNullOrEmpty(PlayerId) || string.IsNullOrEmpty(AuthenticationProfile) ||
                auth.PlayerId != PlayerId || auth.Profile != AuthenticationProfile ||
                EronyaGoogleSelection.ExpectedUgsPlayerId != null && EronyaGoogleSelection.ExpectedUgsPlayerId != PlayerId ||
                EronyaGoogleSelection.AuthenticationProfile != null && EronyaGoogleSelection.AuthenticationProfile != AuthenticationProfile)
                throw new EronyaAccountException("online-identity-changed-or-expired");
            // UGS owns refresh; reading again allows a new access token for this SAME subject.
            string token = auth.AccessToken;
            if (string.IsNullOrWhiteSpace(token) || token.Length > 8192)
                throw new EronyaAccountException("online-authentication-required");
            foreach (char c in token)
                if (c <= 32 || c >= 127)
                    throw new EronyaAccountException("online-authentication-required");
            return token;
        }
    }
}
