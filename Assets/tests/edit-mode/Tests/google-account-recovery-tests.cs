using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Local.Accounts;
using NUnit.Framework;

namespace MonsterPouch.Gameplay.Tests
{
    public sealed class GoogleAccountRecoveryTests
    {
        string root;
        EronyaGoogleRecoveryStore store;
        FakeGames games;
        FakeIdentity identity;
        EronyaGoogleAccounts accounts;
        [SetUp] public void Setup()
        {
            root = Path.Combine(Path.GetTempPath(), "eronya-google-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            store = new EronyaGoogleRecoveryStore(root);
            games = new FakeGames(); identity = new FakeIdentity();
            accounts = new EronyaGoogleAccounts(games, identity, store, () => true);
        }
        [TearDown] public void Cleanup() { Directory.Delete(root, true); }
        static EronyaGoogleBackup Fixture()
        {
            var result = new EronyaGoogleBackup { UgsPlayerId = "ugs", PlayGamesPlayerId = "pgs",
                LocalProfileId = Guid.NewGuid().ToString("N"), CreatedUtc = DateTime.UtcNow.ToString("O") };
            foreach (var path in EronyaGoogleBackup.AllowedFiles)
                result.Files.Add(new EronyaBackupFile { Path = path, Text = "{\"fixture\":true}", Sha256 = EronyaGoogleBackup.Hash("{\"fixture\":true}") });
            return result;
        }
        [Test] public void EmptyRemoteCannotResetLocalProgress()
        {
            string file = Path.Combine(root, "original-save"); File.WriteAllText(file, "keep-me");
            Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.PrepareConfirmedRecoveryAsync("slot", true, (_, __) => {}));
            Assert.That(identity.RecoverCalls, Is.Zero); Assert.That(store.ReadActiveDirectory(), Is.Null);
            Assert.That(File.ReadAllText(file), Is.EqualTo("keep-me"));
        }
        [Test] public void UnconfirmedRecoveryDoesNotAuthenticate()
        {
            Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.PrepareConfirmedRecoveryAsync("slot", false, (_, __) => {}));
            Assert.That(games.AuthCalls, Is.Zero);
        }
        [Test] public async Task LinkConflictKeepsGuestAndDoesNotSignInAsOtherUser()
        {
            identity.LinkConflict = true;
            Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.LinkGuestAsync());
            Assert.That(identity.PlayerId, Is.EqualTo("ugs")); Assert.That(identity.RecoverCalls, Is.Zero);
            identity.LinkConflict = false; await accounts.LinkGuestAsync();
        }
        [Test] public async Task RecoveryCreatesNewGenerationAndPreservesOriginalFiles()
        {
            var fixture = Fixture(); games.Bytes = fixture.Encode();
            Directory.CreateDirectory(Path.Combine(root, "GuestProfile"));
            string original = Path.Combine(root, "GuestProfile", "guest-profile.json"); File.WriteAllText(original, "old");
            string generation = await accounts.PrepareConfirmedRecoveryAsync("slot", true, (_, backup) => Assert.That(backup.LocalProfileId, Is.EqualTo(fixture.LocalProfileId)));
            Assert.That(store.ReadActiveDirectory(), Is.EqualTo(store.GenerationDirectory(generation)));
            Assert.That(File.ReadAllText(original), Is.EqualTo("old"));
        }
        [Test] public void InvalidGameDataDoesNotActivateAndRollsBackIdentity()
        {
            games.Bytes = Fixture().Encode();
            Assert.ThrowsAsync<InvalidDataException>(async () => await accounts.PrepareConfirmedRecoveryAsync("slot", true, (_, __) => throw new InvalidDataException("invalid-game-fixture")));
            Assert.That(store.ReadActiveDirectory(), Is.Null); Assert.That(identity.RollbackCalls, Is.EqualTo(1));
        }
        [Test] public void WrongGoogleOrUgsCannotRestore()
        {
            var fixture = Fixture();
            Assert.Throws<InvalidDataException>(() => EronyaGoogleBackup.Decode(fixture.Encode(), "another-ugs", "pgs"));
            Assert.Throws<InvalidDataException>(() => EronyaGoogleBackup.Decode(fixture.Encode(), "ugs", "another-pgs"));
        }
        [Test] public void MissingProgressAndPathTraversalAreRejected()
        {
            var fixture = Fixture(); fixture.Files.RemoveAt(1);
            Assert.Throws<InvalidDataException>(() => fixture.Encode());
            fixture = Fixture(); fixture.Files[1].Path = "../original-save";
            Assert.Throws<InvalidDataException>(() => fixture.Encode());
        }
        [Test] public void DuplicateOrCorruptFilesAreRejected()
        {
            var fixture = Fixture(); fixture.Files[1].Text = "tampered";
            Assert.Throws<InvalidDataException>(() => fixture.Encode());
            fixture = Fixture(); fixture.Files[1] = fixture.Files[0];
            Assert.Throws<InvalidDataException>(() => fixture.Encode());
        }
        [Test] public void SecretsAreNotAllowedPreferences()
        {
            var fixture = Fixture(); fixture.Preferences.Add(new EronyaBackupPreference { Key = "ugs-session-token", Value = "must-not-upload" });
            Assert.Throws<InvalidDataException>(() => fixture.Encode());
        }
        [Test] public async Task DoubleTapIsBusyAndOnlyOneProviderRequestRuns()
        {
            games.HoldAuth = new TaskCompletionSource<bool>();
            var first = accounts.LinkGuestAsync();
            Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.LinkGuestAsync());
            games.HoldAuth.SetResult(true); await first;
            Assert.That(games.AuthCalls, Is.EqualTo(1));
        }
        [Test] public void NoSdkOrUnsafeMenuNeverTouchesAuthentication()
        {
            games.Available = false;
            Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.LinkGuestAsync());
            games.Available = true;
            var unsafeAccounts = new EronyaGoogleAccounts(games, identity, store, () => false);
            Assert.ThrowsAsync<EronyaAccountException>(async () => await unsafeAccounts.LinkGuestAsync());
            Assert.That(games.AuthCalls, Is.Zero);
        }
        [Test] public void ActualAdapterCannotPretendSdkIsInstalled()
        {
#if !ERONYA_GOOGLE_PLAY_GAMES || UNITY_EDITOR
            var adapter = new EronyaGooglePlayGames(true);
            Assert.That(adapter.Available, Is.False);
            Assert.ThrowsAsync<EronyaAccountException>(async () => await adapter.AuthenticateAsync(true));
#endif
        }
        [Test] public void CorruptRemoteRestoresPreviousIdentityAndKeepsOriginalPointer()
        {
            games.Bytes = new byte[] { 1, 2, 3 };
            // Real JsonUtility throws ArgumentException; the headless double throws JsonException.
            Assert.CatchAsync(async () => await accounts.PrepareConfirmedRecoveryAsync("slot", true, (_, __) => {}));
            Assert.That(identity.RollbackCalls, Is.EqualTo(1)); Assert.That(store.ReadActiveDirectory(), Is.Null);
        }
        [Test] public void CancelledProviderDoesNotTouchUgsOrAnySave()
        {
            games.Cancel = true;
            Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.LinkGuestAsync());
            Assert.That(identity.RecoverCalls, Is.Zero); Assert.That(games.WriteCalls, Is.Zero);
            Assert.That(store.ReadActiveDirectory(), Is.Null);
        }
        [Test] public void CannotActivateUnvalidatedOrMissingGeneration()
        {
            Assert.Throws<DirectoryNotFoundException>(() => store.ActivateForNextStart(Guid.NewGuid().ToString("N")));
            Assert.Throws<InvalidDataException>(() => store.GenerationDirectory("../GuestProfile"));
        }
        [Test] public async Task BackupsUseProviderAndNeverActivateRecovery()
        {
            string name = await accounts.BackupAsync((_, __) => Fixture());
            Assert.That(name, Is.EqualTo("immutable-new-slot"));
            Assert.That(games.WriteCalls, Is.EqualTo(1)); Assert.That(store.ReadActiveDirectory(), Is.Null);
        }
        [Test] public void ActivePointerDirectoryFailsClosedAndRetryRetainsTheSameGeneration()
        {
            var fixture = Fixture();
            string generation = store.Stage(fixture, (_, __) => {}, "eronya-google-recovery");
            store.ActivateForNextStart(generation);
            string pointer = Path.Combine(root, "GoogleRecovery", "active");
            File.Delete(pointer); Directory.CreateDirectory(pointer);
            var error = Assert.Catch(() => store.ReadActiveDirectory());
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(Directory.Exists(pointer), Is.True);
            Directory.Delete(pointer); File.WriteAllText(pointer, generation);
            Assert.That(store.ReadActiveDirectory(), Is.EqualTo(store.GenerationDirectory(generation)));
            var recovered = EronyaGoogleBackup.InspectOfflineCopy(File.ReadAllBytes(Path.Combine(store.ReadActiveDirectory(), "backup.json")));
            Assert.That(recovered.LocalProfileId, Is.EqualTo(fixture.LocalProfileId));
        }
        [TestCase(false)] [TestCase(true)]
        public void OriginallyRestoredGiftHistoryCannotSilentlyBecomeEmpty(bool hasRecoveryBackup)
        {
            var fixture = Fixture();
            string relative = EronyaGoogleBackup.GiftPath(fixture.LocalProfileId);
            const string gift = "{\"claimedDays\":[\"2026-11-26\"]}";
            fixture.Files.Add(new EronyaBackupFile { Path = relative, Text = gift, Sha256 = EronyaGoogleBackup.Hash(gift) });
            string generation = store.Stage(fixture, (_, __) => {}, "eronya-google-recovery");
            store.ActivateForNextStart(generation);
            string directory = store.GenerationDirectory(generation);
            string primary = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
            if (hasRecoveryBackup) File.Copy(primary, primary + ".backup");
            File.Delete(primary);
            if (hasRecoveryBackup)
            {
                Assert.That(store.ReadActiveDirectory(), Is.EqualTo(directory));
                Assert.That(File.ReadAllText(primary + ".backup"), Is.EqualTo(gift));
            }
            else Assert.Throws<InvalidDataException>(() => store.ReadActiveDirectory());
            Assert.That(File.Exists(primary), Is.False, "Reading selection must not recreate an empty gift history.");
            Assert.That(File.ReadAllText(Path.Combine(root, "GoogleRecovery", "active")), Is.EqualTo(generation));
        }
