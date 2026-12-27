using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Run with a rendering GameView. No desktop capture, test labels or account rewards.
// Reuses the established-account fixture's isolated Guest/Progress/Deck stores.
public sealed class ReleaseVisualAcceptancePlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Ambience = "monster-pouch.ambience-volume";
    static string DefaultOutput => Path.GetFullPath("Logs/visual-acceptance");
    LobbyRedesignPlayTests isolated;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    string output, caseName;
    bool hadAmbience, oldListenerPause;
    float oldAmbience, oldListenerVolume, oldTimeScale;
    readonly StringBuilder report = new StringBuilder();
    readonly List<string> errors = new List<string>();
    readonly List<GameObject> scratch = new List<GameObject>();
    readonly Dictionary<string, Vector2> briefSizes = new Dictionary<string, Vector2>();
    readonly string[] stringKeys = { "monster-pouch.language", "monster-pouch.player-name", CardTableTheme.PreferenceKey, CardTableTheme.LobbyPreferenceKey, "monster-pouch.decks.v1", "monster-pouch.progress.v1", "monster-pouch.monster", "monster-pouch.whelps" };
    readonly string[] floatKeys = { "monster-pouch.volume", "monster-pouch.music-volume", Ambience };
    string[] originalStrings; float[] originalFloats; bool[] hadStrings, hadFloats;
    PropertyInfo[] overrides; object[] originalOverrides; bool oldSpanish;

    object FixtureField(string name) => typeof(LobbyRedesignPlayTests).GetField(name, Hidden).GetValue(isolated);
    IEnumerator Existing(string name, params object[] args) =>
        (IEnumerator)typeof(LobbyRedesignPlayTests).GetMethod(name, Hidden).Invoke(isolated, args);
    void Log(string text, string stack, LogType type)
    { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(type + ": " + text + "\n" + stack); }

    [SetUp] public void Setup()
    {
        report.Clear(); errors.Clear(); scratch.Clear(); briefSizes.Clear(); view = null; ui = null;
        caseName = TestContext.CurrentContext.Test.Name;
        output = Environment.GetEnvironmentVariable("MONSTER_POUCH_RELEASE_CAPTURES");
        if (string.IsNullOrWhiteSpace(output)) output = DefaultOutput;
        output = Path.GetFullPath(output); Directory.CreateDirectory(output);
        hadAmbience = PlayerPrefs.HasKey(Ambience); oldAmbience = PlayerPrefs.GetFloat(Ambience);
        originalStrings = stringKeys.Select(PlayerPrefs.GetString).ToArray(); hadStrings = stringKeys.Select(PlayerPrefs.HasKey).ToArray();
        originalFloats = floatKeys.Select(k => PlayerPrefs.GetFloat(k)).ToArray(); hadFloats = floatKeys.Select(PlayerPrefs.HasKey).ToArray(); oldSpanish = GameText.Spanish;
        overrides = new[] { "GuestProfileDirectoryOverride", "ProgressionDirectoryOverride", "DeckDirectoryOverride" }
            .Select(n => typeof(LocalGameUI).GetProperty(n, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
        originalOverrides = overrides.Select(p => p.GetValue(null)).ToArray();
        oldListenerPause = AudioListener.pause; oldListenerVolume = AudioListener.volume; oldTimeScale = Time.timeScale;
        // Silence the test session without changing the user's persisted audio controls.
        AudioListener.volume = 0;
        Application.logMessageReceived += Log;
        isolated = new LobbyRedesignPlayTests(); isolated.Setup();
        report.AppendLine("Case=" + caseName + "; Unity=" + Application.unityVersion + "; GPU=" + SystemInfo.graphicsDeviceType);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        // The shared cleanup destroys the live UI before removing the temporary account
        // and restores all three store overrides, language, string settings and music/SFX.
        try
        {
            foreach (var go in scratch) if (go != null) Object.Destroy(go);
            scratch.Clear();
            // The shared fixture then restores and checks the original pre-fixture view.
            Exception resizeError = null;
            try { view?.RestoreSelection(); } catch (Exception e) { resizeError = e; }
            if (isolated != null) yield return isolated.Cleanup();
            if (resizeError != null) throw resizeError;
        }
        finally
        {
            // Belt-and-braces restoration if a shared-cleanup assertion throws.
            for (int i = 0; i < overrides.Length; i++) overrides[i].SetValue(null, originalOverrides[i]);
            GameText.SetLanguage(oldSpanish);
            for (int i = 0; i < stringKeys.Length; i++)
                if (hadStrings[i]) PlayerPrefs.SetString(stringKeys[i], originalStrings[i]); else PlayerPrefs.DeleteKey(stringKeys[i]);
            for (int i = 0; i < floatKeys.Length; i++)
                if (hadFloats[i]) PlayerPrefs.SetFloat(floatKeys[i], originalFloats[i]); else PlayerPrefs.DeleteKey(floatKeys[i]);
            if (isolated != null)
            {
                var originalView = FixtureField("gameView"); var selection = (PropertyInfo)FixtureField("sizeSelection");
                if (originalView != null && selection != null) { selection.SetValue(originalView, (int)FixtureField("previousSize")); originalView.GetType().GetMethod("Repaint").Invoke(originalView, null); }
            }
            if (hadAmbience) PlayerPrefs.SetFloat(Ambience, oldAmbience); else PlayerPrefs.DeleteKey(Ambience);
            PlayerPrefs.Save(); AudioListener.pause = oldListenerPause; AudioListener.volume = oldListenerVolume;
            Time.timeScale = oldTimeScale; Application.logMessageReceived -= Log;
            report.AppendLine("Errors=" + errors.Count);
            foreach (string error in errors) report.AppendLine(error);
            File.WriteAllText(Path.Combine(output, caseName + ".txt"), report.ToString());
        }
    }

    IEnumerator Load(int width, int height)
    {
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "A GPU is required for engine screenshots.");
        yield return Existing("Load", true); ui = (LocalGameUI)FixtureField("ui");
        view = new InteractionCaptureGameView(); yield return view.Open(width, height);
        typeof(LocalGameUI).GetMethod("UpdateLayout", Hidden).Invoke(ui, null);
        ui.Match.enabled = false; ui.Match.SetLocalAbilityAccess(AbilityAccessSnapshot.Unrestricted);
        ui.CloseModal();
    }
    RectTransform Part(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true)
        .Single(x => x.name == name && x.gameObject.activeInHierarchy);
    static Vector2 Center(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
    IEnumerator Settle()
    {
        float deadline = Time.realtimeSinceStartup + 20;
        while ((!ui.BriefReady || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking); Assert.IsFalse(ui.MapTransitionActive); Assert.IsTrue(ui.BriefReady);
        yield return new WaitForSecondsRealtime(.35f); yield return null;
    }
    IEnumerator Capture(string name)
    {
        yield return null; yield return null; Canvas.ForceUpdateCanvases();
        string path = Path.Combine(output, name + ".png");
        // A stale PNG must never make a failed new capture look successful.
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        for (int i = 0; i < 120; i++)
        { yield return null; if (i >= 3 && File.Exists(path) && new FileInfo(path).Length > 24) break; }
        Assert.IsTrue(File.Exists(path), path); byte[] png = File.ReadAllBytes(path);
        Assert.Greater(png.Length, 24);
        int Dimension(int i) => png[i] << 24 | png[i + 1] << 16 | png[i + 2] << 8 | png[i + 3];
        Assert.AreEqual(Screen.width, Dimension(16)); Assert.AreEqual(Screen.height, Dimension(20));
        report.AppendLine("Captured=" + path + "; pixels=" + Screen.width + "x" + Screen.height + "; bytes=" + png.Length);
    }
    void AuditAll45()
    {
        var ids = ui.Match.Config.Units.Where(x => x != null).Select(x => x.Id).Distinct().OrderBy(x => x).ToArray();
        Assert.AreEqual(45, ids.Length);
        var go = new GameObject("temporary native figure audit", typeof(RectTransform), typeof(CanvasRenderer)); scratch.Add(go);
        // Detached: resource/identity audit only; deliberately absent from screenshots.
        var figure = go.AddComponent<LobbyFrameGraphic>(); figure.rectTransform.sizeDelta = new Vector2(100, 100);
        foreach (string id in ids)
        {
            Assert.IsTrue(figure.Configure(id, false, LobbyArtworkContext.DeckShelf, true), id);
            Assert.AreEqual(id, figure.UnitId, id); Assert.IsNotNull(figure.CurrentSprite, id);
            Assert.Greater(figure.BodyWidth, 0, id); Assert.Greater(figure.BodyHeight, 0, id);
            report.AppendLine("Native figure=" + id + "; sprite=" + figure.CurrentSprite.name + "; body=" + figure.BodyWidth + "x" + figure.BodyHeight);
        }
        Object.Destroy(go);
    }
    IEnumerator ReserveThree()
    {
        ui.Match.Player.AddCombatCoins(100);
        for (int attempt = 0; attempt < 12 && ui.Match.Player.BankedUnits.Count() < 3; attempt++)
        {
            for (int slot = 0; slot < ui.Match.Player.Offers.Count && ui.Match.Player.BankedUnits.Count() < 3; slot++)
            {
                var offer = ui.Match.Player.Offers[slot]; if (offer == null) continue;
                if (ui.Match.Player.BankedUnits.Any(x => x.Definition.Id == offer.UnitId)) continue;
                var graphic = Part("offer-" + slot).GetComponentInChildren<LobbyFrameGraphic>();
                Assert.IsNotNull(graphic); Assert.AreEqual(offer.UnitId, graphic.UnitId); Assert.IsNotNull(graphic.CurrentSprite);
                briefSizes[offer.UnitId] = new Vector2(graphic.BodyWidth, graphic.BodyHeight);
                Assert.IsTrue(ui.Match.BuyAndPlace(slot, offer.Token, null, true), ui.Match.Notice);
                ui.RenderPage(); yield return null; yield return null;
            }
            if (ui.Match.Player.BankedUnits.Count() < 3)
                Assert.IsTrue(ui.Match.Player.TryReroll(ui.Match.Player.OfferVersion, out string reason), reason);
        }
        Assert.AreEqual(3, ui.Match.Player.BankedUnits.Count(), "Fixture requires three distinct figures.");
        ui.RenderPage(); yield return null; yield return null;
    }
    IEnumerator Bank(int width, int height)
    {
        yield return Load(width, height); AuditAll45();
        Assert.IsTrue(ui.Match.StartMatch("serya", new[] { "pokrak", "jazar", "tsu" }, 261126, "naturalis", "naturalis"), ui.Match.Notice);
        ui.RenderPage(); yield return Settle(); yield return ReserveThree();
        var figures = ui.Match.Player.BankedUnits.ToArray(); int coins = ui.Match.Player.Coins;
        var compactSizes = figures.ToDictionary(x => x.Definition.Id, x => {
            var g = Part("bank-unit-" + x.Definition.Id).GetComponentInChildren<LobbyFrameGraphic>();
            Assert.IsNotNull(g.CurrentSprite, x.Definition.Id); Assert.AreEqual(x.Definition.Id, g.UnitId);
            return new Vector2(g.BodyWidth, g.BodyHeight);
        });
        yield return Capture("bank-brief-naturalis-" + width + "x" + height);
        ui.ToggleBankContents(); yield return new WaitForSecondsRealtime(.35f);
        Assert.IsTrue(ui.BankExpanded);
        foreach (var owned in figures)
        {
            var g = Part("bank-unit-" + owned.Definition.Id).GetComponentInChildren<LobbyFrameGraphic>();
            Assert.AreEqual(owned.Definition.Id, g.UnitId); Assert.IsNotNull(g.CurrentSprite);
            // Compare the same figure across bank views, not an unrelated character's dimensions.
            Assert.That(g.BodyWidth, Is.EqualTo(briefSizes[owned.Definition.Id].x).Within(.05f));
            Assert.That(g.BodyHeight, Is.EqualTo(briefSizes[owned.Definition.Id].y).Within(.05f));
            var compact = compactSizes[owned.Definition.Id];
            Assert.That(g.BodyWidth / g.BodyHeight, Is.EqualTo(compact.x / compact.y).Within(.005f), "Bank scaling must preserve physique.");
        }
        Assert.AreEqual(coins, ui.Match.Player.Coins);
        yield return Capture("bank-expanded-three-naturalis-" + width + "x" + height);
        Part("Bank return to Brief").GetComponent<Button>().onClick.Invoke(); yield return null; yield return null;
        Assert.IsFalse(ui.BankExpanded);
        // Combat reveals both real sides and their contact shadows, with no artificial test HUD.
        Assert.IsTrue(ui.Match.Place(ui.Match.Player.Monster, ui.Match.Board.GetCell(4, 9)), ui.Match.Notice);
        foreach (var owned in figures) Assert.IsTrue(ui.Match.Place(owned, ui.Match.Board.GetCell(Array.IndexOf(figures, owned) + 1, 7)), ui.Match.Notice);
        typeof(MatchController).GetMethod("BeginCombat", Hidden).Invoke(ui.Match, null);
        yield return null; ui.Match.Pause(true); yield return null;
        foreach (BoardSide side in new[] { BoardSide.Blue, BoardSide.Red })
        {
            var actors = ui.Match.Actors.Values.Where(x => x.Side == side && x.IsAlive).ToArray(); Assert.IsNotEmpty(actors);
            foreach (var actor in actors)
            {
                var presentation = actor.GetComponent<UnitPresentation>(); Assert.IsNotNull(presentation); Assert.IsNotNull(presentation.Renderer.sprite);
                var shadow = actor.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r => r != presentation.Renderer && r.sprite == UnitPresentation.ContactShadowSprite);
                Assert.IsNotNull(shadow, actor.name + " contact shadow"); Assert.IsTrue(shadow.enabled); Assert.Greater(shadow.color.a, 0);
            }
        }
        yield return Capture("map-both-sides-shadows-naturalis-" + width + "x" + height);
        Assert.IsEmpty(errors, string.Join("\n", errors));
    }
    [UnityTest] public IEnumerator BankNaturalis540x960() { yield return Bank(540, 960); }
    [UnityTest] public IEnumerator BankNaturalis1080x2400() { yield return Bank(1080, 2400); }

    object Clock(BattleUnit unit) => ((IEnumerable)typeof(CombatSimulation).GetField("actors", Hidden).GetValue(ui.Match.Simulation))
        .Cast<object>().Single(a => (BattleUnit)a.GetType().GetField("Unit").GetValue(a) == unit);
    void Cast(string name, params BattleUnit[] actors) => typeof(CombatSimulation).GetMethod(name, Hidden)
        .Invoke(ui.Match.Simulation, actors.Select(Clock).ToArray());
    void Move(BattleUnit unit, int x, int y)
    {
        Assert.IsTrue(ui.Match.Board.TryRepositionUnit(unit, ui.Match.Board.GetCell(x, y)));
        unit.GetComponent<UnitPresentation>().SnapToCell();
    }
    IEnumerator DrawPaused()
    {
        // Match's automatic Update is disabled; zero simulation ticks can elapse here.
        ui.Match.Pause(false); yield return null; yield return null;
        ui.Match.Pause(true); yield return null;
    }
    Image[] VisibleEffects(string root) => Part("Combat status effects").GetComponentsInChildren<Image>()
        .Where(x => x.isActiveAndEnabled && x.color.a > .01f && (x.name == root || x.transform.parent.name == root)).ToArray();
    static void AssertGreenRadiation(Image particle)
    {
        Assert.IsNotNull(particle.sprite);
        var sprite = particle.sprite;
        Assert.That(sprite.name, Is.EqualTo("status-radiation-bubble").Or.EqualTo("status-radiation-pop"));
        // Radiation stores its green pigment and white glints in the sprite itself.
        // Its white Image tint must not make the visible-colour assertion fail. Read
        // the actual GPU texture: these procedural sprites intentionally discard CPU pixels.
        var texture = sprite.texture;
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Texture2D read = null;
        try
        {
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            read = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); read.Apply();
            var pixels = read.GetPixels32(); var rect = sprite.textureRect;
            double red = 0, green = 0, blue = 0, alpha = 0;
            for (int y = Mathf.RoundToInt(rect.yMin); y < Mathf.RoundToInt(rect.yMax); y++)
            for (int x = Mathf.RoundToInt(rect.xMin); x < Mathf.RoundToInt(rect.xMax); x++)
            {
                var pixel = pixels[y * texture.width + x];
                double weight = pixel.a / 255d * particle.color.a;
                red += pixel.r * particle.color.r * weight;
                green += pixel.g * particle.color.g * weight;
                blue += pixel.b * particle.color.b * weight;
                alpha += weight;
            }
            Assert.Greater(alpha, 0, "Radiation has visible sprite pixels after tint.");
            Assert.Greater(green, red, "Radiation's displayed pixels must be predominantly green, including its Image tint.");
            Assert.Greater(green, blue, "Radiation's displayed pixels must remain green rather than blue.");
        }
        finally
        {
            RenderTexture.active = previous;
            if (read != null) Object.Destroy(read);
            RenderTexture.ReleaseTemporary(target);
        }
    }
    [UnityTest] public IEnumerator SupportFootprintsFlamesAndJazzyUseRealRecords()
    {
        yield return Load(1080, 2400);
        Assert.IsTrue(ui.Match.StartMatch("serya", new[] { "pokrak", "jazar", "tsu" }, 261126, "naturalis", "naturalis"), ui.Match.Notice);
        ui.RenderPage(); yield return Settle(); yield return ReserveThree();
        Assert.IsTrue(ui.Match.Place(ui.Match.Player.Monster, ui.Match.Board.GetCell(4, 9)), ui.Match.Notice);
        foreach (var owned in ui.Match.Player.BankedUnits.ToArray())
        { int x = owned.Definition.Id == "pokrak" ? 2 : owned.Definition.Id == "jazar" ? 1 : 3; Assert.IsTrue(ui.Match.Place(owned, ui.Match.Board.GetCell(x, 7)), ui.Match.Notice); }
        typeof(MatchController).GetMethod("BeginCombat", Hidden).Invoke(ui.Match, null); yield return null;
        foreach (var actor in ui.Match.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor, true);
        var serya = ui.Match.Actors.Values.Single(x => x.Side == BoardSide.Blue && x.BaseStats.DefinitionId == "serya");
        var pokrak = ui.Match.Actors.Values.Single(x => x.Side == BoardSide.Blue && x.BaseStats.DefinitionId == "pokrak");
        var jazzy = ui.Match.Actors.Values.Single(x => x.Side == BoardSide.Blue && x.BaseStats.DefinitionId == "jazar");
        var ally = ui.Match.Actors.Values.Single(x => x.Side == BoardSide.Blue && x.BaseStats.DefinitionId == "tsu");
        var enemy = ui.Match.Actors.Values.First(x => x.Side == BoardSide.Red && x.IsAlive);
        Move(serya, 2, 6);
        int health = ally.CurrentHealth; Cast("SeryaShareFlame", serya); Cast("CastPokrakBubbles", pokrak);
        yield return DrawPaused();
        Assert.IsTrue(ui.Match.Simulation.HasSeryaSharedFlame(ally)); Assert.AreEqual(health, ally.CurrentHealth);
        var cells = new List<BoardCell>(); ui.Match.Simulation.CollectPokrakSupportCells(cells); Assert.AreEqual(9, cells.Count);
        var bubbles = VisibleEffects("pokrak-support-cell"); Assert.AreEqual(9, bubbles.Length);
        foreach (var bubble in bubbles) { Assert.IsNotNull(bubble.sprite); Assert.Greater(bubble.rectTransform.rect.width, 0); }
        var flames = VisibleEffects("fx-fire-imbue").Where(x => x.name == "effect-particle").ToArray();
        Assert.GreaterOrEqual(flames.Length, 2); Assert.IsTrue(flames.All(x => x.sprite != null));
        yield return Capture("support-serya-flames-pokrak-nine-1080x2400");
        // Clear through the simulation's lifecycle, then use a per-match editable area.
        foreach (var actor in ui.Match.Actors.Values) actor.ResetForCombat();
        ui.Match.Simulation.Step(CombatSimulation.TickDuration);
        ui.Match.Simulation.CollectPokrakSupportCells(cells); Assert.IsEmpty(cells, "Reset is consumed before casting a fresh support area.");
        Move(pokrak, 0, 9); Cast("CastPokrakBubbles", pokrak); yield return DrawPaused();
        ui.Match.Simulation.CollectPokrakSupportCells(cells); Assert.AreEqual(4, cells.Count); Assert.AreEqual(4, VisibleEffects("pokrak-support-cell").Length);
        yield return Capture("support-pokrak-edge-four-1080x2400");
        foreach (var actor in ui.Match.Actors.Values) actor.ResetForCombat();
        ui.Match.Simulation.Step(CombatSimulation.TickDuration);
        ui.Match.Simulation.CollectPokrakSupportCells(cells); Assert.IsEmpty(cells, "The second reset clears the previous edge cast.");
        // Edit only the isolated actor's captured runtime area; never a Resources asset.
        var areas = (Dictionary<string, AbilityAreaDefinition>)typeof(UnitStats).GetField("abilityAreas", Hidden).GetValue(pokrak.BaseStats);
        areas["pokrak-bubbles"] = new AbilityAreaDefinition { Shape = AbilityAreaShape.Cross, IncludeCenter = true, UpWidth = 1, UpDepth = 2 };
        Move(pokrak, 2, 7); Cast("CastPokrakBubbles", pokrak); Cast("ApplyJazzySlow", jazzy, enemy); yield return DrawPaused();
        ui.Match.Simulation.CollectPokrakSupportCells(cells); Assert.AreEqual(3, cells.Count); Assert.AreEqual(3, VisibleEffects("pokrak-support-cell").Length);
        Assert.IsTrue(enemy.IsSlowed); Assert.AreEqual("jazar-radiation", enemy.SlowEffectId);
        var toxic = VisibleEffects("fx-toxic").Where(x => x.name == "effect-particle").ToArray();
        Assert.IsNotEmpty(toxic); Assert.LessOrEqual(toxic.Length, 6);
        foreach (var particle in toxic) AssertGreenRadiation(particle);
        yield return Capture("support-pokrak-cross-jazzy-green-1080x2400");
        var frozen = toxic.Select(x => x.rectTransform.anchoredPosition).ToArray(); yield return null; yield return null;
        CollectionAssert.AreEqual(frozen, toxic.Select(x => x.rectTransform.anchoredPosition).ToArray(), "Paused effects must not advance with wall clock.");
        Assert.IsEmpty(errors, string.Join("\n", errors));
    }
}
