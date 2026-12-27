using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Install ONLY beside lobby-redesign-play-tests.cs in Assets/tests/play-mode.
// Reuses its temporary account, directory overrides, settings backup and teardown.
public sealed class AvatarNativeCapturePlayTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    LobbyRedesignPlayTests fixture;
    LocalGameUI ui;
    string output;
    readonly List<string> errors = new List<string>();
    readonly StringBuilder report = new StringBuilder();
    static object Field(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);
    IEnumerator Existing(string name, params object[] args) =>
        (IEnumerator)typeof(LobbyRedesignPlayTests).GetMethod(name, Private).Invoke(fixture, args);
    void Log(string text, string stack, LogType kind)
    {
        if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)
            errors.Add(kind + ": " + text + "\n" + stack);
    }
    [SetUp] public void Setup()
    {
        output = Environment.GetEnvironmentVariable("MONSTER_POUCH_AVATAR_CAPTURES");
        if (string.IsNullOrWhiteSpace(output)) output = Path.Combine(Path.GetTempPath(), "MonsterPouchAvatarQA", Guid.NewGuid().ToString("N"));
        output = Path.GetFullPath(output); Directory.CreateDirectory(output);
        Application.logMessageReceived += Log;
        fixture = new LobbyRedesignPlayTests(); fixture.Setup();
        report.AppendLine("Unity=" + Application.unityVersion + "; GPU=" + SystemInfo.graphicsDeviceType);
        report.AppendLine("Output=" + output);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        // Existing teardown disables/destroys UI before restoring real-account paths.
        try { if (fixture != null) yield return fixture.Cleanup(); }
        finally
        {
            Application.logMessageReceived -= Log;
            report.AppendLine("Errors=" + errors.Count);
            foreach (string error in errors) report.AppendLine(error);
            File.WriteAllText(Path.Combine(output, "report.txt"), report.ToString());
            Debug.Log("Avatar QA report: " + Path.Combine(output, "report.txt"));
        }
    }
    Button Button(string name) => ui.CanvasRoot.GetComponentsInChildren<Button>()
        .Last(b => b.name == name && b.gameObject.activeInHierarchy);
    IEnumerator Capture(string name)
    {
        yield return null; yield return null;
        Assert.AreEqual(new Vector2Int(720, 1280), new Vector2Int(Screen.width, Screen.height));
        string path = Path.Combine(output, name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        for (int frame = 0; frame < 120; frame++)
        {
            yield return null;
            if (frame >= 3 && File.Exists(path) && new FileInfo(path).Length > 24) break;
        }
        Assert.IsTrue(File.Exists(path), path);
        // Inspect the PNG IHDR without texture readback or changing import settings.
        byte[] png = File.ReadAllBytes(path);
        int Width(int offset) => (png[offset] << 24) | (png[offset+1] << 16) | (png[offset+2] << 8) | png[offset+3];
        Assert.Greater(png.Length, 24); Assert.AreEqual(720, Width(16)); Assert.AreEqual(1280, Width(20));
        report.AppendLine("Captured=" + name + "; bytes=" + png.Length + "; pixels=720x1280");
    }
    void AuditTextures()
    {
        var ids = ui.Match.Config.Units.Where(u => u != null).Select(u => u.Id).Distinct().OrderBy(id => id).ToArray();
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var db = assemblies.Select(a => a.GetType("UnityEditor.AssetDatabase")).First(t => t != null);
        var importerType = assemblies.Select(a => a.GetType("UnityEditor.AssetImporter")).First(t => t != null);
        var guidMethod = db.GetMethod("AssetPathToGUID", new[] { typeof(string) });
        var pathMethod = db.GetMethod("GetAssetPath", new[] { typeof(UnityEngine.Object) });
        var importerMethod = importerType.GetMethod("GetAtPath", new[] { typeof(string) });
        int failed = 0; var guids = new HashSet<string>();
        report.AppendLine("id\tloaded\twidth\theight\tfilter\tmaxSize\tGUID\tassetPath\tpass");
        foreach (string id in ids)
        {
            var texture = Resources.Load<Texture2D>("MonsterPouch/UI/ProfilePersonalityIcons/" + id);
            string path = texture == null ? "" : (string)pathMethod.Invoke(null, new object[] { texture });
            string guid = string.IsNullOrEmpty(path) ? "" : (string)guidMethod.Invoke(null, new object[] { path });
            object importer = string.IsNullOrEmpty(path) ? null : importerMethod.Invoke(null, new object[] { path });
            int maximum = importer == null ? -1 : (int)importer.GetType().GetProperty("maxTextureSize").GetValue(importer);
            bool pass = texture != null && texture.width == 512 && texture.height == 512 && texture.filterMode == FilterMode.Bilinear && maximum == 512 && !string.IsNullOrEmpty(guid) && guids.Add(guid);
            if (!pass) failed++;
            report.AppendLine(id + "\t" + (texture != null) + "\t" + (texture != null ? texture.width : 0) + "\t" + (texture != null ? texture.height : 0) + "\t" + (texture != null ? texture.filterMode.ToString() : "missing") + "\t" + maximum + "\t" + guid + "\t" + path + "\t" + pass);
        }
        File.WriteAllText(Path.Combine(output, "textures.tsv"), report.ToString());
        Assert.AreEqual(45, ids.Length, "The catalogue must contain the expected 45 unique IDs.");
        Assert.AreEqual(0, failed, "See textures.tsv: require all 45 native textures, Bilinear and maxSize=512.");
    }
    [UnityTest] public IEnumerator SelectorAndHudAt720x1280()
    {
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "Run with GPU; omit -nographics.");
        yield return Existing("LoadEstablishedAccount");
        ui = (LocalGameUI)Field(fixture, "ui");
        yield return Existing("Resize", 720, 1280);
        AuditTextures();
        var store = (LocalGuestProfileStore)typeof(LobbyRedesignPlayTests).GetProperty("Store", Private).GetValue(fixture);
        var bugaloo = ui.Match.Config.Get("bugaloo");
        Assert.IsTrue(store.Reload().OwnsCharacter(bugaloo.Id));
        Assert.AreEqual(3, bugaloo.Tricks.Length);
        foreach (var trick in bugaloo.Tricks)
            if (!store.Reload().OwnsAbility(bugaloo.Id, trick.Id))
                Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,
                    store.UnlockAbility(ui.Match.Config, "qa:avatar:" + trick.Id, bugaloo.Id, trick.Id, GuestUnlockSource.NormalPouch));
        ui.ShowProfileAvatars(); yield return null;
        Assert.AreEqual(LobbyAvatarSelection.DefaultId, ui.SelectedProfileAvatar);
        Assert.IsTrue(Button("Player avatar " + LobbyAvatarSelection.DefaultId).interactable);
        Assert.AreEqual(1, LobbyAvatarSelection.Available(store.Reload(), ui.Match.Config.Units).Length);
        Assert.IsTrue(ui.SelectProfileAvatar("bugaloo"));
        ui.ShowProfileAvatars(); yield return null;
        // Keep neutral and the first locked entries visible, then scroll just enough
        // to include Bugaloo's selected tile together with nearby locked portraits.
        yield return Capture("01-selector-top-neutral-locked");
        var scroll = ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Last(s => s.name == "Avatar viewport");
        var selected = (RectTransform)Button("Player avatar bugaloo").transform;
        float rowTop = -selected.anchoredPosition.y;
        float maximumY = Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height);
        float offset = Mathf.Clamp(rowTop - 144, 0, maximumY);
        scroll.verticalNormalizedPosition = maximumY > 0 ? 1 - offset / maximumY : 1;
        yield return Capture("02-selector-bugaloo-selected-locked");
        var locked = ui.Match.Config.Units.First(u => u != null && !store.Reload().OwnsCharacter(u.Id));
        var lockedButton = Button("Player avatar " + locked.Id);
        Assert.IsTrue(lockedButton.interactable);
        var availability = lockedButton.GetComponent<AbilityAvailabilityVisual>();
        Assert.IsNotNull(availability); Assert.IsTrue(availability.IsGrayscale);
        var grayGraphic = lockedButton.GetComponentInChildren<PlayerAvatarGraphic>();
        Assert.IsNotNull(grayGraphic.material.shader); Assert.IsTrue(grayGraphic.material.shader.isSupported);
        Assert.IsFalse(ui.SelectProfileAvatar(locked.Id));
        // Dispatch the real UI handler and verify its inspection modal.
        ExecuteEvents.Execute(lockedButton.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        yield return null;
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t => t.name == "Avatar requirement"));
        yield return Capture("03-locked-requirement");
        ui.CloseModal();
        Assert.AreEqual("bugaloo", ui.SelectedProfileAvatar);
        string guestPath = Path.Combine((string)typeof(LobbyRedesignPlayTests).GetProperty("GuestDirectory", Private).GetValue(fixture), "guest-profile.json");
        string profileBefore = File.ReadAllText(guestPath);
        Assert.IsTrue(ui.Match.StartMatch("bugaloo", new[] { "stein" }, 1905), ui.Match.Notice);
        ui.Match.enabled = false; ui.RenderPage(); yield return null; yield return null;
        foreach (string hud in new[] { "Player round HUD", "Enemy round HUD" })
        {
            var root = ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(t => t.name == hud && t.gameObject.activeInHierarchy);
            var portrait = root.Find("Hero portrait");
            Assert.IsNotNull(portrait.GetComponent<LobbyControlFace>(), hud + " frame");
            var graphic = portrait.Find("Profile artwork").GetComponent<PlayerAvatarGraphic>();
            Assert.IsNotNull(graphic); Assert.IsNotNull(graphic.mainTexture);
            if (hud == "Player round HUD") Assert.AreEqual("bugaloo", graphic.CharacterId);
            report.AppendLine(hud + "; avatar=" + graphic.CharacterId + "; framed=true");
        }
        yield return Capture("04-preparation-hud-frames");
        ui.Match.Ready(); yield return null;
        yield return Capture("05-combat-hud-frames");
        Assert.AreEqual(profileBefore, File.ReadAllText(guestPath), "Visual match fixture must not alter profile inventory.");
        report.AppendLine("Native UI checks passed; Android physical touch and human visual approval remain separate.");
        Assert.AreEqual(0, errors.Count, string.Join("\n", errors));
    }
}