#if UNITY_EDITOR
        [Test] public void UnityRoundTripUsesRealProfileProgressAndDeckValidators()
        {
            var catalogue = MonsterPouch.Gameplay.Match.MatchConfig.CreateDefault();
            try
            {
                var guest = new MonsterPouch.Gameplay.Profiles.LocalGuestProfileStore(Path.Combine(root, "GuestProfile"));
                var profile = guest.OpenOrCreate(true);
                new MonsterPouch.Gameplay.Progression.LocalProgressStore(Path.Combine(root, "PlayerProgress")).LoadOrImport(null);
                new MonsterPouch.Gameplay.Match.LocalDeckStore(Path.Combine(root, "PlayerDecks")).LoadOrImport(null, catalogue, null, Array.Empty<string>());
                var captured = EronyaGoogleLocalSaves.Capture(root, "ugs", "pgs", catalogue, _ => null);
                string generation = store.Stage(captured, (directory, backup) => EronyaGoogleLocalSaves.ValidateGameStores(directory, backup, catalogue), "eronya-google-recovery");
                var restored = new MonsterPouch.Gameplay.Profiles.LocalGuestProfileStore(Path.Combine(store.GenerationDirectory(generation), "GuestProfile")).Reload();
                Assert.That(restored.ProfileId, Is.EqualTo(profile.ProfileId));
                Assert.That(store.ReadActiveDirectory(), Is.Null);
                Assert.That(guest.Reload().ProfileId, Is.EqualTo(profile.ProfileId));
            }
            finally { UnityEngine.Object.DestroyImmediate(catalogue); }
        }
