using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OnlineCanonicalFastEntryTests
{
    const string Origin="https://fixture.invalid",Protocol="mp-test",Rules="ranked-v5";
    static readonly string Hash=new string('a',64);
    static string Ping=>new JObject{["schema"]=1,["region"]="beta-fixed",["protocol"]=Protocol,["content"]=Hash,["rules"]=Rules}.ToString(Formatting.None);
    sealed class Identity:IOnlineMatchResolverIdentity
    {
        public string PlayerId=>"Blue";public bool Authorized=true;
        public Task<string> AccessTokenAsync(CancellationToken cancel){cancel.ThrowIfCancellationRequested();if(!Authorized)throw new InvalidOperationException("fixture revoked");return Task.FromResult("fixture-token");}
    }
    // Discrete, deterministic RTT scheduler. No sleep, live HTTP or guessed
    // Android timings. Each request completes exactly one supplied RTT later.
    sealed class NetworkClock
    {
        public double Now;readonly SortedDictionary<double,List<Action>> pending=new SortedDictionary<double,List<Action>>();
        public Task Wait(double milliseconds,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();var done=new TaskCompletionSource<bool>();double at=Now+milliseconds;
            if(!pending.TryGetValue(at,out var items))pending.Add(at,items=new List<Action>());
            items.Add(()=>{if(cancel.IsCancellationRequested)done.TrySetCanceled(cancel);else done.TrySetResult(true);});return done.Task;
        }
        public T Finish<T>(Task<T> task)
        {
            for(int steps=0;!task.IsCompleted&&steps<1000;steps++)
            {
                Assert.True(pending.Count>0,"Fixture stalled without a scheduled request");var next=pending.First();pending.Remove(next.Key);Now=next.Key;
                foreach(var complete in next.Value)complete();
            }
            Assert.True(task.IsCompleted,"Fixture exceeded request bound");return task.GetAwaiter().GetResult();
        }
    }
    sealed class Server:IOnlineAuthorityTransport,IOnlineLatencyTransport
    {
        public int Probes,Selections,Activations,Admissions;public long Revision=10,Sequence=1;
        public string State="absent",Selection="null",Lose;public bool ReserveOnQueue=true,ReserveOnStatus;
        public double Now,Rtt=200,ProbeRtt=60;public NetworkClock Clock;public TaskCompletionSource<bool> ProfileGate,ProbeGate;
        public readonly List<string> Calls=new List<string>(),Bodies=new List<string>();readonly Dictionary<string,string> replies=new Dictionary<string,string>();
        public static string Reserved=>"{\"state\":\"reserved\",\"matchId\":\"1234567890abcdef1234567890abcdef\",\"epoch\":\"fixture-epoch\"}";
        string View=>State=="reserved"?Reserved:new JObject{["activationId"]="fixture-activation",["nextSequence"]=Sequence,["state"]=State,["ticketId"]=State=="waiting"?(JToken)"fixture-ticket":JValue.CreateNull(),["expires"]=9999999999999,["room"]=JValue.CreateNull()}.ToString(Formatting.None);
        public async Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string body,int max,CancellationToken cancel)
        {
            var action=url.Substring(url.LastIndexOf('/')+1);Calls.Add(action);
            if(Clock!=null)await Clock.Wait(Rtt,cancel);cancel.ThrowIfCancellationRequested();string result;
            switch(action)
            {
                case "challenge":result=State=="absent"?"{\"contract\":\"rooms-retention-2\",\"nonce\":\"fixture-nonce\",\"expiresAt\":9999999999999}":State=="reserved"?Reserved:"{\"contract\":\"rooms-retention-2\",\"session\":"+View+"}";break;
                case "activate":Activations++;State="idle";Sequence=1;result=View;break;
                case "enter":if(!replies.ContainsKey(body)){Activations++;Sequence=1;}goto case "queue";
                case "queue":Bodies.Add(body);if(!replies.TryGetValue(body,out result)){Admissions++;State=ReserveOnQueue?"reserved":"waiting";Sequence++;result=View;replies.Add(body,result);}break;
                case "progress":if(ProfileGate!=null)await ProfileGate.Task;result=Profile;break;
                case "loadout":
                    var selected=JObject.Parse(body);Selections++;Revision++;Selection=new JObject{["sourceRevision"]=selected["revision"],["selection"]=new JObject{["monsterId"]=selected["monsterId"],["whelpIds"]=selected["whelpIds"],["catalogueSha256"]=Hash}}.ToString(Formatting.None);result=Profile;break;
                case "leave":State="absent";result="{\"state\":\"left\"}";break;
                case "status":if(ReserveOnStatus)State="reserved";result=View;break;
                case "heartbeat":Sequence++;result=View;break;
                default:throw new AssertionException("Unknown fixture action "+action);
            }
            if(Lose==action){Lose=null;throw new InvalidOperationException("fixture lost reply");}
            return new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=result};
        }
        public string Profile=>new JObject{["schema"]=1,["userId"]="ugs:Blue",["catalogueSha256"]=Hash,["revision"]=Revision,["trophies"]=100,["highestTrophies"]=200,["earthkens"]=25,["sunkens"]=30,["earnedSaturnkens"]=5,
            ["inventory"]=new JObject{["characterIds"]=new JArray("bugaloo","tsu"),["abilityAccess"]=new JObject{["unrestricted"]=false,["entries"]=new JArray()}},
            ["progress"]=new JObject{["level"]=2,["experience"]=10,["unlocks"]=new JArray(),["completedMatches"]=new JArray()},["selectedLoadout"]=JToken.Parse(Selection),
            ["migration"]=new JObject{["source"]="owner-approved-legacy",["proposalSha256"]=new string('b',64)},["receipt"]=JValue.CreateNull()}.ToString(Formatting.None);
        public async Task<OnlineLatencySample> MeasureAsync(string url,CancellationToken cancel)
        {
            Probes++;if(Clock!=null)await Clock.Wait(ProbeRtt,cancel);if(ProbeGate!=null)await ProbeGate.Task;cancel.ThrowIfCancellationRequested();
            return new OnlineLatencySample(200,"application/json",Ping,ProbeRtt);
        }
        public Task<IOnlineAuthoritySocket> ConnectAsync(string u,string b,CancellationToken c)=>throw new AssertionException("No socket in entry fixture");
    }
    static OnlineCanonicalCatalogue Catalogue()=>new OnlineCanonicalCatalogue(Hash,new[]{new OnlineCanonicalUnit("bugaloo",true,Array.Empty<string>()),new OnlineCanonicalUnit("tsu",false,Array.Empty<string>())}.Concat(Enumerable.Range(0,42).Select(i=>new OnlineCanonicalUnit("unit"+i,false,Array.Empty<string>()))));
    static OnlineCanonicalDuelSession Session(Server server,Identity identity=null)=>new OnlineCanonicalDuelSession(Origin,identity??new Identity(),Catalogue(),Protocol,Rules,server,server);
    static OnlineCanonicalLatencyProbe Probe(Server server)=>new OnlineCanonicalLatencyProbe(Origin,Protocol,Hash,Rules,server,()=>server.Now);
    static async Task Failure<T>(Task task) where T:Exception{try{await task;}catch(T){return;}throw new AssertionException("Expected "+typeof(T).Name);}

    [Test]public async Task BattleTapRefreshesExpiredLobbyProbeBeforeRecoveryWithoutCreatingATicket()
    {
        var go=new UnityEngine.GameObject("Duel latency fixture");
        var s=new Server();
        try
        {
            var room=go.AddComponent<OnlineRoom>();
            var probe=Probe(s);
            typeof(OnlineRoom).GetField("menuLatency",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(room,probe);
            await probe.MeasurePreparedAsync();Assert.AreEqual(3,s.Probes);
            s.Now=14999;room.PrimeDuelLatency(refreshForTap:true);Assert.AreEqual(3,s.Probes);
            s.Now=15000;room.PrimeDuelLatency();Assert.AreEqual(3,s.Probes,"No polling on menu repaints");
            room.PrimeDuelLatency(refreshForTap:true);Assert.AreEqual(6,s.Probes);
            Assert.AreEqual(60,await probe.MeasurePreparedAsync());
            Assert.AreEqual(6,s.Probes);Assert.IsEmpty(s.Calls);Assert.AreEqual(0,s.Admissions);
            room.InvalidateCanonicalEntryPreparation();
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    [Test]public async Task PreparedProbeIsSingleBatchAndExpiresAtBoundary()
    {var s=new Server();using(var p=Probe(s)){await p.MeasurePreparedAsync();s.Now=14999;Assert.AreEqual(60,await p.MeasurePreparedAsync());Assert.AreEqual(3,s.Probes);s.Now=15000;await p.MeasurePreparedAsync();Assert.AreEqual(6,s.Probes);}}
    [Test]public async Task NetworkOrResumeInvalidationForcesThreeNewActualSamples()
    {var s=new Server();using(var p=Probe(s)){await p.MeasurePreparedAsync();p.InvalidatePrepared();await p.MeasurePreparedAsync();Assert.AreEqual(6,s.Probes);}}
    [Test]public async Task ConcurrentPreparationSharesOneBatch()
    {var s=new Server{ProbeGate=new TaskCompletionSource<bool>()};using(var p=Probe(s)){var a=p.MeasurePreparedAsync();var b=p.MeasurePreparedAsync();Assert.AreEqual(1,s.Probes);s.ProbeGate.SetResult(true);await Task.WhenAll(a,b);Assert.AreEqual(3,s.Probes);}}
    [Test]public async Task ContextChangeDuringProbeCannotBecomePreparedEvidence()
    {var s=new Server{ProbeGate=new TaskCompletionSource<bool>()};using(var p=Probe(s)){var a=p.MeasurePreparedAsync();p.InvalidatePrepared();s.ProbeGate.SetResult(true);await Failure<InvalidOperationException>(a);s.ProbeGate=null;await p.MeasurePreparedAsync();Assert.AreEqual(6,s.Probes);}}
    [Test]public async Task CancelledPreparationDoesNotCacheAnUnfinishedBatch()
    {var s=new Server{ProbeGate=new TaskCompletionSource<bool>()};using(var p=Probe(s))using(var cancel=new CancellationTokenSource()){var a=p.MeasurePreparedAsync(cancel.Token);cancel.Cancel();s.ProbeGate.SetResult(true);await Failure<OperationCanceledException>(a);s.ProbeGate=null;await p.MeasurePreparedAsync();Assert.AreEqual(4,s.Probes);}}
    [Test]public async Task MenuPreparationDoesNotReadOrMutateQueueOrProfile()
    {var s=new Server();using(var c=Session(s)){await c.PrepareEntryAsync();Assert.AreEqual(3,s.Probes);Assert.IsEmpty(s.Calls);Assert.IsNull(c.Profile);Assert.IsNull(c.State);await c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"});Assert.AreEqual(3,s.Probes);Assert.AreEqual(1,s.Admissions);}}
    [Test]public async Task RevokedIdentityCannotUsePreparedSampleToAdmit()
    {var s=new Server();var id=new Identity();using(var c=Session(s,id)){await c.PrepareEntryAsync();id.Authorized=false;await Failure<OnlineCanonicalQueueFault>(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));Assert.IsEmpty(s.Calls);Assert.AreEqual(0,s.Admissions);}}
    [TestCase(true,true,true,true)]
    [TestCase(true,true,false,false)]
    [TestCase(false,false,true,true)]
    [TestCase(false,false,false,false)]
    [TestCase(true,false,true,false)]
    public void ExpiredUgsStillCountsAsSignedInAndMayResumeOnlyWithACachedSession(bool signedIn,bool expired,bool cached,bool expected)
    {
        var method=typeof(MonsterPouch.Local.Accounts.EronyaOnlineUgsSession).GetMethod("CanResumeCachedSession",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        Assert.AreEqual(expected,method.Invoke(null,new object[]{signedIn,expired,cached}));
    }
    [Test]public async Task CombinedAdmissionRetainsSameNonceBodyAfterLostReply()
    {
        var server=new Server{ReserveOnQueue=false,Lose="enter"};
        using(var session=Session(server))
        {
            session.CombinedAdmission=true;
            await Failure<OnlineCanonicalQueueFault>(session.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));
            Assert.True(session.HasPendingQueueRequest);
            var state=await session.BeginOrRecoverAsync("bugaloo",new[]{"tsu"});
            Assert.AreEqual("waiting",state.State);
            Assert.AreEqual(2,state.NextSequence);
            Assert.AreEqual(1,server.Admissions);
            Assert.AreEqual(1,server.Activations);
            Assert.AreEqual(2,server.Bodies.Count);
            Assert.AreEqual(server.Bodies[0],server.Bodies[1]);
            CollectionAssert.AreEqual(new[]{"challenge","progress","loadout","enter","enter","status"},server.Calls);
        }
    }
    [Test]public async Task OneFreshChallengePerEntryStillRequiresProfileAndServerActivation()
    {
        var server=new Server();
        using(var session=Session(server))
        {
            Assert.AreEqual("reserved",(await session.BeginOrRecoverAsync("bugaloo",new[]{"tsu"})).State);
            CollectionAssert.AreEqual(new[]{"challenge","progress","loadout","activate","queue"},server.Calls);
            Assert.AreEqual(1,server.Admissions);
        }
    }
    [Test]public async Task ARejectedAttemptDoesNotCarryItsChallengeAcrossRetries()
    {
        var server=new Server();
        using(var session=Session(server))
        {
            session.NewAdmissionGuard=()=>Task.FromResult(false);
            await Failure<InvalidOperationException>(session.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));
            Assert.AreEqual(0,server.Activations);
            session.NewAdmissionGuard=()=>Task.FromResult(true);
            Assert.AreEqual("reserved",(await session.BeginOrRecoverAsync("bugaloo",new[]{"tsu"})).State);
            Assert.AreEqual(2,server.Calls.Count(name=>name=="challenge"));
            Assert.AreEqual(1,server.Activations);
        }
    }
    [Test]public async Task FreshProfileAndProbeActuallyOverlap()
    {var s=new Server{ProfileGate=new TaskCompletionSource<bool>(),ProbeGate=new TaskCompletionSource<bool>()};using(var c=Session(s)){var entry=c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"});Assert.True(s.Calls.Contains("progress"));Assert.AreEqual(1,s.Probes);Assert.False(s.Calls.Contains("loadout"));s.ProbeGate.SetResult(true);s.ProfileGate.SetResult(true);Assert.AreEqual("reserved",(await entry).State);}}
    [TestCase("waiting")][TestCase("reserved")]public async Task RecoveryNeverStartsSpeculativeProfileOrProbe(string state)
    {var s=new Server{State=state};using(var c=Session(s)){c.NewAdmissionGuard=()=>throw new AssertionException("Recovery must bypass new admission");Assert.AreEqual(state,(await c.BeginOrRecoverAsync(null,null)).State);Assert.AreEqual(0,s.Probes);CollectionAssert.AreEqual(new[]{"challenge"},s.Calls);}}
    [Test]public async Task CancellationDuringOverlappedReadNeverActivates()
    {var s=new Server{ProfileGate=new TaskCompletionSource<bool>(),ProbeGate=new TaskCompletionSource<bool>()};using(var c=Session(s)){var entry=c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"});c.RequestCancellation();s.ProfileGate.SetResult(true);s.ProbeGate.SetResult(true);Assert.AreEqual("left",(await entry).State);Assert.AreEqual(0,s.Activations);Assert.AreEqual(0,s.Selections);Assert.AreEqual(0,s.Admissions);}}
    [Test]public async Task PreparedProbePreservesAmbiguousAdmissionIdempotency()
    {var s=new Server{Lose="queue"};using(var c=Session(s)){await c.PrepareEntryAsync();await Failure<OnlineCanonicalQueueFault>(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));Assert.True(c.HasPendingQueueRequest);Assert.AreEqual("reserved",(await c.CancelAsync()).State);Assert.AreEqual(1,s.Admissions);Assert.AreEqual(1,s.Selections);Assert.AreEqual(s.Bodies[0],s.Bodies[1]);}}
    [Test]public void CompatibleWaitingRivalIsReservedWithinDeterministicBudget()
    {var clock=new NetworkClock();var s=new Server{Clock=clock,ReserveOnQueue=true};using(var c=Session(s)){Assert.AreEqual("reserved",clock.Finish(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"})).State);Assert.AreEqual(1000,clock.Now,"Five authenticated calls at 200ms. Three 60ms pings overlap the profile read.");Assert.LessOrEqual(clock.Now,2000);Assert.AreEqual(1,s.Admissions);}}
    [Test]public async Task EntryTraceIsMonotonicBoundedAndCannotBreakRecovery()
    {var t=new OnlineCanonicalEntryTrace();t.Marked+=_=>throw new InvalidOperationException("bad diagnostic observer");var s=new Server{State="reserved"};using(var c=Session(s)){c.EntryTrace=t;await c.BeginOrRecoverAsync(null,null);}for(int i=0;i<100;i++)t.Mark(OnlineCanonicalEntryStage.Socket);var marks=t.Snapshot;Assert.AreEqual(64,marks.Length);for(int i=1;i<marks.Length;i++)Assert.GreaterOrEqual(marks[i].ElapsedMilliseconds,marks[i-1].ElapsedMilliseconds);Assert.True(marks.Any(m=>m.Stage==OnlineCanonicalEntryStage.Recovery&&m.Kind==OnlineCanonicalEntryMarkKind.Completed));}
    [Test]public void PollBurstIsBoundedAndFirstObservationHasNoArtificialDelay()
    {Assert.AreEqual(0,OnlineCanonicalSearchCadence.DelayBeforePollMilliseconds(0));for(int i=1;i<4;i++)Assert.AreEqual(500,OnlineCanonicalSearchCadence.DelayBeforePollMilliseconds(i));for(int i=10;i<1000;i++)Assert.AreEqual(2000,OnlineCanonicalSearchCadence.DelayBeforePollMilliseconds(i));}
    [Test]public async Task CancellationWakesSteadyPollWithoutWaitingTwoSeconds()
    {using(var wake=new SemaphoreSlim(0,1)){var wait=OnlineCanonicalSearchCadence.WaitAsync(100,wake,CancellationToken.None);Assert.False(wait.IsCompleted);wake.Release();Assert.AreSame(wait,await Task.WhenAny(wait,Task.Delay(1000)),"Wake must complete before the steady two-second timer");await wait;}}
}
