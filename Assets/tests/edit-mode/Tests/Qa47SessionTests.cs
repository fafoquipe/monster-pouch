#if !ERONYA_BOT_BETA
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    public sealed class Qa47SessionTests
    {
        const string Read = "{\"generation\":8,\"active\":false}";
        const string OK = "{\"ok\":true}";
        const string Replaced = "{\"error\":\"session_replaced\"}";
        static OnlineAuthorityResponse Json(string body,int status=200) => new OnlineAuthorityResponse
            {Status=status,Body=body,ContentType="application/json; charset=UTF-8"};

        [Test] public async Task ConcurrentLaunchClaimsOnlyOnce()
        {
            var s=new OnlineDeviceSession();
            StringAssert.IsMatch("^[0-9a-f]{32}$",s.Id);
            Assert.AreNotEqual(s.Id,new OnlineDeviceSession().Id);
            var block=new TaskCompletionSource<OnlineAuthorityResponse>();
            var calls=new List<string>();
            Task<OnlineAuthorityResponse> Send(string action,string body,CancellationToken stop)
            {
                calls.Add(action+body);
                return action=="current"?block.Task:Task.FromResult(Json(OK));
            }
            var first=s.EnsureAsync(Send,default);
            var second=s.EnsureAsync(Send,default);
            Assert.AreEqual(1,calls.Count);
            block.SetResult(Json(Read));
            Assert.IsNull(await first);Assert.IsNull(await second);
            Assert.IsTrue(s.Active);
            CollectionAssert.AreEqual(new[]{"current{}","start{\"generation\":8}"},calls);
        }

        [Test] public async Task LostAcknowledgementCannotTakeTheDeviceBack()
        {
            var s=new OnlineDeviceSession();
            var calls=new List<string>();
            Task<OnlineAuthorityResponse> Send(string action,string body,CancellationToken stop)
            {
                calls.Add(action+body);
                if(action=="current")return Task.FromResult(Json(Read));
                if(calls.Count==2)throw new IOException();
                return Task.FromResult(Json(Replaced,409));
            }
            Assert.ThrowsAsync<IOException>(async()=>await s.EnsureAsync(Send,default));
            Assert.IsFalse(s.Replaced);
            Assert.AreEqual(409,(await s.EnsureAsync(Send,default)).Status);
            Assert.IsTrue(s.Replaced);Assert.IsFalse(s.Active);
            Assert.CatchAsync<OperationCanceledException>(async()=>await s.EnsureAsync(Send,default));
            CollectionAssert.AreEqual(new[]{"current{}","start{\"generation\":8}","start{\"generation\":8}"},calls);
        }

        [Test] public async Task DisplacementCancelsWaitingTransportsButTransientFailuresDoNot()
        {
            var s=new OnlineDeviceSession();
            await s.EnsureAsync((a,b,t)=>Task.FromResult(Json("{\"generation\":2,\"active\":true}")),default);
            Assert.IsTrue(s.Active);
            bool stopped=false;
            using(var subscription=s.Interrupted.Register(()=>stopped=true))
            {
                s.Observe(Json("bad",409));
                s.Observe(Json(Replaced,503));
                s.Observe(Json("{\"error\":\"plaza_name_taken\"}",409));
                s.Observe(Json("{\"error\":\"session_replaced\",\"extra\":true}",409));
                Assert.IsFalse(stopped);Assert.IsTrue(s.Active);
                s.Observe(Json(Replaced,409));
                Assert.IsTrue(stopped);Assert.IsTrue(s.Replaced);Assert.IsFalse(s.Active);
            }
        }

        [Test] public async Task RefusedLinkKeepsTheReasonAndDoesNotStart()
        {
            var s=new OnlineDeviceSession();
            var denied=Json("{\"error\":\"play_games_link_required\"}",403);
            Assert.AreSame(denied,await s.EnsureAsync((a,b,t)=>{Assert.AreEqual("current",a); return Task.FromResult(denied);},default));
            Assert.IsFalse(s.Active);Assert.IsFalse(s.Replaced);
            Assert.IsNull(await s.EnsureAsync((a,b,t)=>Task.FromResult(Json(a=="current"?Read:OK)),default));
        }

        [TestCase("{}")][TestCase("{\"generation\":0,\"active\":true}")]
        [TestCase("{\"generation\":-1,\"active\":false}")][TestCase("{\"generation\":9,\"active\":null}")]
        public void InvalidReadCannotActivate(string read)
        {
            var s=new OnlineDeviceSession();
            int calls=0;
            Assert.CatchAsync<Exception>(async()=>await s.EnsureAsync((a,b,t)=>{calls++;return Task.FromResult(Json(read));},default));
            Assert.AreEqual(1,calls);Assert.IsFalse(s.Active);
        }
    }
}
#endif