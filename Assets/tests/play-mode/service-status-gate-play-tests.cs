using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using MonsterPouch.Local;
using UnityEngine;
using UnityEngine.TestTools;
using System;
using System.Reflection;
using System.Threading;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Object=UnityEngine.Object;

public sealed class ServiceStatusGatePlayTests
{
    sealed class Query:IServiceStatusQuery
    {
        public bool Done,Ok=true;public ServiceStatusSnapshot Value=Status("open",1);
        public bool IsDone=>Done;public bool Succeeded=>Ok;public ServiceStatusSnapshot Result=>Value;public void Cancel(){}
    }
    sealed class Provider:IServiceStatusProvider{public Query Next=new Query();public int Calls;public IServiceStatusQuery Query(){Calls++;return Next;}}
    sealed class PlayQuery:IPlayUpdateQuery
    {
        public PlayUpdateAvailability Value;public bool IsDone=>true;public bool Succeeded=>true;public PlayUpdateAvailability Availability=>Value;public bool ImmediateAllowed=>false;public object Ticket=>null;
    }
    sealed class PlayProvider:IPlayUpdateProvider{public int Calls;public PlayUpdateAvailability Value=PlayUpdateAvailability.Current;public IPlayUpdateQuery Query(){Calls++;return new PlayQuery{Value=Value};}public IPlayUpdateFlow StartImmediate(object ticket){Assert.Fail("No native prompt without an offered update");return null;}}
    static ServiceStatusSnapshot Status(string phase,int revision)=>new ServiceStatusSnapshot{schemaVersion=1,revision=revision,serverUnixMs=1000000,phase=phase,maintenanceId=phase=="open"?"":"test",startsAtUnixMs=phase=="open"?0:phase=="draining"?1600000:999999,minimumAndroidVersionCode=3};
    GameObject host,ownedEvents;ServiceStatusGate service;PlayUpdateGate play;Provider provider;PlayProvider playProvider;bool accepted;int entered;
    [SetUp]public void Setup()
    {
        accepted=false;entered=0;ownedEvents=null;
        bool hadEvents=UnityEngine.EventSystems.EventSystem.current!=null;
        host=new GameObject("Service status isolated fixture");play=host.AddComponent<PlayUpdateGate>();play.SetPreflightBlocked(true);playProvider=new PlayProvider();play.Initialize(playProvider,true);
        service=host.AddComponent<ServiceStatusGate>();provider=new Provider();service.DeferForActiveMatch=()=>accepted;play.DeferForActiveMatch=()=>accepted;service.Initialize(provider,true,play,3);
        if(!hadEvents&&UnityEngine.EventSystems.EventSystem.current!=null)ownedEvents=UnityEngine.EventSystems.EventSystem.current.gameObject;
    }
    [TearDown]public void TearDown(){Object.DestroyImmediate(host);if(ownedEvents!=null)Object.DestroyImmediate(ownedEvents);}
    async Task Startup(){if(await service.WaitForStartupAsync()&&await play.WaitForEntryAsync())entered++;}
    [UnityTest]public IEnumerator DrainingAllowsLobbyButNoPlayCheckOrNewMatch()
    {
        var startup=Startup();provider.Next.Value=Status("draining",1);provider.Next.Done=true;yield return null;yield return null;
        Assert.True(startup.IsCompleted);Assert.AreEqual(1,entered);Assert.AreEqual(0,playProvider.Calls);
        var entry=service.VerifyEntryAsync();yield return null;yield return null;Assert.True(entry.IsCompleted);Assert.False(entry.Result);Assert.AreEqual(0,playProvider.Calls);
    }
    [UnityTest]public IEnumerator RoutinePollAndRoundExitStaySilentWithoutReopeningPlay()
    {
        Assert.False(host.transform.Find("Service availability/Maintenance input shield").gameObject.activeSelf);
        provider.Next.Done=true;yield return null;yield return null;
        Assert.True(service.EntryStillPermitted);
        int checks=playProvider.Calls;
        provider.Next=new Query{Value=Status("open",2)};
        service.Retry();yield return null;
        var banner=host.transform.Find("Service availability/Maintenance notice").gameObject;
        Assert.False(banner.activeInHierarchy);Assert.False(play.Blocking);
        Assert.False(service.EntryStillPermitted);
        accepted=true;provider.Next.Done=true;yield return null;yield return null;
        Assert.False(banner.activeInHierarchy);
        accepted=false;yield return null;yield return null;
        Assert.AreEqual(checks,playProvider.Calls);
        Assert.True(service.EntryStillPermitted);
        Assert.False(host.transform.Find("Google Play required update").gameObject.activeSelf);
        provider.Next=new Query{Value=Status("open",3),Done=true};
        var entry=service.VerifyEntryAsync();
        for(int i=0;i<8&&!entry.IsCompleted;i++)yield return null;
        Assert.True(entry.IsCompleted && entry.Result);
        Assert.AreEqual(checks+1,playProvider.Calls,"A new match still requires Play verification.");
    }
    [UnityTest]public IEnumerator BackgroundFailureDuringMatchIsSilentAndNextEntryStillRequiresVerification()
    {
        provider.Next.Done=true;yield return null;yield return null;
        accepted=true;
        provider.Next=new Query{Done=true,Ok=false};
        service.Retry();yield return null;yield return null;
        Assert.False(service.Blocking);Assert.False(play.Blocking);Assert.False(service.CanEnter);
        Assert.False(host.transform.Find("Service availability/Maintenance notice").gameObject.activeInHierarchy);
        Assert.False(host.transform.Find("Service availability/Maintenance input shield").gameObject.activeInHierarchy);
        Assert.False(host.transform.Find("Google Play required update").gameObject.activeInHierarchy);
        accepted=false;yield return null;
        Assert.False(service.EntryStillPermitted);
    }
    [UnityTest]public IEnumerator StartupErrorAndMaintenanceDoNotContinueReopenVerifiesPlay()
    {
        var startup=Startup();provider.Next.Ok=false;provider.Next.Done=true;yield return null;Assert.False(startup.IsCompleted);Assert.AreEqual(0,entered);
        provider.Next=new Query{Done=true,Value=Status("maintenance",2)};service.Retry();yield return null;yield return null;Assert.False(startup.IsCompleted);Assert.AreEqual(0,playProvider.Calls);
        provider.Next=new Query{Done=true,Value=Status("open",3)};service.Retry();yield return null;yield return null;yield return null;
        Assert.True(startup.IsCompleted);Assert.AreEqual(1,entered);Assert.Greater(playProvider.Calls,0);
    }
    [UnityTest]public IEnumerator CommittedDuelFinishesDespiteDrainAndScreenAppliesOnlyAtMenu()
    {
        provider.Next.Done=true;yield return null;yield return null;
        accepted=true;provider.Next=new Query{Done=true,Value=Status("maintenance",2)};service.Retry();yield return null;yield return null;
        Assert.False(service.Blocking);Assert.False(play.Blocking);Assert.False(service.CanEnter);
        var extra=service.VerifyEntryAsync();Assert.True(extra.IsCompleted);Assert.False(extra.Result);
        accepted=false;yield return null;Assert.True(service.Blocking);Assert.True(play.PreflightBlocked);Assert.AreEqual(0,entered);
    }
    [UnityTest]public IEnumerator EntryFreshCheckRejectsBeforeCallerChargesAndDuplicatesDoNotEnter()
    {
        provider.Next.Done=true;yield return null;yield return null;
        provider.Next=new Query{Value=Status("draining",2)};int charged=0;
        async Task Enter(){if(await service.VerifyEntryAsync())charged++;}
        var first=Enter();var second=Enter();Assert.True(second.IsCompleted);Assert.AreEqual(0,charged);
        provider.Next.Done=true;yield return null;yield return null;Assert.True(first.IsCompleted);Assert.AreEqual(0,charged);
    }
    [UnityTest]public IEnumerator CachedOpenPollCannotReleaseKnownUpdateStartupWait()
    {
        playProvider.Value=PlayUpdateAvailability.Available;provider.Next.Done=true;
        var startup=Startup();yield return null;yield return null;Assert.False(startup.IsCompleted);Assert.True(play.Model.KnownRequired);
        provider.Next=new Query();service.Retry();yield return null;
        Assert.True(play.PreflightBlocked);Assert.True(play.Blocking);Assert.True(service.Blocking);Assert.False(startup.IsCompleted);Assert.AreEqual(0,entered);
    }
    [UnityTest]public IEnumerator TrainingEntryCannotStartOrGrantAnythingDuringDraining()
    {
        provider.Next.Value=Status("draining",1);provider.Next.Done=true;yield return null;yield return null;
        int starts=0,rewards=0;
        Assert.False(ServiceEntryGuard.RunWhenVerified(()=>{starts++;rewards++;return true;}));
        yield return null;yield return null;Assert.AreEqual(0,starts);Assert.AreEqual(0,rewards);
        provider.Next=new Query{Done=true,Value=Status("open",2)};
        ServiceEntryGuard.RunWhenVerified(()=>{starts++;return true;});yield return null;yield return null;yield return null;
        Assert.AreEqual(1,starts);Assert.AreEqual(0,rewards);
    }
}

