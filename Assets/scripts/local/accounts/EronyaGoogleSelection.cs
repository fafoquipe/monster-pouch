using System.IO;
using UnityEngine;

namespace MonsterPouch.Local.Accounts
{
    public static class EronyaGoogleSelection
    {
        public static string AccountDirectory { get; private set; }
        public static string ExpectedUgsPlayerId { get; private set; }
        public static string ExpectedLocalProfileId { get; private set; }
        public static string AuthenticationProfile { get; private set; }
        static string preferencePrefix;
        // Root calls before SetupGuestProfile, only for the normal release account.
        // A read error MUST stop account initialization; do not catch it and create a blank profile.
        public static void InitializeAtStartup(string persistentDirectory)
        {
            AccountDirectory = null; ExpectedUgsPlayerId = null; ExpectedLocalProfileId = null; AuthenticationProfile = null; preferencePrefix = null;
            var store = new EronyaGoogleRecoveryStore(persistentDirectory);
            string directory = store.ReadActiveDirectory();
            if (directory == null) return;
            string authenticationProfile = File.ReadAllText(Path.Combine(directory, "auth-profile"));
            EronyaGoogleRecoveryStore.ValidateAuthenticationProfile(authenticationProfile);
            var backup = EronyaGoogleBackup.InspectOfflineCopy(File.ReadAllBytes(Path.Combine(directory, "backup.json")));
            preferencePrefix = "monster-pouch.google." + Path.GetFileName(directory) + ".";
            // Seed once. Subsequent offline team/map changes survive every restart.
            string seeded = preferencePrefix + "preferences-seeded";
            if (!PlayerPrefs.HasKey(seeded))
            {
                foreach (var preference in backup.Preferences)
                    PlayerPrefs.SetString(preferencePrefix + preference.Key, preference.Value);
                PlayerPrefs.SetInt(seeded, 1); PlayerPrefs.Save();
            }
            AccountDirectory = directory;
            ExpectedUgsPlayerId = backup.UgsPlayerId;
            ExpectedLocalProfileId = backup.LocalProfileId;
            AuthenticationProfile = authenticationProfile;
        }
        public static string ChildDirectory(string child) => AccountDirectory == null ? null : Path.Combine(AccountDirectory, child);
        public static string PreferenceKey(string key) => preferencePrefix == null ? key : preferencePrefix + key;
    }
}
