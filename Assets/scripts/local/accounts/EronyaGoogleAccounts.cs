using System;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local.Accounts
{
    public sealed class EronyaAccountException : Exception
    {
        // Display a translated message for Code. Do not display/log inner OAuth responses.
        public string Code { get; }
        public EronyaAccountException(string code) : base(code) { Code = code; }
    }
    public interface IEronyaPlayGames
    {
        bool Available { get; }
        string PlayerId { get; }
        Task AuthenticateAsync(bool interactive);
        Task<string> GetServerAuthCodeAsync();
        Task<string[]> ListBackupsAsync();
        Task<byte[]> ReadBackupAsync(string name);
        Task<string> SaveNewBackupAsync(byte[] bytes);
    }
    public interface IEronyaGoogleIdentity
    {
        string PlayerId { get; }
        string RecoveryProfile { get; }
        Task EnsureGuestAsync();
        Task LinkAsync(string oneTimeCode, string expectedPlayGamesId);
        // This must NOT switch identity while an online room or pending save exists.
        // A production UI must explicitly confirm recovery first.
        Task RecoverAsync(string oneTimeCode);
        Task RollBackRecoveryAsync();
    }
    public sealed class EronyaGoogleAccounts
    {
        readonly IEronyaPlayGames games;
        readonly IEronyaGoogleIdentity identity;
        readonly EronyaGoogleRecoveryStore recovery;
        readonly SemaphoreSlim operation = new SemaphoreSlim(1, 1);
        readonly Func<bool> safeMenu;
        public EronyaGoogleAccounts(IEronyaPlayGames games, IEronyaGoogleIdentity identity,
            EronyaGoogleRecoveryStore recovery, Func<bool> safeMenu)
        {
            this.games = games ?? throw new ArgumentNullException(nameof(games));
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            this.recovery = recovery ?? throw new ArgumentNullException(nameof(recovery));
            this.safeMenu = safeMenu ?? throw new ArgumentNullException(nameof(safeMenu));
        }
        void Ready()
        {
            if (!games.Available) throw new EronyaAccountException("sdk-or-configuration-missing");
            if (!safeMenu()) throw new EronyaAccountException("return-to-menu-and-finish-saves");
        }
        async Task Enter()
        {
            if (!await operation.WaitAsync(0)) throw new EronyaAccountException("busy");
            try { Ready(); } catch { operation.Release(); throw; }
        }
        void RequireSamePlayers(string google, string ugs)
        {
            Ready();
            if (string.IsNullOrEmpty(google) || google != games.PlayerId)
                throw new EronyaAccountException("google-account-changed");
            if (string.IsNullOrEmpty(ugs) || ugs != identity.PlayerId)
                throw new EronyaAccountException("unexpected-identity-change");
        }

        // Snapshot both subjects before requesting the single-use code. Never
        // follow a profile switch across an await or retry a conflicting link.
        async Task<(string google, string ugs)> VerifyLinkAsync()
        {
            string stage = "play-sign-in";
            try
            {
                await games.AuthenticateAsync(true);
                string google = games.PlayerId;
                if (string.IsNullOrEmpty(google)) throw new EronyaAccountException("google-account-changed");
                Ready();
                stage = "player-sign-in";
                await identity.EnsureGuestAsync();
                string ugs = identity.PlayerId;
                RequireSamePlayers(google, ugs);
                stage = "auth-code-missing";
                string code = await games.GetServerAuthCodeAsync();
                RequireSamePlayers(google, ugs);
                if (string.IsNullOrEmpty(code)) throw new EronyaAccountException(stage);
                stage = "profile-link-failed";
                await identity.LinkAsync(code, google);
                RequireSamePlayers(google, ugs);
                return (google, ugs);
            }
            catch (EronyaAccountException) { throw; }
            catch (Exception) { throw new EronyaAccountException(stage); }
        }

        public async Task LinkGuestAsync()
        {
            await Enter();
            try { await VerifyLinkAsync(); }
            finally { operation.Release(); }
        }
        public async Task<string[]> ListBackupsAsync()
        {
            await Enter();
            try { await games.AuthenticateAsync(true); return await games.ListBackupsAsync(); }
            finally { operation.Release(); }
        }
        public async Task<string> BackupAsync(Func<string, string, EronyaGoogleBackup> captureValidatedLocalSave)
        {
            if (captureValidatedLocalSave == null) throw new ArgumentNullException(nameof(captureValidatedLocalSave));
            await Enter();
            string stage = "local-backup-invalid";
            try
            {
                var owner = await VerifyLinkAsync();
                var backup = captureValidatedLocalSave(owner.ugs, owner.google);
                backup.Validate(owner.ugs, owner.google);
                var bytes = backup.Encode();
                RequireSamePlayers(owner.google, owner.ugs);
                stage = "cloud-commit-failed";
                return await games.SaveNewBackupAsync(bytes);
            }
            catch (EronyaAccountException) { throw; }
            catch (Exception) { throw new EronyaAccountException(stage); }
            finally { operation.Release(); }
        }
        public async Task<string> PrepareConfirmedRecoveryAsync(string name, bool playerConfirmed,
            Action<string, EronyaGoogleBackup> validateGameStores)
        {
            if (!playerConfirmed) throw new EronyaAccountException("confirmation-required");
            if (validateGameStores == null) throw new ArgumentNullException(nameof(validateGameStores));
            await Enter();
            bool startedRecovery = false;
            try
            {
                await games.AuthenticateAsync(true);
                string google = games.PlayerId;
                byte[] bytes = await games.ReadBackupAsync(name);
                // Download first; an empty/missing snapshot must not even switch UGS identity.
                if (bytes == null || bytes.Length == 0) throw new EronyaAccountException("remote-backup-empty");
                string code = await games.GetServerAuthCodeAsync();
                Ready();
                if (games.PlayerId != google) throw new EronyaAccountException("google-account-changed");
                startedRecovery = true;
                await identity.RecoverAsync(code);
                Ready();
                if (games.PlayerId != google) throw new EronyaAccountException("google-account-changed");
                var backup = EronyaGoogleBackup.Decode(bytes, identity.PlayerId, google);
                string generation = recovery.Stage(backup, validateGameStores, identity.RecoveryProfile);
                recovery.ActivateForNextStart(generation);
                // Caller MUST stop writes and restart. All old files/generations remain untouched.
                return generation;
            }
            catch
            {
                if (startedRecovery) await identity.RollBackRecoveryAsync();
                throw;
            }
            finally { operation.Release(); }
        }
    }
}
