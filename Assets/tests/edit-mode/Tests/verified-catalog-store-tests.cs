using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MonsterPouch.Local.Updates;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    public sealed class VerifiedCatalogStoreTests
    {
        const string Hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        string root, path;
        [SetUp] public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "monster-pouch-updater-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root); path = Path.Combine(root, "catalog.bin");
        }
        [TearDown] public void TearDown()
        {
            var prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "monster-pouch-updater-tests")) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(root).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
            Directory.Delete(root, true);
        }
        static byte[] Valid => Encoding.UTF8.GetBytes("abc");

        [Test] public void ValidDestinationIsReusedWithoutAnyReplacement()
        {
            File.WriteAllBytes(path, Valid);
            // A write/delete attempt would fail while this Windows read lease is held.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                VerifiedCatalogStore.Install(path, Valid, Hash);
            Assert.That(Directory.GetFiles(root).Length, Is.EqualTo(1));
            Assert.That(VerifiedCatalogStore.HasVerifiedFile(path, Hash), Is.True);
        }

        [Test] public void FailedAtomicReplacementPreservesDestinationAndRetrySucceeds()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows file-share failure injection; run the companion storage harness on Windows.");
            var damaged = Encoding.UTF8.GetBytes("damaged-existing-catalog"); File.WriteAllBytes(path, damaged);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Throws<IOException>(() => VerifiedCatalogStore.Install(path, Valid, Hash));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(damaged));
            VerifiedCatalogStore.Install(path, Valid, Hash);
            Assert.That(VerifiedCatalogStore.HasVerifiedFile(path, Hash), Is.True);
            Assert.That(Directory.GetFiles(root, "*.replaced-*").Any(p => File.ReadAllBytes(p).SequenceEqual(damaged)), Is.True);
            Assert.That(Directory.GetFiles(root, "*.part-*").Length, Is.Zero);
        }

        [Test] public void ConcurrentRetriesDoNotCollideOrDeleteOtherStagingFiles()
        {
            var orphan = path + ".part-other-attempt"; File.WriteAllText(orphan, "incomplete");
            Parallel.For(0, 12, _ => VerifiedCatalogStore.Install(path, Valid, Hash));
            Assert.That(VerifiedCatalogStore.HasVerifiedFile(path, Hash), Is.True);
            Assert.That(File.ReadAllText(orphan), Is.EqualTo("incomplete"));
            Assert.That(Directory.GetFiles(root, "*.part-*").Length, Is.EqualTo(1));
        }

        [Test] public void UnverifiedIncomingBytesCannotReplaceExistingCatalog()
        {
            File.WriteAllBytes(path, Valid);
            Assert.Throws<FormatException>(() => VerifiedCatalogStore.Install(path, Encoding.UTF8.GetBytes("tampered"), Hash));
            Assert.That(VerifiedCatalogStore.HasVerifiedFile(path, Hash), Is.True);
        }
    }
}
