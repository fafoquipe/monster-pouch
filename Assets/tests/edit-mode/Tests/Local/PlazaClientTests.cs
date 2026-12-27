using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    // Synthetic fixtures only. No accounts, network, wallet writes or Unity lifecycle.
    public sealed class PlazaClientTests
    {
        const string Request="0123456789abcdef0123456789abcdef",Room="ABCDEFGH23",Secret="fixture-plaza-bearer-never-log";
        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId {get;set;}="Blue";
            internal int Reads;
            internal string Token=Secret;
            public Task<string> AccessTokenAsync(CancellationToken cancel){cancel.ThrowIfCancellationRequested();Reads++;return Task.FromResult(Token);}
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            internal readonly List<string> Bodies=new List<string>();
            internal string Url;internal int Limit;
            internal Func<CancellationToken,Task<OnlineAuthorityResponse>> Reply=c=>Task.FromResult(Json(View()));
            public Task<OnlineAuthorityResponse> PostAsync(string url,string token,string body,int limit,CancellationToken cancel)
            {Assert.AreEqual(Secret,token);Url=url;Limit=limit;Bodies.Add(body);return Reply(cancel);}
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string token,CancellationToken cancel)=>throw new AssertionException("No sockets in Plaza");
        }
        static OnlineCanonicalCatalogue Catalogue()
        {
            var units=new List<OnlineCanonicalUnit>{new OnlineCanonicalUnit("miko",true,Array.Empty<string>())};
            units.AddRange(Enumerable.Range(0,43).Select(i=>new OnlineCanonicalUnit("unit"+i,false,Array.Empty<string>())));
            return new OnlineCanonicalCatalogue(new string('a',64),units);
        }
        static OnlineCanonicalProfileClient Client(Transport t,Identity id=null)=>new OnlineCanonicalProfileClient("https://fixture.invalid",id??new Identity(),Catalogue(),t);
        static OnlineAuthorityResponse Json(string body,int status=200)=>new OnlineAuthorityResponse{Status=status,ContentType="application/json; charset=utf-8",Body=body};
        static string Member(string id="p_self",long trophies=100,bool owner=true,bool blocked=false)=>
            "{\"id\":\""+id+"\",\"name\":\"Jugador\",\"avatar\":\"miko\",\"trophies\":"+trophies+",\"owner\":"+(owner?"true":"false")+",\"blocked\":"+(blocked?"true":"false")+"}";
        static string View(bool joined=false,long revision=12,long balance=25)=>
            "{\"self\":\"p_self\",\"balance\":"+balance+",\"revision\":"+revision+",\"room\":\""+(joined?Room:"")+"\",\"title\":\""+(joined?"Plaza de prueba":"")+"\",\"flag\":0,\"accepted\":false,\"members\":["+(joined?Member():"")+"],\"messages\":[],\"world\":[]}";
        static Task<PlazaSnapshot> Act(OnlineCanonicalProfileClient c,string action="view",string request=Request,string room="",string text="",string target="",int flag=0,long revision=0,CancellationToken cancel=default)=>
            c.PlazaAsync(action,request,room,"Jugador","miko",text,target,flag,revision,cancel);
        [Test] public async Task ExactBoundedPostReadsSnapshotWithoutChangingCanonicalWallet()
        {
            var t=new Transport();var id=new Identity();using(var c=Client(t,id))
            {
                var s=await Act(c);
                Assert.AreEqual("https://fixture.invalid/v2/match/plaza",t.Url);Assert.AreEqual(131072,t.Limit);Assert.AreEqual(2,id.Reads);
                Assert.AreEqual("{\"action\":\"view\",\"requestId\":\""+Request+"\",\"room\":\"\",\"name\":\"Jugador\",\"avatar\":\"miko\",\"text\":\"\",\"target\":\"\",\"flag\":0,\"revision\":0}",t.Bodies.Single());
                Assert.AreEqual(25,s.Balance);Assert.AreEqual(12,s.Revision);Assert.IsNull(c.Last);Assert.AreEqual(5,OnlineCanonicalProfileClient.PlazaCreationCost);
            }
        }
        [Test] public async Task CreationAndLostReplyRetryUseExactlyTheSameIntent()
        {
            var t=new Transport{Reply=k=>throw new IOException(Secret)};using(var c=Client(t))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",text:"Plaza de prueba",revision:12));
                t.Reply=k=>Task.FromResult(Json(View(true,13,20)));
                var s=await Act(c,"create",text:"Plaza de prueba",revision:12);
                Assert.AreEqual(t.Bodies[0],t.Bodies[1]);Assert.AreEqual(20,s.Balance);Assert.AreEqual(13,s.Revision);
                Assert.That(t.Bodies[1],Does.Not.Contain("cost"));Assert.IsNull(c.Last);
                var conflict=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",text:"Otro nombre",revision:12));
                Assert.AreEqual("plaza-idempotency-conflict",conflict.Code);Assert.AreEqual(2,t.Bodies.Count);
            }
        }
        [TestCase("join","","")][TestCase("leave","","")][TestCase("rules","plaza-rules-1","")]
        [TestCase("send","Hola","")][TestCase("flag","","")][TestCase("block","","p_other")]
        [TestCase("unblock","","p_other")][TestCase("report","","m_other")][TestCase("remove","","m_other")][TestCase("kick","","p_other")]
        public async Task EveryRoomOperationUsesTheExistingAuthenticatedTransport(string action,string text,string target)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(action!="leave")))};using(var c=Client(t))
            {await Act(c,action,room:Room,text:text,target:target);Assert.That(t.Bodies.Single(),Does.Contain("\"room\":\""+Room+"\""));}
        }
        [TestCase("plaza_insufficient")][TestCase("plaza_stale")][TestCase("plaza_missing")][TestCase("plaza_already_member")]
        [TestCase("plaza_full")][TestCase("plaza_rules")][TestCase("plaza_restricted")][TestCase("plaza_invalid")]
        [TestCase("plaza_rate")][TestCase("plaza_forbidden")][TestCase("plaza_unavailable")]
        public void KnownErrorsRemainSafeAndMachineReadable(string code)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json("{\"error\":\""+code+"\"}",409))};using(var c=Client(t))
            {var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.AreEqual(code,f.Code);Assert.AreEqual(409,f.Status);}
        }
        [Test] public void RemoteErrorsAndTransportExceptionsCannotExposeBearer()
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json("{\"error\":\""+Secret+"\"}",503))};using(var c=Client(t))
            {
                var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.AreEqual("canonical-server-rejected",f.Code);Assert.That(f.ToString(),Does.Not.Contain(Secret));
                t.Reply=k=>throw new IOException(Secret);f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.That(f.ToString(),Does.Not.Contain(Secret));Assert.IsNull(f.InnerException);
            }
        }
        [TestCase("duplicate")][TestCase("extra")][TestCase("missing")][TestCase("negative")][TestCase("unsafe")][TestCase("float")]
        [TestCase("string-number")][TestCase("trailing")][TestCase("depth")][TestCase("oversize")][TestCase("html")]
        [TestCase("room")][TestCase("absent-self")][TestCase("owner")][TestCase("world-role")][TestCase("world-threshold")]
        [TestCase("world-order")][TestCase("duplicate-member")][TestCase("avatar")][TestCase("unknown-author")]
        [TestCase("blocked-author")][TestCase("message-order")][TestCase("too-many-messages")][TestCase("too-many-members")]
        [TestCase("too-many-world")][TestCase("message-control")][TestCase("duplicate-message")]
        public void InvalidOrPrivateProjectionsFailClosed(string kind)
        {
            string b=View(true);
            switch(kind)
            {
                case "duplicate":b=b.Replace("\"balance\":25","\"balance\":25,\"balance\":25");break;
                case "extra":b=b.Replace("\"balance\":25","\"balance\":25,\"email\":\"private\"");break;
                case "missing":b=b.Replace("\"balance\":25,","");break;
                case "negative":b=b.Replace("\"balance\":25","\"balance\":-1");break;
                case "unsafe":b=b.Replace("\"balance\":25","\"balance\":9007199254740992");break;
                case "float":b=b.Replace("\"balance\":25","\"balance\":25.0");break;
                case "string-number":b=b.Replace("\"balance\":25","\"balance\":\"25\"");break;
                case "trailing":b+="{}";break;
                case "depth":b=new string('[',10)+"0"+new string(']',10);break;
                case "oversize":b+=new string(' ',131072);break;
                case "html":b=b.Replace("Jugador","<b>Jugador</b>");break;
                case "room":b=b.Replace(Room,"ugs:private");break;
                case "absent-self":b=b.Replace("\"self\":\"p_self\"","\"self\":\"p_absent\"");break;
                case "owner":b=b.Replace("\"owner\":true","\"owner\":false");break;
                case "world-role":b=b.Replace("\"world\":[]","\"world\":["+Member("p_world",1500)+"]");break;
                case "world-threshold":b=b.Replace("\"world\":[]","\"world\":["+Member("p_world",1499,false)+"]");break;
                case "world-order":b=b.Replace("\"world\":[]","\"world\":["+Member("p_b",1500,false)+","+Member("p_a",1500,false)+"]");break;
                case "duplicate-member":b=b.Replace("\"members\":["+Member()+"]","\"members\":["+Member()+","+Member()+"]");break;
                case "avatar":b=b.Replace("\"avatar\":\"miko\"","\"avatar\":\"unknown\"");break;
                case "unknown-author":b=Messages(b,Message("m_one","p_absent"));break;
                case "blocked-author":b=b.Replace("\"members\":["+Member()+"]","\"members\":["+Member()+","+Member("p_other",99,false,true)+"]");b=Messages(b,Message("m_one","p_other"));break;
                case "message-order":b=Messages(b,Message(time:2)+","+Message("m_two",time:1));break;
                case "too-many-messages":b=Messages(b,string.Join(",",Enumerable.Range(0,41).Select(i=>Message("m_"+i))));break;
                case "too-many-members":b=b.Replace("\"members\":["+Member()+"]","\"members\":["+string.Join(",",Enumerable.Range(0,21).Select(i=>Member("p_"+i)))+"]");break;
                case "too-many-world":b=b.Replace("\"world\":[]","\"world\":["+string.Join(",",Enumerable.Range(0,101).Select(i=>Member("p_"+i,1500,false)))+"]");break;
                case "message-control":b=Messages(b,Message().Replace("Hola","Hola\\nMundo"));break;
                case "duplicate-message":b=Messages(b,Message()+","+Message());break;
            }
            var t=new Transport{Reply=k=>Task.FromResult(Json(b))};using(var c=Client(t))
            {Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.IsNull(c.Last);}
        }
        static string Message(string id="m_one",string author="p_self",long time=1)=>"{\"id\":\""+id+"\",\"author\":\""+author+"\",\"text\":\"Hola\",\"time\":"+time+"}";
        static string Messages(string b,string messages)=>b.Replace("\"messages\":[]","\"messages\":["+messages+"]");
        [Test] public async Task SnapshotArraysAreDefensiveAndRankingAllowsNeutralAvatar()
        {
            string b=Messages(View(true),Message()).Replace("\"world\":[]","\"world\":["+Member("p_world",1500,false).Replace("miko","profile-neutral")+"]");
            var t=new Transport{Reply=k=>Task.FromResult(Json(b))};using(var c=Client(t))
            {
                var s=await Act(c);s.Members[0]=null;s.Messages[0]=null;s.World[0]=null;
                Assert.NotNull(s.Members[0]);Assert.NotNull(s.Messages[0]);Assert.NotNull(s.World[0]);
            }
        }
        [TestCase("cancel")][TestCase("switch")][TestCase("expired")][TestCase("dispose")]
        public async Task LateResponsesCannotEscapeRetiredSessions(string stage)
        {
            var t=new Transport();var id=new Identity();var reply=new TaskCompletionSource<OnlineAuthorityResponse>();
            t.Reply=k=>reply.Task;
            using(var stop=new CancellationTokenSource())using(var c=Client(t,id))
            {
                var pending=Act(c,cancel:stop.Token);
                if(stage=="cancel")stop.Cancel();if(stage=="switch")id.PlayerId="Red";if(stage=="expired")id.Token="";if(stage=="dispose")c.Dispose();
                reply.SetResult(Json(View()));
                if(stage=="cancel"||stage=="dispose")Assert.CatchAsync<OperationCanceledException>(async()=>await pending);
                else Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await pending);
                Assert.IsNull(c.Last);await Task.CompletedTask;
            }
        }
        [Test] public async Task SelfChangesRollbackAndWrongRoomDoNotReplaceTheAcceptedFence()
        {
            var t=new Transport();using(var c=Client(t))
            {
                await Act(c);
                foreach(string invalid in new[]{View(revision:11),View().Replace("p_self","p_other"),View(true).Replace(Room,"ZZZZZZZZ22")})
                {
                    t.Reply=k=>Task.FromResult(Json(invalid));
                    Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"join",room:Room));
                }
                t.Reply=k=>Task.FromResult(Json(View(true)));Assert.AreEqual("p_self",(await Act(c,"join",room:Room)).Self);
            }
        }
        [Test] public void InvalidRequestsDoNotReachTransport()
        {
            var t=new Transport();using(var c=Client(t))
            {
                Assert.Throws<ArgumentException>(()=>Act(c,"award"));Assert.Throws<ArgumentException>(()=>Act(c,request:"UPPER"));
                Assert.Throws<ArgumentException>(()=>Act(c,room:Room));Assert.Throws<ArgumentException>(()=>Act(c,"join",room:"old"));
                Assert.Throws<ArgumentException>(()=>Act(c,"create",text:"ok"));Assert.Throws<ArgumentException>(()=>Act(c,"send",room:Room,text:"<b>x</b>"));
                Assert.Throws<ArgumentException>(()=>Act(c,"send",room:Room,text:"hello\nworld"));Assert.Throws<ArgumentException>(()=>Act(c,"rules",room:Room,text:"wrong"));
                Assert.Throws<ArgumentException>(()=>Act(c,"block",room:Room,target:"ugs:private"));Assert.Throws<ArgumentException>(()=>Act(c,flag:9));
                Assert.Throws<ArgumentException>(()=>Act(c,revision:12));Assert.IsEmpty(t.Bodies);
            }
        }
        [Test] public async Task ConcurrentMutationsAreSerializedAndPreCanceledCallsDoNotReserveKeys()
        {
            var t=new Transport();var release=new TaskCompletionSource<OnlineAuthorityResponse>();t.Reply=k=>release.Task;
            using(var c=Client(t))using(var stop=new CancellationTokenSource())
            {
                stop.Cancel();Assert.CatchAsync<OperationCanceledException>(async()=>await Act(c,"create",text:"Cancelada",revision:12,cancel:stop.Token));
                var first=Act(c,"create",text:"Plaza de prueba",revision:12);
                var second=Act(c,"create",text:"Plaza de prueba",revision:12);
                Assert.AreEqual(1,t.Bodies.Count);release.SetResult(Json(View(true,13,20)));
                await Task.WhenAll(first,second);Assert.AreEqual(2,t.Bodies.Count);Assert.AreEqual(t.Bodies[0],t.Bodies[1]);
            }
        }
        [Test] public async Task MutationIntentCapacityIsBoundedAndExistingRetriesStillWork()
        {
            var t=new Transport();using(var c=Client(t))
            {
                // Failed replies still retain intent fingerprints; no unknown outcome is silently forgotten.
                t.Reply=k=>throw new IOException("fixture");
                for(int i=0;i<1024;i++)
                {
                    string request=i.ToString("x32");
                    var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",request,text:"Plaza de prueba",revision:12));
                    Assert.AreEqual("canonical-transport-unavailable",f.Code);
                }
                var full=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",text:"Plaza de prueba",revision:12));
                Assert.AreEqual("plaza-intent-capacity",full.Code);Assert.AreEqual(1024,t.Bodies.Count);
                t.Reply=k=>Task.FromResult(Json(View(true,13,20)));
                Assert.AreEqual(20,(await Act(c,"create",new string('0',32),text:"Plaza de prueba",revision:12)).Balance);
                Assert.AreEqual(1025,t.Bodies.Count);
                Assert.AreEqual(13,(await Act(c)).Revision); // Reads remain available at capacity.
            }
        }
        [Test] public async Task SingleLineUnicodeIsAcceptedAndMalformedRequestedNamesUseFallback()
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(Messages(View(true),Message().Replace("Hola","¡Hola 🐒!"))))};
            using(var c=Client(t))
            {
                var s=await c.PlazaAsync("send",Request,Room,"<b>nombre</b>","miko","¡Hola 🐒!","",0,0);
                Assert.AreEqual("¡Hola 🐒!",s.Messages.Single().Text);Assert.That(t.Bodies.Single(),Does.Contain("\"name\":\"Jugador\""));
            }
        }
