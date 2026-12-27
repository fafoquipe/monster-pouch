using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using MonsterPouch.Local.Updates;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Synthetic, inactive trees only. No scene, Awake, account, filesystem, download, ad or purchase is started.
public sealed class CleanPlayerPresentationPlayTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string Hash = new string('a', 64);
    static readonly string[] Forbidden = { "local mode", "modo local", "progreso del servidor", "server progress",
        "sin copas ni premios", "no cups or rewards", "migration", "migración", "recompensas no", "rewards unavailable" };
    GameObject root;
    LocalGameUI ui;
    MatchConfig config;
    CanonicalLobbyProfileController controller;
    Binding binding;
    bool spanish, hadLanguage;
    string language;

    sealed class Binding : ICanonicalLobbyProfileBinding, IOnlineMatchResolverIdentity, IOnlineAuthorityTransport
    {
        internal int Status = 200, Reads;
        internal string Error;
        internal TaskCompletionSource<OnlineCanonicalProfile> Pending;
        bool disposed;
        readonly OnlineCanonicalProfileClient client;
        public string PlayerId => "Blue";
        public string UserId => "ugs:Blue";
        public bool IsCurrent => !disposed;
        public event Action Revoked { add { } remove { } }
        internal Binding()
        {
            var units = new[] { new OnlineCanonicalUnit("bugaloo", true, Array.Empty<string>()) }
                .Concat(Enumerable.Range(0, 43).Select(i => new OnlineCanonicalUnit("fixture" + i.ToString("D2"), false, Array.Empty<string>())));
            client = new OnlineCanonicalProfileClient("https://fixture.invalid", this, new OnlineCanonicalCatalogue(Hash, units), this);
        }
        public Task<string> AccessTokenAsync(CancellationToken cancel) => Task.FromResult("explicit-presentation-fixture");
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => Pending != null ? Pending.Task : client.ReadProgressAsync(cancel);
        public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string body, int maximum, CancellationToken cancel)
        {
            Assert.That(url, Does.StartWith("https://fixture.invalid/")); Reads++;
            string json = Status == 200 ? "{\"schema\":1,\"userId\":\"ugs:Blue\",\"catalogueSha256\":\"" + Hash + "\",\"revision\":10," +
                "\"trophies\":135,\"highestTrophies\":1800,\"earthkens\":25,\"sunkens\":30,\"earnedSaturnkens\":80," +
                "\"inventory\":{\"characterIds\":[\"bugaloo\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}}," +
                "\"progress\":{\"level\":3,\"experience\":19,\"unlocks\":[],\"completedMatches\":[]},\"selectedLoadout\":null," +
                "\"migration\":{\"source\":\"owner-approved-legacy\",\"proposalSha256\":\"" + new string('b', 64) + "\"},\"receipt\":null}" :
                "{\"error\":\"" + Error + "\"}";
            return Task.FromResult(new OnlineAuthorityResponse { Status = Status, ContentType = "application/json", Body = json });
        }
        public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel)
            => throw new AssertionException("No socket belongs to a presentation test.");
        public void Dispose() { if (disposed) return; disposed = true; Pending?.TrySetCanceled(); client.Dispose(); }
    }

    [SetUp] public void Setup()
    {
        spanish = GameText.Spanish; hadLanguage = PlayerPrefs.HasKey("monster-pouch.language");
        language = PlayerPrefs.GetString("monster-pouch.language");
        root = new GameObject("Clean player presentation fixture", typeof(RectTransform), typeof(Canvas)); root.SetActive(false);
        var canvas = (RectTransform)root.transform; canvas.sizeDelta = new Vector2(540, 960);
        ui = root.AddComponent<LocalGameUI>();
        Set(ui, "CanvasRoot", canvas); Set(ui, "page", canvas);
        var font = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Set(ui, "font", font); Set(ui, "headingFont", font);
        var match = root.AddComponent<MatchController>();
        var asset = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"); Assert.IsNotNull(asset);
        config = asset.CreateRuntimeConfig(); Set(match, "Config", config); Set(match, "Phase", MatchPhase.Menu); Set(ui, "Match", match);
        binding = new Binding();
    }
    [TearDown] public void Cleanup()
    {
        controller?.Dispose(); binding?.Dispose(); Object.DestroyImmediate(root); Object.DestroyImmediate(config);
        GameText.SetLanguage(spanish);
        if (hadLanguage) PlayerPrefs.SetString("monster-pouch.language", language); else PlayerPrefs.DeleteKey("monster-pouch.language");
    }
    static void Set(object target, string name, object value)
    {
        var property = target.GetType().GetProperty(name, Private | BindingFlags.Public);
        if (property != null) property.SetValue(target, value);
        else { var field = target.GetType().GetField(name, Private); Assert.IsNotNull(field, name); field.SetValue(target, value); }
    }
    static object Invoke(object target, string name, params object[] args)
    {
        var method = target.GetType().GetMethod(name, Private); Assert.IsNotNull(method, name); return method.Invoke(target, args);
    }
    void State(string state, bool es)
    {
        GameText.SetLanguage(es);
        if (state == "loading") binding.Pending = new TaskCompletionSource<OnlineCanonicalProfile>();
        if (state == "migration") { binding.Status = 409; binding.Error = "canonical_profile_migration_required"; }
        if (state == "unavailable") { binding.Status = 503; binding.Error = "canonical-server-rejected"; }
        controller = new CanonicalLobbyProfileController(Hash, _ => Task.FromResult<ICanonicalLobbyProfileBinding>(state == "signin" ? null : binding));
        if (state != "local")
        {
            var refresh = controller.RefreshAsync();
            if (state != "loading") refresh.GetAwaiter().GetResult();
        }
        var expected = state == "local" ? CanonicalLobbyProfileState.Local : state == "loading" ? CanonicalLobbyProfileState.Loading :
            state == "migration" ? CanonicalLobbyProfileState.MigrationRequired : state == "signin" ? CanonicalLobbyProfileState.SignInRequired :
            state == "ready" ? CanonicalLobbyProfileState.Ready : CanonicalLobbyProfileState.Unavailable;
        Assert.AreEqual(expected, controller.State, "The fake must reach the real controller state before checking presentation.");
        Set(ui, "canonicalLobby", controller);
    }
    void NoAmbientDiagnostics()
    {
        Assert.IsFalse(root.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Lobby progress source" || t.name == "Canonical shop source"),
            "Removed rows must leave no empty label, hit target or inactive replacement.");
        foreach (var text in root.GetComponentsInChildren<Text>(true))
            foreach (var forbidden in Forbidden) Assert.That((text.text ?? "").ToLowerInvariant(), Does.Not.Contain(forbidden), text.name);
    }

    [TestCase("local", true)] [TestCase("local", false)] [TestCase("loading", true)] [TestCase("loading", false)]
    [TestCase("ready", true)] [TestCase("ready", false)] [TestCase("migration", true)] [TestCase("migration", false)]
    [TestCase("unavailable", true)] [TestCase("unavailable", false)] [TestCase("signin", true)] [TestCase("signin", false)]
    public void HeaderHasRealControlsAndBalancesWithoutAmbientDiagnosticRows(string state, bool es)
    {
        State(state, es); Invoke(ui, "RenderLobbyHeader"); NoAmbientDiagnostics();
        var trophy = root.GetComponentsInChildren<Text>(true).Single(t => t.name == "Lobby trophy amount");
        Assert.AreEqual(state == "ready" ? "135" : "0", trophy.text); Assert.IsFalse(trophy.raycastTarget);
        var buttons = root.GetComponentsInChildren<Button>(true);
        Assert.AreEqual(8, buttons.Length, "Two resources, news, settings, avatar, trophies, cases and missions remain available.");
        foreach (string name in new[] { "Lobby news", "Lobby settings", "Lobby trophies", "Lobby missions", "Lobby cases" })
            Assert.IsTrue(buttons.Single(b => b.name == name).interactable, name);
        Assert.AreEqual(state == "ready" ? 1 : state == "local" || state == "loading" || state == "signin" ? 0 : 1, binding.Reads);
    }

    [TestCase("ready", true)] [TestCase("ready", false)] [TestCase("unavailable", true)] [TestCase("unavailable", false)]
    public void WalletKeepsThreeAmountsAndAnActionWithoutTheSourceRow(string state, bool es)
    {
        State(state, es); Invoke(ui, "DrawCanonicalLobbyWallet", 24f); NoAmbientDiagnostics();
        var amounts = root.GetComponentsInChildren<Text>(true).Where(t => t.name.StartsWith("Canonical shop amount ", StringComparison.Ordinal)).OrderBy(t => t.name).ToArray();
        CollectionAssert.AreEqual(state == "ready" ? new[] { "25", "30", "80" } : new[] { "—", "—", "—" }, amounts.Select(t => t.text).ToArray());
        Assert.IsTrue(amounts.All(t => !t.raycastTarget && !t.supportRichText));
        var action = root.GetComponentsInChildren<Button>(true).Single(); Assert.IsTrue(action.interactable);
        Assert.AreEqual(new Vector2(352, 64), ((RectTransform)action.transform).rect.size);
        Assert.AreEqual(-432, ((RectTransform)action.transform).anchoredPosition.y);
    }

    [TestCase(true)] [TestCase(false)]
    public void FailedRequestedRefreshShowsContextAndPreservesTheLastConfirmedBalance(bool es)
    {
        State("ready", es); Invoke(ui, "DrawCanonicalLobbyWallet", 24f);
        Assert.IsFalse(root.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Lobby notice"));
        binding.Status = 503; binding.Error = "canonical-server-rejected";
        Invoke(ui, "RefreshCanonicalLobbyWallet"); Invoke(ui, "RefreshCanonicalLobbyLabels");
        Assert.AreEqual(CanonicalLobbyProfileState.Unavailable, controller.State);
        Assert.AreEqual(80, controller.Profile.EarnedSaturnkens, "A presentation failure cannot replace a confirmed wallet.");
        var notice = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Lobby notice");
        Assert.IsTrue(notice.GetComponentsInChildren<Text>(true).Any(t => t.text.Contains(es ? "Comprueba tu conexión" : "Check your connection")));
        NoAmbientDiagnostics();
    }

    [Test] public void InactiveFrostDefersCaptureUntilThePanelIsShown()
    {
        var panel = new GameObject("Inactive frost lifecycle", typeof(RectTransform));
        panel.SetActive(false);
        try
        {
            var attach = typeof(LobbyModalFrost).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Static);
            attach.Invoke(null, new object[] { (RectTransform)panel.transform });
            var frost = panel.GetComponent<LobbyModalFrost>(); Assert.IsNotNull(frost, "A rendering PlayMode run must exercise the actual frost component.");
            var capture = typeof(LobbyModalFrost).GetField("capture", Private);
            Assert.IsNull(capture.GetValue(frost));
            Assert.AreEqual(1f, panel.GetComponent<CanvasGroup>().alpha);
            panel.SetActive(true);
            Assert.IsNotNull(capture.GetValue(frost), "Showing the panel starts capture without rebuilding it.");
            panel.SetActive(false);
            Assert.IsNull(capture.GetValue(frost), "Hiding the panel cancels the capture.");
            Assert.AreEqual(1f, panel.GetComponent<CanvasGroup>().alpha);
        }
        finally { Object.DestroyImmediate(panel); }
    }

    [TestCase(true)] [TestCase(false)]
    public void FriendlyRoomSubtitleDescribesTheActionWithoutExposingTheBackendPolicy(bool es)
    {
        GameText.SetLanguage(es); Assert.AreEqual(es ? "Invita a un amigo" : "Invite a friend", OnlineRoom.CasualLabel);
    }

    [TestCase(true, true)] [TestCase(true, false)] [TestCase(false, true)] [TestCase(false, false)]
    public void DownloadOverlayKeepsItsShieldAndActionsAndRetiresOnlyInactiveProgress(bool busy, bool es)
    {
        string[] names = { "State", "Message", "DownloadedBytes", "TotalBytes" };
        var properties = names.Select(n => typeof(ContentUpdateClient).GetProperty(n, BindingFlags.Public | BindingFlags.Static)).ToArray();
        var saved = properties.Select(p => p.GetValue(null)).ToArray();
        var go = new GameObject("Download presentation fixture", typeof(RectTransform)); go.transform.SetParent(root.transform, false);
        try
        {
            GameText.SetLanguage(es);
            properties[0].SetValue(null, busy ? ContentUpdateState.Downloading : ContentUpdateState.Retry);
            properties[1].SetValue(null, es ? "Descargando actualización…" : "Downloading update…");
            properties[2].SetValue(null, 1048576L); properties[3].SetValue(null, 2097152L);
            var overlay = go.AddComponent<ContentUpdateOverlay>(); Invoke(overlay, "Build"); Invoke(overlay, "Refresh");
            var all = go.GetComponentsInChildren<Transform>(true);
            var bytes = all.Single(t => t.name == "Bytes").GetComponent<Text>();
            var progress = all.Single(t => t.name == "Progress");
            Assert.AreEqual(busy, bytes.gameObject.activeSelf); Assert.AreEqual(busy, progress.gameObject.activeSelf);
            Assert.AreEqual(busy, bytes.text.Contains(" MB")); Assert.IsFalse(bytes.raycastTarget);
            Assert.AreEqual(busy ? new Vector2(500, 290) : new Vector2(500, 250), ((RectTransform)all.Single(t => t.name == "Update panel")).sizeDelta);
            Assert.IsTrue(all.Single(t => t.name == "Input shield").GetComponent<Image>().raycastTarget);
            var keepPlaying = go.GetComponentsInChildren<Button>(true).Single(b => b.name == (es ? "CONTINUAR" : "CONTINUE"));
            Assert.AreEqual(!busy, keepPlaying.gameObject.activeSelf);
            Assert.IsTrue(go.GetComponentsInChildren<Button>(true).Any(b => b.name == (es ? "REINTENTAR" : "RETRY")));
            Assert.IsTrue(go.GetComponentsInChildren<Button>(true).Any(b => b.name == (es ? "ACTUALIZAR" : "UPDATE")));
            NoAmbientDiagnostics();
        }
        finally { for (int i = 0; i < properties.Length; i++) properties[i].SetValue(null, saved[i]); Object.DestroyImmediate(go); }
    }
}
