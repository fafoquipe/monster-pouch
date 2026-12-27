using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class MonetizationIntegrationTests
    {
        [Test]
        public void EarnedThenClosedThenDuplicateOnlyCompletesOnce()
        {
            int calls=0; GuestPouchResetAdResult result=null;
            var latch=new RewardedResultLatch("request-17",r=>{calls++;result=r;});
            Assert.That(latch.Complete(GuestPouchResetAdOutcome.RewardEarned),Is.True);
            Assert.That(latch.Complete(GuestPouchResetAdOutcome.Dismissed),Is.False);
            Assert.That(latch.Complete(GuestPouchResetAdOutcome.RewardEarned),Is.False);
            Assert.That(calls,Is.EqualTo(1));Assert.That(result.RequestId,Is.EqualTo("request-17"));
            Assert.That(result.RewardReceiptId,Is.EqualTo("admob:request-17"));
        }
        [TestCase(GuestPouchResetAdOutcome.Dismissed)]
        [TestCase(GuestPouchResetAdOutcome.Unavailable)]
        [TestCase(GuestPouchResetAdOutcome.Cancelled)]
        public void UnsuccessfulAdNeverCarriesRewardReceipt(GuestPouchResetAdOutcome outcome)
        {
            GuestPouchResetAdResult result=null;
            new RewardedResultLatch("request-18",r=>result=r).Complete(outcome);
            Assert.That(result.Outcome,Is.EqualTo(outcome));Assert.That(result.RewardReceiptId,Is.Null);
        }
        [TestCase("http://example.com")]
        [TestCase("https://secret@example.com")]
        [TestCase("https://example.com?key=secret")]
        [TestCase("https://example.com#fragment")]
        [TestCase("https://localhost")]
        public void InvalidCommerceDestinationsAreRejected(string url) => Assert.That(MonetizationConfiguration.ValidEndpoint(url),Is.False);
#if ERONYA_BOT_BETA
        [TestCase("monsters_of_eronya.moe.botbeta", false, false)]
        [TestCase("monsters_of_eronya.moe.botbeta", true, true)]
        [TestCase("monsters_of_eronya.moe", false, true)]
#else
        [TestCase("monsters_of_eronya.moe", false, false)]
#endif
        [TestCase("monsters_of_eronya.moe", true, true)]
        [TestCase("monsters_of_eronya.moe.devbuild", false, true)]
        [TestCase("", false, true)]
        [TestCase(null, false, true)]
        public void AdUnitsMatchTheBuildAudience(string package, bool development, bool test)
        {
            var config = MonetizationConfiguration.Load();
#if ERONYA_BOT_BETA
            Assert.AreEqual(MonetizationConfiguration.TestRewardedUnit,config.ResolveRewardedUnit(package,development));
            Assert.AreEqual(MonetizationConfiguration.TestRewardedUnit,config.ResolveBetaUnit(package,development,false));
            Assert.AreEqual(test ? MonetizationConfiguration.TestRewardedUnit : "ca-app-pub-8103843685739730/7571318814",
                config.ResolveBetaUnit(package,development,true));
#else
            Assert.That(config.ResolveRewardedUnit(package, development), Is.EqualTo(test ?
                MonetizationConfiguration.TestRewardedUnit : "ca-app-pub-8103843685739730/2361783800"));
#endif
        }
        [Test]
        public void ExplicitTestOverrideStillWorksInPlayerBuild()
        {
            var config = MonetizationConfiguration.Load(); config.UseTestAds = true;
            Assert.That(config.ResolveRewardedUnit(MonetizationConfiguration.PlayerPackage, false),
                Is.EqualTo(MonetizationConfiguration.TestRewardedUnit));
        }
        [Test]
        public void ProductionPurchasesCannotStartBeforeExternalConfiguration()
        {
#if ERONYA_BOT_BETA
            var config=MonetizationConfiguration.Load();Assert.That(config.CommerceConfigured,Is.False);
#else
            // The packaged client now includes a commerce endpoint. Test the unconfigured
            // state explicitly instead of inferring it from the current deployment.
            var absent = new MonetizationConfiguration();
            Assert.IsFalse(absent.CommerceConfigured);
            absent.PurchasesEnabled = true;
            Assert.IsFalse(absent.CommerceConfigured);
            absent.CommerceBaseUrl = "http://example.com";
            Assert.IsFalse(absent.CommerceConfigured);
            absent.PurchasesEnabled = false;
            absent.CommerceBaseUrl = "https://example.com";
            Assert.IsFalse(absent.CommerceConfigured);
            var config=MonetizationConfiguration.Load();
            Assert.IsTrue(config.CommerceConfigured);
            Assert.AreEqual("moe-commerce-beta.fafo-quipe.workers.dev",new System.Uri(config.CommerceBaseUrl).Host);
#endif
            Assert.That(config.UseTestAds,Is.False);Assert.That(config.RewardedUnit,Is.EqualTo(MonetizationConfiguration.TestRewardedUnit));
        }
    }
}
