using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class DevelopmentAccountModePlayTests
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly PropertyInfo[] Overrides = new[] { "GuestProfileDirectoryOverride", "DeckDirectoryOverride", "ProgressionDirectoryOverride", "DevelopmentPersistentDirectoryOverride" }
        .Select(n => typeof(LocalGameUI).GetProperty(n, BindingFlags.NonPublic | BindingFlags.Static)).ToArray();
    static readonly string[] AccountKeys = { "monster-pouch.monster", "monster-pouch.whelps", CardTableTheme.PreferenceKey, CardTableTheme.LobbyPreferenceKey };
    string root;
    string[] oldOverrides, oldAccountValues;
    bool[] oldAccountPresence;
    bool spanish, hadLanguage;
    string oldLanguage, oldScope;
    readonly HashSet<string> scopedKeys = new HashSet<string>();
    LocalGameUI ui;
    DevelopmentAccountStore Accounts => new DevelopmentAccountStore(root);

    [UnitySetUp] public IEnumerator Setup()
    {
        root = Path.Combine(Path.GetTempPath(), "MPDevUI", Guid.NewGuid().ToString("N").Substring(0, 12));
        oldOverrides = Overrides.Select(p => (string)p.GetValue(null)).ToArray();
        foreach (var property in Overrides) property.SetValue(null, null);
        Overrides[3].SetValue(null, root);
        oldScope = (string)typeof(LocalAccountPreferences).GetField("DevelopmentScope", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        oldAccountValues = AccountKeys.Select(k => PlayerPrefs.GetString(k)).ToArray();
        oldAccountPresence = AccountKeys.Select(PlayerPrefs.HasKey).ToArray();
        spanish = GameText.Spanish; hadLanguage = PlayerPrefs.HasKey("monster-pouch.language"); oldLanguage = PlayerPrefs.GetString("monster-pouch.language");
        yield return Load();
    }

    IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return WaitForUi();
    }
    IEnumerator WaitForUi()
    {
        yield return null; yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.IsNotNull(ui); ui.Match.enabled = false;
        float deadline = Time.realtimeSinceStartup + 10f;
        while (LoadingArtworkScreen.IsBlocking && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        foreach (string key in AccountKeys) scopedKeys.Add(LocalAccountPreferences.Key(key));
    }
    Button Button(string name) => ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b => b.name == name && b.gameObject.activeInHierarchy);
    void Settings() => typeof(LocalGameUI).GetMethod("ShowLobbySettings", Private).Invoke(ui, null);
    bool Has(string name) => ui.CanvasRoot.GetComponentsInChildren<Transform>().Any(t => t.name == name && t.gameObject.activeInHierarchy);
    LocalGuestProfile ReadProfile() => Accounts.Open(ui.Match.Config);

    [UnityTest] public IEnumerator DevelopmentDefaultShowsAllBoardsAndOneHomeDailyCasesRouteInBothLanguages()
    {
        var profile = ReadProfile();
        Assert.AreEqual(45, profile.GetOwnedCharacterIds().Count);
        Assert.IsNotNull(CharacterSkinRuntime.Selection);
        foreach (var skin in CharacterSkinCatalog.All) Assert.IsTrue(CharacterSkinRuntime.Selection.CanUse(skin), skin.Id);
        Assert.IsNull(ui.CharacterSkinCommerce, "The isolated visual account must not request canonical purchases.");
        foreach (TableStyle style in Enum.GetValues(typeof(TableStyle))) Assert.IsTrue(ui.CanSelectTrophyBoard(style), style.ToString());
        foreach (bool es in new[] { true, false })
        {
            GameText.SetLanguage(es); ui.RenderPage(); yield return null;
            Assert.AreEqual(es ? "ESTUCHES" : "CASES", Button("Lobby cases").GetComponentInChildren<Text>().text);
            Button("Lobby cases").onClick.Invoke(); yield return null;
            Assert.IsTrue(Has("Pouch room panel")); Button("Close pouch room").onClick.Invoke(); yield return null;
            Button("Lobby settings").onClick.Invoke(); yield return null;
            Assert.IsFalse(Has("Pouch room"), "Quick settings must not duplicate Cases inventory.");
            Button("Open settings").onClick.Invoke(); yield return null;
            Assert.AreEqual(es ? "COMENZAR DESDE CERO" : "START FROM ZERO", Button("Development start fresh").GetComponentInChildren<Text>().text);
            Assert.AreEqual(es ? "DESBLOQUEAR TODO" : "UNLOCK ALL", Button("Development unlock all").GetComponentInChildren<Text>().text);
            yield return Capture(es ? "development-settings-es" : "development-settings-en");
            ui.CloseModal();
        }
        for (int i = 0; i < AccountKeys.Length; i++)
        { Assert.AreEqual(oldAccountPresence[i], PlayerPrefs.HasKey(AccountKeys[i])); Assert.AreEqual(oldAccountValues[i], PlayerPrefs.GetString(AccountKeys[i])); }
    }

    [UnityTest] public IEnumerator ConfirmationCancelAndDirtyGateDoNotChangeTheAccount()
    {
        string identity = ReadProfile().ProfileId;
        Settings(); Button("Development start fresh").onClick.Invoke(); yield return null;
        Assert.IsTrue(Button("Confirm development account change").interactable);
        yield return Capture("development-reset-confirmation");
        Button("Cancel development account change").onClick.Invoke(); yield return null;
        Assert.AreEqual(identity, ReadProfile().ProfileId);
        typeof(LocalGameUI).GetField("pendingDeckJson", Private).SetValue(ui, "pending-fixture");
        Button("Development start fresh").onClick.Invoke(); yield return null;
        Assert.IsFalse(Button("Confirm development account change").interactable);
        yield return Capture("development-pending-save-gate");
        Assert.AreEqual(identity, ReadProfile().ProfileId);
        typeof(LocalGameUI).GetField("pendingDeckJson", Private).SetValue(ui, null);
    }

    [UnityTest] public IEnumerator ConfirmedFreshResetRestartsWithStarterAndStaysFreshUntilExplicitUnlockAll()
    {
        string before = ReadProfile().ProfileId;
        Settings(); Button("Development start fresh").onClick.Invoke();
        Button("Confirm development account change").onClick.Invoke(); yield return WaitForUi();
        var fresh = ReadProfile();
        Assert.AreNotEqual(before, fresh.ProfileId); Assert.AreEqual(DevelopmentAccountMode.Fresh, fresh.DevelopmentMode);
        Assert.IsFalse(Has("Starter selection"));
        Assert.AreEqual(1, fresh.StarterSelections.Count);
        Assert.AreEqual(StarterRoster.QuickReceiptId, fresh.Starter.ReceiptId);
        Assert.AreEqual("cael", fresh.Starter.Deck.Monster);
        CollectionAssert.AreEquivalent(new[] { "cael", "arboreo", "guarda-veterano" }, fresh.GetOwnedCharacterIds());
        Assert.AreEqual(GuestOnboardingStage.Tutorial, fresh.OnboardingStage);
        Assert.IsTrue(ui.FirstContactTutorialActive);
        foreach (var skin in CharacterSkinCatalog.All) Assert.IsFalse(CharacterSkinRuntime.Selection?.CanUse(skin) == true, skin.Id);
        Assert.AreEqual(0, fresh.Trophies); Assert.IsFalse(ui.CanSelectTrophyBoard(TableStyle.CampoReal));
        yield return Load();
        var reopened = ReadProfile();
        Assert.AreEqual(fresh.ProfileId, reopened.ProfileId);
        Assert.AreEqual(DevelopmentAccountMode.Fresh, reopened.DevelopmentMode);
        Assert.IsFalse(Has("Starter selection"));
        Assert.AreEqual(1, reopened.StarterSelections.Count);
        CollectionAssert.AreEquivalent(fresh.GetOwnedCharacterIds(), reopened.GetOwnedCharacterIds());
        Assert.IsTrue(ui.FirstContactTutorialActive);
        Button("Exit first contact tutorial").onClick.Invoke(); yield return null;
        Assert.AreEqual(MatchPhase.Menu, ui.Match.Phase);
        Settings(); Button("Development unlock all").onClick.Invoke(); yield return null;
        Assert.IsTrue(Button("Confirm development account change").interactable);
        Button("Confirm development account change").onClick.Invoke(); yield return WaitForUi();
        Assert.AreEqual(fresh.ProfileId, ReadProfile().ProfileId); Assert.AreEqual(45, ReadProfile().GetOwnedCharacterIds().Count);
        Assert.IsFalse(Has("Starter selection")); Assert.IsTrue(ui.CanSelectTrophyBoard(TableStyle.CampoReal));
        Assert.IsNotNull(CharacterSkinRuntime.Selection);
        foreach (var skin in CharacterSkinCatalog.All) Assert.IsTrue(CharacterSkinRuntime.Selection.CanUse(skin), skin.Id);
    }

    [UnityTest] public IEnumerator ResourceSelectorValidatesAddsOnceAndReopensInBothLanguages()
    {
        var initial=ReadProfile();
        var balances=Enum.GetValues(typeof(PermanentCurrency)).Cast<PermanentCurrency>().ToDictionary(c=>c,initial.FreeBalance);
        foreach(bool es in new[]{true,false})
        {
            GameText.SetLanguage(es); ui.RenderPage(); Settings();
            Assert.AreEqual(es?"AÑADIR RECURSOS":"ADD RESOURCES",Button("Development add resources").GetComponentInChildren<Text>().text);
            Button("Development add resources").onClick.Invoke(); yield return null;
            foreach(PermanentCurrency currency in Enum.GetValues(typeof(PermanentCurrency)))
            {
                Button("Development resource "+currency).onClick.Invoke(); yield return null;
                long before=ReadProfile().FreeBalance(currency);
                var input=ui.CanvasRoot.GetComponentsInChildren<InputField>().Last(i=>i.name=="Development resource amount"&&i.gameObject.activeInHierarchy);
                Assert.AreEqual(TouchScreenKeyboardType.NumberPad,input.keyboardType);
                Assert.AreEqual(InputField.CharacterValidation.Integer,input.characterValidation);
                var confirm=Button("Confirm development resources");
                foreach(string invalid in new[]{"","0","-2","9999999"})
                {input.SetTextWithoutNotify(invalid);confirm.onClick.Invoke();Assert.AreEqual(before,ReadProfile().FreeBalance(currency));}
                input.text="20"; confirm.onClick.Invoke(); confirm.onClick.Invoke(); yield return null;
                Assert.IsFalse(confirm.interactable); Assert.AreEqual(before+20,ReadProfile().FreeBalance(currency));
                Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text==(es?"NUEVO SALDO: ":"NEW BALANCE: ")+(before+20)));
                yield return Capture("development-resource-"+currency+(es?"-es":"-en"));
                Settings(); Button("Development add resources").onClick.Invoke(); yield return null;
                Assert.AreEqual(before+20,ReadProfile().FreeBalance(currency));
            }
            ui.CloseModal();
        }
        yield return Load();
        foreach(var pair in balances)
            Assert.AreEqual(pair.Value+40,ReadProfile().FreeBalance(pair.Key),"Scene reload must preserve every resource.");
        var earned=typeof(LocalGameUI).GetMethod("LobbyEarnedBalance",Private);
        Assert.AreEqual(balances[PermanentCurrency.Saturncoins]+40,(long?)earned.Invoke(ui,new object[]{DailyGiftCurrency.Saturnkens}),"Local HUD reads earned DEV Saturnkens.");
        Settings(); Button("Development add resources").onClick.Invoke(); yield return null;
        typeof(LocalGameUI).GetField("pendingDeckJson",Private).SetValue(ui,"pending-fixture");
        Button("Development resource "+PermanentCurrency.Saturncoins).onClick.Invoke(); yield return null;
        Assert.IsFalse(Button("Confirm development resources").interactable);
        typeof(LocalGameUI).GetField("pendingDeckJson",Private).SetValue(ui,null);
    }

    IEnumerator Capture(string name)
    {
        string folder = Environment.GetEnvironmentVariable("MONSTER_POUCH_DEV_ACCOUNT_CAPTURES");
        if (string.IsNullOrWhiteSpace(folder)) yield break;
        Directory.CreateDirectory(folder); string path = Path.Combine(folder, name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        for (int i = 0; i < 30 && !File.Exists(path); i++) yield return null;
        Assert.IsTrue(File.Exists(path));
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (ui != null) { ui.CloseModal(); ui.gameObject.SetActive(false); Object.Destroy(ui.gameObject); }
        yield return null;
        for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, oldOverrides[i]);
        typeof(LocalAccountPreferences).GetField("DevelopmentScope", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, oldScope);
        foreach (string key in scopedKeys) if (!AccountKeys.Contains(key)) PlayerPrefs.DeleteKey(key);
        GameText.SetLanguage(spanish);
        if (hadLanguage) PlayerPrefs.SetString("monster-pouch.language", oldLanguage); else PlayerPrefs.DeleteKey("monster-pouch.language");
        PlayerPrefs.Save();
        string allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MPDevUI")) + Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(root).StartsWith(allowed, StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}