// Exercises the production IDuelConnection caller. Only the local transport and
// lobby packet are arranged; no Authentication/Lobby/Relay/HTTP service is used.
public sealed class ServiceStatusAutomaticDuelPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    sealed class StatusQuery:IServiceStatusQuery
    {
        public bool Done,Ok=true;
        public ServiceStatusSnapshot Value=new ServiceStatusSnapshot{schemaVersion=1,revision=1,serverUnixMs=1000000,phase="open",maintenanceId="",minimumAndroidVersionCode=3};
        public bool IsDone=>Done;public bool Succeeded=>Ok;public ServiceStatusSnapshot Result=>Value;public void Cancel(){}
    }
    sealed class StatusProvider:IServiceStatusProvider
    {
        public StatusQuery Pending=new StatusQuery();public int Calls;
        public IServiceStatusQuery Query(){Calls++;return Pending;}
    }
    sealed class CurrentQuery:IPlayUpdateQuery
    {
        public bool IsDone=>true;public bool Succeeded=>true;public PlayUpdateAvailability Availability=>PlayUpdateAvailability.Current;
        public bool ImmediateAllowed=>false;public object Ticket=>null;
    }
    sealed class CurrentPlay:IPlayUpdateProvider
    {
        public int Calls;public IPlayUpdateQuery Query(){Calls++;return new CurrentQuery();}
        public IPlayUpdateFlow StartImmediate(object ticket){Assert.Fail("Current must not launch an update");return null;}
    }
    GameObject root,transportRoot,gateRoot,ownedEvents;
    MatchConfig config;MatchController match;OnlineRoom room;ServiceStatusGate gate;
    StatusProvider status;CurrentPlay play;CancellationTokenSource cancel;Task waiting;
    static void Set(object target,string field,object value)=>target.GetType().GetField(field,Hidden).SetValue(target,value);
    static object Get(object target,string field)=>target.GetType().GetField(field,Hidden).GetValue(target);
    static object Call(object target,string method,params object[] args)=>target.GetType().GetMethod(method,Hidden).Invoke(target,args);
    object Packet(string kind=null)
    {
        var packet=Activator.CreateInstance(typeof(OnlineRoom).GetNestedType("Packet",BindingFlags.NonPublic));
        var type=packet.GetType();
        void Field(string name,object value)=>type.GetField(name).SetValue(packet,value);
        Field("kind",kind);Field("monster","bugaloo");Field("whelps",new[]{"aky","tsu"});Field("map","royal");
        Field("abilityAccess",AbilityAccessSnapshot.Create(config,Array.Empty<AbilityAccessEntry>()).ToData());
        Field("matchId",room.SharedMatchId);return packet;
    }
    [UnitySetUp]public IEnumerator Setup()
    {
        Assert.IsNull(NetworkManager.Singleton,"Fixture needs an isolated local transport");
        bool hadEvents=UnityEngine.EventSystems.EventSystem.current!=null;
        config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        root=new GameObject("Service gate automatic host");var board=root.AddComponent<BoardManager>();board.BuildBoard();
        var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
        match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);match.enabled=false;
        room=root.AddComponent<OnlineRoom>();room.Configure(match);room.enabled=false;
        transportRoot=new GameObject("Service gate loopback transport");var transport=transportRoot.AddComponent<UnityTransport>();
        transport.SetConnectionData("127.0.0.1",23927,"127.0.0.1");
        var manager=transportRoot.AddComponent<NetworkManager>();manager.NetworkConfig=new NetworkConfig{NetworkTransport=transport,EnableSceneManagement=false};
        Set(room,"manager",manager);Set(room,"networkObject",transportRoot);Set(room,"monster","popow");
        Set(room,"whelps",new[]{"aky","tsu"});Set(room,"selectedMap","classic");Set(room,"balance","isolated-test");
        Set(room,"oldBackground",Application.runInBackground);
        Set(room,"localAbilityAccess",AbilityAccessSnapshot.Create(config,Array.Empty<AbilityAccessEntry>()));
        Assert.True(manager.StartHost());Set(room,"opponent",Packet());
        // peerConnected stays false: Send never emits a packet to a remote peer.
        gateRoot=new GameObject("Real entry gates with pending providers");
        var update=gateRoot.AddComponent<PlayUpdateGate>();update.SetPreflightBlocked(true);play=new CurrentPlay();update.Initialize(play,true);
        gate=gateRoot.AddComponent<ServiceStatusGate>();status=new StatusProvider();
        gate.DeferForActiveMatch=()=>room.AdmissionPending||match.IsOnline;update.DeferForActiveMatch=gate.DeferForActiveMatch;
        gate.Initialize(status,true,update,3);
        if(!hadEvents&&UnityEngine.EventSystems.EventSystem.current!=null)ownedEvents=UnityEngine.EventSystems.EventSystem.current.gameObject;
        cancel=new CancellationTokenSource();yield return null;
    }
    void StartWaiting()
    {
        waiting=((IDuelConnection)room).WaitForMatchAsync(cancel.Token);
        Assert.False(waiting.IsCompleted,"Pending production gate must suspend the real caller; the old async-void call faults here");
        Assert.True(room.Active);Assert.False(room.Busy);Assert.False(room.AdmissionPending);
        Assert.False(match.OnlineAdmissionPrepared);Assert.False(match.IsOnline);Assert.IsNull(room.SharedMatchId);Assert.AreEqual(0,play.Calls);
    }
    IEnumerator Until(Func<bool> ready)
    {
        float end=Time.realtimeSinceStartup+4;
        while(!ready()&&Time.realtimeSinceStartup<end)yield return null;
        Assert.True(ready(),"Timed out waiting for isolated automatic host");
    }
    [UnityTest]public IEnumerator RealAutomaticHostWaitsForOpenAndCurrentAndPreparesOnlyOnce()
    {
        StartWaiting();room.StartRoom();room.StartRoom();yield return null;yield return null;
        Assert.False(waiting.IsCompleted);Assert.False(room.AdmissionPending);Assert.AreEqual(1,status.Calls);
        status.Pending.Done=true;
        yield return Until(()=>match.OnlineAdmissionPrepared);
        Assert.True(room.Active);Assert.True(room.AdmissionPending);Assert.True(room.Busy);Assert.Greater(play.Calls,0);Assert.False(waiting.IsFaulted);
        string id=room.SharedMatchId;var barrier=Get(room,"casualBarrier");
        yield return null;yield return null;yield return null;
        room.StartRoom();Assert.AreEqual(id,room.SharedMatchId);Assert.AreSame(barrier,Get(room,"casualBarrier"));
        Call(room,"ProcessCasualPacket",Packet("beta-ready"));
        yield return Until(()=>match.IsOnline);
        Call(room,"ProcessCasualPacket",Packet("beta-ack"));
        yield return Until(()=>waiting.IsCompleted);
        Assert.False(waiting.IsFaulted);Assert.False(waiting.IsCanceled);Assert.AreEqual(id,room.SharedMatchId);
        Assert.AreEqual(MatchPhase.Preparation,match.Phase);Assert.False(room.AdmissionPending);
    }
    IEnumerator Reject(string phase,bool ok)
    {
        StartWaiting();status.Pending.Value.phase=phase;
        if(phase!="open"){status.Pending.Value.maintenanceId="fixture";status.Pending.Value.startsAtUnixMs=phase=="draining"?1600000:999999;}
        status.Pending.Ok=ok;status.Pending.Done=true;
        yield return Until(()=>waiting.IsCompleted);
        Assert.True(waiting.IsFaulted);Assert.IsInstanceOf<InvalidOperationException>(waiting.Exception.InnerException);
        Assert.False(room.AdmissionPending);Assert.False(room.Busy);Assert.False(match.OnlineAdmissionPrepared);Assert.False(match.IsOnline);
        Assert.IsNull(room.SharedMatchId);Assert.AreEqual(0,play.Calls);Assert.True(room.Active);
    }
    [UnityTest]public IEnumerator DrainingPreventsTheRealAutomaticHostFromPreparing(){yield return Reject("draining",true);}
    [UnityTest]public IEnumerator MaintenancePreventsTheRealAutomaticHostFromPreparing(){yield return Reject("maintenance",true);}
    [UnityTest]public IEnumerator StatusErrorPreventsTheRealAutomaticHostFromPreparing(){yield return Reject("open",false);}
    IEnumerator CancelWhileChecking(bool authoritative)
    {
        if(authoritative)typeof(OnlineRoom).GetProperty("Mode").SetValue(room,OnlineRoomMode.Authoritative);
        StartWaiting();cancel.Cancel();status.Pending.Done=true;
        yield return Until(()=>waiting.IsCompleted);
        Assert.True(waiting.IsCanceled);Assert.True(room.Active);Assert.False(room.AdmissionPending);Assert.False(room.Busy);
        Assert.False(match.OnlineAdmissionPrepared);Assert.False(match.IsOnline);Assert.IsNull(room.SharedMatchId);
        Assert.IsNull(Get(room,"casualBarrier"));
        Assert.IsNull(Get(room,"admissionCancel"));
        Assert.IsNull(Get(room,"authority"));
        Assert.IsNull(room.AuthoritySessionTask);
    }
    [UnityTest]public IEnumerator CancelledCasualCallerNeverAcceptsLateOpen(){yield return CancelWhileChecking(false);}
    [UnityTest]public IEnumerator AuthoritativeCallerAlsoAwaitsItsGateAndRejectsCancellation(){yield return CancelWhileChecking(true);}
    [UnityTest]public IEnumerator LeavingDuringCheckMakesTheLateOpenInert()
    {
        StartWaiting();room.Leave();status.Pending.Done=true;
        yield return Until(()=>waiting.IsCompleted);
        Assert.True(waiting.IsFaulted);Assert.IsInstanceOf<DuelUnavailableException>(waiting.Exception.InnerException);
        Assert.False(room.Active);Assert.False(room.AdmissionPending);Assert.False(match.OnlineAdmissionPrepared);Assert.False(match.IsOnline);Assert.IsNull(room.SharedMatchId);
    }
    [UnityTearDown]public IEnumerator Cleanup()
    {
        cancel?.Cancel();if(status!=null)status.Pending.Done=true;
        if(room!=null){room.Leave();Object.Destroy(root);}
        if(gateRoot!=null)Object.Destroy(gateRoot);if(ownedEvents!=null)Object.Destroy(ownedEvents);
        yield return null;yield return null;
        if(transportRoot!=null)Object.Destroy(transportRoot);if(config!=null)Object.Destroy(config);
        // Observe any failure after cleanup instead of leaking an unobserved task.
        if(waiting!=null&&waiting.IsFaulted){var observed=waiting.Exception;}
        cancel?.Dispose();yield return null;
    }
}
