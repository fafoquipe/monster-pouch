#if ERONYA_BOT_BETA
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class GuestBotBetaSkinsPlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string directory, id;
    LocalGuestProfileStore store;
    LocalGameUI ui;
    RectTransform detail;
    void Set(string name, object value) => typeof(LocalGameUI).GetField(name, Hidden).SetValue(ui, value);
    void Invoke(string name) => typeof(LocalGameUI).GetMethod(name, Hidden).Invoke(ui, null);

    // Historical fixture in an isolated QA directory. Replay the bot ladder without a scene,
    // a player account, or an online receipt. The skin transaction itself uses the real store.
    void Open(int wins, int saturn)
    {
        directory = Path.Combine(Path.GetTempPath(), nameof(GuestBotBetaSkinsPlayTests), Guid.NewGuid().ToString("N"));
        store = new LocalGuestProfileStore(directory);
        var profile = store.OpenOrCreate(false);
        id = profile.ProfileId;
        string now = DateTime.UtcNow.ToString("O");
        profile.StarterSelections.Add(new StarterSelection { ReceiptId = StarterRoster.LegacyReceiptId,
            TimestampUtc = now, Deck = new SavedDeck { Monster = "popow", Whelps = StarterRoster.LegacyWhelps.ToArray() } });
        profile.OnboardingStage = GuestOnboardingStage.Tutorial;
        foreach (var character in new[] { "arboreo", "bugaloo", "kayon" })
            profile.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt { CharacterId = character,
                ReceiptId = "qa-skin:" + character, TimestampUtc = now, Source = GuestUnlockSource.Tutorial });
        profile.WalletEvents.Add(new GuestWalletEvent { Id = "qa-skin-history", SourceId = "historical-fixture-only",
            Kind = GuestWalletEventKind.FreeCredit, TimestampUtc = now,
            Amounts = new[] { new PlayerMachineAmount { Currency = PermanentCurrency.Saturncoins, Amount = saturn } } });
        var engine = GuestTrophyLadder.CreateEngine();
        for (int i = 0; i < wins; ++i)
        {
            string match = Guid.NewGuid().ToString("N");
            var receipt = new TrophyMatchReceipt { PlayerId = id, OpponentPlayerId = "local-bot", MatchId = match,
                SourceModeId = "bot", PlayerTrophiesBefore = profile.Trophies, Outcome = TrophyMatchOutcome.Victory,
                Eligibility = TrophyMatchEligibility.ApprovedLocalBot,
                EligibilityEvidenceId = GuestTrophyLadder.BotPolicyId + ":" + match + ":3:0" };
            var result = engine.Record(profile.TrophyLadder, receipt, profile.TrophyLadder.Revision);
            Assert.AreEqual(TrophyLadderStatus.Applied, result.Status, result.Reason);
            profile.TrophyLadder = result.State;
        }
        profile.Revision++;
        typeof(LocalGuestProfileStore).GetMethod("Save", Hidden).Invoke(store, new object[] { profile });
        detail = new GameObject("Guest skin gallery", typeof(RectTransform)).GetComponent<RectTransform>();
        Bind();
    }

    void Bind()
    {
        var root = new GameObject("Guest skin fixture");
        root.SetActive(false); // Do not run LocalGameUI.Awake.
        ui = root.AddComponent<LocalGameUI>();
        typeof(LocalGameUI).GetProperty("Match").SetValue(ui, root.AddComponent<MatchController>());
        Set("guestProfileStore", store);
        Set("guestProfile", store.Reload());
        Invoke("SetupCharacterSkinCommerce");
        Set("activeModal", detail);
        typeof(LocalGameUI).GetMethod("BeginCharacterSkinCommerceDetail", Hidden).Invoke(ui, new object[] { detail });
        Assert.IsNull(ui.CharacterSkinCommerce);
        Assert.AreEqual(id, CharacterSkinRuntime.Selection.ProfileId);
    }

    void Buy(CharacterSkin skin)
    {
        int finished = 0;
        ui.RequestCharacterSkinPurchase(skin, () => finished++);
        Assert.AreEqual(1, finished);
    }

    [Test] public void FiveReceiptsSpendOnlyEarnedSaturnThenEquippedArtSurvivesReopen()
    {
        Open(60, 240);
        Assert.AreEqual(5, CharacterSkinCatalog.All.Count);
        foreach (var skin in CharacterSkinCatalog.All)
        {
            Assert.IsTrue(ui.CanPurchaseCharacterSkin(skin), skin.Id);
            Assert.IsFalse(CharacterSkinRuntime.Select(skin.CharacterId, skin.Id));
            Buy(skin);
            Assert.IsNull(CharacterSkinRuntime.Selection.Selected(skin.CharacterId));
            Assert.IsTrue(CharacterSkinRuntime.Select(skin.CharacterId, skin.Id));
            Assert.IsFalse(ui.CanPurchaseCharacterSkin(skin));
            Buy(skin);
        }
        Invoke("DisposeCharacterSkinCommerce");
        Object.Destroy(ui.gameObject);
        CharacterSkinRuntime.Clear();
        store = new LocalGuestProfileStore(directory);
        Bind();
        var saved = store.Reload();
        Assert.AreEqual(0, saved.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(5, saved.WalletEvents.Count(e => e.Kind == GuestWalletEventKind.CharacterSkinPurchase));
        foreach (var skin in CharacterSkinCatalog.All)
        {
            Assert.AreSame(skin, CharacterSkinRuntime.Selection.Selected(skin.CharacterId));
            Assert.NotNull(CharacterSkinArtwork.Icon(skin));
            Assert.AreSame(CharacterSkinArtwork.Icon(skin), CharacterSkinArtwork.MenuIcon(skin.CharacterId, null));
            Assert.IsTrue(CharacterSkinRuntime.Select(skin.CharacterId, ""));
            Assert.IsNull(CharacterSkinRuntime.Selection.Selected(skin.CharacterId));
        }
    }

    [Test] public void MilestoneBalanceClosedDetailAndUntrustedPreferenceCannotGrantSkins()
    {
        Open(0, 40);
        var dragon = CharacterSkinCatalog.Find("pombu-dragon");
        var brol = CharacterSkinCatalog.Find("brol-decorated");
        Assert.That(ui.CharacterSkinPurchaseReason(dragon), Does.Contain("1800"));
        Assert.IsFalse(ui.CanPurchaseCharacterSkin(CharacterSkinCatalog.Find("wudo-nutcracker")));
        PlayerPrefs.SetString(CharacterSkinSelection.PreferenceKey(id, brol.CharacterId), brol.Id);
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected(brol.CharacterId));
        Assert.IsTrue(ui.CanPurchaseCharacterSkin(brol));
        Invoke("EndCharacterSkinCommerceDetail");
        Buy(brol);
        Assert.AreEqual(40, store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsFalse(store.Reload().OwnsCharacterSkin(brol.Entitlement));
    }

    [TearDown] public void Cleanup()
    {
        CharacterSkinRuntime.Clear();
        if (ui != null) Object.Destroy(ui.gameObject);
        if (detail != null) Object.Destroy(detail.gameObject);
        if (id != null)
        {
            foreach (var skin in CharacterSkinCatalog.All)
                PlayerPrefs.DeleteKey(CharacterSkinSelection.PreferenceKey(id, skin.CharacterId));
            PlayerPrefs.Save();
        }
        var prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), nameof(GuestBotBetaSkinsPlayTests))) + Path.DirectorySeparatorChar;
        if (directory != null && Path.GetFullPath(directory).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}
#endif
