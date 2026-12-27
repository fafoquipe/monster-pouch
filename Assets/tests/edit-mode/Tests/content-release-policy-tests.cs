using System;
using System.Text;
using MonsterPouch.Local.Updates;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    public sealed class ContentReleasePolicyTests
    {
        const string Root = "https://assets.example.test/objects/";
        const string Hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        static ContentRelease Valid() => new ContentRelease { schema = 1, platform = "Android", channel = "internal",
            minAppCode = 2, maxAppCode = 3, protocol = ContentReleasePolicy.Protocol, content = "android-pilot-1",
            rules = ContentReleasePolicy.Rules, catalog = "releases/pilot/catalog.bin", catalogSha256 = Hash };

        [Test] public void ValidReleaseUsesOnlyPackagedRoot()
        {
            var release = Valid();
            ContentReleasePolicy.Validate(release, "Android", "internal", 2, Root);
            Assert.That(ContentReleasePolicy.CatalogUrl(release, Root), Is.EqualTo(Root + release.catalog));
            Assert.That(ContentReleasePolicy.Matches(Encoding.UTF8.GetBytes("abc"), Hash), Is.True);
            Assert.That(ContentReleasePolicy.Matches(Encoding.UTF8.GetBytes("tampered"), Hash), Is.False);
        }

        [TestCase("https://evil.test/catalog.bin")]
        [TestCase("//evil.test/catalog.bin")]
        [TestCase("../catalog.bin")]
        [TestCase("releases/../catalog.bin")]
        [TestCase("releases/%2e%2e/catalog.bin")]
        [TestCase("releases\\catalog.bin")]
        [TestCase("catalog.bin?redirect=evil")]
        [TestCase("catalog.exe")]
        public void RejectsManifestPathsThatCanEscapeObjectRoot(string path)
        {
            var release = Valid(); release.catalog = path;
            Assert.Throws<FormatException>(() => ContentReleasePolicy.CatalogUrl(release, Root));
        }

        [Test] public void RejectsExampleHashAndIncompatibleRules()
        {
            var release = Valid(); release.catalogSha256 = new string('0', 64);
            Assert.Throws<FormatException>(() => ContentReleasePolicy.Validate(release, "Android", "internal", 2, Root));
            release = Valid(); release.rules = "unknown-rules";
            Assert.Throws<FormatException>(() => ContentReleasePolicy.Validate(release, "Android", "internal", 2, Root));
        }

        [Test] public void UsesRealAppBoundsAndProtocol()
        {
            var release = Valid();
            Assert.That(ContentReleasePolicy.RequiresApp(release, 1), Is.True);
            Assert.That(ContentReleasePolicy.RequiresApp(release, 4), Is.True);
            Assert.That(ContentReleasePolicy.RequiresApp(release, 3), Is.False);
            release.protocol = "future-protocol";
            Assert.That(ContentReleasePolicy.RequiresApp(release, 2), Is.True);
        }

        [Test] public void BuildChannelAndPlatformCannotBeChangedByManifest()
        {
            var release = Valid();
            Assert.Throws<FormatException>(() => ContentReleasePolicy.Validate(release, "Android", "production", 2, Root));
            Assert.Throws<FormatException>(() => ContentReleasePolicy.Validate(release, "iOS", "internal", 2, Root));
        }

        [TestCase("https://assets.example.test/objects/pilot.bundle", true)]
        [TestCase("https://assets.example.test/objects-evil/pilot.bundle", false)]
        [TestCase("https://evil.test/objects/pilot.bundle", false)]
        [TestCase("http://assets.example.test/objects/pilot.bundle", false)]
        [TestCase("https://assets.example.test/objects/pilot.bundle?url=evil", false)]
        public void BundleOriginsAreConfinedToPackagedRoot(string url, bool expected) =>
            Assert.That(ContentReleasePolicy.IsUnderRoot(url, Root), Is.EqualTo(expected));
    }
}
