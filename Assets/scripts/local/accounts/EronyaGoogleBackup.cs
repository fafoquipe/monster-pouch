using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace MonsterPouch.Local.Accounts
{
    // Client backup only. A checksum detects corruption; it is NOT a server signature.
    [Serializable] public sealed class EronyaBackupFile
    {
        public string Path, Text, Sha256;
    }
    [Serializable] public sealed class EronyaBackupPreference
    {
        public string Key, Value;
    }
    [Serializable] public sealed class EronyaGoogleBackup
    {
        public const int MaxBytes = 2 * 1024 * 1024;
        public int Version = 1;
        public string Kind = "eronya-untrusted-offline-backup";
        public string UgsPlayerId, PlayGamesPlayerId, LocalProfileId, CreatedUtc;
        public List<EronyaBackupFile> Files = new List<EronyaBackupFile>();
        public List<EronyaBackupPreference> Preferences = new List<EronyaBackupPreference>();
        public static readonly string[] AllowedFiles = {
            "GuestProfile/guest-profile.json", "PlayerProgress/progress.json", "PlayerDecks/decks.json"
        };
        public static readonly string[] AllowedPreferences = {
            "monster-pouch.monster", "monster-pouch.whelps", "monster-pouch.player-name",
            "monster-pouch.map-skin", "monster-pouch.lobby-style"
        };
        [Serializable] sealed class Envelope { public int Version; public string Payload, Sha256; }

        public void Validate(string expectedUgs, string expectedPlayGames)
        {
            if (Version != 1 || Kind != "eronya-untrusted-offline-backup")
                throw new InvalidDataException("Unsupported backup format.");
            if (string.IsNullOrEmpty(UgsPlayerId) || string.IsNullOrEmpty(PlayGamesPlayerId) ||
                UgsPlayerId != expectedUgs || PlayGamesPlayerId != expectedPlayGames ||
                !Guid.TryParseExact(LocalProfileId, "N", out _) ||
                !DateTimeOffset.TryParse(CreatedUtc, out _))
                throw new InvalidDataException("Backup identity mismatch.");
            if (Files == null || Files.Count < AllowedFiles.Length || Files.Count > AllowedFiles.Length + 1 ||
                Files.Any(f => f == null || !(AllowedFiles.Contains(f.Path) || f.Path == GiftPath(LocalProfileId)) || string.IsNullOrWhiteSpace(f.Text) ||
                    Encoding.UTF8.GetByteCount(f.Text) > MaxBytes || f.Sha256 != Hash(f.Text)) ||
                Files.Select(f => f.Path).Distinct(StringComparer.Ordinal).Count() != Files.Count ||
                AllowedFiles.Any(path => Files.All(f => f.Path != path)))
                throw new InvalidDataException("Missing, duplicate or corrupt backup file.");
            if (Preferences == null || Preferences.Count > AllowedPreferences.Length ||
                Preferences.Any(p => p == null || !AllowedPreferences.Contains(p.Key) || p.Value == null || p.Value.Length > 4096) ||
                Preferences.Select(p => p.Key).Distinct(StringComparer.Ordinal).Count() != Preferences.Count)
                throw new InvalidDataException("Invalid backup preferences.");
        }
        public byte[] Encode()
        {
            Validate(UgsPlayerId, PlayGamesPlayerId);
            string payload = JsonUtility.ToJson(this);
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { Version = 1, Payload = payload, Sha256 = Hash(payload) }));
            if (bytes.Length > MaxBytes) throw new InvalidDataException("Backup exceeds size limit.");
            return bytes;
        }
        public static EronyaGoogleBackup Decode(byte[] bytes, string expectedUgs, string expectedPlayGames)
        {
            var backup = InspectOfflineCopy(bytes);
            backup.Validate(expectedUgs, expectedPlayGames);
            return backup;
        }
        // Offline inspection of a local copy is NOT proof of account ownership.
        public static EronyaGoogleBackup InspectOfflineCopy(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes)
                throw new InvalidDataException("Backup is empty or too large.");
            try
            {
                var envelope = JsonUtility.FromJson<Envelope>(new UTF8Encoding(false, true).GetString(bytes));
                if (envelope == null || envelope.Version != 1 || string.IsNullOrEmpty(envelope.Payload) || envelope.Sha256 != Hash(envelope.Payload))
                    throw new InvalidDataException("Backup checksum mismatch.");
                var backup = JsonUtility.FromJson<EronyaGoogleBackup>(envelope.Payload);
                if (backup == null) throw new InvalidDataException("Missing backup.");
                backup.Validate(backup.UgsPlayerId, backup.PlayGamesPlayerId);
                return backup;
            }
            catch (ArgumentException e) { throw new InvalidDataException("Invalid backup JSON.", e); }
        }
        public static string Hash(string value)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }
        public static string GiftPath(string profileId) => "PlayerDailyGifts/" + profileId + ".json";
    }
}
