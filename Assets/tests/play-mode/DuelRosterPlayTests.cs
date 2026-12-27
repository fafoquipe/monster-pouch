using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Uses only the existing isolated guest scene and an in-memory identity binding.
public sealed class DuelRosterPlayTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string Hash = OnlineAuthorityRelease.CatalogueSha256;
    LobbyHeaderStatusPlayTests scene;
    LocalGameUI ui;
    string modeKey, savedMode, guestPath, guestBefore, localDeck;
    bool hadMode;
    Dictionary<string, string> deckFiles;
    OnlineCanonicalCatalogue catalogue;

    sealed class PendingAccount : ICanonicalLobbyProfileBinding
    {
        public string UserId { get; }
        public bool IsCurrent { get; private set; } = true;
        public event Action Revoked;
        public TaskCompletionSource<OnlineCanonicalProfile> Pending = new TaskCompletionSource<OnlineCanonicalProfile>();
        public PendingAccount(string user) { UserId = user; }
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => Pending.Task;
        public void Revoke() { IsCurrent = false; Revoked?.Invoke(); }
        public void Dispose() { IsCurrent = false; }
    }

    static T Build<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T),
        PrivateInstance, null, args, null);
    DeckLibrary Decks => (DeckLibrary)typeof(LocalGameUI).GetField("decks", PrivateInstance).GetValue(ui);
    string Chosen => (string)typeof(LocalGameUI).GetField("chosen", PrivateInstance).GetValue(ui);
    string Override(string name) => (string)typeof(LocalGameUI).GetProperty(name,
        BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

    [UnitySetUp] public IEnumerator SetUp()
    {
        scene = new LobbyHeaderStatusPlayTests();
        yield return scene.SetUp();
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.NotNull(ui);
        // No invented unit identifiers: the real runtime catalogue supplies all 45 IDs.
        catalogue = new OnlineCanonicalCatalogue(Hash, OnlineAuthorityRelease.PublishedUnits(ui.Match.Config)
            .Select(u => new OnlineCanonicalUnit(u.Id, u.IsMonster, Array.Empty<string>())));
        Assert.AreEqual(45, catalogue.Units.Count);
        Assert.IsTrue(catalogue.Units.Any(x => x.Id == "miko" && !x.IsMonster));
        modeKey = (string)typeof(LocalGameUI).GetMethod("LobbyPreferenceKey", PrivateInstance)
            .Invoke(ui, new object[] { "mode" });
        hadMode = PlayerPrefs.HasKey(modeKey); savedMode = PlayerPrefs.GetString(modeKey);
        SetMode("bot");
        ui.OpenDecks(); yield return new WaitForSecondsRealtime(.6f);
        localDeck = Decks.Serialize();
        guestPath = Path.Combine(Override("GuestProfileDirectoryOverride"), "guest-profile.json");
        guestBefore = File.ReadAllText(guestPath);
        var directory = Override("DeckDirectoryOverride");
        deckFiles = Directory.Exists(directory) ? Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .ToDictionary(p => p, File.ReadAllText) : new Dictionary<string, string>();
    }

    [UnityTearDown] public IEnumerator TearDown()
    {
        if (modeKey != null)
        {
            if (hadMode) PlayerPrefs.SetString(modeKey, savedMode); else PlayerPrefs.DeleteKey(modeKey);
            PlayerPrefs.Save();
        }
        if (scene != null) yield return scene.TearDown();
    }

    void SetMode(string mode)
    {
        PlayerPrefs.SetString(modeKey, mode); PlayerPrefs.Save();
        ui.CloseModal(); ui.RenderPage();
    }
    void Bind(PendingAccount account) => ui.ConfigureCanonicalLobbyProjection(Hash,
        _ => Task.FromResult<ICanonicalLobbyProfileBinding>(account));
    OnlineCanonicalProfile Ledger(PendingAccount account, string monster, string[] whelps, long revision)
    {
        var loadout = Build<OnlineCanonicalLoadout>(revision, Hash, monster, whelps, Array.Empty<OnlineCharacterSkinChoice>());
        return Build<OnlineCanonicalProfile>(new object(), "fixture:" + account.UserId + ":" + revision,
            account.UserId, Hash, revision, 65L, 350L, 25L, 33L, 0L,
            catalogue.Units.Select(u => u.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            Array.Empty<OnlineCanonicalAbilityAccess>(), 3, 19, Array.Empty<string>(), Array.Empty<string>(),
            loadout, new string('b', 64), null);
    }
    void AssertLocalUnwritten()
    {
        Assert.AreEqual(guestBefore, File.ReadAllText(guestPath), "Remote selection must never overwrite the guest.");
        var directory = Override("DeckDirectoryOverride");
        var files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*", SearchOption.AllDirectories) : Array.Empty<string>();
        CollectionAssert.AreEquivalent(deckFiles.Keys, files, "Projection must not create local deck files.");
        foreach (var file in deckFiles) Assert.AreEqual(file.Value, File.ReadAllText(file.Key), file.Key);
    }
    void AssertServerRoster(string monster, string[] whelps)
    {
        Assert.AreEqual(monster, Decks.Current.Monster);
        Assert.AreEqual(monster, Chosen, "The displayed leader must follow the server selection.");
        CollectionAssert.AreEqual(whelps, Decks.Current.Whelps.Where(id => !string.IsNullOrEmpty(id)).ToArray());
        var count = ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t => t.name == "Brief count value");
        Assert.AreEqual("7/7", count.text);
        var buttons = ui.CanvasRoot.GetComponentsInChildren<Button>();
        Assert.IsTrue(buttons.Any(b => b.name == "deck-monster"));
        for (int i = 0; i < 7; i++)
        {
            var slot = buttons.Single(b => b.name == "deck-slot-" + i);
            Assert.IsNotNull(slot.transform.Find("Art"), "Every rendered shelf slot must contain a character.");
        }
        AssertLocalUnwritten();
    }
    void AssertLocalRoster()
    {
        Assert.AreEqual(localDeck, Decks.Serialize(), "All five local decks and their active slot must survive projection.");
        Assert.AreEqual(Decks.Current.Monster, Chosen);
        AssertLocalUnwritten();
    }

    [UnityTest] public IEnumerator Qa30LateDuelProfileProjectsSevenAndLeaderThenRestoresLocalWithoutMixingAccounts()
    {
        var leaders = catalogue.Units.Where(u => u.IsMonster && u.Id != "cael").Select(u => u.Id).Take(2).ToArray();
        Assert.AreEqual(2, leaders.Length);
        var available = catalogue.Units.Where(u => !u.IsMonster).Select(u => u.Id).ToArray();
        var firstTeam = available.Take(7).Reverse().ToArray();
        var secondTeam = available.Skip(7).Take(7).ToArray();
        Assert.AreEqual(7, secondTeam.Length);
        var first = new PendingAccount("ugs:Qa30First");
        SetMode("duel");
        Bind(first);
        yield return null;
        Assert.AreEqual(CanonicalLobbyProfileState.Loading, ui.CanonicalLobbyProjection.State);
        AssertLocalRoster();
        // Brief and lobby already exist before this delayed server response arrives.
        first.Pending.SetResult(Ledger(first, leaders[0], firstTeam, 7));
        yield return null; yield return null; yield return null;
        AssertServerRoster(leaders[0], firstTeam);

        SetMode("bot"); yield return null;
        AssertLocalRoster();
        SetMode("duel"); yield return null;
        AssertServerRoster(leaders[0], firstTeam);

        // An unchanged inventory count must not hide a newer verified formation.
        first.Pending=new TaskCompletionSource<OnlineCanonicalProfile>();
        var fresh=ui.RefreshCanonicalLobbyProfileAsync();
        first.Pending.SetResult(Ledger(first,leaders[1],secondTeam,8));
        yield return null; yield return null; yield return null;
        Assert.IsTrue(fresh.IsCompleted);
        AssertServerRoster(leaders[1],secondTeam);

        typeof(LocalGameUI).GetMethod("ShowCharacterDestinationPicker",PrivateInstance)
            .Invoke(ui,new object[]{ui.Match.Config.Get(firstTeam[0]),-2,false});
        var staleCallback=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="character-slot-0").onClick;

        // Keep an old account read in flight across revocation and a second login.
        first.Pending = new TaskCompletionSource<OnlineCanonicalProfile>();
        var staleRead = ui.RefreshCanonicalLobbyProfileAsync();
        first.Revoke();
        staleCallback.Invoke();
        yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Character destination" && t.gameObject.activeInHierarchy));
        yield return null; yield return null; yield return null;
        AssertLocalRoster();
        var second = new PendingAccount("ugs:Qa30Second");
        Bind(second); yield return null;
        AssertLocalRoster();
        second.Pending.SetResult(Ledger(second, leaders[1], secondTeam, 2));
        yield return null; yield return null; yield return null;
        AssertServerRoster(leaders[1], secondTeam);
        first.Pending.SetResult(Ledger(first, leaders[0], firstTeam, 99));
        yield return null; yield return null;
        Assert.AreEqual(second.UserId, ui.CanonicalLobbyProjection.Profile.UserId);
        AssertServerRoster(leaders[1], secondTeam);
        second.Revoke(); yield return null; yield return null; yield return null;
        AssertLocalRoster();
        Assert.IsTrue(staleRead.IsCompleted);
    }
}
