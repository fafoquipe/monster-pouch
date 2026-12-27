using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

[Explicit("Root only: integrate external hunks, then run in the native Game view. Not a deployed-server test.")]
public sealed class OnlineEntryNativePlayTests
{
    InteractionCaptureGameView view;
    [UnitySetUp] public IEnumerator Setup(){view=new InteractionCaptureGameView();yield return view.Open();}
    [UnityTearDown] public IEnumerator Cleanup()
    {
        MatchEntryLoadingScreen.Current?.Dismiss();Time.timeScale=1;
        view.RestoreSelection();yield return view.WaitForRestoration();
    }
    [UnityTest] public IEnumerator EntryArtworkBlocksInputWithoutPeacockAnimatedLogoOrStartupAudio()
    {
        LoadingArtworkScreen.Current?.Dismiss();yield return null;
        var prior=EventSystem.current;GameObject owned=null;
        if(prior==null)owned=new GameObject("Entry fixture events",typeof(EventSystem));
        bool navigation=EventSystem.current.sendNavigationEvents;
        var screen=MatchEntryLoadingScreen.Show("Comprobando conexión y disponibilidad de la partida…");
        try
        {
            yield return null;yield return null;Canvas.ForceUpdateCanvases();
            Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);Assert.AreEqual(1,Time.timeScale);
            Assert.IsFalse(EventSystem.current.sendNavigationEvents);
            Assert.IsEmpty(screen.GetComponentsInChildren<FafoStudioIntro>(true));
            Assert.IsEmpty(screen.GetComponentsInChildren<StartupMusicPlayer>(true));
            Assert.IsEmpty(screen.GetComponentsInChildren<AudioSource>(true));
            Assert.IsFalse(screen.GetComponentsInChildren<Transform>(true).Any(t=>t.name.ToLowerInvariant().Contains("logo")));
            var image=screen.GetComponentsInChildren<UnityEngine.UI.Image>().Single(i=>i.name=="Match loading artwork");
            Assert.AreSame(Resources.Load<Sprite>(LoadingArtworkScreen.ResourcePath),image.sprite);
            Assert.IsNotNull(image.sprite);
            yield return Capture("entry-no-startup-branding");
            screen.SetStatus("Esperando a que ambos jugadores estén listos…");
            yield return Capture("entry-both-ready-wait");
        }
        finally{screen.Dismiss();if(owned!=null)Object.Destroy(owned);}
        if(prior!=null)Assert.AreEqual(navigation,prior.sendNavigationEvents);
    }
    [UnityTest] public IEnumerator UnconfiguredAuthorityCannotGrantStart()
    {
        var previous=OnlineMatchAdmission.ReservationSource;
        OnlineMatchAdmission.ReservationSource=null;
        try
        {
            Assert.IsFalse(OnlineMatchAdmission.Configured);
            var pending=OnlineMatchAdmission.OpenAsync("ABCDEF","protocol","content",CancellationToken.None);
            while(!pending.IsCompleted)yield return null;
            Assert.IsTrue(pending.IsFaulted);
            Assert.IsNotNull(pending.Exception);
        }
        finally{OnlineMatchAdmission.ReservationSource=previous;}
    }
    [UnityTest] public IEnumerator OnlineHasNoPauseOrExitAndEscapeCannotPause_OfflineStillPauses()
    {
        using(var account=new EronyaMapTestAccount(0))
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            LoadingArtworkScreen.Current?.Dismiss();yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;ui.CloseModal();
            // UI fixture only. Bypasses network intentionally; does not prove server admission.
            Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"bugaloo",new[]{"atori"},261126));
            ui.RenderPage();yield return null;
            ui.Match.Pause(true);Assert.IsFalse(ui.Match.Paused);Assert.AreEqual(1,Time.timeScale);
            typeof(LocalGameUI).GetMethod("ShowPause",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Transform>().Any(t=>t.name=="Pause"||t.name=="Battle pause"||t.name=="VOLVER AL MENÚ"));
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));InputSystem.Update();yield return null;
                Assert.IsFalse(ui.Match.Paused);Assert.AreEqual(1,Time.timeScale);
                yield return Capture("online-no-pause-or-exit");
            }
            finally{InputSystem.RemoveDevice(keyboard);}
            ui.Match.Menu();Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori"},261126));ui.RenderPage();yield return null;
            Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Transform>().Any(t=>t.name=="Battle pause"));
            ui.Match.Pause(true);Assert.IsTrue(ui.Match.Paused);Assert.AreEqual(0,Time.timeScale);
            ui.Match.Pause(false);ui.Match.Menu();
        }
        yield return null;
    }
    [UnityTest] public IEnumerator RealPreparationFailsBeforeReady_AndPreparedBoardSurvivesCommitAndSuspend()
    {
        using(var account=new EronyaMapTestAccount(0))
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            LoadingArtworkScreen.Current?.Dismiss();yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;ui.CloseModal();
            var match=ui.Match;
            Assert.IsFalse(match.PrepareOnlineMatch(BoardSide.Blue,"missing-fixture-unit",new[]{"atori"},"bugaloo",new[]{"atori"},261126,"classic","classic",null,null));
            Assert.IsFalse(match.IsOnline);Assert.IsFalse(match.OnlineAdmissionPrepared);Assert.AreEqual(MatchPhase.Menu,match.Phase);
            System.Action<BattleUnit,OwnedUnit> failActor=(actor,unit)=>throw new System.InvalidOperationException("fixture_actor_load_failure");
            match.ActorCreated+=failActor;
            try
            {
                LogAssert.Expect(LogType.Warning,"Online view preparation failed: InvalidOperationException");
                Assert.IsFalse(match.PrepareOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"bugaloo",new[]{"atori"},261126,"classic","classic",null,null));
                Assert.IsFalse(match.IsOnline);Assert.IsFalse(match.OnlineAdmissionPrepared);Assert.AreEqual(MatchPhase.Menu,match.Phase);
                Assert.IsEmpty(match.Actors);Assert.AreEqual(0,match.PlayerWins);Assert.AreEqual(0,match.BotWins);
            }
            finally{match.ActorCreated-=failActor;}
            Assert.IsTrue(match.PrepareOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"bugaloo",new[]{"atori"},261126,"classic","classic",null,null));
            Assert.IsTrue(match.OnlineAdmissionPrepared);Assert.IsFalse(match.IsOnline);Assert.AreEqual(MatchPhase.Preparation,match.Phase);
            var pouch=match.Player;var actor=match.Actors.Values.First();float remaining=match.Remaining;string session=match.SessionId;
            match.Advance(100);Assert.AreEqual(remaining,match.Remaining);Assert.IsFalse(match.SetReady(true));
            match.Pause(true);Assert.IsFalse(match.Paused);Assert.AreEqual(1,Time.timeScale);
            Assert.IsTrue(match.CommitPreparedOnlineMatch());Assert.AreSame(pouch,match.Player);Assert.AreSame(actor,match.Actors.Values.First());Assert.AreEqual(session,match.SessionId);
            var room=ui.GetComponent<OnlineRoom>();const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(OnlineRoom).GetField("authorityStarted",flags).SetValue(room,true);
            typeof(OnlineRoom).GetMethod("OnApplicationPause",flags).Invoke(room,new object[]{true});
            typeof(OnlineRoom).GetMethod("OnApplicationPause",flags).Invoke(room,new object[]{false});
            Assert.IsTrue(match.IsOnline);Assert.IsFalse(match.Paused);Assert.AreEqual(1,Time.timeScale);
            match.Advance(1);Assert.AreEqual(remaining-1,match.Remaining);Assert.AreSame(pouch,match.Player);
            typeof(OnlineRoom).GetField("authorityStarted",flags).SetValue(room,false);
            MatchEntryLoadingScreen.Current?.Dismiss();match.Menu();
        }
        yield return null;
    }
    [UnityTest] public IEnumerator OfflinePreparationFailureClosesLoadingAndKeepsLobbyWithoutResult()
    {
        using(var account=new EronyaMapTestAccount(0))
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            LoadingArtworkScreen.Current?.Dismiss();yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;ui.CloseModal();
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(LocalGameUI).GetField("chosen",flags).SetValue(ui,"missing-fixture-unit");
            var loading=(IEnumerator)typeof(LocalGameUI).GetMethod("EnterOfflineMatchWithLoading",flags).Invoke(ui,null);
            while(loading.MoveNext())yield return loading.Current;
            Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
            Assert.AreEqual(0,ui.Match.PlayerWins);Assert.AreEqual(0,ui.Match.BotWins);
            Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Transform>().Any(t=>t.name=="Match loading failed"));
        }
        yield return null;
    }
    [UnityTest] public IEnumerator HostReadyBeforeGuestActiveIsBufferedAndAppliedOnlyAfterCommit()
    {
        using(var account=new EronyaMapTestAccount(0))
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            LoadingArtworkScreen.Current?.Dismiss();yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;ui.CloseModal();
            var match=ui.Match;var room=ui.GetComponent<OnlineRoom>();const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            const string id="00000000000000000000000000000001";
            var managerField=typeof(OnlineRoom).GetField("manager",flags);
            Assert.IsNull(managerField.GetValue(room));
            // Exercise the real Relay room's current start/ACK barrier. Authoritative
            // admission no longer accepts peer ready packets. No transport is started.
            Assert.AreEqual(OnlineRoomMode.CasualBeta,room.Mode);
            var network=new GameObject("Entry packet fixture network");var manager=network.AddComponent(managerField.FieldType);managerField.SetValue(room,manager);
            try
            {
                Assert.IsFalse(room.IsHost);
                typeof(OnlineRoom).GetMethod("BeginCasualPreparation",flags).Invoke(room,new object[]{id,261126});
                var packetType=typeof(OnlineRoom).GetNestedType("Packet",BindingFlags.NonPublic);
                var packet=System.Activator.CreateInstance(packetType,true);
                packetType.GetField("kind").SetValue(packet,"ready");packetType.GetField("matchId").SetValue(packet,id);
                packetType.GetField("round").SetValue(packet,1);packetType.GetField("revision").SetValue(packet,1);packetType.GetField("ready").SetValue(packet,true);
                var enqueue=typeof(OnlineRoom).GetMethod("TryQueueCasualPacket",flags);
                var packets=(ICollection)typeof(OnlineRoom).GetField("casualPackets",flags).GetValue(room);
                Assert.IsTrue((bool)enqueue.Invoke(room,new[]{packet,(object)200}));
                Assert.AreEqual(1,packets.Count,"An early valid ready must be retained, not merely consumed.");
                Assert.IsTrue(room.AdmissionPending);Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);
                Assert.IsFalse(match.IsOnline);Assert.IsFalse(match.OpponentReady,"Ready cannot apply before guest preparation.");
                Assert.IsTrue(match.PrepareOnlineMatch(BoardSide.Red,"bugaloo",new[]{"atori"},"bugaloo",new[]{"atori"},261126,"classic","classic",null,null));
                var barrier=typeof(OnlineRoom).GetField("casualBarrier",flags).GetValue(room);
                barrier.GetType().GetMethod("Prepared",flags).Invoke(barrier,null);
                Assert.IsTrue(match.OnlineAdmissionPrepared);Assert.IsFalse(match.IsOnline);
                Assert.IsFalse(match.OpponentReady,"A prepared guest must still wait for beta-start to commit.");
                Assert.AreEqual(1,packets.Count);Assert.AreEqual(0,typeof(OnlineRoom).GetField("peerReadyRevision",flags).GetValue(room));
                var pouch=match.Player;var actor=match.Actors.Values.First();string session=match.SessionId;
                var start=System.Activator.CreateInstance(packetType,true);
                packetType.GetField("kind").SetValue(start,"beta-start");packetType.GetField("matchId").SetValue(start,id);
                typeof(OnlineRoom).GetMethod("ProcessPacket",flags).Invoke(room,new[]{start});
                Assert.IsTrue(match.IsOnline);Assert.IsFalse(match.OnlineAdmissionPrepared);
                Assert.AreSame(pouch,match.Player);Assert.AreSame(actor,match.Actors.Values.First());Assert.AreEqual(session,match.SessionId);
                Assert.IsTrue(match.OpponentReady,"Immediate host LISTO must survive delayed guest active response.");
                Assert.AreEqual(1,typeof(OnlineRoom).GetField("peerReadyRevision",flags).GetValue(room));
                Assert.IsEmpty(packets);Assert.AreEqual(0,typeof(OnlineRoom).GetField("casualPacketBytes",flags).GetValue(room));
                Assert.IsFalse(room.AdmissionPending);Assert.IsFalse(room.Busy);Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);
                Assert.AreEqual(MatchPhase.Preparation,match.Phase);Assert.AreEqual(1,match.Round);Assert.AreEqual(BoardSide.Red,match.LocalSide);
                Assert.IsFalse((bool)typeof(OnlineRoom).GetField("transportUnusable",flags).GetValue(room));
            }
            finally{managerField.SetValue(room,null);room.Leave();Object.Destroy(network);match.Menu();}
        }
        yield return null;
    }
    static IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        string folder=Path.GetFullPath("Logs/local-validation/online-entry-20261126");Directory.CreateDirectory(folder);
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,name+".png"),texture.EncodeToPNG());}
        finally{Object.Destroy(texture);}
    }
}
