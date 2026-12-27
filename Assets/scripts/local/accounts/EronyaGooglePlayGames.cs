using System;
using System.Linq;
using System.Threading.Tasks;
#if ERONYA_GOOGLE_PLAY_GAMES && UNITY_ANDROID && !UNITY_EDITOR
using GooglePlayGames;
using GooglePlayGames.BasicApi;
using GooglePlayGames.BasicApi.SavedGame;
#endif

namespace MonsterPouch.Local.Accounts
{
    // Enable ERONYA_GOOGLE_PLAY_GAMES only AFTER importing the official v2.3.0 plugin,
    // adding its assembly reference and configuring Android/OAuth/PGS Saved Games.
    // No SDK/configuration means an explicit unavailable result, never fake success.
    public sealed class EronyaGooglePlayGames : IEronyaPlayGames
    {
        const string Prefix = "eronya-v1-";
        readonly bool configured;
        public EronyaGooglePlayGames(bool configured) { this.configured = configured; }
#if ERONYA_GOOGLE_PLAY_GAMES && UNITY_ANDROID && !UNITY_EDITOR
        public bool Available
        {
            get
            {
                if (!configured) return false;
                // v2.3.0 Setup creates this Resources asset. A define or inspector flag alone
                // must not expose account actions when the public identifiers are missing.
                var settings = PlayGamesSettings.LoadInstance();
                return settings != null && !string.IsNullOrEmpty(settings.AppId) &&
                    settings.AppId.All(c => c >= '0' && c <= '9') &&
                    !string.IsNullOrEmpty(settings.WebClientId) &&
                    settings.WebClientId.StartsWith(settings.AppId + "-", StringComparison.Ordinal) &&
                    settings.WebClientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) &&
                    !settings.WebClientId.Any(char.IsWhiteSpace);
            }
        }
        public string PlayerId => Available && PlayGamesPlatform.Instance.IsAuthenticated()
            ? PlayGamesPlatform.Instance.GetUserId() : null;
        void RequireAuthenticated()
        {
            if (!Available) throw new EronyaAccountException("sdk-or-configuration-missing");
            Network();
            if (!PlayGamesPlatform.Instance.IsAuthenticated() || string.IsNullOrEmpty(PlayerId))
                throw new EronyaAccountException("google-cancelled-or-unavailable");
        }
        static void Network()
        {
            if (UnityEngine.Application.internetReachability == UnityEngine.NetworkReachability.NotReachable)
                throw new EronyaAccountException("offline-local-progress-preserved");
        }
        public async Task AuthenticateAsync(bool interactive)
        {
            if (!Available) throw new EronyaAccountException("sdk-or-configuration-missing");
            Network();
            PlayGamesPlatform.Activate();
            var completion = new TaskCompletionSource<SignInStatus>();
            if (interactive) PlayGamesPlatform.Instance.ManuallyAuthenticate(status => completion.TrySetResult(status));
            else PlayGamesPlatform.Instance.Authenticate(status => completion.TrySetResult(status));
            if (await Timed(completion.Task) != SignInStatus.Success || string.IsNullOrEmpty(PlayerId))
                throw new EronyaAccountException("google-cancelled-or-unavailable");
        }
        public async Task<string> GetServerAuthCodeAsync()
        {
            RequireAuthenticated();
            var completion = new TaskCompletionSource<string>();
            // One-time code only. No token logging, PlayerPrefs, email/profile scopes or refresh-token request.
            PlayGamesPlatform.Instance.RequestServerSideAccess(false, code => completion.TrySetResult(code));
            string codeValue = await Timed(completion.Task);
            if (string.IsNullOrEmpty(codeValue)) throw new EronyaAccountException("auth-code-missing");
            return codeValue;
        }
        public async Task<string[]> ListBackupsAsync()
        {
            RequireAuthenticated();
            var completion = new TaskCompletionSource<string[]>();
            PlayGamesPlatform.Instance.SavedGame.FetchAllSavedGames(DataSource.ReadNetworkOnly, (status, entries) =>
            {
                if (status != SavedGameRequestStatus.Success) completion.TrySetException(new EronyaAccountException("cloud-read-failed"));
                else completion.TrySetResult(entries.Where(e => ValidName(e.Filename)).Select(e => e.Filename).OrderByDescending(n => n, StringComparer.Ordinal).ToArray());
            });
            return await Timed(completion.Task);
        }
        public async Task<byte[]> ReadBackupAsync(string name)
        {
            RequireAuthenticated();
            string google = PlayerId;
            // Listing avoids opening/creating a missing slot during recovery.
            if (!ValidName(name) || !(await ListBackupsAsync()).Contains(name))
                throw new EronyaAccountException("backup-not-found");
            byte[] bytes = await Read(await Open(name));
            if (PlayerId != google) throw new EronyaAccountException("google-account-changed");
            return bytes;
        }
        public async Task<string> SaveNewBackupAsync(byte[] bytes)
        {
            RequireAuthenticated();
            string google = PlayerId;
            if (bytes == null || bytes.Length == 0 || bytes.Length > EronyaGoogleBackup.MaxBytes)
                throw new EronyaAccountException("backup-size-invalid");
            if ((await ListBackupsAsync()).Length >= 16)
                throw new EronyaAccountException("backup-limit-keep-existing-copies");
            // The list request can show a profile picker. Never open an empty slot on a different profile.
            if (PlayerId != google) throw new EronyaAccountException("google-account-changed");
            // Immutable per-operation slot; devices never blindly overwrite a shared latest.json.
            string name = Prefix + DateTime.UtcNow.Ticks.ToString("D19") + "-" + Guid.NewGuid().ToString("N");
            var metadata = await Open(name);
            if (PlayerId != google) throw new EronyaAccountException("google-account-changed");
            var completion = new TaskCompletionSource<bool>();
            var update = new SavedGameMetadataUpdate.Builder().WithUpdatedDescription("Monsters of Eronya offline progress backup").Build();
            PlayGamesPlatform.Instance.SavedGame.CommitUpdate(metadata, update, bytes, (status, saved) =>
            {
                if (status == SavedGameRequestStatus.Success) completion.TrySetResult(true);
                else completion.TrySetException(new EronyaAccountException("cloud-commit-failed"));
            });
            await Timed(completion.Task);
            // Success means durable SDK storage and eventual upload, NOT cross-device sync confirmed.
            return name;
        }
        static async Task<ISavedGameMetadata> Open(string name)
        {
            var completion = new TaskCompletionSource<ISavedGameMetadata>();
            PlayGamesPlatform.Instance.SavedGame.OpenWithManualConflictResolution(name, DataSource.ReadNetworkOnly, true,
                (resolver, original, originalBytes, other, otherBytes) =>
                {
                    // Never choose by client wall-clock/playtime or silently discard a branch.
                    // Immutable random slots should not conflict. Escalate without resolving/deleting either.
                    completion.TrySetException(new EronyaAccountException("cloud-conflict-both-copies-preserved"));
                }, (status, metadata) =>
                {
                    if (status == SavedGameRequestStatus.Success) completion.TrySetResult(metadata);
                    else completion.TrySetException(new EronyaAccountException("cloud-open-failed"));
                });
            return await Timed(completion.Task);
        }
        static async Task<byte[]> Read(ISavedGameMetadata metadata)
        {
            var completion = new TaskCompletionSource<byte[]>();
            PlayGamesPlatform.Instance.SavedGame.ReadBinaryData(metadata, (status, bytes) =>
            {
                if (status == SavedGameRequestStatus.Success) completion.TrySetResult(bytes);
                else completion.TrySetException(new EronyaAccountException("cloud-read-failed"));
            });
            return await Timed(completion.Task);
        }
        static async Task<T> Timed<T>(Task<T> task)
        {
            if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(45))) != task)
                throw new EronyaAccountException("google-timeout-local-progress-preserved");
            return await task;
        }
#else
        public bool Available => false;
        public string PlayerId => null;
        static EronyaAccountException Missing() => new EronyaAccountException("sdk-or-configuration-missing");
        public Task AuthenticateAsync(bool interactive) => Task.FromException(Missing());
        public Task<string> GetServerAuthCodeAsync() => Task.FromException<string>(Missing());
        public Task<string[]> ListBackupsAsync() => Task.FromException<string[]>(Missing());
        public Task<byte[]> ReadBackupAsync(string name) => Task.FromException<byte[]>(Missing());
        public Task<string> SaveNewBackupAsync(byte[] bytes) => Task.FromException<string>(Missing());
#endif
        static bool ValidName(string name) => name != null && name.StartsWith(Prefix, StringComparison.Ordinal) &&
            name.Length <= 100 && name.All(c => char.IsDigit(c) || c >= 'a' && c <= 'z' || c == '-');
    }
}
