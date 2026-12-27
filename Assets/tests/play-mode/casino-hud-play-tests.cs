using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
public sealed class CasinoHudPlayTests
{
    [UnityTearDown] public IEnumerator CleanupScene()
    {
        var ui=Object.FindFirstObjectByType<LocalGameUI>();
        if(ui!=null)
        {
            ui.CloseModal();ui.Match.Menu();ui.Match.enabled=true;
        }
        // Allow deferred UI destruction to finish before the next fixture reloads
        // the scene. The scene tests also run between synchronous NUnit cases.
        yield return null;
    }
    [Test] public void DamageSizesIncreaseAndStayBoundedIncludingCriticalAndPop()
    {
        var d=ScriptableObject.CreateInstance<DamageNumberSettings>();
        try
        {
            float previous=0;
            for(int damage=1;damage<=120;damage++)
            {
                float size=d.SizeFor(damage);Assert.GreaterOrEqual(size,previous);previous=size;
                foreach(bool critical in new[]{false,true})
                foreach(float pop in new[]{.65f,1,1.16f,1.30f})
                    Assert.That(d.ClampAnimatedSize(d.SizeFor(damage,critical)*pop),Is.InRange(d.MinimumSize,d.MaximumSize));
            }
            Assert.Greater(d.SizeFor(50),d.SizeFor(5));Assert.AreEqual(d.MinimumSize,d.SizeFor(0));Assert.AreEqual(d.MaximumSize,d.SizeFor(int.MaxValue));
        }
        finally{Object.DestroyImmediate(d);}
    }
    [TestCase(MatchPhase.Preparation,10.01f,0)]
    [TestCase(MatchPhase.Preparation,10f,10)]
    [TestCase(MatchPhase.Preparation,9.01f,10)]
    [TestCase(MatchPhase.Preparation,9f,9)]
    [TestCase(MatchPhase.Preparation,.01f,1)]
    [TestCase(MatchPhase.Combat,5.01f,0)]
    [TestCase(MatchPhase.Combat,5f,5)]
    [TestCase(MatchPhase.Combat,.01f,1)]
    [TestCase(MatchPhase.Combat,0,0)]
    [TestCase(MatchPhase.RoundResult,4,0)]
    [TestCase(MatchPhase.Menu,4,0)]
    public void CountdownUsesCorrectClockThreshold(MatchPhase phase,float seconds,int expected)
        =>Assert.AreEqual(expected,PhaseCountdownHud.NumberFor(phase,seconds));
    [Test] public void OnlineNamesPreserveActualPlayerNamesAndHandleEmptyValues()
    {
        Assert.AreEqual("Fafo",OnlineRoom.DisplayName(" Fafo "));
        Assert.AreEqual("RIVAL",OnlineRoom.DisplayName("   ","RIVAL"));
        Assert.AreEqual("Érika",OnlineRoom.DisplayName("Érika"));
        Assert.LessOrEqual(OnlineRoom.DisplayName(new string('x',40)).Length,20);
        Assert.AreEqual("Fafo",OnlineRoom.DisplayName("Fa\nfo"));
    }
    [UnityTest] public IEnumerator QA45NormalAndBetaBotsKeepTheirExistingNamedIdentity()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        const BindingFlags hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        try
        {
            Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"stein"},945));yield return null;
            var rival=typeof(LocalGameUI).GetProperty("RivalDisplayName",hidden);
            string name=(string)rival.GetValue(ui);
            Assert.IsNotEmpty(name);Assert.AreNotEqual("BOT",name);Assert.AreNotEqual("RIVAL",name);
            ui.RenderPage();yield return null;
            Assert.AreEqual(name,rival.GetValue(ui),"Renders must retain the identity bound to this SessionId.");
            var hud=ui.CanvasRoot.GetComponentsInChildren<Transform>().Single(t=>t.name=="Enemy round HUD");
            Assert.AreEqual(name,hud.Find("Player name").GetComponent<Text>().text);
            var card=(RectTransform)typeof(LocalGameUI).GetMethod("RenderRoundCard",hidden).Invoke(ui,new object[]{ui.CanvasRoot,ui.Match.RivalSide,name,0,0f});
            Assert.AreEqual(name,card.GetComponentsInChildren<Text>().Single(t=>t.name=="Result player name").text);
            Object.DestroyImmediate(card.gameObject);
        }
        finally{ui.Match.Menu();}
    }
    [UnityTest] public IEnumerator QA45LiteralNamesStayUntranslatedInBattleRoundAndFinalCards()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        var room=ui.GetComponent<OnlineRoom>();
        const BindingFlags hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        bool spanish=GameText.Spanish;
        try
        {
            Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Red,"bugaloo",new[]{"stein"},"popow",new[]{"tsu"},945));
            var peerField=typeof(OnlineRoom).GetField("opponent",hidden);
            foreach(bool es in new[]{true,false})foreach(string name in new[]{"Rival","RIVAL","OPPONENT","WINNER","Érika 龍 🐾","A\u0301lvaro","WWWWWWWWWWWWWWWWWWWW","<b>Rival</b>"})
            {
                GameText.SetLanguage(es);
                var peer=Activator.CreateInstance(peerField.FieldType,true);
                peerField.FieldType.GetField("playerName").SetValue(peer,name);peerField.SetValue(room,peer);
                Assert.AreEqual(name,room.OpponentName);ui.RenderPage();yield return null;
                var hud=ui.CanvasRoot.GetComponentsInChildren<Transform>().Single(t=>t.name=="Enemy round HUD");
                var label=hud.Find("Player name").GetComponent<Text>();
                Assert.AreEqual(name,label.text);Assert.IsFalse(label.supportRichText);
                // This exact card renderer is shared by intermediate round and final match result.
                var card=(RectTransform)typeof(LocalGameUI).GetMethod("RenderRoundCard",hidden).Invoke(ui,new object[]{ui.CanvasRoot,ui.Match.RivalSide,name,0,0f});
                var result=card.GetComponentsInChildren<Text>().Single(t=>t.name=="Result player name");
                Assert.AreEqual(name,result.text);Assert.IsFalse(result.supportRichText);
                Object.DestroyImmediate(card.gameObject);
            }
            peerField.SetValue(room,null);Assert.AreEqual("",room.OpponentName,"A legacy missing public name must never become Rival or a private ID.");
            Assert.AreEqual("🐾",OnlineRoom.DisplayName("🐾"));
            Assert.AreEqual(new string('x',19)+"🐾",OnlineRoom.DisplayName(new string('x',19)+"🐾"));
        }
        finally{GameText.SetLanguage(spanish);ui.Match.Menu();}
    }
    [UnityTest] public IEnumerator OpponentNameReadyAnimationAndCountdownAreNonBlocking()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        try
        {
            var room=ui.GetComponent<OnlineRoom>();
            var packetType=typeof(OnlineRoom).GetNestedType("Packet",BindingFlags.NonPublic);
            var peer=Activator.CreateInstance(packetType,true);
            packetType.GetField("playerName").SetValue(peer,"Rival Érika");
            typeof(OnlineRoom).GetField("opponent",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(room,peer);
            Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Red,"bugaloo",new[]{"stein"},"popow",new[]{"tsu"},932));
            yield return null;yield return null;
            float deadline=Time.realtimeSinceStartup+40f;
            while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive||ui.Match.RoundIntroductionPending)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive||ui.Match.RoundIntroductionPending);
            var enemyHud=ui.CanvasRoot.GetComponentsInChildren<Transform>().Single(t=>t.name=="Enemy round HUD");
            var playerName=enemyHud.Find("Player name").GetComponent<Text>();
            Assert.AreEqual("Rival Érika",playerName.text);Assert.IsFalse(playerName.supportRichText);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>(true).Any(b=>b.name=="Battle pause"),"Online play has no local pause control.");
            ui.Match.SetOpponentReady(true);yield return new WaitForSecondsRealtime(.42f);
            var check=ui.CanvasRoot.GetComponentsInChildren<OpponentReadyCheck>().Single();
            Canvas.ForceUpdateCanvases();var mesh=check.canvasRenderer.GetMesh();
            try{Assert.Greater(mesh.vertexCount,0);}finally{Object.Destroy(mesh);}
            Assert.IsFalse(check.raycastTarget);
            // Advance the real bounded fixed-step clock without leaving catch-up debt.
            for(int i=0;i<100&&ui.Match.Remaining>9.9f+.005f;i++)
                ui.Match.Advance(Mathf.Min(.5f,ui.Match.Remaining-9.9f));
            Assert.That(ui.Match.Remaining,Is.EqualTo(9.9f).Within(.011f));
            yield return null;yield return null;
            var countdown=ui.GetComponent<PhaseCountdownHud>();Assert.AreEqual(10,countdown.VisibleNumber);
            var group=ui.CanvasRoot.GetComponentsInChildren<CanvasGroup>().Single(g=>g.name=="Central phase countdown");
            Assert.IsFalse(group.blocksRaycasts);Assert.IsFalse(group.interactable);
            Assert.IsFalse(group.GetComponentInChildren<Text>().raycastTarget);
            Assert.IsFalse(ui.Match.OnlineReady,"Countdown must not trigger readiness or consume preparation.");
            float time=ui.Match.Remaining;yield return new WaitForSecondsRealtime(.1f);Assert.AreEqual(time,ui.Match.Remaining);
            ui.ShowInspection(ui.Match.Player.Owned["bugaloo"],false);
            Assert.AreEqual(0,group.alpha,"Opening the real inspection modal must suppress the countdown immediately.");
            Assert.IsTrue(countdown.Suppressed);Assert.IsFalse(ui.Match.Paused);
            yield return null;Assert.AreEqual(0,group.alpha);ui.CloseModal();Assert.IsFalse(countdown.Suppressed);
            ui.Match.SetOpponentReady(false);yield return new WaitForSecondsRealtime(.42f);
            check=ui.CanvasRoot.GetComponentsInChildren<OpponentReadyCheck>().Single();Canvas.ForceUpdateCanvases();mesh=check.canvasRenderer.GetMesh();
            try{Assert.AreEqual(0,mesh.vertexCount);}finally{Object.Destroy(mesh);}
            var ready=ui.CanvasRoot.GetComponentsInChildren<MatchHudButton>().Single(b=>b.name=="LISTO");
            Assert.IsTrue(ready.interactable);ready.onClick.Invoke();Assert.IsTrue(ui.Match.OnlineReady);yield return null;
            ready=ui.CanvasRoot.GetComponentsInChildren<MatchHudButton>().Single(b=>b.name=="LISTO");
            Assert.IsTrue(ready.interactable);ready.onClick.Invoke();Assert.IsFalse(ui.Match.OnlineReady,"The actual Ready control must allow withdrawing readiness before the deadline.");
        }
        finally{ui.Match.Menu();}
    }
    [UnityTest] public IEnumerator HotelUsesCurrentContinuousArtworkAndPreservesBoardOnViewportChanges()
    {
        var saved=CardTableTheme.Current;
        try
        {
            CardTableTheme.Select(TableStyle.GrandCasaHotel);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
            var arena=Object.FindFirstObjectByType<CardTableArena>();Assert.IsNotNull(arena);
            // A menu rebuild restores the actual equipped map. Exercise a real
            // lounge round so the UI, the gameplay controller and the arena agree.
            Assert.True(ui.Match.StartMatch("alveyr",new[]{"golem-tectonico"},localMap:"lounge"));
            ui.RenderPage();yield return null;yield return null;
            float limit=Time.realtimeSinceStartup+20;
            while((ui.MapTransitionActive||ui.Match.RoundIntroductionPending)&&Time.realtimeSinceStartup<limit)yield return null;
            Assert.IsFalse(ui.MapTransitionActive||ui.Match.RoundIntroductionPending);
            Assert.AreEqual("lounge",ui.Match.RoundMap);
            Assert.AreEqual(TableStyle.GrandCasaHotel,ui.DisplayedArenaStyle);
            var scenery=arena.GetComponent<NationArenaScenery>();Assert.IsNotNull(scenery);
            Assert.IsTrue(scenery.IsVisible);Assert.IsTrue(scenery.UsesContinuousArtwork);Assert.IsTrue(scenery.UsesPaintedGrid);
            Assert.AreSame(CardTableTheme.NationArtwork(TableStyle.GrandCasaHotel),scenery.Artwork);
            Assert.AreEqual("lounge",scenery.Artwork.NationId);Assert.AreEqual(60,scenery.TileCount);
            Assert.AreSame(Screen.width<Screen.height?scenery.Artwork.CombatPortrait:scenery.Artwork.CombatPanorama,scenery.ActiveCombatArtwork);
            Assert.IsNotNull(scenery.EnvironmentRenderer);Assert.IsTrue(scenery.EnvironmentRenderer.enabled);
            Assert.IsNotNull(scenery.RegisteredFrameRenderer);Assert.IsTrue(scenery.RegisteredFrameRenderer.enabled);
            var environment=scenery.GetComponentsInChildren<MeshFilter>().Single(m=>m.name=="Nation continuous environment");
            Assert.Greater(environment.sharedMesh.vertexCount,0,"The current continuous painted environment must contain rendered geometry.");
            Assert.AreEqual(0,scenery.Artwork.GridLine.a,"Do not draw a duplicate grid over the painting.");
            Assert.IsEmpty(scenery.GetComponentsInChildren<Collider>());Assert.IsEmpty(scenery.GetComponentsInChildren<Collider2D>());
            foreach(var graphic in scenery.GetComponentsInChildren<Graphic>(true))Assert.IsFalse(graphic.raycastTarget,graphic.name);
            var legacy=arena.GetComponent<ModularArenaScenery>();Assert.IsTrue(legacy==null||!legacy.IsVisible,"Retired procedural scenery must not overlap the current painting.");
            var all=Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            foreach(string name in new[]{"clown-tower","shuffler-cart","table-frame","table-surface","casino-table-path","Square environment","clown-tower-shadow","shuffler-cart-shadow"})
                Assert.IsFalse(all.Any(r=>r.name==name&&r.enabled&&r.gameObject.activeInHierarchy),name+" must not duplicate the painted casino.");
            var originalBoard=arena.BoardWorldBounds;var originalFrame=arena.FramePortraitBounds;
            var cells=ui.Match.Board.GetAllCells().Select(c=>ui.Match.Mapper.GetWorldPosition(c)).ToArray();
            var source=scenery.ActiveCombatArtwork;var vertices=environment.sharedMesh.vertices;var uv=environment.sharedMesh.uv;
            var relayout=typeof(LocalGameUI).GetMethod("ApplyViewportLayout",BindingFlags.Instance|BindingFlags.NonPublic);
            relayout.Invoke(ui,new object[]{new Rect(0,0,Screen.width*.70f,Screen.height)});yield return null;
            Assert.AreEqual(originalBoard,arena.BoardWorldBounds);Assert.AreEqual(originalFrame,arena.FramePortraitBounds);
            CollectionAssert.AreEqual(cells,ui.Match.Board.GetAllCells().Select(c=>ui.Match.Mapper.GetWorldPosition(c)).ToArray());
            Assert.AreSame(source,scenery.ActiveCombatArtwork);
            CollectionAssert.AreEqual(vertices,environment.sharedMesh.vertices);CollectionAssert.AreEqual(uv,environment.sharedMesh.uv);
        }
        finally{CardTableTheme.Select(saved);}
    }
}
