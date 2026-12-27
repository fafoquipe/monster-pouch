using System;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class OnlineMatchReservationSourceTests
{
    const string Endpoint = "https://configured.example.test/rooms";
    const string Protocol = "mp-2026-12-02-v24-covered-rounds", Content = "ABCDEF012345";
    [Serializable] sealed class Reply
    {
        public string contract = "eronya-match-admission-1", matchId = "0123456789abcdef0123456789abcdef", epoch = "epoch_1",
            protocol = Protocol, content = Content, rules = "rules-1", userId = "ugs:playerA";
    }
    [Serializable] sealed class Body { public string relayCode, protocol, content; }
    sealed class Identity : IOnlineMatchResolverIdentity
    {
        public string Id = "playerA", Token = "current.access.token";
        public int Calls;
        public Action OnToken;
        public string PlayerId => Id;
        public Task<string> AccessTokenAsync(CancellationToken cancel) { Calls++; OnToken?.Invoke(); return Task.FromResult(Token); }
    }
    sealed class Transport : IOnlineMatchResolveTransport
    {
        public int Calls;
        public string Endpoint, Token, Json;
        public Action OnPost;
        public OnlineMatchResolveHttpResponse Response = Ok(new Reply());
        public Task<OnlineMatchResolveHttpResponse> PostAsync(string endpoint, string token, string json, CancellationToken cancel)
        { Calls++; Endpoint = endpoint; Token = token; Json = json; OnPost?.Invoke(); return Task.FromResult(Response); }
    }
    static OnlineMatchResolveHttpResponse Ok(Reply value) => new OnlineMatchResolveHttpResponse {
        StatusCode = 200, ContentType = "application/json; charset=utf-8", Body = JsonUtility.ToJson(value)
    };
    static async Task Reject(Func<Task> action)
    {
        try { await action(); Assert.Fail("Invalid reservation accepted."); }
        catch (InvalidOperationException) { }
    }
    [Test] public async Task ValidReservationUsesConfiguredEndpointAndCurrentIdentity()
    {
        var identity = new Identity(); var transport = new Transport();
        var source = new OnlineMatchReservationSource(Endpoint + "/", identity, transport);
        var reservation = await source.ResolveAsync(" ab12cd ", Protocol, Content, CancellationToken.None);
        Assert.AreEqual(Endpoint + "/v2/match/resolve", transport.Endpoint);
        Assert.AreEqual(identity.Token, transport.Token);
        var body = JsonUtility.FromJson<Body>(transport.Json);
        Assert.AreEqual("AB12CD", body.relayCode); Assert.AreEqual(Protocol, body.protocol); Assert.AreEqual(Content, body.content);
        Assert.IsFalse(transport.Json.Contains("userId")); Assert.IsFalse(transport.Json.Contains("winner"));
        Assert.AreEqual(Endpoint, reservation.Endpoint); Assert.AreEqual("epoch_1", reservation.Epoch);
        Assert.AreEqual("0123456789abcdef0123456789abcdef", reservation.MatchId);
        Assert.AreEqual(Protocol, reservation.Protocol); Assert.AreEqual(Content, reservation.Content); Assert.AreEqual("rules-1", reservation.Rules);
        identity.Token = "refreshed.token.same.account";
        Assert.AreEqual(identity.Token, await reservation.AccessToken(CancellationToken.None));
        Assert.AreEqual(1, transport.Calls);
    }
    [Test] public void EndpointMustBeExplicitHttpsWithoutCredentialQueryOrFragment()
    {
        foreach (var endpoint in new[] { "", "http://example.test", "https://user:password@example.test", "https://example.test/?token=x", "https://example.test/#x", "/rooms" })
            Assert.Throws<ArgumentException>(() => new OnlineMatchReservationSource(endpoint, new Identity(), new Transport()));
    }
    [Test] public async Task SelectorsAreBoundedBeforeAuthenticationOrNetwork()
    {
        var identity = new Identity(); var transport = new Transport(); var source = new OnlineMatchReservationSource(Endpoint, identity, transport);
        foreach (var code in new[] { "", "ABCDE", "ABCDEFG", "ABC D1", "ＡＢＣ１２３", "AB-123" })
        {
            try { await source.ResolveAsync(code, Protocol, Content, CancellationToken.None); Assert.Fail(); }
            catch (ArgumentException) { }
        }
        try { await source.ResolveAsync("ABC123", new string('a', 97), Content, CancellationToken.None); Assert.Fail(); } catch (ArgumentException) { }
        try { await source.ResolveAsync("ABC123", Protocol, "bad/content", CancellationToken.None); Assert.Fail(); } catch (ArgumentException) { }
        Assert.AreEqual(0, identity.Calls); Assert.AreEqual(0, transport.Calls);
    }
    [Test] public async Task WrongContractAccountContextOrVersionNeverProducesReservation()
    {
        var replies = new[] {
            new Reply { contract = "other" }, new Reply { userId = "ugs:playerB" }, new Reply { userId = "public-id" },
            new Reply { matchId = "not-a-match" }, new Reply { epoch = "old epoch" },
            new Reply { protocol = "other" }, new Reply { content = "other" }, new Reply { rules = "" }
        };
        foreach (var reply in replies)
        {
            var source = new OnlineMatchReservationSource(Endpoint, new Identity(), new Transport { Response = Ok(reply) });
            await Reject(() => source.ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
        }
    }
    [Test] public async Task ErrorRedirectWrongContentTypeAndLargeBodiesNeverProduceReservation()
    {
        foreach (var code in new long[] { 0, 201, 301, 302, 401, 404, 409, 429, 503 })
        {
            var response = Ok(new Reply()); response.StatusCode = code;
            await Reject(() => new OnlineMatchReservationSource(Endpoint, new Identity(), new Transport { Response = response })
                .ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
        }
        foreach (var body in new[] { "", "null", "{broken", new string('x', 8193), new string('é', 4097) })
        {
            var response = Ok(new Reply()); response.Body = body;
            await Reject(() => new OnlineMatchReservationSource(Endpoint, new Identity(), new Transport { Response = response })
                .ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
        }
        foreach (var type in new[] { null, "text/html", "application/jsonp" })
        {
            var response = Ok(new Reply()); response.ContentType = type;
            await Reject(() => new OnlineMatchReservationSource(Endpoint, new Identity(), new Transport { Response = response })
                .ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
        }
    }
    [Test] public async Task IdentityChangeAcrossHttpAwaitRejectsTheOldReply()
    {
        var identity = new Identity(); var transport = new Transport { OnPost = () => identity.Id = "playerB" };
        await Reject(() => new OnlineMatchReservationSource(Endpoint, identity, transport).ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
        Assert.AreEqual(1, transport.Calls);
    }
    [Test] public async Task IdentityChangeDuringTokenReadCannotSendAnotherUsersToken()
    {
        var identity = new Identity(); identity.OnToken = () => identity.Id = "playerB";
        var transport = new Transport();
        await Reject(() => new OnlineMatchReservationSource(Endpoint, identity, transport).ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
        Assert.AreEqual(0, transport.Calls);
    }
    [Test] public async Task ReturnedTokenProviderRemainsBoundToOriginalAccount()
    {
        var identity = new Identity(); var transport = new Transport();
        var reservation = await new OnlineMatchReservationSource(Endpoint, identity, transport).ResolveAsync("ABC123", Protocol, Content, CancellationToken.None);
        identity.Id = "playerB"; await Reject(() => reservation.AccessToken(CancellationToken.None));
        Assert.AreEqual(1, transport.Calls);
    }
    [Test] public async Task InvalidBearerCannotReachTransport()
    {
        foreach (var token in new[] { "", "bad token", "bad\r\ntoken", "bad\ttoken", "bad\u007ftoken", new string('x', 8193) })
        {
            var transport = new Transport();
            await Reject(() => new OnlineMatchReservationSource(Endpoint, new Identity { Token = token }, transport).ResolveAsync("ABC123", Protocol, Content, CancellationToken.None));
            Assert.AreEqual(0, transport.Calls);
        }
    }
    [Test] public async Task CancellationBeforeAndDuringRequestCannotReturnReservation()
    {
        using (var cancel = new CancellationTokenSource())
        {
            var identity = new Identity(); var transport = new Transport(); var source = new OnlineMatchReservationSource(Endpoint, identity, transport);
            cancel.Cancel();
            try { await source.ResolveAsync("ABC123", Protocol, Content, cancel.Token); Assert.Fail(); } catch (OperationCanceledException) { }
            Assert.AreEqual(0, identity.Calls); Assert.AreEqual(0, transport.Calls);
        }
        using (var cancel = new CancellationTokenSource())
        {
            var transport = new Transport { OnPost = cancel.Cancel };
            try { await new OnlineMatchReservationSource(Endpoint, new Identity(), transport).ResolveAsync("ABC123", Protocol, Content, cancel.Token); Assert.Fail(); }
            catch (OperationCanceledException) { }
            Assert.AreEqual(1, transport.Calls);
        }
    }
    [Test] public void StreamingBodyStopsAtBoundAndRejectsInvalidUtf8()
    {
        var type = typeof(OnlineMatchReservationSource).GetNestedType("LimitedBody", BindingFlags.NonPublic);
        var receive = type.GetMethod("ReceiveData", BindingFlags.NonPublic | BindingFlags.Instance);
        using (var body = (IDisposable)Activator.CreateInstance(type))
        {
            Assert.IsTrue((bool)receive.Invoke(body, new object[] { new byte[8192], 8192 }));
            Assert.IsFalse((bool)receive.Invoke(body, new object[] { new byte[1], 1 }));
            Assert.IsTrue((bool)type.GetProperty("Exceeded").GetValue(body));
        }
        using (var body = (IDisposable)Activator.CreateInstance(type))
        {
            Assert.IsTrue((bool)receive.Invoke(body, new object[] { new byte[] { 0xc3 }, 1 }));
            var exception = Assert.Throws<TargetInvocationException>(() => type.GetProperty("Text").GetValue(body));
            Assert.IsInstanceOf<DecoderFallbackException>(exception.InnerException);
        }
    }
}
