#if ERONYA_BOT_BETA && UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BetaBattlePlayTests
{
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    OnlineRoom room;
    string modeKey;
    string previewName, previewAvatar;
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    [UnitySetUp] public IEnumerator Load()
    {
        account = new EronyaMapTestAccount(0);
        modeKey = "monster-pouch.lobby.mode." + PremiumMapQaAccount.Store().Reload().ProfileId;
        PlayerPrefs.SetString(modeKey, "duel");
        view = new InteractionCaptureGameView();
        yield return view.Open(393, 852);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        float until = Time.realtimeSinceStartup + 20;
        while ((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive);
        ui.CloseModal();
        ui.OpenHome();
        yield return null;
        room = ui.GetComponent<OnlineRoom>();
        CheckRoomClosed();
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        MatchEntryLoadingScreen.Current?.Dismiss();
        if (ui != null) { ui.CloseModal(); ui.Match.Menu(); }
        yield return null;
        if (modeKey != null) PlayerPrefs.DeleteKey(modeKey);
        account?.Dispose();
        view?.RestoreSelection();
        if (view != null) yield return view.WaitForRestoration();
    }

    void CheckRoomClosed()
    {
        Assert.IsNotNull(room);
        Assert.IsNull(room.CanonicalSessionFactory);
        Assert.IsFalse(room.CanonicalDuelSelected || room.Active || room.Busy || room.DuelPending);
        Assert.IsFalse(ui.Match.IsOnline || ui.Match.OnlineAdmissionPrepared);
    }

    RectTransform Find(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>()
        .SingleOrDefault(t => t.name == name);

    [UnityTest] public IEnumerator Beta21IgnoresSavedModesAndClosesReviewAndRoomShortcuts()
    {
        foreach (string original in new[] { "duel", "friend", "bot" })
        {
            PlayerPrefs.SetString(modeKey, original);
            ui.RenderPage();
            yield return null;
            Assert.AreEqual("bot", ui.SelectedLobbyMode);
            Assert.IsNull(Find("Selected battle mode"));
            Assert.IsNull(Find("Bot battle mode").GetComponent<Button>());
            Assert.IsTrue(Find("BATALLA").GetComponent<Button>().interactable);
            ui.ShowBattleModes();
            ui.OpenAutomaticDuel();
            ui.OpenOnline();
            ui.ShowJoinRoom();
            ui.ShowMultiplayerReview();
            yield return null;
            foreach (string viewName in new[] { "Battle modes", "Automatic duel", "Online room", "Join room", "Multiplayer review" })
                Assert.IsNull(Find(viewName), viewName);
            Assert.IsNull(MatchEntryLoadingScreen.Current);
            ui.ShowLateTutorialReview();
            Assert.IsNotNull(Find("Open BO5 review"));
            Assert.IsNull(Find("Open multiplayer review"));
            ui.CloseModal();
            Assert.AreEqual(original, PlayerPrefs.GetString(modeKey));
            CheckRoomClosed();
        }
    }

    [UnityTest] public IEnumerator Beta21DoubleTapUsesOneLocalEntryAndKeepsThePreviewIdentityUntilTheNextGame()
    {
        // Sandbox the availability check just like the existing offline entry fixture.
        var guard = ServiceEntryGuard.Current;
        var current = typeof(ServiceEntryGuard).GetProperty("Current");
        try
        {
            current.SetValue(null, null);
            yield return PlayFromLobby();
            string first = previewName, session = ui.Match.SessionId;
            ui.RenderPage();
            yield return null;
            CheckBattleIdentity();
            ui.Match.Menu();
            yield return null;
            ui.CloseModal();
            PlayerPrefs.SetString(modeKey, "friend");
            ui.OpenHome();
            ui.RenderPage();
            yield return null;
            yield return PlayFromLobby();
            Assert.AreNotEqual(first, previewName);
            Assert.AreNotEqual(session, ui.Match.SessionId);
            Assert.AreEqual("friend", PlayerPrefs.GetString(modeKey));
        }
        finally { current.SetValue(null, guard); }
    }

    IEnumerator PlayFromLobby()
    {
        var button = Find("BATALLA").GetComponent<Button>();
        button.onClick.Invoke();
        var screen = MatchEntryLoadingScreen.Current;
        Assert.IsNotNull(screen);
        button.onClick.Invoke();
        Assert.AreSame(screen, MatchEntryLoadingScreen.Current);
        Assert.IsFalse(screen.CanCancel);
        float until = Time.realtimeSinceStartup + 12;
        while (screen != null && screen.transform.Find("Bot versus") == null && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.AreEqual(MatchPhase.Menu, ui.Match.Phase, "The preparation clock cannot run under VS.");
        Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);
        Assert.AreEqual(1, screen.GetComponentsInChildren<RectTransform>().Count(r => r.name == "Bot versus"));
        var card = screen.transform.Find("Bot versus/Versus rival");
        previewName = card.Find("Versus name").GetComponent<Text>().text;
        previewAvatar = card.GetComponentInChildren<PlayerAvatarGraphic>().CharacterId;
        Assert.IsNotEmpty(previewName);
        Assert.AreNotEqual("BOT", previewName);
        Assert.AreEqual("BOT", card.Find("Bot badge").GetComponentInChildren<Text>().text);
        Assert.IsFalse(screen.transform.Find("Bot versus/Versus local/Versus name").GetComponent<Text>().supportRichText);
        while (MatchEntryLoadingScreen.Current != null && Time.realtimeSinceStartup < until) yield return null;
        Assert.IsNull(MatchEntryLoadingScreen.Current);
        Assert.AreEqual(MatchPhase.Preparation, ui.Match.Phase);
        Assert.IsFalse(ui.Match.IsTraining);
        Assert.AreEqual(3, ui.Match.WinsToWin);
        CheckRoomClosed();
        CheckBattleIdentity();
    }

    void CheckBattleIdentity()
    {
        var hud = Find("Enemy round HUD");
        Assert.AreEqual(previewName, hud.Find("Player name").GetComponent<Text>().text);
        Assert.AreEqual(previewAvatar, hud.GetComponentInChildren<PlayerAvatarGraphic>().CharacterId);
        Assert.AreEqual("BOT", hud.Find("Bot badge").GetComponentInChildren<Text>().text);
        Assert.IsNull(Find("Player round HUD").Find("Bot badge"));
    }

    [UnityTest] public IEnumerator Beta21RosterHasDistinctArtworkAndDoesNotAdvanceUnityRandom()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var avatars = new HashSet<string>();
        var type = typeof(LocalGameUI);
        var roster = (Array)type.GetField("BetaIdentities", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        foreach (var row in roster)
        {
            string name = (string)row.GetType().GetField("Name").GetValue(row);
            string avatar = (string)row.GetType().GetField("Avatar").GetValue(row);
            Assert.IsTrue(names.Add(name));
            Assert.IsTrue(avatars.Add(avatar));
            Assert.IsNotNull(Resources.Load<Texture2D>("MonsterPouch/UI/ProfilePersonalityIcons/" + avatar), avatar);
        }
        Assert.GreaterOrEqual(names.Count, 20);
        var next = type.GetMethod("NextBetaRival", Private);
        var state = UnityEngine.Random.state;
        string previous = null;
        for (int i = 0; i < roster.Length * 2; i++)
        {
            var identity = next.Invoke(ui, null);
            string name = (string)identity.GetType().GetField("Name").GetValue(identity);
            Assert.AreNotEqual(previous, name);
            previous = name;
        }
        Assert.AreEqual(state, UnityEngine.Random.state);
        yield return null;
    }
}
#endif