#endif
        [TestCase("guest", 0)]
        [TestCase("code", 0)]
        [TestCase("link", 1)]
        [TestCase("capture", 1)]
        public void ChangingPlayGamesProfileStopsBackupBeforeWriting(string step, int expectedLinks)
        {
            Action change = () => games.PlayerId = "other-profile";
            if (step == "guest") identity.OnGuest = change;
            if (step == "code") games.OnCode = change;
            if (step == "link") identity.OnLink = change;
            var error = Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.BackupAsync((_, __) =>
            {
                if (step == "capture") change();
                return Fixture();
            }));
            Assert.That(error.Code, Is.EqualTo("google-account-changed"));
            Assert.That(identity.LinkCalls, Is.EqualTo(expectedLinks));
            Assert.That(games.WriteCalls, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ChangedUnitySubjectIsRejectedByBothLinkAndBackup(bool backup)
        {
            games.OnCode = () => identity.PlayerId = "unrelated";
            var error = Assert.ThrowsAsync<EronyaAccountException>(async () =>
            {
                if (backup) await accounts.BackupAsync((_, __) => Fixture());
                else await accounts.LinkGuestAsync();
            });
            Assert.That(error.Code, Is.EqualTo("unexpected-identity-change"));
            Assert.That(identity.LinkCalls, Is.Zero);
            Assert.That(games.WriteCalls, Is.Zero);
        }

        [TestCase("guest", "player-sign-in")]
        [TestCase("code", "auth-code-missing")]
        [TestCase("link", "profile-link-failed")]
        [TestCase("capture", "local-backup-invalid")]
        [TestCase("commit", "cloud-commit-failed")]
        public async Task FailureIdentifiesStageWithoutExposingProviderMessages(string step, string expected)
        {
            Action fail = () => throw new InvalidOperationException("private-provider-detail");
            if (step == "guest") identity.OnGuest = fail;
            if (step == "code") games.OnCode = fail;
            if (step == "link") identity.OnLink = fail;
            if (step == "commit") games.OnSave = fail;
            var error = Assert.ThrowsAsync<EronyaAccountException>(async () => await accounts.BackupAsync((_, __) =>
            {
                if (step == "capture") fail();
                return Fixture();
            }));
            Assert.That(error.Code, Is.EqualTo(expected));
            Assert.That(error.ToString(), Does.Not.Contain("private-provider-detail"));
            Assert.That(games.WriteCalls, Is.Zero);
            identity.OnGuest = identity.OnLink = games.OnCode = games.OnSave = null;
            await accounts.BackupAsync((_, __) => Fixture());
            Assert.That(games.WriteCalls, Is.EqualTo(1));
        }

        sealed class FakeIdentity : IEronyaGoogleIdentity
        {
            public string PlayerId { get; set; } = "ugs";
            public Action OnGuest, OnLink;
            public int LinkCalls;
            public string RecoveryProfile => "eronya-google-recovery";
            public bool LinkConflict;
            public int RecoverCalls, RollbackCalls;
            public Task EnsureGuestAsync() { OnGuest?.Invoke(); return Task.CompletedTask; }
            public Task LinkAsync(string code, string expectedId)
            {
                LinkCalls++;
                OnLink?.Invoke();
                return LinkConflict ? Task.FromException(new EronyaAccountException("google-already-linked-use-recovery")) : Task.CompletedTask;
            }
            public Task RecoverAsync(string code) { RecoverCalls++; return Task.CompletedTask; }
            public Task RollBackRecoveryAsync() { RollbackCalls++; return Task.CompletedTask; }
        }
        sealed class FakeGames : IEronyaPlayGames
        {
            public bool Available { get; set; } = true;
            public string PlayerId { get; set; } = "pgs";
            public Action OnCode, OnSave;
            public int AuthCalls, WriteCalls;
            public byte[] Bytes = Array.Empty<byte>();
            public TaskCompletionSource<bool> HoldAuth;
            public bool Cancel;
            public async Task AuthenticateAsync(bool interactive) { AuthCalls++; if (Cancel) throw new EronyaAccountException("google-cancelled-or-unavailable"); if (HoldAuth != null) await HoldAuth.Task; }
            public Task<string> GetServerAuthCodeAsync() { OnCode?.Invoke(); return Task.FromResult("fixture-one-time-code"); }
            public Task<string[]> ListBackupsAsync() => Task.FromResult(new[] { "slot" });
            public Task<byte[]> ReadBackupAsync(string name) => Task.FromResult(Bytes);
            public Task<string> SaveNewBackupAsync(byte[] bytes) { OnSave?.Invoke(); WriteCalls++; return Task.FromResult("immutable-new-slot"); }
        }
    }
}
