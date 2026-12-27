using System;
using System.IO;
using System.Linq;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;

namespace MonsterPouch.Local.Accounts
{
    public static class EronyaGoogleLocalSaves
    {
        [Serializable] sealed class GuestEnvelope { public string Payload; }
        [Serializable] sealed class DevelopmentMarker { public int DevelopmentMode; }
        // Call on Unity's main thread, with the menu/transactions held by the integration gate.
        // accountRoot is a normal player root or validated GoogleRecovery generation, never DevelopmentAccounts.
        public static EronyaGoogleBackup Capture(string accountRoot, string ugsId, string googleId,
            MatchConfig catalogue, Func<string, string> readPreference)
        {
            if (readPreference == null) throw new ArgumentNullException(nameof(readPreference));
            var profile = new LocalGuestProfileStore(Path.Combine(accountRoot, "GuestProfile")).Reload();
            var backup = new EronyaGoogleBackup {
                UgsPlayerId = ugsId, PlayGamesPlayerId = googleId, LocalProfileId = profile.ProfileId,
                CreatedUtc = DateTime.UtcNow.ToString("O")
            };
            foreach (string path in EronyaGoogleBackup.AllowedFiles)
                AddFile(backup, accountRoot, path);
            string gift = EronyaGoogleBackup.GiftPath(profile.ProfileId);
            if (File.Exists(Path.Combine(accountRoot, gift))) AddFile(backup, accountRoot, gift);
            foreach (string key in EronyaGoogleBackup.AllowedPreferences)
            {
                string value = readPreference(key);
                if (value != null) backup.Preferences.Add(new EronyaBackupPreference { Key = key, Value = value });
            }
            backup.Validate(ugsId, googleId);
            ValidateGameStores(accountRoot, backup, catalogue);
            // All file contents must still match the captured revision. No partial or mixed snapshot.
            foreach (var file in backup.Files)
                if (File.ReadAllText(Path.Combine(accountRoot, file.Path), Encoding.UTF8) != file.Text)
                    throw new EronyaAccountException("local-save-changed-retry");
            return backup;
        }
        static void AddFile(EronyaGoogleBackup backup, string root, string path)
        {
            string full = Path.Combine(root, path);
            if (!File.Exists(full) || new FileInfo(full).Length > EronyaGoogleBackup.MaxBytes)
                throw new InvalidDataException("A complete readable local save is required.");
            string text = File.ReadAllText(full, Encoding.UTF8);
            backup.Files.Add(new EronyaBackupFile { Path = path, Text = text, Sha256 = EronyaGoogleBackup.Hash(text) });
        }
        public static void ValidateGameStores(string root, EronyaGoogleBackup backup, MatchConfig catalogue)
        {
            if (catalogue == null) throw new ArgumentNullException(nameof(catalogue));
            var guests = new LocalGuestProfileStore(Path.Combine(root, "GuestProfile"));
            var profile = guests.Reload();
            string guestText = backup.Files.Single(f => f.Path == EronyaGoogleBackup.AllowedFiles[0]).Text;
            var envelope = UnityEngine.JsonUtility.FromJson<GuestEnvelope>(guestText);
            var marker = UnityEngine.JsonUtility.FromJson<DevelopmentMarker>(envelope.Payload);
            if (guests.NeedsRecovery || profile.ProfileId != backup.LocalProfileId || marker.DevelopmentMode != 0)
                throw new InvalidDataException("Backup guest is unavailable, mismatched or a development account.");
            var progress = new LocalProgressStore(Path.Combine(root, "PlayerProgress"));
            if (progress.ReadExisting() == null || progress.NeedsRecovery)
                throw new InvalidDataException("Backup progress is unavailable.");
            var decks = new LocalDeckStore(Path.Combine(root, "PlayerDecks"));
            decks.LoadOrImport(null, catalogue, null, Array.Empty<string>());
            if (decks.NeedsRecovery || decks.NeedsCatalogue ||
                !string.IsNullOrEmpty(decks.InventoryProfileId) && decks.InventoryProfileId != profile.ProfileId)
                throw new InvalidDataException("Backup decks require recovery or a compatible catalogue.");
            if (backup.Files.Any(file => file.Path == EronyaGoogleBackup.GiftPath(profile.ProfileId)))
            {
                var gifts = new LocalDailyGiftStore(Path.Combine(root, "PlayerDailyGifts"));
                gifts.Read(profile.ProfileId);
                if (gifts.NeedsRecovery) throw new InvalidDataException("Backup daily gifts require recovery.");
            }
        }
    }
}
