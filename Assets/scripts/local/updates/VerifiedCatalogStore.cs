using System;
using System.IO;

namespace MonsterPouch.Local.Updates
{
    // Catalogs are addressed by digest. Never remove an existing destination before committing its replacement.
    public static class VerifiedCatalogStore
    {
        static readonly object Gate = new object();

        public static bool HasVerifiedFile(string path, string sha256)
        {
            try { return File.Exists(path) && ContentReleasePolicy.Matches(File.ReadAllBytes(path), sha256); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void Install(string path, byte[] bytes, string sha256)
        {
            if (!ContentReleasePolicy.Matches(bytes, sha256)) throw new FormatException("Catalog SHA-256 mismatch.");
            lock (Gate)
            {
                if (HasVerifiedFile(path, sha256)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                // Unique siblings prevent concurrent/retried attempts from overwriting each other's staging bytes.
                string attempt = Guid.NewGuid().ToString("N");
                string temporary = path + ".part-" + attempt;
                string previous = path + ".replaced-" + attempt;
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }
                    if (!HasVerifiedFile(temporary, sha256)) throw new IOException("Staged catalog verification failed.");
                    // Another writer may have committed the same digest while this one staged its bytes.
                    if (HasVerifiedFile(path, sha256)) return;
                    try
                    {
                        if (File.Exists(path)) File.Replace(temporary, path, previous);
                        else File.Move(temporary, path);
                    }
                    catch (IOException)
                    {
                        // A competing process may win the first File.Move. Accept only the verified winner.
                        if (!HasVerifiedFile(path, sha256)) throw;
                    }
                    if (!HasVerifiedFile(path, sha256)) throw new IOException("Committed catalog verification failed.");
                }
                finally
                {
                    // Only our own uncommitted staging file is disposable. Existing/replaced catalogs are retained.
                    try { if (File.Exists(temporary)) File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
