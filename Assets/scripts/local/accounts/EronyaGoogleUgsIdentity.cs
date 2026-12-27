using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;

namespace MonsterPouch.Local.Accounts
{
    public sealed class EronyaGoogleUgsIdentity : IEronyaGoogleIdentity
    {
        // Keep the old profile's token. A failed/cancelled recovery must not destroy the guest login.
        public const string RecoveryAuthProfile = "eronya-google-recovery";
        public const string SecondRecoveryAuthProfile = "eronya-google-recovery-2";
        public string RecoveryProfile { get; private set; }
        string previousProfile;
        bool previouslySignedIn;
        public string PlayerId => AuthenticationService.Instance.PlayerId;
        public async Task EnsureGuestAsync()
        {
            if (EronyaGoogleSelection.AccountDirectory != null)
            {
                await EnsureRecoveredIdentityAsync(new EronyaGooglePlayGames(true),
                    EronyaGoogleSelection.ExpectedUgsPlayerId, EronyaGoogleSelection.AuthenticationProfile);
                return;
            }
            await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
        public async Task LinkAsync(string oneTimeCode, string expectedPlayGamesId)
        {
            if (string.IsNullOrEmpty(oneTimeCode)) throw new EronyaAccountException("auth-code-missing");
            var info = await AuthenticationService.Instance.GetPlayerInfoAsync();
            string linked = info.GetGooglePlayGamesId();
            if (linked == expectedPlayGamesId) return;
            if (!string.IsNullOrEmpty(linked)) throw new EronyaAccountException("ugs-already-linked-to-different-google");
            try { await AuthenticationService.Instance.LinkWithGooglePlayGamesAsync(oneTimeCode); }
            catch (AuthenticationException e) when (e.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked)
            { throw new EronyaAccountException("google-already-linked-use-recovery"); }
            info = await AuthenticationService.Instance.GetPlayerInfoAsync();
            if (info.GetGooglePlayGamesId() != expectedPlayGamesId)
                throw new EronyaAccountException("google-account-changed");
        }
        public async Task RecoverAsync(string oneTimeCode)
        {
            await UnityServices.InitializeAsync();
            var auth = AuthenticationService.Instance;
            previousProfile = auth.Profile;
            previouslySignedIn = auth.IsSignedIn;
            if (auth.IsSignedIn) auth.SignOut();
            // Protect the active generation even when no online login selected its profile yet.
            string protectedProfile = EronyaGoogleSelection.AccountDirectory != null
                ? EronyaGoogleSelection.AuthenticationProfile : previousProfile;
            RecoveryProfile = protectedProfile == RecoveryAuthProfile ? SecondRecoveryAuthProfile : RecoveryAuthProfile;
            auth.SwitchProfile(RecoveryProfile);
            // Recovery must not manufacture a new UGS account when no old link exists.
            await auth.SignInWithGooglePlayGamesAsync(oneTimeCode, new SignInOptions { CreateAccount = false });
        }
        public async Task RollBackRecoveryAsync()
        {
            if (previousProfile == null) return;
            var auth = AuthenticationService.Instance;
            if (auth.IsSignedIn) auth.SignOut();
            auth.SwitchProfile(previousProfile);
            previousProfile = null;
            if (previouslySignedIn) await auth.SignInAnonymouslyAsync();
        }
        // Root/server integration calls this before ANY OnlineRoom anonymous sign-in,
        // when a validated recovery generation is active. Offline local play never waits here.
        public static async Task EnsureRecoveredIdentityAsync(IEronyaPlayGames games, string expectedUgsPlayerId, string authenticationProfile)
        {
            EronyaGoogleRecoveryStore.ValidateAuthenticationProfile(authenticationProfile);
            await UnityServices.InitializeAsync();
            var auth = AuthenticationService.Instance;
            if (auth.Profile != authenticationProfile)
            {
                if (auth.IsSignedIn) throw new EronyaAccountException("restart-before-online");
                auth.SwitchProfile(authenticationProfile);
            }
            if (auth.IsSignedIn)
            {
                if (auth.PlayerId != expectedUgsPlayerId) throw new EronyaAccountException("recovered-identity-mismatch");
                return;
            }
            // Cached token first; after reinstall recovery needs Play Games again.
            if (auth.SessionTokenExists)
            {
                await auth.SignInAnonymouslyAsync();
                if (auth.PlayerId != expectedUgsPlayerId) throw new EronyaAccountException("recovered-identity-mismatch");
                return;
            }
            await games.AuthenticateAsync(false);
            await auth.SignInWithGooglePlayGamesAsync(await games.GetServerAuthCodeAsync(), new SignInOptions { CreateAccount = false });
            if (auth.PlayerId != expectedUgsPlayerId) throw new EronyaAccountException("recovered-identity-mismatch");
        }
    }
}
