using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OnlineCanonicalDuelSessionTests
{
    const string Match="1234567890abcdef1234567890abcdef",Epoch="epoch-fixture";
    static readonly string Hash=new string('a',64);
    sealed class Identity:IOnlineMatchResolverIdentity
    {public string PlayerId{get;set;}="Blue";public Task<string> AccessTokenAsync(CancellationToken c){c.ThrowIfCancellationRequested();return Task.FromResult("fixture-bearer");}}
    sealed class Server:IOnlineAuthorityTransport,IOnlineLatencyTransport
    {
        public string State="absent";public long Seq=1,Revision=10;public string Selection="null";public int LatencyCalls,Selections;public double Latency=42;
        public readonly List<string> Calls=new List<string>(),SelectionBodies=new List<string>(),QueueBodies=new List<string>();
        readonly Dictionary<string,string> queueReplies=new Dictionary<string,string>();
        public string Lose;public bool ReserveOnQueue;public TaskCompletionSource<bool> SelectGate;public OnlineServerResult Result;
        public static string Reserved()=>"{\"state\":\"reserved\",\"matchId\":\""+Match+"\",\"epoch\":\""+Epoch+"\"}";
        string View()=>State=="reserved"?Reserved():"{\"activationId\":\"fixture-activation\",\"nextSequence\":"+Seq+",\"state\":\""+State+"\",\"ticketId\":"+(State=="waiting"?"\"ticket\"":"null")+",\"expires\":9999999999999,\"room\":null}";
        public async Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string body,int max,CancellationToken cancel)
        {
            string action=url.Substring(url.LastIndexOf('/')+1);Calls.Add(action);string result;
            switch(action)
            {
                case "challenge":result=State=="reserved"?Reserved():State=="absent"?"{\"contract\":\"rooms-retention-2\",\"nonce\":\"fixture-nonce\",\"expiresAt\":9999999999999}":"{\"contract\":\"rooms-retention-2\",\"session\":"+View()+"}";break;
                case "activate":State="idle";Seq=1;result=View();break;
                case "status":result=View();break;
                case "queue":QueueBodies.Add(body);if(!queueReplies.TryGetValue(body,out result)){State=ReserveOnQueue?"reserved":"waiting";Seq++;result=View();queueReplies.Add(body,result);}break;
                case "heartbeat":Seq++;result=View();break;
                case "leave":if(State=="reserved")result=Reserved();else{State="absent";result="{\"state\":\"left\"}";}break;
                case "progress":result=Profile();break;
                case "loadout":
                    SelectionBodies.Add(body);var selected=JObject.Parse(body);
                    if(Selection=="null") {Selections++;Revision++;Selection=new JObject{["sourceRevision"]=selected["revision"],["selection"]=new JObject{["monsterId"]=selected["monsterId"],["whelpIds"]=selected["whelpIds"],["catalogueSha256"]=selected["catalogueSha256"]}}.ToString(Formatting.None);}
                    if(SelectGate!=null)await SelectGate.Task;
                    result=Profile();break;
                default:throw new AssertionException(action);
            }
            if(Lose==action){Lose=null;throw new InvalidOperationException("fixture lost response");}
            return new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=result};
        }
        public JArray Inventory=new JArray("bugaloo","tsu");
        public string Profile()=>new JObject{["schema"]=1,["userId"]="ugs:Blue",["catalogueSha256"]=Hash,["revision"]=Revision,["trophies"]=Result==null?100:130,["highestTrophies"]=200,["earthkens"]=Result==null?25:45,["sunkens"]=Result==null?30:50,["earnedSaturnkens"]=5,
            ["inventory"]=new JObject{["characterIds"]=Inventory.DeepClone(),["abilityAccess"]=new JObject{["unrestricted"]=false,["entries"]=new JArray()}},
            ["progress"]=new JObject{["level"]=2,["experience"]=10,["unlocks"]=new JArray(),["completedMatches"]=new JArray()},["selectedLoadout"]=JToken.Parse(Selection),
            ["migration"]=new JObject{["source"]="owner-approved-legacy",["proposalSha256"]=new string('b',64)},["receipt"]=Result==null?JValue.CreateNull():JObject.FromObject(Result)}.ToString(Formatting.None);
        public Task<OnlineLatencySample> MeasureAsync(string url,CancellationToken cancel){LatencyCalls++;return Task.FromResult(new OnlineLatencySample(200,"application/json",new JObject{["schema"]=1,["region"]="beta-fixed",["protocol"]="mp-test",["content"]=Hash,["rules"]="ranked-v5"}.ToString(Formatting.None),Latency));}
        public Task<IOnlineAuthoritySocket> ConnectAsync(string u,string b,CancellationToken c)=>throw new AssertionException("Session does not start combat sockets itself");
    }
    static OnlineCanonicalCatalogue Catalogue()=>new OnlineCanonicalCatalogue(Hash,new[]{new OnlineCanonicalUnit("bugaloo",true,Array.Empty<string>()),new OnlineCanonicalUnit("tsu",false,Array.Empty<string>())}.Concat(Enumerable.Range(0,42).Select(i=>new OnlineCanonicalUnit("unit"+i,false,Array.Empty<string>()))));
    static OnlineCanonicalDuelSession Session(Server server,Identity identity=null)=>new OnlineCanonicalDuelSession("https://fixture.invalid",identity??new Identity(),Catalogue(),"mp-test","ranked-v5",server,server);
    static async Task Failure<T>(Task task) where T:Exception
    {
        try { await task; }
        catch(T) { return; }
        throw new AssertionException("Expected "+typeof(T).Name);
    }
    static Server FullRoster()
    {
        var s=new Server();
        s.Inventory=new JArray(Catalogue().Units.Select(x=>x.Id).OrderBy(x=>x,StringComparer.Ordinal));
        return s;
    }
    [Test] public async Task DuelFillsThreeLocalSlotsWithOnlyOwnedSupportsAndRetriesExactly()
    {
        var s=FullRoster();s.Lose="loadout";
        using(var c=Session(s))
        {
            c.RosterOwner=string.Empty;
            var entered=new[]{"unit9","tsu","unit4"};
            await Failure<OnlineCanonicalProfileFault>(c.BeginOrRecoverAsync("bugaloo",entered));
            Assert.AreEqual("waiting",(await c.BeginOrRecoverAsync("bugaloo",new[]{"unit0"})).State);
            Assert.AreEqual(s.SelectionBodies[0],s.SelectionBodies[1]);
            var ids=c.Profile.SelectedLoadout.WhelpIds.ToArray();
            Assert.AreEqual(7,ids.Distinct().Count());
            CollectionAssert.AreEqual(entered,ids.Take(3));
            Assert.True(ids.All(id=>id!="bugaloo" && c.Profile.CharacterIds.Contains(id)));
            Assert.AreEqual(3,entered.Length);
        }
    }
    [Test] public async Task DuelRestoresAlreadySelectedServerTeamWithoutRewritingIt()
    {
        var s=FullRoster();var selected=Enumerable.Range(1,7).Select(n=>"unit"+n).Reverse().ToArray();
        s.Selection=new JObject{["sourceRevision"]=s.Revision-1,["selection"]=new JObject{
            ["monsterId"]="bugaloo",["whelpIds"]=new JArray(selected),["catalogueSha256"]=Hash}}.ToString(Formatting.None);
        using(var c=Session(s))
        {
            c.RosterOwner=string.Empty;
            Assert.AreEqual("waiting",(await c.BeginOrRecoverAsync("bugaloo",new[]{"unit8","tsu","unit4"})).State);
            Assert.AreEqual(0,s.SelectionBodies.Count);
            CollectionAssert.AreEqual(selected,c.Profile.SelectedLoadout.WhelpIds);
        }
    }
    [Test] public async Task DuelAccountSwitchRejectsOldTeamButNeverBlocksReservationRecovery()
    {
        var s=FullRoster();
        using(var c=Session(s))
        {
            c.RosterOwner="ugs:Red";
            await Failure<OnlineCanonicalProfileFault>(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));
            Assert.IsFalse(s.Calls.Contains("loadout"));Assert.IsFalse(s.Calls.Contains("activate"));
            s.State="reserved";
            Assert.AreEqual("reserved",(await c.BeginOrRecoverAsync(null,null)).State);
        }
    }
    [Test] public async Task DuelSmallInventoryNeverInventsSevenOrUsesAnUnownedCharacter()
    {
        var s=new Server();using(var c=Session(s))
        {
            c.RosterOwner=string.Empty;
            await c.BeginOrRecoverAsync("unit1",new[]{"unit9","tsu","tsu"});
            Assert.AreEqual("bugaloo",c.Profile.SelectedLoadout.MonsterId);
            CollectionAssert.AreEqual(new[]{"tsu"},c.Profile.SelectedLoadout.WhelpIds);
        }
    }
    [Test]public async Task SelectsCanonicalTeamBeforeMeasuredAdmissionWithoutLocalTotals()
    {var s=new Server();using(var c=Session(s)){Assert.AreEqual("waiting",(await c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"})).State);Assert.Less(s.Calls.IndexOf("loadout"),s.Calls.IndexOf("activate"));Assert.AreEqual(3,s.LatencyCalls);var body=JObject.Parse(s.QueueBodies.Single());Assert.AreEqual(42,(double)body["latencyMs"]);Assert.Null(body["trophies"]);Assert.Null(body["inventory"]);Assert.AreEqual(25,c.Profile.Earthkens);}}
    [TestCase("reserved")][TestCase("waiting")]public async Task RecoveryPrecedesInvalidLocalDeckAndMaintenance(string state)
    {var s=new Server{State=state};using(var c=Session(s)){c.NewAdmissionGuard=()=>throw new AssertionException("Recovery may not be stopped by admission gate");Assert.AreEqual(state,(await c.BeginOrRecoverAsync(null,null)).State);CollectionAssert.AreEqual(new[]{"challenge"},s.Calls);Assert.AreEqual(0,s.LatencyCalls);}}
    [Test]public async Task IdleActivationIsClosedBeforeReselection()
    {var s=new Server{State="idle"};using(var c=Session(s)){await c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"});Assert.Less(s.Calls.IndexOf("leave"),s.Calls.IndexOf("loadout"));}}
    [Test]public async Task ClosedAdmissionDoesNotSelectOrEnqueue()
    {var s=new Server();using(var c=Session(s)){c.NewAdmissionGuard=()=>Task.FromResult(false);await Failure<InvalidOperationException>(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));CollectionAssert.AreEqual(new[]{"challenge"},s.Calls);}}
    [Test]public async Task LostSelectionRetriesExactlyAndIgnoresChangedCallerArray()
    {var s=new Server{Lose="loadout"};using(var c=Session(s)){var team=new[]{"tsu"};await Failure<OnlineCanonicalProfileFault>(c.BeginOrRecoverAsync("bugaloo",team));team[0]="unit0";await c.BeginOrRecoverAsync("bugaloo",team);Assert.AreEqual(1,s.Selections);Assert.AreEqual(s.SelectionBodies[0],s.SelectionBodies[1]);Assert.AreEqual("tsu",c.Profile.SelectedLoadout.WhelpIds[0]);}}
    [Test]public async Task CancelDuringSelectionNeverAdmitsAndAwaitsConfirmation()
    {var s=new Server{SelectGate=new TaskCompletionSource<bool>()};using(var c=Session(s)){var begin=c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"});Assert.False(begin.IsCompleted);var cancel=c.CancelAsync();s.SelectGate.SetResult(true);Assert.AreEqual("left",(await begin).State);Assert.AreEqual("left",(await cancel).State);Assert.False(s.Calls.Contains("queue"));Assert.LessOrEqual(s.LatencyCalls,3,"Only the bounded read-only probe may overlap selection; cancellation never admits");}}
    [Test]public async Task CancelRecoversAssignedMatchInsteadOfDroppingIt()
    {var s=new Server{State="reserved"};using(var c=Session(s)){c.RequestCancellation();var state=await c.BeginOrRecoverAsync(null,null);Assert.AreEqual(Match,state.Reservation.MatchId);Assert.False(s.Calls.Contains("leave"));}}
    [Test]public async Task LostQueueResponseRetainsReservationAndDoesNotReselect()
    {var s=new Server{Lose="queue",ReserveOnQueue=true};using(var c=Session(s)){await Failure<OnlineCanonicalQueueFault>(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));Assert.True(c.HasPendingQueueRequest);Assert.AreEqual("reserved",(await c.CancelAsync()).State);Assert.AreEqual(1,s.Selections);Assert.AreEqual(s.QueueBodies[0],s.QueueBodies[1]);}}
    [Test]public async Task ChangedIdentityCannotAdmitAnotherAccount()
    {var s=new Server();var id=new Identity();using(var c=Session(s,id)){id.PlayerId="Red";await Failure<OnlineCanonicalQueueFault>(c.BeginOrRecoverAsync("bugaloo",new[]{"tsu"}));Assert.AreEqual(0,s.Calls.Count);}}
    static OnlineServerResult Result()=>new OnlineServerResult{contract="eronya-match-admission-1",matchId=Match,epoch=Epoch,users=new[]{"ugs:Blue","ugs:Red"},winnerId="ugs:Blue",reason="completed",finishedAt=1000000,policyId="local-online.ladder.2026-10-25",policyVersion=5,rewardPolicyId="match-victory.20-20.v1",awards=new[]{new OnlineServerAward{userId="ugs:Blue",outcome="victory",delta=30,before=100,after=130,revision=12,earthkensDelta=20,sunkensDelta=20,earthkensAfter=45,sunkensAfter=50}}};
    [Test]public async Task ReceiptReloadReplacesBaselineWithoutAddingRewardTwice()
    {var s=new Server{State="reserved",Result=Result(),Revision=12};using(var c=Session(s)){await c.BeginOrRecoverAsync(null,null);Assert.AreEqual(45,(await c.RefreshResultAsync(Result(),CancellationToken.None)).Earthkens);Assert.AreEqual(45,(await c.RefreshResultAsync(Result(),CancellationToken.None)).Earthkens);Assert.AreEqual(130,c.Profile.Trophies);}}
    [Test]public async Task MismatchingReceiptCannotBePresented()
    {var s=new Server{State="reserved",Result=Result(),Revision=12};using(var c=Session(s)){await c.BeginOrRecoverAsync(null,null);var altered=Result();altered.awards[0].earthkensDelta=2000;await Failure<InvalidOperationException>(c.RefreshResultAsync(altered,CancellationToken.None));}}
    [Test]public async Task RealRoomRetainsFailedSearchAndCancelWaitsForServerLeave()
    {
        var go=new UnityEngine.GameObject("canonical-room-test");var config=MonsterPouch.Gameplay.Match.MatchConfig.CreateDocumented();
        try
        {
            var board=go.AddComponent<MonsterPouch.Gameplay.Board.BoardManager>();var mapper=go.AddComponent<MonsterPouch.Gameplay.Board.BoardWorldMapper>();
            mapper.Configure(board,go.transform,new UnityEngine.Vector2(1,-1),UnityEngine.Vector2.zero);
            var match=go.AddComponent<MonsterPouch.Gameplay.Match.MatchController>();match.Configure(config,board,mapper);
            var room=go.AddComponent<OnlineRoom>();room.Configure(match);var s=new Server{Lose="queue"};
            room.AuthorityCatalogueHashProvider=_=>Hash;room.CanonicalProgressRefresher=room.RefreshCanonicalResult;
            room.CanonicalSessionFactory=_=>Task.FromResult(Session(s));
            await room.SearchCanonicalDuel("bugaloo",new[]{"tsu"});
            Assert.AreEqual(AutomaticDuelState.Failed,room.DuelState);Assert.True(room.DuelPending,"Unknown remote search must block another mode/account");Assert.AreEqual("waiting",s.State);
            room.CancelCanonicalDuel();
            for(int i=0;i<100&&room.CanonicalDuelPending;i++)await Task.Delay(25);
            Assert.False(room.CanonicalDuelPending,"Cancellation task still running");Assert.False(room.DuelPending,"Remote cancellation failed: "+room.DuelFailureCode);Assert.AreEqual("absent",s.State);Assert.AreEqual(AutomaticDuelState.Idle,room.DuelState);
            Assert.AreEqual(1,s.Selections);Assert.AreEqual(s.QueueBodies[0],s.QueueBodies[1]);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(config);}
    }
    sealed class PendingService:IServiceStatusQuery,IServiceStatusProvider
    {
        public bool Done;public bool IsDone=>Done;public bool Succeeded=>true;
        public ServiceStatusSnapshot Result=>new ServiceStatusSnapshot{schemaVersion=1,revision=1,serverUnixMs=1000000,phase="open",maintenanceId="",minimumAndroidVersionCode=3};
        public void Cancel(){} public IServiceStatusQuery Query()=>this;
    }
    [Test]public async Task ManualRoomRechecksUncertainSearchAfterAvailabilityWait()
    {
        var go=new UnityEngine.GameObject("manual-entry-race");
        var config=MonsterPouch.Gameplay.Match.MatchConfig.CreateDocumented();
        try
        {
            var board=go.AddComponent<MonsterPouch.Gameplay.Board.BoardManager>();var mapper=go.AddComponent<MonsterPouch.Gameplay.Board.BoardWorldMapper>();
            mapper.Configure(board,go.transform,new UnityEngine.Vector2(1,-1),UnityEngine.Vector2.zero);
            var match=go.AddComponent<MonsterPouch.Gameplay.Match.MatchController>();match.Configure(config,board,mapper);
            var room=go.AddComponent<OnlineRoom>();room.Configure(match);
            var play=go.AddComponent<PlayUpdateGate>();play.Initialize(null,false);
            var service=go.AddComponent<ServiceStatusGate>();var query=new PendingService();service.Initialize(query,true,play,3);
            bool validated=false;room.LocalTeamValidator=(m,w)=>{validated=true;return false;};
            var host=room.Host("bugaloo",new[]{"tsu"});Assert.False(host.IsCompleted);
            typeof(OnlineRoom).GetProperty("DuelPending").SetValue(room,true);
            query.Done=true;
            var update=typeof(ServiceStatusGate).GetMethod("Update",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            for(int i=0;i<100&&!host.IsCompleted;i++){update.Invoke(service,null);await Task.Delay(10);}
            Assert.True(host.IsCompleted,"Availability fixture must resolve");await host;
            Assert.False(validated,"Manual room advanced past availability into another pending search");
            Assert.True(room.DuelPending);Assert.False(room.Active);Assert.False(room.StatusIsError);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(config);}
    }
    [Test]public void OfflineEntryRevalidatesPendingSearchAfterLoadingYield()
    {
        var go=new UnityEngine.GameObject("entry-race-test");go.SetActive(false);
        var config=MonsterPouch.Gameplay.Match.MatchConfig.CreateDocumented();
        UnityEngine.GameObject loading=null;
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        try
        {
            var board=go.AddComponent<MonsterPouch.Gameplay.Board.BoardManager>();var mapper=go.AddComponent<MonsterPouch.Gameplay.Board.BoardWorldMapper>();
            mapper.Configure(board,go.transform,new UnityEngine.Vector2(1,-1),UnityEngine.Vector2.zero);
            var match=go.AddComponent<MonsterPouch.Gameplay.Match.MatchController>();match.Configure(config,board,mapper);
            var room=go.AddComponent<OnlineRoom>();room.Configure(match);var ui=go.AddComponent<LocalGameUI>();
            typeof(LocalGameUI).GetProperty("Match").SetValue(ui,match);
            typeof(LocalGameUI).GetField("online",flags).SetValue(ui,room);
            var entry=(System.Collections.IEnumerator)typeof(LocalGameUI).GetMethod("EnterOfflineMatchWithLoading",flags).Invoke(ui,new object[]{null});
            Assert.True(entry.MoveNext());loading=MatchEntryLoadingScreen.Current.gameObject;
            // The actual button cannot start a competing search while local entry waits.
            ui.OpenAutomaticDuel();Assert.False(room.DuelPending);Assert.False(room.CanonicalDuelSelected);
            // An independently recovered queue is also checked at the commit boundary.
            typeof(OnlineRoom).GetProperty("DuelPending").SetValue(room,true);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error,"Destroy may not be called from edit mode! Use DestroyImmediate instead.\nDestroying an object in edit mode destroys it permanently.");
            for(int i=0;i<5&&entry.MoveNext();i++){}
            Assert.AreEqual(MonsterPouch.Gameplay.Match.MatchPhase.Menu,match.Phase);
            Assert.False((bool)typeof(LocalGameUI).GetField("enteringOfflineMatch",flags).GetValue(ui));
        }
        finally
        {
            if(loading!=null)UnityEngine.Object.DestroyImmediate(loading);
            UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(config);
        }
    }

}
