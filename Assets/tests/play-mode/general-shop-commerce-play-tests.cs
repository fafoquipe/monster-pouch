using System;
using System.Collections;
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

// Synthetic presentation trees. The UI component stays inactive (no Awake, services or scene).
// A separate active canvas lets real Button.onClick callbacks exercise the guarded UI flow.
// Internal DTOs are constructed explicitly by reflection because this assembly has no friend access.
public sealed class GeneralShopCommercePlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string User = "ugs:ShopUiPlayFixture";
    static readonly string Hash = new string('a', 64);
    GameObject owner, canvas;
    LocalGameUI ui;
    MatchConfig config;
    ProfileBinding profile;
    ShopBinding shop;
    GuestShopCatalogue catalogue;
    GuestShopOffer offer;
    bool spanish;
    static T Create<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T), Hidden, null, args, null);
    static OnlineCanonicalProfile Snapshot(long revision = 10, long balance = 80) => Create<OnlineCanonicalProfile>(
        new object(), "fixture-profile:" + revision + ":" + balance, User, Hash, revision, 135L, 1800L, 25L, 30L, balance,
        new[] { "cael" }, Array.Empty<OnlineCanonicalAbilityAccess>(), 3, 19, new[] { "road:1" }, new[] { "prior-match" }, null, new string('b', 64), null);
    sealed class ProfileBinding : ICanonicalLobbyProfileBinding
    {
        internal OnlineCanonicalProfile Profile = Snapshot();
        bool disposed;
        public string UserId => User;
        public bool IsCurrent => !disposed;
        public event Action Revoked { add { } remove { } }
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => Task.FromResult(Profile);
        public void Dispose() { disposed = true; }
    }
    sealed class ShopBinding : IGeneralShopCommerceBinding
    {
        internal GuestShopOffer Offer;
        internal int Quotes, Purchases, Recoveries;
        internal bool HoldQuote;
        internal OnlineGeneralShopIntent Pending;
        internal CancellationToken Cancel;
        internal readonly TaskCompletionSource<OnlineGeneralShopQuote> QuoteGate = new TaskCompletionSource<OnlineGeneralShopQuote>();
        internal readonly TaskCompletionSource<OnlineGeneralShopPurchase> PurchaseGate = new TaskCompletionSource<OnlineGeneralShopPurchase>();
        internal string ReplayRequest;
        bool disposed;
        public string UserId => User;
        public bool IsCurrent => !disposed;
        public event Action Revoked { add { } remove { } }
        internal OnlineGeneralShopQuote Quotation()
        {
            string json = "{\"Status\":0,\"Revision\":10,\"ProfileId\":\"" + new string('c', 32) + "\",\"Offer\":" + JsonUtility.ToJson(Offer) +
                ",\"MachineAttemptsInCycle\":2,\"DrawsUntilGuaranteedCharacter\":3,\"Odds\":[],\"NominalOdds\":[]}";
            return Create<OnlineGeneralShopQuote>(User, Offer.Id, 10L, "{}", json, new object());
        }
        internal OnlineGeneralShopIntent Intention() => Create<OnlineGeneralShopIntent>(User, "https://fixture.invalid", "shop_ui_fixture_request", Offer.Id,
            10L, GuestShopPayment.Saturn, new string('c', 32), "{}", new string('A', 64), 1, new string('B', 64), null);
        public Task<OnlineGeneralShopIntent> GetPendingAsync(CancellationToken cancel) { Cancel = cancel; return Task.FromResult(Pending); }
        public Task<OnlineGeneralShopQuote> QuoteAsync(string offerId, CancellationToken cancel)
        { Cancel = cancel; Quotes++; Assert.AreEqual(Offer.Id, offerId); return HoldQuote ? QuoteGate.Task : Task.FromResult(Quotation()); }
        public Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopQuote quote, GuestShopPayment payment, CancellationToken cancel)
        { Cancel = cancel; Purchases++; Pending = Intention(); return PurchaseGate.Task; }
        public Task<OnlineGeneralShopPurchase> RecoverAsync(CancellationToken cancel)
        { Cancel = cancel; Recoveries++; ReplayRequest = Pending.RequestId; return PurchaseGate.Task; }
        public void Dispose() { disposed = true; }
    }
    [SetUp] public void Setup()
    {
        spanish = GameText.Spanish; GameText.SetLanguage(true);
        owner = new GameObject("Inactive general shop UI owner"); owner.SetActive(false);
        ui = owner.AddComponent<LocalGameUI>(); var match = owner.AddComponent<MatchController>();
        config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        Set(match, "Config", config); Set(match, "Phase", MatchPhase.Menu); Set(ui, "Match", match);
        canvas = new GameObject("Synthetic general shop canvas", typeof(RectTransform), typeof(Canvas));
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(540, 960);
        Set(ui, "CanvasRoot", canvas.transform); Set(ui, "page", canvas.transform); Set(ui, "menuPage", "shop");
        Set(ui, "fullCanvas", canvas.transform); Set(ui, "appliedSafeArea", Screen.safeArea);
        var backdrop = new GameObject("Synthetic backdrop", typeof(RectTransform), typeof(Image)); backdrop.transform.SetParent(canvas.transform, false);
        Set(ui, "screenBackdrop", backdrop.GetComponent<Image>());
        var font = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Set(ui, "font", font); Set(ui, "headingFont", font);
        profile = new ProfileBinding(); shop = new ShopBinding();
        ui.ConfigureCanonicalLobbyProjection(Hash, _ => Task.FromResult<ICanonicalLobbyProfileBinding>(profile));
        ui.ConfigureGeneralShopCommerce(_ => Task.FromResult<IGeneralShopCommerceBinding>(shop));
        catalogue = GuestEconomyConfig.LoadDefault().CreateShopCatalogue(config); catalogue.Validate(config);
        offer = catalogue.Offers.First(o => o.Kind == GuestShopOfferKind.FactionMachine); shop.Offer = offer;
    }
    [TearDown] public void Cleanup()
    {
        if (ui != null) { ui.CloseModal(); Call("DisposeCanonicalLobbyProjection"); }
        shop?.QuoteGate.TrySetResult(null); shop?.PurchaseGate.TrySetResult(null);
        if (canvas != null) Object.DestroyImmediate(canvas); if (owner != null) Object.DestroyImmediate(owner);
        if (config != null) Object.DestroyImmediate(config); GameText.SetLanguage(spanish);
    }
    static void Set(object target, string name, object value)
    {
        var property = target.GetType().GetProperty(name, Hidden | BindingFlags.Public);
        if (property != null) property.SetValue(target, value);
        else { var field = target.GetType().GetField(name, Hidden); Assert.NotNull(field, name); field.SetValue(target, value); }
    }
    object Call(string name, params object[] args) => typeof(LocalGameUI).GetMethod(name, Hidden).Invoke(ui, args);
    Button Button(string name) => canvas.GetComponentsInChildren<Button>().Single(b => b.name == name);
    bool Named(string name) => canvas.GetComponentsInChildren<Transform>().Any(t => t.name == name);
    void DrawCards()
    {
        Call("RenderCanonicalLobbyWallet");
    }
    [UnityTest] public IEnumerator CardTapOnlyQuotesAndOddsBackUsesSameQuoteThenDoubleConfirmHasOneAttempt()
    {
        DrawCards(); Assert.AreEqual(0, shop.Quotes); Assert.AreEqual(0, shop.Purchases);
        Button("Shop inspect " + offer.Id).onClick.Invoke(); yield return null;
        Assert.AreEqual(1, shop.Quotes); Assert.AreEqual(0, shop.Purchases); Assert.IsTrue(Named("Shop confirmation " + offer.Id));
        Button("Shop odds info").onClick.Invoke(); yield return null; Assert.AreEqual(1, shop.Quotes);
        Button("Shop odds back").onClick.Invoke(); yield return null; Assert.AreEqual(1, shop.Quotes); Assert.AreEqual(0, shop.Purchases);
        var original = ui.CanonicalLobbyProjection.Profile;
        var confirm = Button("Canonical shop confirm Saturn"); Assert.IsTrue(confirm.interactable);
        confirm.onClick.Invoke(); confirm.onClick.Invoke(); Assert.AreEqual(1, shop.Purchases);
        var token = shop.Cancel; Set(ui, "menuPage", "home"); Call("UpdateGeneralShopCommerce"); Assert.IsTrue(token.IsCancellationRequested);
        shop.PurchaseGate.SetResult(Create<OnlineGeneralShopPurchase>("COMMITTED", "shop_ui_fixture_request", Snapshot(11, 65), "{}"));
        yield return null; yield return null;
        Assert.AreNotSame(original, ui.CanonicalLobbyProjection.Profile); Assert.AreEqual(65, ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens);
        Assert.AreEqual(25, ui.CanonicalLobbyProjection.Profile.Earthkens, "Only the full profile replaces balances; receipt deltas are never applied.");
        Assert.IsFalse(Named("Shop committed reward"));
        Assert.IsFalse(canvas.GetComponentsInChildren<Transform>().Any(t => t.name.StartsWith("Shop confirmation ")));
    }
    [UnityTest] public IEnumerator ClosingTheWindowSuppressesLateQuoteWithoutReopening()
    {
        shop.HoldQuote = true; DrawCards(); Button("Shop inspect " + offer.Id).onClick.Invoke();
        var token = shop.Cancel; Assert.IsTrue(Named("Shop preparing offer")); ui.CloseModal(); Call("UpdateGeneralShopCommerce");
        Assert.IsTrue(token.IsCancellationRequested); shop.QuoteGate.SetResult(shop.Quotation()); yield return null; yield return null;
        Assert.IsFalse(Named("Shop confirmation " + offer.Id)); Assert.AreEqual(0, shop.Purchases);
    }
    [UnityTest] public IEnumerator PausingSuppressesLateQuoteAndResumingDoesNotReconstructConfirmation()
    {
        shop.HoldQuote = true; DrawCards(); Button("Shop inspect " + offer.Id).onClick.Invoke(); var token = shop.Cancel;
        Set(ui, "applicationPaused", true); Call("UpdateGeneralShopCommerce"); Assert.IsTrue(token.IsCancellationRequested);
        shop.QuoteGate.SetResult(shop.Quotation()); yield return null; Set(ui, "applicationPaused", false); Call("UpdateGeneralShopCommerce"); yield return null;
        Assert.IsFalse(Named("Shop confirmation " + offer.Id)); Assert.AreEqual(1, shop.Quotes); Assert.AreEqual(0, shop.Purchases);
    }
    [UnityTest] public IEnumerator PendingOpeningBlocksNewCardsAndRetryReplaysWhenBalanceAndRevisionChanged()
    {
        shop.Pending = shop.Intention(); DrawCards();
        Assert.IsFalse(Button("Shop inspect " + offer.Id).interactable); Assert.AreEqual(0, shop.Recoveries);
        ui.CanonicalLobbyProjection.ObserveProfile(Snapshot(20, 0)); Call("UpdateGeneralShopCommerce");
        Button("Canonical shop retry").onClick.Invoke(); Assert.AreEqual(1, shop.Recoveries);
        Assert.AreEqual("shop_ui_fixture_request", shop.ReplayRequest); Assert.AreEqual(0, shop.Quotes); Assert.AreEqual(0, shop.Purchases);
        ui.CloseModal(); Call("UpdateGeneralShopCommerce"); shop.PurchaseGate.SetResult(null); yield return null;
        Assert.AreEqual(0, ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens); Assert.IsFalse(Named("Shop committed reward"));
    }
    [UnityTest] public IEnumerator CompleteProfileRefreshKeepsExactLongBalanceLabelsAndExistingScroll()
    {
        DrawCards();
        var labels = canvas.GetComponentsInChildren<Text>().Where(t => t.name.StartsWith("Canonical shop amount ")).OrderBy(t => t.name).ToArray();
        Assert.AreEqual(3, labels.Length);
        var scroll = canvas.GetComponentsInChildren<ScrollRect>().Single(s => s.name == "Shop viewport");
        var content = scroll.content; content.anchoredPosition = new Vector2(0, 185);
        var card = canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "Shop offer " + offer.Id);
        ui.CanonicalLobbyProjection.ObserveProfile(Snapshot(20, 9007199254740991L)); Call("RefreshCanonicalLobbyLabels");
        Assert.AreSame(labels[2], canvas.GetComponentsInChildren<Text>().Single(t => t.name == "Canonical shop amount 2"));
        Assert.AreEqual(LobbyAccountSummary.Number(9007199254740991L), labels[2].text); Assert.GreaterOrEqual(labels[2].rectTransform.rect.width, 400);
        Assert.AreEqual(new Vector2(0, 185), content.anchoredPosition); Assert.IsTrue(scroll.vertical); Assert.IsFalse(scroll.horizontal);
        Assert.AreSame(card, canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "Shop offer " + offer.Id));
        Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.text.Contains("Modo local") || t.text.Contains("private-fixture")));
        yield return null;
    }
}
