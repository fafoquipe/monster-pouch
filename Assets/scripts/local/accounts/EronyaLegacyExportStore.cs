using System;
using System.IO;
using System.Linq;
using System.Text;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local.Accounts
{
    // Local review artifacts only. The caller supplies identities verified by the
    // existing account flow. Nothing here uploads, imports or grants progression.
    public static class EronyaLegacyExportStore
    {
        public sealed class Result
        {
            public string Directory { get; internal set; }
            public bool ProposalReady { get; internal set; }
        }
        public static Result Prepare(string exportRoot, byte[] originalArchive, string verifiedUgs,
            string verifiedPlayGames, MatchConfig config, OnlineCanonicalCatalogue catalogue) =>
            PrepareCore(exportRoot,originalArchive,verifiedUgs,verifiedPlayGames,config,catalogue,false);
        public static Result PrepareV2(string exportRoot,byte[] originalArchive,string verifiedUgs,
            string verifiedPlayGames,MatchConfig config,OnlineCanonicalCatalogue catalogue) =>
            PrepareCore(exportRoot,originalArchive,verifiedUgs,verifiedPlayGames,config,catalogue,true);
        static Result PrepareCore(string exportRoot,byte[] originalArchive,string verifiedUgs,
            string verifiedPlayGames,MatchConfig config,OnlineCanonicalCatalogue catalogue,bool fullState)
        {
            if (string.IsNullOrWhiteSpace(exportRoot)) throw new ArgumentException(nameof(exportRoot));
            if (originalArchive == null) throw new ArgumentNullException(nameof(originalArchive));
            byte[] bytes = (byte[])originalArchive.Clone();
            // Identity/format errors must not create an artifact under another account.
            if (fullState) EronyaLegacyProposalBuilder.InspectV2Archive(bytes, verifiedUgs, verifiedPlayGames);
            else EronyaGoogleBackup.Decode(bytes, verifiedUgs, verifiedPlayGames);
            string hash = EronyaLegacyProposalBuilder.Hash(bytes);
            string root = Path.GetFullPath(exportRoot), directory = Path.Combine(root, hash);
            if (!System.IO.Directory.Exists(directory) && System.IO.Directory.Exists(root) &&
                System.IO.Directory.EnumerateDirectories(root).Take(32).Count() >= 32)
                throw new IOException("legacy-export-capacity-review-required");
            System.IO.Directory.CreateDirectory(directory);
            WriteOnce(Path.Combine(directory, "original-backup.json"), bytes);
            WriteOnce(Path.Combine(directory, "archive-sha256.txt"), Encoding.UTF8.GetBytes(hash + "\n"));
            EronyaLegacyProposal proposal;
            try { proposal = fullState?EronyaLegacyProposalBuilder.BuildV2(bytes,verifiedUgs,verifiedPlayGames,config,catalogue):
                EronyaLegacyProposalBuilder.Build(bytes, verifiedUgs, verifiedPlayGames, config, catalogue); }
            catch (InvalidDataException)
            {
                // Keep the original even when the strict importer cannot yet represent it.
                // No guessed zero balances, dropped entitlements or automatic approval.
                return new Result { Directory = directory, ProposalReady = false };
            }
            WriteOnce(Path.Combine(directory, fullState?"proposal-v2.json":"proposal.json"), Encoding.UTF8.GetBytes(proposal.ProposalJson));
            WriteOnce(Path.Combine(directory, fullState?"review-v2.json":"review.json"), Encoding.UTF8.GetBytes(proposal.ReviewJson));
            WriteOnce(Path.Combine(directory, fullState?"proposal-v2-sha256.txt":"proposal-sha256.txt"), Encoding.UTF8.GetBytes(proposal.ProposalSha256 + "\n"));
            return new Result { Directory = directory, ProposalReady = true };
        }
        static void WriteOnce(string path, byte[] bytes)
        {
            if (File.Exists(path))
            {
                if (new FileInfo(path).Length != bytes.Length || !File.ReadAllBytes(path).SequenceEqual(bytes)) throw new IOException("legacy-export-conflict");
                return;
            }
            string pending = path + ".pending-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
                // Same-directory rename. Existing originals are never replaced or deleted.
                File.Move(pending, path);
            }
            finally
            {
                // Only this invocation's unfinished temporary, never an archive or proposal.
                if (File.Exists(pending)) File.Delete(pending);
            }
        }
    }
}
