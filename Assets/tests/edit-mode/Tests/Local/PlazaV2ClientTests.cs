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
    public sealed class PlazaV2ClientTests
    {
        const string Request="0123456789abcdef0123456789abcdef",Room="ABCDEFGH23",Group="g_0123456789abcdef0123456789abcdef";
        sealed class Identity:IOnlineMatchResolverIdentity
        {
            public string PlayerId{get;set;}="Blue";
            public Task<string> AccessTokenAsync(CancellationToken c){c.ThrowIfCancellationRequested();return Task.FromResult("fixture-token");}
        }
        sealed class Transport:IOnlineAuthorityTransport
        {
            internal readonly List<string> Bodies=new List<string>();
            internal Func<CancellationToken,Task<OnlineAuthorityResponse>> Reply=k=>Task.FromResult(Json(View()));
            public Task<OnlineAuthorityResponse> PostAsync(string url,string token,string body,int limit,CancellationToken c)
            {Assert.AreEqual("https://fixture.invalid/v2/match/plaza",url);Assert.AreEqual(131072,limit);Bodies.Add(body);return Reply(c);}
            public Task<IOnlineAuthoritySocket> ConnectAsync(string u,string t,CancellationToken c)=>throw new AssertionException("No sockets");
        }
        static OnlineCanonicalProfileClient Client(Transport t,Identity id=null)
        {
            var units=new List<OnlineCanonicalUnit>{new OnlineCanonicalUnit("miko",true,Array.Empty<string>())};
            units.AddRange(Enumerable.Range(0,43).Select(i=>new OnlineCanonicalUnit("unit"+i,false,Array.Empty<string>())));
            return new OnlineCanonicalProfileClient("https://fixture.invalid",id??new Identity(),new OnlineCanonicalCatalogue(new string('a',64),units),t);
        }
        static OnlineAuthorityResponse Json(string body,int status=200)=>new OnlineAuthorityResponse{Status=status,ContentType="application/json",Body=body};
        [Test] public async Task PlazaSignalNeverHoldsTheWriterAndOnlyAcceptsAChangeBit()
        {
            var held=new TaskCompletionSource<OnlineAuthorityResponse>();
            var t=new Transport{Reply=k=>held.Task};
            using(var c=Client(t))
            {
                var signal=c.WatchPlazaAsync(Room,"",default);
                var body=t.Bodies.Single();
                StringAssert.Contains("\"action\":\"watch\"",body);
                StringAssert.Contains("\"room\":\"ABCDEFGH23\",\"name\":\"\",\"avatar\":\"profile-neutral\",\"text\":\"\"",body);
                Assert.False(signal.IsCompleted);
                t.Reply=k=>Task.FromResult(Json(View(true,accepted:true)));
                var write=Act(c,"send",room:Room,text:"Hola");
                Assert.IsTrue(write.IsCompleted,"a wait may not stall chat or wallet writes");
                Assert.AreEqual(Room,(await write).Room);
                held.SetResult(Json("{\"changed\":true}"));Assert.IsTrue(await signal);
                foreach(var bad in new[]{"{}","{\"changed\":0}","{\"changed\":true,\"name\":\"otro\"}",View(true)})
                {
                    t.Reply=k=>Task.FromResult(Json(bad));
                    Assert.CatchAsync<Exception>(async()=>await c.WatchPlazaAsync(Room,"",default));
                }
                int count=t.Bodies.Count;
                var cancel=new CancellationTokenSource();cancel.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async()=>await c.WatchPlazaAsync(Room,"",cancel.Token));
                Assert.ThrowsAsync<ArgumentException>(async()=>await c.WatchPlazaAsync(Room,"<otro>",default));
                Assert.AreEqual(count,t.Bodies.Count);cancel.Dispose();
            }
        }
        const string NameReply="{\"self\":\"p_self\",\"name\":\"Player One\",\"chosen\":false,\"free\":true,\"balance\":105,\"revision\":10}";
        [Test] public async Task Qa47TakenNameRetainsTheFreeQuote()
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(NameReply))};
            using(var c=Client(t))
            {
                var quote=await c.NameViewAsync("Player One",default);
                t.Reply=k=>Task.FromResult(new OnlineAuthorityResponse{Status=409,ContentType="application/json",Body="{\"error\":\"plaza_name_taken\"}"});
                var fault=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.RenameAsync(quote,"Ben",false,default));
                Assert.AreEqual("plaza_name_taken",fault.Code);
                Assert.IsTrue(quote.Free);
                Assert.AreEqual(105,quote.Balance);
                Assert.AreEqual(10,quote.Revision);
            }
        }
        [Test] public async Task NameChoiceAndFreeRenameCannotAuthorizeLaterCharges()
        {
            string reply=NameReply;
            var t=new Transport{Reply=k=>Task.FromResult(Json(reply))};
            using(var c=Client(t))
            {
                var first=await c.NameViewAsync("<anon>",default);
                Assert.IsFalse(first.Chosen);Assert.IsTrue(first.Free);
                StringAssert.StartsWith("{\"action\":\"nameView\"",t.Bodies.Single());
                StringAssert.EndsWith("\"name\":\"Player One\",\"avatar\":\"profile-neutral\",\"text\":\"\",\"target\":\"\",\"flag\":0,\"revision\":0}",t.Bodies.Single());
                Assert.Throws<ArgumentException>(()=>c.RenameAsync(first,"Player One",false,default));
                Assert.Throws<ArgumentException>(()=>c.RenameAsync(first,"Fafo",true,default));
                Assert.Throws<ArgumentException>(()=>c.RenameAsync(first,"<b>",false,default));
                Assert.AreEqual("Álvaro Sol",PlayerNameState.Clean("  A\u0301lvaro   Sol "));
                reply=reply.Replace("Player One","Fafo").Replace("false","true").Replace(":10}",":11}");
                var next=await c.RenameAsync(first,"Fafo",false,default);
                Assert.IsTrue(next.Free);Assert.IsTrue(next.Chosen);Assert.AreEqual(105,next.Balance);
                StringAssert.Contains("\"action\":\"rename\"",t.Bodies.Last());
                reply=reply.Replace("Fafo","Norte").Replace("\"free\":true","\"free\":false").Replace(":11}",":12}");
                var paid=await c.RenameAsync(next,"Norte",false,default);
                StringAssert.EndsWith("\"flag\":0,\"revision\":11}",t.Bodies.Last());
                Assert.IsFalse(paid.Free);Assert.AreEqual(105,paid.Balance);
                Assert.Throws<ArgumentException>(()=>c.RenameAsync(paid,"Sol",false,default));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.RenameAsync(next,"Otro",false,default));
                Assert.AreEqual(3,t.Bodies.Count);
                reply=reply.Replace("Norte","Sol").Replace("105","5").Replace(":12}",":13}");
                var end=await c.RenameAsync(paid,"Sol",true,default);
                Assert.AreEqual(5,end.Balance);Assert.AreEqual(13,end.Revision);
                StringAssert.EndsWith("\"flag\":1,\"revision\":12}",t.Bodies.Last());
                Assert.Throws<ArgumentException>(()=>c.RenameAsync(end,"Otro",true,default));
                Assert.AreEqual(4,t.Bodies.Count);
            }
        }
        [Test] public async Task PlayerNameRejectsInvalidQuoteReceiptAndExpiredIdentity()
        {
            string reply=NameReply;var t=new Transport{Reply=k=>Task.FromResult(Json(reply))};
            var identity=new Identity();
            using(var c=Client(t,identity))
            {
                var quote=await c.NameViewAsync("Player One",default);
                foreach(var bad in new[]{NameReply.Replace("p_self","p_other"),NameReply.Replace("true","false"),
                    NameReply.Replace("105","-1"),NameReply.Replace("Player One","<b>"),View(),NameReply.Replace("10}","9}")})
                {
                    reply=bad;
                    Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.NameViewAsync("Player One",default));
                }
                reply=NameReply.Replace("Player One","Fafo").Replace("false","true").Replace(":10}",":11}").Replace("105","5");
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.RenameAsync(quote,"Fafo",false,default));
                int calls=t.Bodies.Count;
                identity.PlayerId="Other";
                Assert.CatchAsync<Exception>(async()=>await c.NameViewAsync("Player One",default));
                Assert.AreEqual(calls,t.Bodies.Count);
            }
        }
        [Test] public async Task PlazaRetitleUsesOnlyTheCurrentRoomAndPolicy()
        {
            string reply=View(true,policyRevision:44).Replace("La Arboleda","Las Hojas");
            var t=new Transport{Reply=k=>Task.FromResult(Json(reply))};
            using(var c=Client(t))
            {
                var data=await Act(c,"retitle",room:Room,text:"Las Hojas",revision:43);
                Assert.AreEqual("Las Hojas",data.Title);
                StringAssert.Contains("\"revision\":43",t.Bodies.Single());
                StringAssert.Contains("\"events\":true",t.Bodies.Single());
            }
        }
        static string Member(string id="p_self",long trophies=100,bool owner=true,bool blocked=false)=>
            "{\"id\":\""+id+"\",\"name\":\"Jugador\",\"avatar\":\"miko\",\"trophies\":"+trophies+",\"owner\":"+(owner?"true":"false")+",\"blocked\":"+(blocked?"true":"false")+"}";
        static string RoleMember(string id="p_self",long trophies=100,bool owner=true,string role=null)=>
            Member(id,trophies,owner).TrimEnd('}')+",\"role\":\""+(role??(owner?"owner":"member"))+"\"}";
        static string WithRoles(string members)=>System.Text.RegularExpressions.Regex.Replace(members,
            "\"owner\":(true|false),\"blocked\":(true|false)}",m=>m.Value.TrimEnd('}')+",\"role\":\""+(m.Groups[1].Value=="true"?"owner":"member")+"\"}");
        static string Listing(string id=Group,string access="open",bool pending=false,string members=null,long total=100,string description="Bienvenidos",long minimum=0)=>
            "{\"id\":\""+id+"\",\"title\":\"La Arboleda\",\"flag\":3,\"access\":\""+access+"\",\"total\":"+total+
            ",\"ticket\":"+(pending?"87":"0")+",\"pending\":"+(pending?"true":"false")+",\"members\":["+WithRoles(members??Member("p_other"))+"],\"description\":\""+description+"\",\"minimum\":"+minimum+"}";
        static string WithTickets(string requests)
        {
            int ticket=0;
            return System.Text.RegularExpressions.Regex.Replace(requests,"}",m=>",\"ticket\":"+(++ticket)+"}");
        }
        const long EventTime=1799000000123L;
        static string EventId(int index)=>"e_"+index.ToString("x32");
        static string Notice(int index=1,string kind="join",string name="Iván",string by="",long minimum=0,long time=EventTime)=>
            "{\"id\":\""+EventId(index)+"\",\"kind\":\""+kind+"\",\"name\":\""+name+"\",\"by\":\""+by+"\",\"minimum\":"+minimum+",\"time\":"+time+"}";
        static string Message(string id)=>"{\"id\":\""+id+"\",\"author\":\"p_self\",\"text\":\"Hola\",\"time\":"+(EventTime+10)+"}";
        static string View(bool joined=false,string access="open",string directory="",string requests="",string description="Bienvenidos",bool owner=true,string members=null,
            long minimum=0,long? policyRevision=null,bool accepted=false,string events="",string messages="")=>
            "{\"self\":\"p_self\",\"balance\":25,\"revision\":12,\"room\":\""+(joined?Room:"")+"\",\"title\":\""+(joined?"La Arboleda":"")+
            "\",\"flag\":0,\"accepted\":"+(accepted?"true":"false")+",\"members\":["+(joined?WithRoles(members??(owner?Member():Member("p_owner",101)+","+Member(owner:false))):"")+
            "],\"messages\":["+messages+"],\"world\":[],\"access\":\""+(joined?access:"")+"\",\"directory\":["+directory+"],\"requests\":["+WithTickets(requests)+
            "],\"description\":\""+(joined?description:"")+"\",\"minimum\":"+minimum+",\"policyRevision\":"+(policyRevision??(joined?43L:0L))+",\"events\":["+events+"]}";
        static Task<PlazaSnapshot> Act(OnlineCanonicalProfileClient c,string action="view",string request=Request,string room="",string text="",string target="",int flag=0,
            long revision=0,CancellationToken cancel=default,string description="")=>c.PlazaV2Async(action,request,room,"Jugador","miko",text,target,flag,action=="approve"||action=="reject"||action=="withdraw"?87:revision,cancel,description);

        [Test] public async Task GlobalRankingDoesNotReadPlazaOrRequireMembership()
        {
            string reply="{\"self\":\"p_self\",\"world\":["+Member("p_self",1500,false)+"]}";
            var t=new Transport{Reply=k=>Task.FromResult(Json(reply))};
            using(var c=Client(t))
            {
                var data=await c.GlobalStandingsAsync("Jugador","miko",default);
                Assert.AreEqual("p_self",data.Self);Assert.AreEqual(1500,data.Entries.Single().Trophies);
                string body=t.Bodies.Single();
                StringAssert.StartsWith("{\"action\":\"leaderboard\",\"requestId\":\"",body);
                StringAssert.EndsWith("\",\"room\":\"\",\"name\":\"Jugador\",\"avatar\":\"miko\",\"text\":\"\",\"target\":\"\",\"flag\":0,\"revision\":0}",body);
                Assert.IsNull(c.Last);
                var saved=reply;
                foreach(var invalid in new[]{saved.Replace("1500","1499"),saved.Replace("\"owner\":false","\"owner\":true"),
                    saved.Replace("p_self","p_other"),View(),saved.Replace("\"world\":","\"room\":\"secret\",\"world\":")})
                {
                    reply=invalid;
                    Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.GlobalStandingsAsync("Jugador","miko",default));
                }
                Assert.IsNull(c.Last);
            }
        }
        [Test] public void ApprovalAndWithdrawalRejectMissingTicketBeforeNetwork()
        {
            var t=new Transport();using(var c=Client(t))
            {
                foreach(var a in new[]{"approve","reject","withdraw"})
                    Assert.Throws<ArgumentException>(()=>c.PlazaV2Async(a,Request,a=="withdraw"?"":Room,"Jugador","miko","",a=="withdraw"?Group:"p_other",0,0));
                Assert.IsEmpty(t.Bodies);
            }
        }
        [Test] public async Task ApplicationTicketIsVisibleOnlyDuringPendingApplication()
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(directory:Listing(access:"request",pending:true))))};
            using(var c=Client(t))
            {
                Assert.AreEqual(87,(await Act(c)).Directory.Single().Ticket);
                t.Reply=k=>Task.FromResult(Json(View(true,"request",requests:Member("p_a",150,false))));
                Assert.AreEqual(1,(await Act(c)).Requests.Single().Ticket);
                t.Reply=k=>Task.FromResult(Json(View(directory:Listing()).Replace("\"ticket\":0","\"ticket\":5")));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));
            }
        }
        [Test] public async Task ViewAddsDirectoryRolesAndSettingsAndKeepsWalletReadOnly()
        {
            var t=new Transport();using(var c=Client(t))
            {
                var s=await Act(c);Assert.IsNull(c.Last);Assert.AreEqual("",s.Description);
                Assert.AreEqual(0,s.Minimum);Assert.AreEqual(0,s.PolicyRevision);Assert.IsEmpty(s.Events);
                Assert.AreEqual("{\"action\":\"view\",\"requestId\":\""+Request+"\",\"room\":\"\",\"name\":\"Jugador\",\"avatar\":\"miko\",\"text\":\"\",\"target\":\"\",\"flag\":0,\"revision\":0,\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true}",t.Bodies.Single());
            }
        }
        [TestCase("")][TestCase("open")][TestCase("code")][TestCase("request")]
        public async Task CreateAlwaysSendsDescriptionAfterDirectoryWithOptionalMode(string mode)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(true,mode==""?"code":mode)))};using(var c=Client(t))
            {
                await Act(c,"create",text:"La Arboleda",target:mode,flag:3,revision:12);
                Assert.That(t.Bodies.Single(),Does.EndWith(",\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true,\"description\":\"\"}"));
                Assert.That(t.Bodies.Single(),Does.Contain("\"target\":\""+mode+"\",\"flag\":3,\"revision\":12"));
            }
        }
        [Test] public async Task UnicodeDescriptionIsIncludedInExactRetryAndCannotChangeAfterLostReply()
        {
            var t=new Transport{Reply=k=>throw new IOException("fixture")};using(var c=Client(t))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",text:"La Arboleda",target:"open",revision:12,description:"¡Hola 🐒!"));
                t.Reply=k=>Task.FromResult(Json(View(true,description:"¡Hola 🐒!")));
                Assert.AreEqual("¡Hola 🐒!",(await Act(c,"create",text:"La Arboleda",target:"open",revision:12,description:"¡Hola 🐒!")).Description);
                Assert.AreEqual(t.Bodies[0],t.Bodies[1]);
                var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",text:"La Arboleda",target:"open",revision:12,description:"Otra"));
                Assert.AreEqual("plaza-idempotency-conflict",f.Code);Assert.AreEqual(2,t.Bodies.Count);
            }
        }
        [TestCase("enter")][TestCase("apply")][TestCase("withdraw")]
        public async Task PublicActionsHaveEmptyInputRoomAndOnlyEnterReturnsAnAssignedRoom(string action)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(action=="enter")))};using(var c=Client(t))
            {
                var s=await Act(c,action,target:Group);Assert.AreEqual(action=="enter"?Room:"",s.Room);Assert.IsEmpty(s.Directory);Assert.IsEmpty(s.Requests);
                Assert.That(t.Bodies.Single(),Does.EndWith(",\"revision\":"+(action=="withdraw"?87:0)+",\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true}"));
            }
        }
        [TestCase("approve","p_other","")][TestCase("reject","p_other","")]
        [TestCase("access","request","")][TestCase("describe","","Nueva descripción")][TestCase("describe","","")]
        [TestCase("join","","")][TestCase("leave","","")][TestCase("rules","","plaza-rules-1")]
        [TestCase("send","","Hola")][TestCase("flag","","")][TestCase("block","p_other","")]
        [TestCase("unblock","p_other","")][TestCase("report","m_other","")][TestCase("remove","m_other","")][TestCase("kick","p_other","")]
        [TestCase("deputy","p_other","")][TestCase("veteran","p_other","")][TestCase("member","p_other","")]
        [TestCase("minimum","","0")][TestCase("minimum","","9999999")]
        public async Task MemberActionsUseOwnRoomAndNeverSendDescriptionKey(string action,string target,string text)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(action!="leave")))};using(var c=Client(t))
            {
                bool policy=action=="access"||action=="minimum"||action=="deputy"||action=="veteran"||action=="member";
                long revision=policy?42:0;
                await Act(c,action,room:Room,text:text,target:target,revision:revision);
                Assert.That(t.Bodies.Single(),Does.Not.Contain("\"description\""));
                long expected=action=="approve"||action=="reject"?87:revision;
                Assert.That(t.Bodies.Single(),Does.EndWith(",\"revision\":"+expected+",\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true}"));
            }
        }
        [Test] public async Task DirectoryMayBeUnsortedWhileMembersAndRequestsUseTrophiesThenOrdinalId()
        {
            string group2="g_ffffffffffffffffffffffffffffffff";
            string sorted=Member("p_z",200)+","+Member("p_a",100,false)+","+Member("p_b",100,false);
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(directory:Listing(group2,members:sorted,total:400)+","+Listing())))};
            using(var c=Client(t))
            {
                var s=await Act(c);Assert.AreEqual(group2,s.Directory[0].Id);Assert.AreEqual(400,s.Directory[0].Total);
                Assert.AreEqual("p_a",s.Directory[0].Members[1].Id);
                t.Reply=k=>Task.FromResult(Json(View(true,"request",requests:Member("p_a",150,false)+","+Member("p_b",150,false))));
                Assert.AreEqual(2,(await Act(c)).Requests.Length);
            }
        }
        [Test] public async Task NewAndExistingArraysAreDefensiveAtConstructionAndRead()
        {
            var m=new PlazaMember("p_self","Jugador","miko",100,true,false);var members=new[]{m};
            var listing=new PlazaListing(Group,"La Arboleda",0,"open",100,false,members,"Descripción");var listings=new[]{listing};
            var s=new PlazaSnapshot("p_self",25,12,"","",0,false,members,Array.Empty<PlazaMessage>(),members,"",listings,members,"Descripción");
            members[0]=null;listings[0]=null;s.Members[0]=null;s.World[0]=null;s.Directory[0]=null;s.Requests[0]=null;listing.Members[0]=null;
            Assert.AreSame(m,s.Members[0]);Assert.AreSame(m,s.World[0]);Assert.AreSame(m,s.Requests[0]);Assert.AreSame(listing,s.Directory[0]);Assert.AreSame(m,listing.Members[0]);
            Assert.AreEqual("Descripción",s.Description);Assert.AreEqual("Descripción",listing.Description);
            Assert.AreEqual(0,s.Minimum);Assert.AreEqual(0,s.PolicyRevision);Assert.AreEqual(0,listing.Minimum);
            var old=new PlazaSnapshot("p_self",0,0,"","",0,false,Array.Empty<PlazaMember>(),Array.Empty<PlazaMessage>(),Array.Empty<PlazaMember>());
            Assert.IsEmpty(old.Directory);Assert.IsEmpty(old.Requests);Assert.IsEmpty(old.Events);
            Assert.AreEqual("",old.Access);Assert.AreEqual("",old.Description);await Task.CompletedTask;
        }

        [Test] public async Task V1ReaderAndPreviousConstructorsInferOwnerOrMember()
        {
            Assert.AreEqual("owner",new PlazaMember("p_owner","Jugador","miko",100,true,false).Role);
            Assert.AreEqual("member",new PlazaMember("p_other","Jugador","miko",100,false,false,9).Role);
            Assert.AreEqual("deputy",new PlazaMember("p_other","Jugador","miko",100,false,false,0,"deputy").Role);
            string body=View(true).Replace(",\"role\":\"owner\"","")
                .Replace(",\"access\":\"open\",\"directory\":[],\"requests\":[],\"description\":\"Bienvenidos\",\"minimum\":0,\"policyRevision\":43,\"events\":[]","");
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {
                var s=await c.PlazaAsync("view",Request,"","Jugador","miko","","",0,0);
                Assert.AreEqual("owner",s.Members.Single().Role);
                Assert.AreEqual(0,s.Minimum);Assert.AreEqual(0,s.PolicyRevision);
                Assert.IsEmpty(s.Events);Assert.That(t.Bodies.Single(),Does.Not.Contain("\"events\""));
                Assert.That(t.Bodies.Single(),Does.Not.Contain("\"settings\""));
                Assert.That(t.Bodies.Single(),Does.Not.Contain("\"roles\""));Assert.IsNull(c.Last);
                t.Reply=k=>Task.FromResult(Json(body.Replace("\"world\":[]","\"world\":[],\"events\":[]")));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.PlazaAsync("view",Request,"","Jugador","miko","","",0,0));
            }
        }
        [Test] public async Task EventsHaveTheirOwnChronologyAndKeepHistoricalNamesAfterDeparture()
        {
            string notices=string.Join(",",Notice(),Notice(2,"leave"),Notice(3,"kick","Lía","Álex",time:EventTime+1),
                Notice(4,"below","José 🐒",minimum:1,time:EventTime+1),Notice(5,"below",minimum:9999999,time:EventTime+2));
            string body=View(true,accepted:true,events:notices,messages:Message("m_chat"));
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {
                var s=await Act(c,"rules",room:Room,text:"plaza-rules-1");var events=s.Events;
                Assert.AreEqual("Hola",s.Messages.Single().Text);Assert.AreEqual("p_self",s.Members.Single().Id);
                CollectionAssert.AreEqual(new[]{"join","leave","kick","below","below"},events.Select(e=>e.Kind));
                Assert.AreEqual(EventId(3),events[2].Id);Assert.AreEqual("Lía",events[2].Name);Assert.AreEqual("Álex",events[2].By);
                Assert.AreEqual(EventTime+1,events[2].Time);Assert.AreEqual(0,events[2].Minimum);
                Assert.AreEqual("José 🐒",events[3].Name);Assert.AreEqual("",events[3].By);Assert.AreEqual(1,events[3].Minimum);
                Assert.AreEqual(9999999,events[4].Minimum);Assert.IsNull(c.Last);
            }
        }
        [Test] public async Task EventsAreBoundedAndOrderedIndependentlyFromMessages()
        {
            string notices=string.Join(",",Enumerable.Range(1,24).Select(i=>Notice(i,time:EventTime+i)));
            string body=View(true,accepted:true,events:notices);
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {
                var s=await Act(c);Assert.AreEqual(24,s.Events.Length);Assert.IsEmpty(s.Messages);
                Assert.AreEqual(EventId(24),s.Events.Last().Id);
            }
            AssertBadProjection(View(true,accepted:true,events:notices+","+Notice(25,time:EventTime+25)));
            AssertBadProjection(View(true,accepted:true,events:Notice(1,time:EventTime+1)+","+Notice(2)));
            AssertBadProjection(View(true,accepted:true,events:Notice()+","+Notice(1,"leave")));
            AssertBadProjection(View(true,accepted:true,events:Notice(),messages:Message(EventId(1))));
        }
        [Test] public void EventsArrayIsMandatoryAndPrivateToMembersWhoAcceptedChatRules()
        {
            const string field=",\"events\":[]";
            foreach(string body in new[]{View(),View(true),View(true,accepted:true)})
            {
                AssertBadProjection(body.Replace(field,""));
                AssertBadProjection(body.Replace(field,field+field));
                AssertBadProjection(body.Replace(field,",\"events\":null"));
                AssertBadProjection(body.Replace(field,",\"events\":{}"));
            }
            AssertBadProjection(View(events:Notice()));
            AssertBadProjection(View(true,events:Notice()));
            AssertBadProjection(View(directory:Listing().Replace("\"total\":100","\"total\":100"+field)));
            AssertBadProjection(View(true,accepted:true,events:"null"));
            AssertBadProjection(View(true,accepted:true,events:Message("m_chat")));
            AssertBadProjection(View(true,accepted:true,messages:Notice()));
        }
        [TestCase("id")][TestCase("kind")][TestCase("name")][TestCase("by")][TestCase("minimum")][TestCase("time")]
        public void EveryEventFieldIsRequiredExactlyOnce(string key)
        {
            string notice=Notice();
            string field=notice.Trim('{','}').Split(',').Single(part=>part.StartsWith("\""+key+"\":",StringComparison.Ordinal));
            string omit=key=="id"?field+",":","+field;
            foreach(string bad in new[]{notice.Replace(omit,""),notice.Replace(field,field+","+field),notice.Replace(field,"\""+key+"\":null")})
                AssertBadProjection(View(true,accepted:true,events:bad));
        }
        [Test] public void InvalidEventIdentityShapeOrTimeIsRejected()
        {
            string notice=Notice();
            foreach(string id in new[]{"",Group,"E_"+Request,"e_"+Request.ToUpperInvariant(),"e_"+new string('a',31),
                "e_"+new string('a',33),"e_"+new string('g',32)})
                AssertBadProjection(View(true,accepted:true,events:notice.Replace(EventId(1),id)));
            foreach(string time in new[]{"-1","1.5","1e3","true","\"123\"","9007199254740992"})
                AssertBadProjection(View(true,accepted:true,events:notice.Replace(EventTime.ToString(),time)));
            AssertBadProjection(View(true,accepted:true,events:notice.TrimEnd('}')+",\"author\":\"p_self\"}"));
            AssertBadProjection(View(true,accepted:true,events:Notice(kind:"Join")));
            AssertBadProjection(View(true,accepted:true,events:Notice(kind:"message")));
        }
        [Test] public void EventNamesFollowMemberRulesAndOnlyKickMayIdentifyAnActor()
        {
            foreach(string invalid in new[]{""," Ana","Ana ","<b>Ana</b>","\\n","A\\u200bB",new string('a',21)})
            {
                AssertBadProjection(View(true,accepted:true,events:Notice(name:invalid)));
                AssertBadProjection(View(true,accepted:true,events:Notice(kind:"kick",by:invalid)));
            }
            foreach(string kind in new[]{"join","leave","below"})
                AssertBadProjection(View(true,accepted:true,events:Notice(kind:kind,by:"Ana",minimum:kind=="below"?1:0)));
        }
        [Test] public void OnlyBelowCarriesAPositiveIntegerMinimum()
        {
            foreach(string kind in new[]{"join","leave","kick"})
                AssertBadProjection(View(true,accepted:true,events:Notice(kind:kind,by:kind=="kick"?"Ana":"",minimum:1)));
            foreach(string value in new[]{"-1","0","10000000","1.5","1e3","\"1\"","true"})
                AssertBadProjection(View(true,accepted:true,events:Notice(kind:"below").Replace("\"minimum\":0","\"minimum\":"+value)));
        }
        [Test] public void EventsAreDefensiveAndChangesInvalidatePresentationWithoutRosterOrMessageChanges()
        {
            var compare=typeof(LocalGameUI).GetMethod("SamePlazaPresentation",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(compare);
            var me=new PlazaMember("p_self","Yo","miko",80,true,false);
            PlazaSnapshot Snapshot(params PlazaEvent[] events)=>new PlazaSnapshot(me.Id,25,12,Room,"Plaza",0,true,new[]{me},
                Array.Empty<PlazaMessage>(),Array.Empty<PlazaMember>(),"open",policyRevision:43,events:events);
            PlazaEvent Change(int id=1,string kind="join",string name="Ana",string by="",long minimum=0,long time=EventTime)=>
                new PlazaEvent(EventId(id),kind,name,by,minimum,time);
            bool Same(PlazaSnapshot a,PlazaSnapshot b)=>(bool)compare.Invoke(null,new object[]{a,b});
            var first=Change();var input=new[]{first};var s=Snapshot(input);
            input[0]=null;s.Events[0]=null;Assert.AreSame(first,s.Events.Single());
            Assert.IsTrue(Same(s,Snapshot(Change())));Assert.IsFalse(Same(s,Snapshot()));
            foreach(var change in new[]{Change(id:2),Change(kind:"leave"),Change(name:"Eva"),Change(time:EventTime+1)})
                Assert.IsFalse(Same(s,Snapshot(change)));
            Assert.IsFalse(Same(Snapshot(Change(kind:"kick",by:"Eva")),Snapshot(Change(kind:"kick",by:"Lía"))));
            Assert.IsFalse(Same(Snapshot(Change(kind:"below",minimum:10)),Snapshot(Change(kind:"below",minimum:20))));
            Assert.IsFalse(Same(Snapshot(first,Change(id:2)),Snapshot(Change(id:2),first)));
        }
        [TestCase("owner")][TestCase("deputy")][TestCase("veteran")]
        public async Task OnlyLeadershipRolesMayReceiveApplications(string role)
        {
            string roster=role=="owner"?RoleMember():RoleMember("p_owner",101)+","+RoleMember(owner:false,role:role);
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(true,"request",requests:Member("p_applicant",90,false),members:roster)))};
            using(var c=Client(t))
            {
                var s=await Act(c);Assert.AreEqual(role,s.Members.Single(m=>m.Id==s.Self).Role);
                Assert.AreEqual(1,s.Requests.Single().Ticket);Assert.AreEqual("member",s.Requests.Single().Role);Assert.IsNull(c.Last);
            }
        }
        [TestCase("deputy","open")][TestCase("deputy","code")]
        [TestCase("veteran","open")][TestCase("veteran","code")]
        public void LeadershipDoesNotExposeApplicationsOutsideRequestAccess(string role,string access)
        {
            string roster=RoleMember("p_owner",101)+","+RoleMember(owner:false,role:role);
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(true,access,requests:Member("p_applicant",90,false),members:roster)))};
            using(var c=Client(t))
            {Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.IsNull(c.Last);}
        }
        [Test] public async Task OptInStillAcceptsUnchangedWorldMemberSchema()
        {
            string body=View(true).Replace("\"world\":[]","\"world\":["+Member("p_world",1500,false)+"]");
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {
                var s=await Act(c);Assert.AreEqual(1500,s.World.Single().Trophies);
                Assert.AreEqual("member",s.World.Single().Role);Assert.IsNull(c.Last);
            }
        }
        [Test] public void RoleChangesInvalidateOwnAndDirectoryPresentationEquality()
        {
            var compare=typeof(LocalGameUI).GetMethod("SamePlazaPresentation",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(compare);
            var owner=new PlazaMember("p_self","Jugador","miko",100,true,false);
            var member=new PlazaMember("p_other","Jugador","miko",99,false,false);
            foreach(bool directory in new[]{false,true})
            {
                Func<string,PlazaSnapshot> snapshot=role=>
                {
                    var roster=new[]{owner,role==null?member:new PlazaMember("p_other","Jugador","miko",99,false,false,0,role)};
                    return new PlazaSnapshot("p_self",25,12,directory?"":Room,directory?"":"La Arboleda",0,false,
                        directory?Array.Empty<PlazaMember>():roster,Array.Empty<PlazaMessage>(),Array.Empty<PlazaMember>(),directory?"":"open",
                        directory?new[]{new PlazaListing(Group,"La Arboleda",0,"open",199,false,roster)}:null);
                };
                var before=snapshot(null);
                Assert.AreEqual(true,compare.Invoke(null,new object[]{before,snapshot("member")}));
                foreach(var role in new[]{"deputy","veteran"})
                    Assert.AreEqual(false,compare.Invoke(null,new object[]{before,snapshot(role)}));
            }
        }
        [Test] public async Task RolesAreProjectedInOwnGroupAndDirectoryWithOneDeputyAndSeveralVeterans()
        {
            string roster=RoleMember()+","+RoleMember("p_deputy",99,false,"deputy")+","+
                RoleMember("p_vet_a",98,false,"veteran")+","+RoleMember("p_vet_b",97,false,"veteran")+","+RoleMember("p_member",96,false);
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(true,members:roster)))};
            using(var c=Client(t))
            {
                CollectionAssert.AreEqual(new[]{"owner","deputy","veteran","veteran","member"},(await Act(c)).Members.Select(m=>m.Role));
                t.Reply=k=>Task.FromResult(Json(View(directory:Listing(members:roster,total:490))));
                CollectionAssert.AreEqual(new[]{"owner","deputy","veteran","veteran","member"},(await Act(c)).Directory.Single().Members.Select(m=>m.Role));
            }
        }
        [TestCase(false,"missing")][TestCase(true,"missing")]
        [TestCase(false,"unknown")][TestCase(true,"unknown")]
        [TestCase(false,"champion")][TestCase(true,"champion")]
        [TestCase(false,"case")][TestCase(true,"case")]
        [TestCase(false,"null")][TestCase(true,"null")]
        [TestCase(false,"number")][TestCase(true,"number")]
        [TestCase(false,"duplicate")][TestCase(true,"duplicate")]
        [TestCase(false,"owner-role")][TestCase(true,"owner-role")]
        [TestCase(false,"member-owner")][TestCase(true,"member-owner")]
        [TestCase(false,"two-deputies")][TestCase(true,"two-deputies")]
        public void InvalidMembershipRolesFailClosedInBothProjections(bool directory,string kind)
        {
            string roster=RoleMember()+","+RoleMember("p_other",99,false);
            switch(kind)
            {
                case "missing":roster=roster.Replace(",\"role\":\"member\"","");break;
                case "unknown":roster=roster.Replace("\"role\":\"member\"","\"role\":\"admin\"");break;
                case "champion":roster=roster.Replace("\"role\":\"member\"","\"role\":\"champion\"");break;
                case "case":roster=roster.Replace("\"role\":\"member\"","\"role\":\"Member\"");break;
                case "null":roster=roster.Replace("\"role\":\"member\"","\"role\":null");break;
                case "number":roster=roster.Replace("\"role\":\"member\"","\"role\":1");break;
                case "duplicate":roster=roster.Replace("\"role\":\"member\"","\"role\":\"member\",\"role\":\"member\"");break;
                case "owner-role":roster=roster.Replace("\"role\":\"owner\"","\"role\":\"member\"");break;
                case "member-owner":roster=roster.Replace("\"role\":\"member\"","\"role\":\"owner\"");break;
                case "two-deputies":roster=RoleMember()+","+RoleMember("p_a",99,false,"deputy")+","+RoleMember("p_b",98,false,"deputy");break;
            }
            // Corrupt the final payload so fixture normalization cannot restore a missing role.
            string valid=RoleMember()+","+RoleMember("p_other",99,false);
            string body=(directory?View(directory:Listing(members:valid,total:kind=="two-deputies"?297:199)):View(true,members:valid)).Replace(valid,roster);
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.AreEqual("invalid-plaza-response",f.Code);Assert.IsNull(c.Last);}
        }
        [TestCase("world")][TestCase("requests")][TestCase("root")][TestCase("listing")]
        public void RoleFieldIsRejectedOutsideMemberships(string location)
        {
            string body=View(true,"request",requests:Member("p_other",99,false));
            if(location=="world")body=body.Replace("\"world\":[]","\"world\":["+RoleMember("p_world",1500,false)+"]");
            if(location=="requests")body=body.Replace("\"ticket\":1}","\"ticket\":1,\"role\":\"member\"}");
            if(location=="root")body=body.Replace("\"balance\":25","\"balance\":25,\"role\":\"owner\"");
            if(location=="listing")body=View(directory:Listing()).Replace("\"total\":100","\"total\":100,\"role\":\"owner\"");
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.IsNull(c.Last);}
        }
        [TestCase("deputy")][TestCase("veteran")][TestCase("member")]
        public async Task AssigningRolesUsesPolicyRevisionAndExactRetryWithoutWalletWrites(string action)
        {
            var t=new Transport{Reply=k=>throw new IOException("fixture")};using(var c=Client(t))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,action,room:Room,target:"p_other",revision:42));
                t.Reply=k=>Task.FromResult(Json(View(true,members:RoleMember()+","+RoleMember("p_other",99,false,action))));
                Assert.AreEqual(action,(await Act(c,action,room:Room,target:"p_other",revision:42)).Members[1].Role);
                string body=t.Bodies[0];Assert.AreEqual(body,t.Bodies[1]);
                Assert.AreEqual("{\"action\":\""+action+"\",\"requestId\":\""+Request+"\",\"room\":\""+Room+
                    "\",\"name\":\"Jugador\",\"avatar\":\"miko\",\"text\":\"\",\"target\":\"p_other\",\"flag\":0,\"revision\":42,\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true}",body);
                var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,action,room:Room,target:"p_new",revision:42));
                Assert.AreEqual("plaza-idempotency-conflict",f.Code);Assert.AreEqual(2,t.Bodies.Count);Assert.IsNull(c.Last);
            }
        }
        [TestCase("deputy")][TestCase("veteran")][TestCase("member")]
        public void InvalidRoleAssignmentsFailBeforeTransport(string action)
        {
            var t=new Transport();using(var c=Client(t))
            {
                Assert.Throws<ArgumentException>(()=>Act(c,action,target:"p_other",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,target:"bad!",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,target:"p_other",text:"x",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,target:"p_other",flag:1,revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,target:"p_other",revision:0));
                Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,target:"p_other",description:"x",revision:42));
                Assert.IsEmpty(t.Bodies);
            }
        }

        [Test] public async Task MinimumAppliesToAdmissionsWithoutFilteringExistingMembersOrPendingTickets()
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(true,minimum:9999999,policyRevision:9007199254740991L)))};
            using(var c=Client(t))
            {
                var own=await Act(c);
                Assert.AreEqual(9999999,own.Minimum);Assert.AreEqual(9007199254740991L,own.PolicyRevision);
                Assert.AreEqual(100,own.Members.Single().Trophies);Assert.AreEqual(12,own.Revision);
                t.Reply=k=>Task.FromResult(Json(View(directory:Listing(access:"request",pending:true,minimum:9999999))));
                var outside=await Act(c);var listing=outside.Directory.Single();
                Assert.AreEqual(0,outside.Minimum);Assert.AreEqual(0,outside.PolicyRevision);
                Assert.AreEqual(9999999,listing.Minimum);Assert.AreEqual(87,listing.Ticket);Assert.AreEqual(100,listing.Total);
                Assert.AreEqual(87,BoundRevision(outside,"withdraw",Group));Assert.IsNull(c.Last);
            }
        }
        [TestCase("missing")][TestCase("duplicate")][TestCase("null")][TestCase("true")][TestCase("\"100\"")]
        [TestCase("1.5")][TestCase("1e3")][TestCase("-1")][TestCase("10000000")]
        public void InvalidMinimumIsRejectedInOwnRoomAndInEachListing(string token)
        {
            const string minimum=",\"minimum\":111";
            string corrupt=token=="missing"?"":token=="duplicate"?minimum+minimum:",\"minimum\":"+token;
            foreach(var valid in new[]{View(true,minimum:111),View(directory:Listing()+","+Listing("g_"+new string('f',32),minimum:111))})
            {
                StringAssert.Contains(minimum,valid);
                AssertBadProjection(valid.Replace(minimum,corrupt));
            }
        }
        [TestCase("missing")][TestCase("duplicate")][TestCase("null")][TestCase("false")][TestCase("\"43\"")]
        [TestCase("1.5")][TestCase("0")][TestCase("-1")][TestCase("9007199254740992")]
        public void JoinedRoomRequiresPositiveSafePolicyRevision(string token)
        {
            const string revision=",\"policyRevision\":43";
            string corrupt=token=="missing"?"":token=="duplicate"?revision+revision:",\"policyRevision\":"+token;
            AssertBadProjection(View(true).Replace(revision,corrupt));
        }
        [Test] public void PublicRoomRequiresTwoZeroesAndListingsNeverExposeAPolicyRevision()
        {
            AssertBadProjection(View(minimum:1));AssertBadProjection(View(policyRevision:1));
            AssertBadProjection(View().Replace(",\"minimum\":0",""));
            AssertBadProjection(View().Replace(",\"policyRevision\":0",""));
            AssertBadProjection(View(directory:Listing().Replace("\"total\":100","\"total\":100,\"policyRevision\":1")));
        }
        static void AssertBadProjection(string body)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {
                var error=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));
                Assert.AreEqual("invalid-plaza-response",error.Code);Assert.IsNull(c.Last);
            }
        }
        [Test] public void MinimumAcceptsOnlyCanonicalAsciiAndCorrectPolicyEnvelope()
        {
            var t=new Transport();using(var c=Client(t))
            {
                foreach(var bad in new[]{null,"","00","050"," 1","1 ","+1","-1","-0","1.0","1e3","1,000","١","０","10000000","1\n"})
                    Assert.Throws<ArgumentException>(()=>Act(c,"minimum",room:Room,text:bad,revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,"minimum",text:"1",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,"minimum",room:Room,text:"1",target:"p_other",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,"minimum",room:Room,text:"1",flag:1,revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,"minimum",room:Room,text:"1",description:"x",revision:42));
                foreach(long invalid in new[]{-1L,0L,9007199254740992L})
                {
                    Assert.Throws<ArgumentException>(()=>Act(c,"minimum",room:Room,text:"1",revision:invalid));
                    Assert.Throws<ArgumentException>(()=>Act(c,"access",room:Room,target:"open",revision:invalid));
                    foreach(string role in new[]{"member","veteran","deputy"})
                        Assert.Throws<ArgumentException>(()=>Act(c,role,room:Room,target:"p_other",revision:invalid));
                }
                Assert.Throws<ArgumentException>(()=>Act(c,"kick",room:Room,target:"p_other",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,"describe",room:Room,text:"Hola",revision:42));
                Assert.Throws<ArgumentException>(()=>c.PlazaAsync("minimum",Request,Room,"Jugador","miko","50","",0,42));
                Assert.IsEmpty(t.Bodies);
            }
        }
        [Test] public async Task SettingsRetryCannotRebaseOrChangeQuantityUnderSameRequestId()
        {
            var t=new Transport{Reply=k=>throw new IOException("fixture")};using(var c=Client(t))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"minimum",room:Room,text:"250",revision:42));
                t.Reply=k=>Task.FromResult(Json(View(true,minimum:250)));
                var reply=await Act(c,"minimum",room:Room,text:"250",revision:42);
                Assert.AreEqual(250,reply.Minimum);Assert.AreEqual(43,reply.PolicyRevision);Assert.AreEqual(12,reply.Revision);
                Assert.AreEqual(t.Bodies[0],t.Bodies[1]);
                StringAssert.EndsWith("\"text\":\"250\",\"target\":\"\",\"flag\":0,\"revision\":42,\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true}",t.Bodies[0]);
                var conflict=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"minimum",room:Room,text:"250",revision:43));
                Assert.AreEqual("plaza-idempotency-conflict",conflict.Code);
                conflict=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"minimum",room:Room,text:"0",revision:42));
                Assert.AreEqual("plaza-idempotency-conflict",conflict.Code);Assert.AreEqual(2,t.Bodies.Count);Assert.IsNull(c.Last);
            }
        }
        [Test] public void SettingsAdmissionRejectionPreservesPublicCode()
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json("{\"error\":\"plaza_trophies\"}",403))};
            using(var c=Client(t))
            {
                var error=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"enter",target:Group));
                Assert.AreEqual("plaza_trophies",error.Code);Assert.AreEqual(403,error.Status);Assert.IsNull(c.Last);
            }
        }
        static long BoundRevision(PlazaSnapshot snapshot,string action,string target,string expectedError=null)
        {
            var method=typeof(LocalGameUI).GetMethod("PreparePlazaAction",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(method);
            object[] args={snapshot,action,target,0L};
            Assert.AreEqual(expectedError,method.Invoke(null,args),action);
            return (long)args[3];
        }
        [TestCase("owner")][TestCase("deputy")][TestCase("veteran")][TestCase("member")]
        public void SessionUsesTheRightPermissionsAndDistinctPolicyTicketAndWalletRevisions(string role)
        {
            var me=new PlazaMember("p_self","Yo","miko",80,role=="owner",false,role:role);
            var applicant=new PlazaMember("p_applicant","Jugador","miko",120,false,false,ticket:87);
            var group=new PlazaSnapshot(me.Id,25,12,Room,"Plaza",0,true,new[]{me},Array.Empty<PlazaMessage>(),
                Array.Empty<PlazaMember>(),"request",requests:new[]{applicant},minimum:100,policyRevision:43);
            bool owner=role=="owner",manager=owner||role=="deputy",admit=manager||role=="veteran";
            foreach(string a in new[]{"minimum","access"})
                Assert.AreEqual(manager?43:0,BoundRevision(group,a,"",manager?null:"plaza_forbidden"));
            foreach(string a in new[]{"deputy","veteran","member"})
                Assert.AreEqual(owner?43:0,BoundRevision(group,a,"p_other",owner?null:"plaza_forbidden"));
            foreach(string a in new[]{"approve","reject"})
                Assert.AreEqual(admit?87:0,BoundRevision(group,a,applicant.Id,admit?null:"plaza_forbidden"));
            foreach(string a in new[]{"flag","describe","remove","kick"})
                Assert.AreEqual(0,BoundRevision(group,a,"",owner?null:"plaza_forbidden"));
            if(admit)Assert.AreEqual(0,BoundRevision(group,"reject","p_missing","plaza_stale"));
            Assert.AreEqual(0,BoundRevision(group,"send",""));
            var outside=new PlazaSnapshot(me.Id,25,12,"","",0,false,Array.Empty<PlazaMember>(),Array.Empty<PlazaMessage>(),Array.Empty<PlazaMember>());
            Assert.AreEqual(12,BoundRevision(outside,"create",""));
            Assert.AreEqual(0,BoundRevision(outside,"withdraw",Group,"plaza_stale"));
        }
        [Test] public void SettingsInvalidatePresentationEvenWithoutRosterChanges()
        {
            var compare=typeof(LocalGameUI).GetMethod("SamePlazaPresentation",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(compare);
            var me=new PlazaMember("p_self","Yo","miko",80,true,false);
            PlazaSnapshot Own(long minimum,long revision)=>new PlazaSnapshot(me.Id,25,12,Room,"Plaza",0,true,new[]{me},
                Array.Empty<PlazaMessage>(),Array.Empty<PlazaMember>(),"open",minimum:minimum,policyRevision:revision);
            PlazaSnapshot Outside(long minimum)=>new PlazaSnapshot("p_other",25,12,"","",0,false,Array.Empty<PlazaMember>(),
                Array.Empty<PlazaMessage>(),Array.Empty<PlazaMember>(),directory:new[]{new PlazaListing(Group,"Plaza",0,"open",80,false,new[]{me},minimum:minimum)});
            Assert.AreEqual(true,compare.Invoke(null,new object[]{Own(50,43),Own(50,43)}));
            Assert.AreEqual(false,compare.Invoke(null,new object[]{Own(50,43),Own(51,43)}));
            Assert.AreEqual(false,compare.Invoke(null,new object[]{Own(50,43),Own(50,44)}));
            Assert.AreEqual(false,compare.Invoke(null,new object[]{Outside(0),Outside(50)}));
            Assert.AreEqual(0,BoundRevision(Own(0,0),"minimum","","plaza_stale"));
        }
        [Test] public void IntentWindowEndsWellBeforeServerReceiptsExpireEvenAfterClockRollback()
        {
            var current=typeof(OnlineCanonicalProfileClient).GetMethod("PlazaIntentCurrent",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(current);
            const long start=100000000000L,end=start+5*TimeSpan.TicksPerMinute;
            Assert.AreEqual(true,current.Invoke(null,new object[]{start,start+8*TimeSpan.TicksPerSecond}));
            Assert.AreEqual(true,current.Invoke(null,new object[]{start,end-1}));
            Assert.AreEqual(false,current.Invoke(null,new object[]{start,end}));
            Assert.AreEqual(false,current.Invoke(null,new object[]{start,start-1}));
        }

        [TestCase("root-extra")][TestCase("missing-description")][TestCase("duplicate-description")][TestCase("public-room")]
        [TestCase("listing-code")][TestCase("listing-extra")][TestCase("listing-id")][TestCase("listing-id-uppercase")]
        [TestCase("listing-duplicate")][TestCase("listing-total")][TestCase("listing-overflow")][TestCase("listing-empty")]
        [TestCase("listing-no-owner")][TestCase("listing-two-owners")][TestCase("listing-blocked")][TestCase("listing-order")]
        [TestCase("listing-pending-mode")][TestCase("listing-two-pending")][TestCase("listing-description")][TestCase("listing-description-length")]
        [TestCase("listing-missing-description")][TestCase("listing-too-many")][TestCase("requests-public")][TestCase("requests-not-owner")]
        [TestCase("requests-wrong-mode")][TestCase("requests-owner")][TestCase("requests-blocked")][TestCase("requests-member")]
        [TestCase("requests-order")][TestCase("requests-duplicate")][TestCase("requests-too-many")][TestCase("joined-directory")]
        [TestCase("access")][TestCase("public-access")][TestCase("public-description")][TestCase("description-html")][TestCase("description-control")]
        public void MalformedOrPrivateV2ProjectionsFailClosed(string kind)
        {
            string listing=Listing(),body=View(directory:listing);
            switch(kind)
            {
                case "root-extra":body=body.Replace("\"balance\":25","\"balance\":25,\"email\":\"private@example.invalid\"");break;
                case "missing-description":body=View().Replace(",\"description\":\"\"","");break;
                case "duplicate-description":body=View().Replace("\"description\":\"\"","\"description\":\"\",\"description\":\"\"");break;
                case "public-room":body=body.Replace("\"room\":\"\"","\"room\":\""+Room+"\"");break;
                case "listing-code":body=body.Replace("\"id\":\""+Group+"\"","\"id\":\""+Room+"\"");break;
                case "listing-extra":body=body.Replace("\"total\":100","\"room\":\""+Room+"\",\"total\":100");break;
                case "listing-id":body=body.Replace(Group,"ugs:private");break;
                case "listing-id-uppercase":body=body.Replace(Group,Group.ToUpperInvariant());break;
                case "listing-duplicate":body=View(directory:listing+","+listing);break;
                case "listing-total":body=View(directory:Listing(total:101));break;
                case "listing-overflow":body=View(directory:Listing(members:Member("p_a",9007199254740991L)+","+Member("p_b",1,false),total:0));break;
                case "listing-empty":body=View(directory:Listing(members:"",total:0));break;
                case "listing-no-owner":body=View(directory:Listing(members:Member("p_other",100,false)));break;
                case "listing-two-owners":body=View(directory:Listing(members:Member("p_a")+","+Member("p_b"),total:200));break;
                case "listing-blocked":body=View(directory:Listing(members:Member("p_other",100,true,true)));break;
                case "listing-order":body=View(directory:Listing(members:Member("p_b")+","+Member("p_a",100,false),total:200));break;
                case "listing-pending-mode":body=View(directory:Listing(pending:true));break;
                case "listing-two-pending":body=View(directory:Listing(access:"request",pending:true)+","+Listing("g_ffffffffffffffffffffffffffffffff","request",true));break;
                case "listing-description":body=View(directory:Listing(description:"<b>hola</b>"));break;
                case "listing-description-length":body=View(directory:Listing(description:new string('a',121)));break;
                case "listing-missing-description":body=body.Replace(",\"description\":\"Bienvenidos\"","");break;
                case "listing-too-many":body=View(directory:string.Join(",",Enumerable.Range(0,21).Select(i=>Listing("g_"+i.ToString("x32")))));break;
                case "requests-public":body=View(requests:Member("p_other",100,false));break;
                case "requests-not-owner":body=View(true,"request",requests:Member("p_other",100,false),owner:false);break;
                case "requests-wrong-mode":body=View(true,requests:Member("p_other",100,false));break;
                case "requests-owner":body=View(true,"request",requests:Member("p_other"));break;
                case "requests-blocked":body=View(true,"request",requests:Member("p_other",100,false,true));break;
                case "requests-member":body=View(true,"request",requests:Member("p_self",100,false));break;
                case "requests-order":body=View(true,"request",requests:Member("p_b",100,false)+","+Member("p_a",100,false));break;
                case "requests-duplicate":body=View(true,"request",requests:Member("p_other",100,false)+","+Member("p_other",100,false));break;
                case "requests-too-many":body=View(true,"request",requests:string.Join(",",Enumerable.Range(0,21).Select(i=>Member("p_"+i,100-i,false))));break;
                case "joined-directory":body=View(true,directory:listing);break;
                case "access":body=View(true,"friends");break;
                case "public-access":body=View().Replace("\"access\":\"\"","\"access\":\"open\"");break;
                case "public-description":body=View().Replace("\"description\":\"\"","\"description\":\"Private\"");break;
                case "description-html":body=View(true,description:"<b>Hola</b>");break;
                case "description-control":body=View(true,description:"Hola\\nMundo");break;
            }
            var t=new Transport{Reply=k=>Task.FromResult(Json(body))};using(var c=Client(t))
            {var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c));Assert.AreEqual("invalid-plaza-response",f.Code);Assert.IsNull(c.Last);}
        }
        [TestCase("apply")][TestCase("withdraw")]
        public void ApplyingOrWithdrawingCannotReturnPrivateMembershipEvenIfOtherwiseValid(string action)
        {
            var t=new Transport{Reply=k=>Task.FromResult(Json(View(true)))};using(var c=Client(t))
            {Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,action,target:Group));Assert.IsNull(c.Last);}
        }
        [Test] public void EnterMustActuallyJoinAndRoomActionsMustKeepTheirOwnRoom()
        {
            var t=new Transport();using(var c=Client(t))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"enter",target:Group));
                t.Reply=k=>Task.FromResult(Json(View(true).Replace(Room,"ZZZZZZZZ22")));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"approve",request:new string('a',32),room:Room,target:"p_other"));
            }
        }
        [Test] public void InvalidNewRequestsFailBeforeTransport()
        {
            var t=new Transport();using(var c=Client(t))
            {
                foreach(string action in new[]{"enter","apply","withdraw"})
                {
                    Assert.Throws<ArgumentException>(()=>Act(c,action,room:Room,target:Group));
                    Assert.Throws<ArgumentException>(()=>Act(c,action,target:Room));
                    Assert.Throws<ArgumentException>(()=>Act(c,action,target:Group,text:"x"));
                }
                Assert.Throws<ArgumentException>(()=>Act(c,"create",text:"La Arboleda",target:"friends"));
                Assert.Throws<ArgumentException>(()=>Act(c,"access",room:Room,target:"",revision:42));
                Assert.Throws<ArgumentException>(()=>Act(c,"approve",target:"p_other"));
                Assert.Throws<ArgumentException>(()=>Act(c,"describe",room:Room,text:"<b>x</b>"));
                Assert.Throws<ArgumentException>(()=>Act(c,"view",description:"No"));
                Assert.Throws<ArgumentException>(()=>Act(c,"create",text:"La Arboleda",description:new string('a',121)));
                Assert.Throws<ArgumentException>(()=>Act(c,"create",text:"La Arboleda",description:"hola\nMundo"));
                Assert.Throws<ArgumentException>(()=>Act(c,"create",text:"La Arboleda",description:null));
                Assert.Throws<ArgumentException>(()=>Act(c,"apply",target:Group,revision:1));
                Assert.Throws<ArgumentException>(()=>Act(c,"apply",target:Group,flag:1));Assert.IsEmpty(t.Bodies);
            }
        }
        [Test] public async Task V1AndV2CannotShareAConflictingMutationIdAndV2StillHonorsSessionFences()
        {
            var t=new Transport{Reply=k=>throw new IOException("fixture")};using(var c=Client(t))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await c.PlazaAsync("create",Request,"","Jugador","miko","La Arboleda","",0,12));
                var f=Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Act(c,"create",text:"La Arboleda",revision:12));
                Assert.AreEqual("plaza-idempotency-conflict",f.Code);Assert.AreEqual(1,t.Bodies.Count);
            }
            var id=new Identity();var release=new TaskCompletionSource<OnlineAuthorityResponse>();t=new Transport{Reply=k=>release.Task};
            using(var c=Client(t,id))
            {
                var pending=Act(c);id.PlayerId="Red";release.SetResult(Json(View()));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await pending);Assert.IsNull(c.Last);
            }
            await Task.CompletedTask;
        }
    }
}
