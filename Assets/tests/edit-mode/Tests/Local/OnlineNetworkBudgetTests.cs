using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Threading;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine.Networking;
using UnityEngine.TestTools;

namespace MonsterPouch.Tests
{
    public sealed class OnlineNetworkBudgetTests
    {
        [TestCase(16)]
        [TestCase(8192)]
        [TestCase(16384)]
        [TestCase(32768)]
        [TestCase(98560)]
        [TestCase(589824)]
        [TestCase(786432)]
        public void LimitIsLogicalEvenAcrossFragments(int limit)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(new string('m', 4095));
            using (var sink = new OnlineResponseBytes(limit))
            {
                int left = limit;
                while (left > 0)
                {
                    int size = Math.Min(bytes.Length, left);
                    Assert.IsTrue(sink.Append(bytes, size));
                    left -= size;
                }
                Assert.AreEqual(limit, sink.Text.Length);
                Assert.IsFalse(sink.Append(bytes, 1));
                Assert.IsTrue(sink.Exceeded);
                Assert.IsFalse(sink.Append(bytes, 0));
                Assert.Throws<InvalidOperationException>(() => { _ = sink.Text; });
            }
        }
        [Test]
        public void FragmentedUtf8AndDisposalAreIndependent()
        {
            using (var a = new OnlineResponseBytes(32))
            using (var b = new OnlineResponseBytes(32))
            {
                foreach (var c in Encoding.UTF8.GetBytes("Aire • 🐉")) Assert.IsTrue(a.Append(new[] { c }, 1));
                Assert.AreEqual("Aire • 🐉", a.Text);
                Assert.AreEqual("", b.Text);
                b.Append(new byte[] { 0xc3 }, 1);
                Assert.Throws<DecoderFallbackException>(() => { _ = b.Text; });
                a.Dispose();
                Assert.Throws<ObjectDisposedException>(() => a.Append(new byte[] { 1 }, 1));
                Assert.Throws<ObjectDisposedException>(() => { _ = a.Text; });
            }
        }
        [Test]
        public void MatchTokenOnlySentToReleaseDestination()
        {
            string origin = OnlineAuthorityRelease.Endpoint;
            OnlineRequest.CheckDestination(origin + "/v2/match/profile", false);
            OnlineRequest.CheckDestination("wss://" + new Uri(origin).Authority + "/v2/match/socket?matchId=test&epoch=one", true);
            Assert.Throws<ArgumentException>(() => OnlineRequest.CheckDestination("https://example.invalid/v2/match/profile", false));
            Assert.Throws<ArgumentException>(() => OnlineRequest.CheckDestination(origin + "/other", false));
            Assert.Throws<ArgumentException>(() => OnlineRequest.CheckDestination(origin + "/v2/match/profile", true));
        }
        [Test]
        public void RawSlicesPreserveSignaturesAndStrictValidation()
        {
            const string value = @"{""x"":""a\n\u2603\/b"",""y"":[-2,true,false,null,""🪙""]}";
            var node = OnlineAuthorityJson.Parse(" [ " + value + " ] ", 512).Array()[0];
            node.Keys("x,y");
            Assert.AreEqual(value, node.Raw);
            Assert.AreEqual(Encoding.UTF8.GetByteCount(value), node.RawByteCount);
            Assert.AreEqual("a\n☃/b", node.Get("x").String());
            var y = node.Get("y").Array();
            Assert.AreEqual(-2L, y[0].Integer(-3, 0));
            Assert.IsTrue(y[1].Boolean()); Assert.IsFalse(y[2].Boolean());
            Assert.IsNull(y[3].NullableString()); Assert.AreEqual("🪙", y[4].String());
            Assert.Throws<InvalidOperationException>(() => OnlineAuthorityJson.Parse(@"{""x"":1,""\u0078"":1}", 100));
            Assert.Throws<InvalidOperationException>(() => OnlineAuthorityJson.Parse("true false", 100));
            Assert.Throws<InvalidOperationException>(() => OnlineAuthorityJson.Parse("1.5", 3).Integer());
        }
        [Test]
        public void AlreadyCancelledDoesNotStartTransfer()
        {
            using (var request = UnityWebRequest.Get("https://example.invalid/"))
            {
                var task = OnlineRequest.SendAsync(request, new CancellationToken(true));
                Assert.IsTrue(task.IsCanceled);
                Assert.AreEqual(0, request.downloadedBytes);
            }
        }
        [Test]
        public void SchemaValidationRejectsMissingUnknownAndEmptyFieldsOnReuse()
        {
            var a = OnlineAuthorityJson.Parse(@"{""ok"":true,""status"":200}", 100);
            var b = OnlineAuthorityJson.Parse(@"{""ok"":true}", 100);
            var c = OnlineAuthorityJson.Parse(@"{""ok"":true,"""":1}", 100);
            for (int i = 0; i < 3; i++)
            {
                a.Keys("ok", "status");
                b.Keys("ok", "status");
                Assert.Throws<InvalidOperationException>(() => b.Keys("ok,status"));
                Assert.Throws<InvalidOperationException>(() => a.Keys("ok", "body"));
                Assert.Throws<InvalidOperationException>(() => a.Keys("OK", "status"));
                Assert.Throws<InvalidOperationException>(() => c.Keys("ok"));
                Assert.Throws<InvalidOperationException>(() => a.Keys("ok", "stat"));
            }
        }


        [UnityTest]
        public IEnumerator TimerCancellationAbortsIncompleteTransferAndAllowsNextRead()
        {
            // No external traffic. Advertise more bytes than we send and keep the
            // peer open until the operation finishes. A normal completion is impossible.
            var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            server.Start(1);
            int main = Thread.CurrentThread.ManagedThreadId;
            try
            {
                int port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
                string uri = "http://127.0.0.1:" + port + "/partial";
                var body = new OnlineResponseBody(24576);
                using (body)
                using (var request = new UnityWebRequest(uri, UnityWebRequest.kHttpVerbGET))
                using (var stop = new CancellationTokenSource())
                {
                    request.downloadHandler = body;
                    request.disposeDownloadHandlerOnDispose = false;
                    var read = OnlineRequest.SendAsync(request, stop.Token);
                    double until = UnityEngine.Time.realtimeSinceStartupAsDouble + 12;
                    while (!server.Pending() && !read.IsCompleted && UnityEngine.Time.realtimeSinceStartupAsDouble < until)
                        yield return null;
                    if (read.IsFaulted) read.GetAwaiter().GetResult();
                    Assert.IsTrue(server.Pending(), "Loopback connection was not established");
                    using (var peer = server.AcceptTcpClient())
                    {
                        var bytes = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 24576\r\nContent-Type: text/plain\r\n\r\n" + new string('a', 8192));
                        peer.GetStream().Write(bytes, 0, bytes.Length);
                        until = UnityEngine.Time.realtimeSinceStartupAsDouble + 12;
                        while (request.downloadedBytes == 0 && !read.IsCompleted && UnityEngine.Time.realtimeSinceStartupAsDouble < until)
                            yield return null;
                        Assert.IsTrue(request.downloadedBytes > 0 && request.downloadedBytes < 24576);
                        Assert.IsFalse(request.isDone);
                        Assert.IsFalse(read.IsCompleted);
                        stop.CancelAfter(1);
                        until = UnityEngine.Time.realtimeSinceStartupAsDouble + 12;
                        while (!read.IsCompleted && UnityEngine.Time.realtimeSinceStartupAsDouble < until)
                            yield return null;
                        if (read.IsFaulted) read.GetAwaiter().GetResult();
                        Assert.IsTrue(read.IsCanceled);
                        Assert.AreEqual(main, Thread.CurrentThread.ManagedThreadId);
                        Assert.IsTrue(request.isDone, "The native operation was still waiting on the open peer");
                        Assert.AreNotEqual(UnityWebRequest.Result.Success, request.result);
                    }
                }
                Assert.Throws<ObjectDisposedException>(() => { _ = body.Text; });
            }
            finally { server.Stop(); }
            yield return LocalReadCompletesAndConservesBytes();
        }


        [UnityTest]
        public IEnumerator LocalReadCompletesAndConservesBytes()
        {
            string path = Path.GetTempFileName();
            try
            {
                string value = new string('z', 8129) + "🌊";
                File.WriteAllText(path, value, new UTF8Encoding(false));
                using (var body = new OnlineResponseBody(8192))
                using (var request = new UnityWebRequest(new Uri(path).AbsoluteUri, UnityWebRequest.kHttpVerbGET))
                using (var stop = new CancellationTokenSource(8000))
                {
                    request.downloadHandler = body;
                    request.disposeDownloadHandlerOnDispose = false;
                    var task = OnlineRequest.SendAsync(request, stop.Token);
                    while (!task.IsCompleted) yield return null;
                    task.GetAwaiter().GetResult();
                    Assert.AreEqual(UnityWebRequest.Result.Success, request.result);
                    Assert.AreEqual(value, body.Text);
                    Assert.IsFalse(body.Exceeded);
                }
            }
            finally { File.Delete(path); }
        }
    }
}
