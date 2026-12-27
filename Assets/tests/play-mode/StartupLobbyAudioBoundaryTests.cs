using System.Collections;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class StartupLobbyAudioBoundaryTests
{
    const string LobbyFile = "Eronya_Lobby_Rumbo_a_Eronya_LOOP_V1";
    GameObject root;
    MatchConfig config;
    MatchController match;
    EronyaMusicPlayer music;
    AudioSource voice;
    LoadingArtworkScreen screen;
    bool lobbyVisible;

    [UnitySetUp] public IEnumerator Create()
    {
        LoadingArtworkScreen.Current?.Dismiss();
        yield return null;
        root = new GameObject("Startup lobby audio boundary");
        var board = root.AddComponent<BoardManager>(); board.BuildBoard();
        var mapper = root.AddComponent<BoardWorldMapper>(); mapper.Configure(board, root.transform, Vector2.one, Vector2.zero);
        config = ScriptableObject.CreateInstance<MatchConfig>(); config.Units = DocumentedRoster.CreateAll(); config.RoundIncome = new[] { 50 };
        match = root.AddComponent<MatchController>(); match.Configure(config, board, mapper); match.enabled = false;
        music = root.AddComponent<EronyaMusicPlayer>();
        lobbyVisible = false;
        music.Configure(match, () => true, visibleLobby: () => lobbyVisible);
        voice = root.transform.Find("Music").GetComponent<AudioSource>();
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (screen != null) screen.Dismiss();
        if (root != null) Object.Destroy(root);
        if (config != null) Object.Destroy(config);
        yield return null;
    }

    void AssertNoSong()
    {
        Assert.IsFalse(voice.isPlaying);
        Assert.IsNull(voice.clip, "No muted lobby clip may be consuming time behind loading/onboarding.");
        Assert.IsNull(music.CurrentFile);
        Assert.IsNull(typeof(EronyaMusicPlayer).GetField("request", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(music));
    }

    IEnumerator WaitForLobby()
    {
        float deadline = Time.realtimeSinceStartup + 10;
        while (music.CurrentFile != LobbyFile && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(LobbyFile, music.CurrentFile);
        Assert.IsTrue(voice.isPlaying);
        Assert.Less(voice.time, .5f, "The newly visible lobby must begin at the opening, not the elapsed loading time.");
    }

    [UnityTest] public IEnumerator LoadingAndOnboardingNeverStartOrLoadTheLobbySong()
    {
        screen = LoadingArtworkScreen.Show(); Assert.NotNull(screen);
        lobbyVisible = true;
        yield return new WaitForSecondsRealtime(.3f);
        AssertNoSong();
        Assert.NotNull(screen.GetComponent<StartupMusicPlayer>(), "Loading retains its characteristic signature.");
        screen.Dismiss(); lobbyVisible = false;
        yield return null; yield return null;
        AssertNoSong();
        lobbyVisible = true;
        yield return WaitForLobby();
    }

    [UnityTest] public IEnumerator ARepeatedLoadingOverlayCancelsTheOldSongAndRestartsOnlyAfterResume()
    {
        lobbyVisible = true; yield return WaitForLobby();
        yield return new WaitForSecondsRealtime(.2f);
        screen = LoadingArtworkScreen.Show();
        yield return null; yield return null;
        AssertNoSong();
        screen.CompleteLoading(); screen.CompleteLoading();
        music.SendMessage("OnApplicationPause", true);
        screen.Dismiss(); yield return null;
        AssertNoSong();
        music.SendMessage("OnApplicationPause", false);
        yield return WaitForLobby();
    }

    [UnityTest] public IEnumerator DisabledPlayerCannotSurviveItsUiOrResumeAnOldClip()
    {
        lobbyVisible = true; yield return WaitForLobby();
        music.enabled = false;
        AssertNoSong();
        music.SendMessage("OnApplicationPause", true);
        music.SendMessage("OnApplicationPause", false);
        yield return null;
        AssertNoSong();
        music.enabled = true;
        yield return WaitForLobby();
    }
}
