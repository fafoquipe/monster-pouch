using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Exercise the real page, widgets and click handlers without running Awake,
// starting account services or giving the fixture access to a real wallet.
public sealed class ShopCasePresentationPlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string User = "ugs:ShopCasePresentationFixture";
    const string LanguageKey = "monster-pouch.language";
    const long MaxOnline = 9007199254740991L;
    static readonly string Hash = new string('a', 64);
    static readonly PropertyInfo GuestPath = typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride", BindingFlags.Static | BindingFlags.NonPublic);
    static readonly PermanentCurrency[] Currencies = { PermanentCurrency.Earthcoins, PermanentCurrency.Suncoins, PermanentCurrency.Saturncoins };
    GameObject driver, canvas;
    RectTransform root;
    LocalGameUI ui;
    MatchConfig config;
    GuestShopOffer[] cases;
    LocalGuestProfileStore store;
    Binding binding;
    InteractionCaptureGameView view;
    string directory, previousDirectory, profileId, language;
    bool spanish;

    static T Create<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T), Hidden, null, args, null);
    static OnlineCanonicalProfile Profile(long revision, long earth, long sun, long saturn) => Create<OnlineCanonicalProfile>(
        new object(), "shop-fixture-" + revision, User, Hash, revision, 0L, 0L, earth, sun, saturn, new[] { "cael" },
        Array.Empty<OnlineCanonicalAbilityAccess>(), 1, 0, Array.Empty<string>(), Array.Empty<string>(), null, new string('b', 64), null);

    sealed class Binding : ICanonicalLobbyProfileBinding, IGeneralShopCommerceBinding
    {
        public string UserId => User;
        public bool IsCurrent => true;
        public event Action Revoked { add { } remove { } }
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => Task.FromResult(Profile(10, 25, 30, 80));
        public Task<OnlineGeneralShopIntent> GetPendingAsync(CancellationToken cancel) => Task.FromResult<OnlineGeneralShopIntent>(null);
        public readonly TaskCompletionSource<OnlineGeneralShopQuote> Response = new TaskCompletionSource<OnlineGeneralShopQuote>();
        public int Requests, Purchases;
        public string Requested;
        public Task<OnlineGeneralShopQuote> QuoteAsync(string id, CancellationToken cancel)
        { Requests++; Requested = id; return Response.Task; }
        public void Reply(GuestShopOffer offer, GuestShopStatus status)
        {
            string json = "{\"Status\":" + (int)status + ",\"Revision\":10,\"ProfileId\":\"" + new string('c', 32) +
                "\",\"Offer\":" + JsonUtility.ToJson(offer) + ",\"Odds\":[],\"NominalOdds\":[]}";
            Response.SetResult(Create<OnlineGeneralShopQuote>(User, offer.Id, 10L, "{}", json, new object()));
        }
        public Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopQuote quote, GuestShopPayment payment, CancellationToken cancel)
        { Purchases++; return Task.FromResult<OnlineGeneralShopPurchase>(null); }
        public Task<OnlineGeneralShopPurchase> RecoverAsync(CancellationToken cancel)
        { Purchases++; return Task.FromResult<OnlineGeneralShopPurchase>(null); }
        public void Dispose() { }
    }

    [SetUp] public void SaveState()
    {
        previousDirectory = (string)GuestPath.GetValue(null);
        spanish = GameText.Spanish;
        language = PlayerPrefs.HasKey(LanguageKey) ? PlayerPrefs.GetString(LanguageKey) : null;
    }
    [UnityTearDown] public IEnumerator Restore()
    {
        try
        {
            if (ui != null) { ui.CloseModal(); Call("DisposeCanonicalLobbyProjection"); }
            binding?.Response.TrySetResult(null);
            if (canvas != null) Object.DestroyImmediate(canvas);
            if (driver != null) Object.DestroyImmediate(driver);
            if (config != null) Object.DestroyImmediate(config);
        }
        finally
        {
            view?.RestoreSelection();
            GuestPath.SetValue(null, previousDirectory);
            if (profileId != null) PlayerPrefs.DeleteKey(ShopMachineUnlockState.PreferenceKey(profileId));
            GameText.SetLanguage(spanish);
            if (language == null) PlayerPrefs.DeleteKey(LanguageKey); else PlayerPrefs.SetString(LanguageKey, language);
            PlayerPrefs.Save();
            if (directory != null && Directory.Exists(directory))
            {
                var prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "EronyaShopCaseTests")) + Path.DirectorySeparatorChar;
                Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                Directory.Delete(directory, true);
            }
            directory = profileId = null; binding = null;
        }
        if (view != null) yield return view.WaitForRestoration();
        view = null;
    }

    static void Set(object owner, string name, object value)
    {
        var property = owner.GetType().GetProperty(name, Hidden | BindingFlags.Public);
        if (property != null) property.SetValue(owner, value);
        else owner.GetType().GetField(name, Hidden).SetValue(owner, value);
    }
    object Call(string method, params object[] args) => typeof(LocalGameUI).GetMethod(method, Hidden).Invoke(ui, args);
    RectTransform Find(string name) => root.GetComponentsInChildren<RectTransform>().Single(t => t.name == name);
    Button Inspect(GuestShopOffer offer) => Find("Shop inspect " + offer.Id).GetComponent<Button>();
    bool Has(string prefix) => root.GetComponentsInChildren<Transform>().Any(t => t.name.StartsWith(prefix, StringComparison.Ordinal));

    IEnumerator Open(bool online, bool es, int width, int height)
    {
        view = new InteractionCaptureGameView();
        yield return view.Open(width, height);
        GameText.SetLanguage(es);
        driver = new GameObject("Shop case test driver"); driver.SetActive(false);
        ui = driver.AddComponent<LocalGameUI>();
        var match = driver.AddComponent<MatchController>();
        config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        Set(match, "Config", config); Set(match, "Phase", MatchPhase.Menu); Set(ui, "Match", match);
        canvas = new GameObject("Shop case canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var display = canvas.GetComponent<Canvas>();
        display.renderMode = RenderMode.ScreenSpaceOverlay; display.sortingOrder = 25000;
        var screen = new Vector2(width, height);
        var fit = PortraitViewport.Fit(screen, Screen.safeArea, out float scale);
        canvas.GetComponent<CanvasScaler>().scaleFactor = scale;
        root = new GameObject("Shop portrait", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(canvas.transform, false); root.sizeDelta = new Vector2(540, 960);
        root.anchoredPosition = (fit.center - screen * .5f) / scale;
        var backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        backdrop.transform.SetParent(canvas.transform, false); backdrop.transform.SetAsFirstSibling();
        Set(ui, "screenBackdrop", backdrop.GetComponent<Image>());
        Set(ui, "font", Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold"));
        Set(ui, "headingFont", Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"));
        Set(ui, "CanvasRoot", root); Set(ui, "page", root); Set(ui, "fullCanvas", canvas.transform);
        Set(ui, "appliedSafeArea", Screen.safeArea); Set(ui, "menuPage", "shop"); Set(ui, "menuTab", 0); Set(ui, "shopSection", 1);
        if (online)
        {
            binding = new Binding();
            ui.ConfigureCanonicalLobbyProjection(Hash, _ => Task.FromResult<ICanonicalLobbyProfileBinding>(binding));
            ui.ConfigureGeneralShopCommerce(_ => Task.FromResult<IGeneralShopCommerceBinding>(binding));
        }
        else
        {
            directory = Path.Combine(Path.GetTempPath(), "EronyaShopCaseTests", Guid.NewGuid().ToString("N"));
            GuestPath.SetValue(null, directory);
            string gifts = (string)typeof(LocalGameUI).GetProperty("AccountDailyGiftDirectory", Hidden).GetValue(ui);
            Assert.AreEqual(Path.Combine(directory, "DailyGifts"), gifts, "Keep all guest reads in the fixture.");
            store = new LocalGuestProfileStore(directory); profileId = store.OpenOrCreate(false).ProfileId;
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected, store.ChooseStarter(config, "cael"));
            Set(ui, "guestProfileStore", store); Set(ui, "guestProfile", store.Reload());
        }
        yield return null;
        Canvas.ForceUpdateCanvases();
        cases = ((GuestShopCatalogue)Call("LoadShopCatalogue")).Offers.Where(o => o.Kind == GuestShopOfferKind.FactionCase).ToArray();
        Assert.IsNotEmpty(cases);
        Call(online ? "RenderCanonicalLobbyWallet" : "RenderShopRoom");
        Call("RenderDockedNavigation");
        yield return null;
        Canvas.ForceUpdateCanvases();
    }

    static Rect Bounds(RectTransform target)
    {
        var corners = new Vector3[4]; target.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
    }
    static void Complete(Text label, string expected)
    {
        Assert.AreEqual(expected, label.text, label.name);
        Assert.IsFalse(label.raycastTarget); Assert.IsFalse(label.supportRichText);
        var generator = label.cachedTextGenerator;
        generator.Populate(label.text, label.GetGenerationSettings(label.rectTransform.rect.size));
        Assert.GreaterOrEqual(generator.characterCountVisible, expected.Length, label.name);
        Assert.AreEqual(1, generator.lineCount, label.name);
    }
    static void Inside(Rect outer, Rect inner)
    {
        Assert.GreaterOrEqual(inner.xMin, outer.xMin - .1f); Assert.LessOrEqual(inner.xMax, outer.xMax + .1f);
        Assert.GreaterOrEqual(inner.yMin, outer.yMin - .1f); Assert.LessOrEqual(inner.yMax, outer.yMax + .1f);
    }
    Text[] Wallet(bool online, params long[] values)
    {
        var labels = new Text[3];
        var plates = new Rect[3];
        for (int i = 0; i < 3; i++)
        {
            var plate = Find("Shop wallet " + Currencies[i]);
            plates[i] = Bounds(plate); Inside(Screen.safeArea, plates[i]);
            var amount = labels[i] = Find(online ? "Canonical shop amount " + i : "Shop wallet amount " + Currencies[i]).GetComponent<Text>();
            Complete(amount, LobbyAccountSummary.Number(values[i]));
            Inside(plates[i], Bounds(amount.rectTransform));
            var icon = plate.GetComponentsInChildren<Image>().Single(x => x.name == "Art");
            Assert.IsNotNull(icon.sprite); Assert.IsFalse(Bounds(icon.rectTransform).Overlaps(Bounds(amount.rectTransform)));
            if (i == 0) continue;
            Assert.AreEqual(plates[0].center.y, plates[i].center.y, .1f);
            Assert.AreEqual(Bounds(labels[0].rectTransform).center.y, Bounds(amount.rectTransform).center.y, .1f);
            Assert.Less(plates[i-1].xMax, plates[i].xMin);
        }
        return labels;
    }
    void CheckPage(bool es)
    {
        var sign = Find("Shop awning"); var art = sign.GetComponentInChildren<Image>();
        var sprite = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/shop-toy-awning");
        Assert.IsNotNull(sprite); Assert.AreSame(sprite, art.sprite); Assert.IsFalse(art.raycastTarget);
        Inside(Screen.safeArea, Bounds(sign)); Inside(Bounds(sign), Bounds(Find("Shop title")));
        Complete(Find("Shop title").GetComponent<Text>(), es ? "TIENDA" : "SHOP");
        Assert.Less(Bounds(Find("Shop wallet Earthcoins")).yMax, Bounds(sign).yMin);
        Assert.Less(Bounds(Find("Shop tab 1")).yMax, Bounds(Find("Shop wallet Earthcoins")).yMin);
        Assert.IsFalse(Has("Shop price ")); Assert.IsFalse(Has("Shop buy ")); Assert.IsFalse(Has("Canonical shop confirm "));
        foreach (var offer in cases)
        {
            var card = Find("Shop offer " + offer.Id);
            var button = Inspect(offer);
            Assert.IsTrue(button.interactable); Assert.GreaterOrEqual(((RectTransform)button.transform).rect.height, 44f);
            var text = card.GetComponentsInChildren<Text>().Single();
            Assert.IsTrue(text.transform.IsChildOf(button.transform)); Complete(text, es ? "COMPRAR" : "BUY");
            var expected = Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/" + offer.WorldId);
            Assert.IsNotNull(expected); Assert.IsTrue(card.GetComponentsInChildren<Image>().Any(i => i.sprite == expected));
            if (offer.RequiredTrophies > 0)
            {
                Assert.IsNotNull(button.transform.Find("Locked"));
                Assert.IsTrue(card.GetComponentsInChildren<Button>().Any(b => b != button && b.interactable));
            }
        }
    }
    void CheckDetail(GuestShopOffer offer, bool online)
    {
        Canvas.ForceUpdateCanvases();
        var detail = Find("Shop confirmation " + offer.Id);
        var expected = Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/" + offer.WorldId);
        Assert.IsTrue(detail.GetComponentsInChildren<Image>().Any(i => i.sprite == expected));
        var costs = new[] { offer.EarthCost, offer.SunCost, offer.SaturnCost };
        var options = new[] { "Earth", "Sun", "Saturn" };
        Assert.AreEqual(3, detail.GetComponentsInChildren<Text>().Count(t => t.name.StartsWith("Shop price ")));
        for (int i = 0; i < options.Length; i++)
        {
            var button = Find((online ? "Canonical shop confirm " : "Shop buy ") + options[i]);
            var price = button.GetComponentsInChildren<Text>().Single(t => t.name == "Shop price " + Currencies[i]);
            Complete(price, costs[i].ToString(CultureInfo.InvariantCulture));
            Inside(Bounds(button), Bounds(price.rectTransform)); Inside(Screen.safeArea, Bounds(button));
            if (online) Assert.IsTrue(button.GetComponent<Button>().interactable);
        }
    }
    IEnumerator Capture(string name)
    {
        var folder = Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if (string.IsNullOrWhiteSpace(folder)) yield break;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "qa16-shop-" + name + ".png");
        var previous = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
        var modal = root.GetComponentInChildren<LobbyModalFrost>();
        if (modal != null)
        {
            var group = modal.GetComponent<CanvasGroup>();
            for (int i = 0; i < 90 && group.alpha < .99f; i++) { view.RepaintForCapture(); yield return null; }
        }
        Canvas.ForceUpdateCanvases(); view.RepaintForCapture(); yield return null;
        ScreenCapture.CaptureScreenshot(path);
        for (int i = 0; i < 90; i++)
        {
            view.RepaintForCapture(); yield return null;
            if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > previous && new FileInfo(path).Length > 64) yield break;
        }
        Assert.Fail("Missing capture " + path);
    }

    [UnityTest] public IEnumerator GuestSpanishCardsOpenThreeExactPricesWithoutSpending()
    {
        yield return Open(false, true, 540, 960);
        var profile = store.Reload(); CheckPage(true);
        Wallet(false, Currencies.Select(c => profile.FreeBalance(c)).ToArray());
        yield return Capture("guest-es");
        var offer = cases.First(o => o.RequiredTrophies == 0);
        Inspect(offer).onClick.Invoke(); yield return null;
        CheckDetail(offer, false);
        Assert.AreEqual(profile.Revision, store.Reload().Revision);
        yield return Capture("guest-es-prices");
    }

    [UnityTest] public IEnumerator EnglishOnlineWaitsForActualQuoteAndDoesNotPurchase()
    {
        yield return Open(true, false, 1080, 2400);
        CheckPage(false); Wallet(true, 25, 30, 80);
        Assert.Zero(binding.Requests); Assert.Zero(binding.Purchases);
        yield return Capture("online-en");
        var offer = cases.First(o => o.RequiredTrophies == 0);
        Inspect(offer).onClick.Invoke(); yield return null;
        Assert.AreEqual(offer.Id, binding.Requested); Assert.IsTrue(Has("Shop preparing offer"));
        Assert.IsFalse(Has("Shop price ")); Assert.IsFalse(Has("Canonical shop confirm "));
        // Deliberately different from all three catalogue costs.
        offer.EarthCost = MaxOnline; offer.SunCost = 3017; offer.SaturnCost = 419;
        binding.Reply(offer, GuestShopStatus.Ready); yield return null; yield return null;
        CheckDetail(offer, true); Assert.AreEqual(1, binding.Requests); Assert.Zero(binding.Purchases);
        yield return Capture("online-en-prices");
    }

    [UnityTest] public IEnumerator CanonicalRefreshKeepsThreeCompleteLongBalancesOnOneLine()
    {
        yield return Open(true, true, 540, 960);
        var labels = Wallet(true, 25, 30, 80);
        var scroll = Find("Shop viewport").GetComponent<ScrollRect>(); var content = scroll.content;
        content.anchoredPosition = new Vector2(0, 60);
        Assert.IsTrue(ui.CanonicalLobbyProjection.ObserveProfile(Profile(11, MaxOnline, MaxOnline-1, MaxOnline-2)));
        Call("RefreshCanonicalLobbyLabels"); Canvas.ForceUpdateCanvases();
        CollectionAssert.AreEqual(labels, Wallet(true, MaxOnline, MaxOnline-1, MaxOnline-2));
        Assert.AreSame(content, scroll.content); Assert.AreEqual(60f, content.anchoredPosition.y, .1f);
        Assert.Zero(binding.Requests); Assert.Zero(binding.Purchases);
        yield return Capture("online-es-long");
    }

    [UnityTest] public IEnumerator LockedOnlineCaseStillAllowsInspectionButNeverOffersConfirmation()
    {
        yield return Open(true, true, 540, 960);
        CheckPage(true);
        var locked = cases.First(o => o.RequiredTrophies > 0);
        Inspect(locked).onClick.Invoke();
        Assert.AreEqual(locked.Id, binding.Requested);
        binding.Reply(locked, GuestShopStatus.Locked); yield return null; yield return null;
        Assert.IsTrue(Has("Shop notice")); Assert.IsFalse(Has("Shop price "));
        Assert.IsFalse(Has("Canonical shop confirm ")); Assert.Zero(binding.Purchases);
    }

    [UnityTest] public IEnumerator GuestAmountsKeepEveryInt64DigitInTheSmallPortrait()
    {
        yield return Open(false, false, 320, 568);
        CheckPage(false);
        foreach (var currency in Currencies)
            Find("Shop wallet amount " + currency).GetComponent<Text>().text = LobbyAccountSummary.Number(long.MaxValue);
        Canvas.ForceUpdateCanvases();
        Wallet(false, long.MaxValue, long.MaxValue, long.MaxValue);
    }
}
