using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace MonsterPouch.Local.Accounts
{
    // Restores into NEW directories. Never overwrites GuestProfile/PlayerProgress/PlayerDecks.
    // The integrator must select the generation at startup, before opening any game store.
    public sealed class EronyaGoogleRecoveryStore
    {
        readonly string root;
        public EronyaGoogleRecoveryStore(string persistentDirectory)
        {
            root = Path.Combine(Path.GetFullPath(persistentDirectory), "GoogleRecovery");
        }
        public string Stage(EronyaGoogleBackup backup, Action<string, EronyaGoogleBackup> validateGameStores, string authenticationProfile)
        {
            if (validateGameStores == null) throw new ArgumentNullException(nameof(validateGameStores));
            backup.Validate(backup.UgsPlayerId, backup.PlayGamesPlayerId);
            ValidateAuthenticationProfile(authenticationProfile);
            string generation = Guid.NewGuid().ToString("N");
            string directory = GenerationDirectory(generation);
            Directory.CreateDirectory(directory);
            foreach (var file in backup.Files)
            {
                // Path was checked against a fixed allowlist, never a server-supplied relative path.
                string target = Path.Combine(directory, file.Path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                DurableNewFile(target, Encoding.UTF8.GetBytes(file.Text));
            }
            DurableNewFile(Path.Combine(directory, "backup.json"), backup.Encode());
            DurableNewFile(Path.Combine(directory, "auth-profile"), Encoding.UTF8.GetBytes(authenticationProfile));
            // Includes real LocalGuestProfileStore.Reload/Validate, decks and progress readers.
            // Failed validation leaves an inactive diagnostic candidate, not an active empty save.
            validateGameStores(directory, backup);
            DurableNewFile(Path.Combine(directory, "validated"), Encoding.UTF8.GetBytes(EronyaGoogleBackup.Hash(File.ReadAllText(Path.Combine(directory, "backup.json")))));
            return generation;
        }
        public string GenerationDirectory(string generation)
        {
            if (!Guid.TryParseExact(generation, "N", out _)) throw new InvalidDataException("Invalid recovery generation.");
            return Path.Combine(root, generation);
        }
        public static void ValidateAuthenticationProfile(string profile)
        {
            if (profile != "eronya-google-recovery" && profile != "eronya-google-recovery-2")
                throw new InvalidDataException("Invalid recovery authentication profile.");
        }
        public void ActivateForNextStart(string generation)
        {
            string directory = GenerationDirectory(generation);
            string saved = File.ReadAllText(Path.Combine(directory, "backup.json"));
            if (File.ReadAllText(Path.Combine(directory, "validated")) != EronyaGoogleBackup.Hash(saved))
                throw new InvalidDataException("Recovery candidate was not validated.");
            // Keep the previous pointer and every old generation. Activation is one durable file replace.
            string temporary = Path.Combine(root, "active." + Guid.NewGuid().ToString("N") + ".tmp");
            DurableNewFile(temporary, Encoding.UTF8.GetBytes(generation));
            string active = Path.Combine(root, "active");
            if (File.Exists(active)) File.Replace(temporary, active, Path.Combine(root, "active.previous"));
            else File.Move(temporary, active);
        }
        public string ReadActiveDirectory()
        {
            string pointer = Path.Combine(root, "active");
            string generation;
            try { generation = File.ReadAllText(pointer); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            // An inaccessible pointer or a directory is an error, never an absent selection.
            string directory = GenerationDirectory(generation);
            // Never silently fall back to a new profile if the active data becomes unreadable.
            if (!File.Exists(Path.Combine(directory, "validated")) || !File.Exists(Path.Combine(directory, "backup.json")))
                throw new InvalidDataException("Recovery generation is unavailable.");
            string saved = File.ReadAllText(Path.Combine(directory, "backup.json"));
            if (File.ReadAllText(Path.Combine(directory, "validated")) != EronyaGoogleBackup.Hash(saved))
                throw new InvalidDataException("Recovery metadata is corrupt.");
            var original = EronyaGoogleBackup.InspectOfflineCopy(Encoding.UTF8.GetBytes(saved));
            // These stores are mutable after recovery. Do not compare them to initial hashes,
            // but never let their missing files trigger OpenOrCreate/LoadOrImport at startup.
            // An optional gift store becomes required when the recovered copy contained it.
            // Gifts use <id>.json.backup; the three other stores use <name>.backup.json.
            foreach (var file in original.Files)
            {
                string primary = Path.Combine(directory, file.Path.Replace('/', Path.DirectorySeparatorChar));
                string previous = file.Path == EronyaGoogleBackup.GiftPath(original.LocalProfileId)
                    ? primary + ".backup"
                    : Path.Combine(Path.GetDirectoryName(primary), Path.GetFileNameWithoutExtension(primary) + ".backup.json");
                if (!File.Exists(primary) && !File.Exists(previous))
                    throw new InvalidDataException("A required recovery store is unavailable.");
            }
            return directory;
        }
        static void DurableNewFile(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
        }
    }
}
