using System;
using System.Threading.Tasks;
using MonsterPouch.Local.Accounts;
using NUnit.Framework;

namespace MonsterPouch.Gameplay.Tests
{
    public sealed class PublicIdentityClientTests
    {
        [TestCase("abcdefgh", "ABCDEFGH")]
        [TestCase("  jl29lyyq  ", "JL29LYYQ")]
        [TestCase("ABCD0123", null)]
        [TestCase("ABCDO123", null)]
        [TestCase("ABCDI234", null)]
        [TestCase("ＡBCDEFGH", null)]
        [TestCase("ABCDEＦGH", null)]
        [TestCase("ABCDEFG", null)]
        [TestCase("ABCDEFGHI", null)]
        [TestCase(null, null)]
        public void FormatMatchesExistingServerAlphabet(string value, string expected) => Assert.That(EronyaPublicIdentity.Normalize(value), Is.EqualTo(expected));
        [Test] public async Task AssignedIdIsScopedToUgsSubjectAndNeverReplacesIt()
        {
            string subject = "internal-ugs-A";
            var service = new EronyaPublicIdentity(() => subject, () => Task.FromResult("JL29LYYQ"));
            Assert.That(await service.RefreshAsync(), Is.EqualTo("JL29LYYQ"));
            Assert.That(subject, Is.EqualTo("internal-ugs-A"));
            subject = "internal-ugs-B"; Assert.That(service.Current, Is.Null);
        }
        [Test] public async Task LateResponseForPreviousAccountIsDiscarded()
        {
            string subject = "A"; var response = new TaskCompletionSource<string>();
            var service = new EronyaPublicIdentity(() => subject, () => response.Task);
            Task<string> request = service.RefreshAsync(); subject = "B"; response.SetResult("JL29LYYQ");
            try { await request; Assert.Fail("Expected account change rejection."); }
            catch (EronyaAccountException error) { Assert.That(error.Code, Is.EqualTo("public-id-account-changed")); }
            Assert.That(service.Current, Is.Null);
        }
        [Test] public async Task ServerMappingCannotSilentlyChangeOnRefresh()
        {
            string response = "JL29LYYQ";
            var service = new EronyaPublicIdentity(() => "A", () => Task.FromResult(response));
            await service.RefreshAsync(); response = "ABCDEFGH";
            Assert.ThrowsAsync<EronyaAccountException>(async () => await service.RefreshAsync());
            Assert.That(service.Current, Is.EqualTo("JL29LYYQ"));
        }
        [Test] public void NoAuthenticationDoesNotCallServer()
        {
            bool called = false;
            var service = new EronyaPublicIdentity(() => null, () => { called = true; return Task.FromResult("JL29LYYQ"); });
            Assert.ThrowsAsync<EronyaAccountException>(async () => await service.RefreshAsync());
            Assert.That(called, Is.False); Assert.That(service.Current, Is.Null);
        }
        [Test] public void GuidAndTruncatedUidAreNeverAcceptedAsFallback()
        {
            var service = new EronyaPublicIdentity(() => "A", () => Task.FromResult(Guid.NewGuid().ToString("N")));
            Assert.ThrowsAsync<EronyaAccountException>(async () => await service.RefreshAsync());
            Assert.That(service.Current, Is.Null);
        }
        [Test] public void EmptyServerResponseCannotBeAcceptedAsAssignedId()
        {
            var service = new EronyaPublicIdentity(() => "A", () => Task.FromResult<string>(null));
            Assert.ThrowsAsync<EronyaAccountException>(async () => await service.RefreshAsync());
            Assert.That(service.Current, Is.Null);
        }
        [Test] public async Task AllocationFailureDoesNotGenerateClientIdAndCanRetryLater()
        {
            int calls = 0;
            var service = new EronyaPublicIdentity(() => "A", () => ++calls == 1 ?
                Task.FromException<string>(new EronyaAccountException("public-id-allocation-unavailable")) : Task.FromResult("JL29LYYQ"));
            Assert.ThrowsAsync<EronyaAccountException>(async () => await service.RefreshAsync());
            Assert.That(calls, Is.EqualTo(1)); Assert.That(service.Current, Is.Null);
            Assert.That(await service.RefreshAsync(), Is.EqualTo("JL29LYYQ"));
        }
#if UNITY_EDITOR
        [TestCase("http://example.test/self", false)]
        [TestCase("https://user:secret@example.test/self", false)]
        [TestCase("https://example.test/self?token=forbidden", false)]
        [TestCase("https://example.test/self#fragment", false)]
        [TestCase("https://example.test/identity/self", true)]
        [TestCase("", false)]
        public void HttpEndpointRequiresHttpsWithoutEmbeddedCredentials(string endpoint, bool expected) => Assert.That(EronyaPublicIdentityHttp.IsConfigured(endpoint), Is.EqualTo(expected));
#endif
    }
}