#if UNITY_EDITOR
        [Test] public async Task PlazaViewChecksTheFullCanonicalBaselineWithoutApplyingItsWallet()
        {
            string profile="{\"schema\":1,\"userId\":\"ugs:Blue\",\"catalogueSha256\":\""+new string('a',64)+
                "\",\"revision\":12,\"trophies\":100,\"highestTrophies\":100,\"earthkens\":25,\"sunkens\":30,\"earnedSaturnkens\":25,"+
                "\"inventory\":{\"characterIds\":[\"miko\",\"unit0\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}},"+
                "\"progress\":{\"level\":1,\"experience\":0,\"unlocks\":[],\"completedMatches\":[]},\"selectedLoadout\":null,"+
                "\"migration\":{\"source\":\"owner-approved-legacy\",\"proposalSha256\":\""+new string('b',64)+"\"},\"receipt\":null}";
            var t=new Transport{Reply=k=>Task.FromResult(Json(profile))};using(var c=Client(t))
            {
                var canonical=await c.ReadProgressAsync();
                foreach(string invalid in new[]{View(balance:24),View(revision:11)})
                {
                    t.Reply=k=>Task.FromResult(Json(invalid));Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));
                    Assert.AreSame(canonical,c.Last);
                }
                t.Reply=k=>Task.FromResult(Json(View(revision:13,balance:20)));
                Assert.AreEqual(20,(await Act(c)).Balance);Assert.AreSame(canonical,c.Last);Assert.AreEqual(25,c.Last.EarnedSaturnkens);
            }
        }
#endif
        [TestCase("null")][TestCase("content")][TestCase("redirect")][TestCase("error-extra")]
        public void InvalidHttpResponsesAreRejected(string kind)
        {
            var response=Json(View());if(kind=="null")response=null;if(kind=="content")response.ContentType="text/plain";if(kind=="redirect")response.Status=302;
            if(kind=="error-extra")response=Json("{\"error\":\"plaza_rate\",\"token\":\""+Secret+"\"}",429);
            var t=new Transport{Reply=k=>Task.FromResult(response)};using(var c=Client(t))Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));
        }
    }
}
