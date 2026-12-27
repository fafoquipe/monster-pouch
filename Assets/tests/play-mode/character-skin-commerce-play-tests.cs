using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Serial PlayMode suite. Explicit fictional identity/transport; no UGS login and no real HTTP.
// CharacterSkinRackPlayTests additionally exercises real touchscreen drag over BUY in the gallery.
public sealed class CharacterSkinCommercePlayTests
{
    const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    const string BrolEntitlement = "skin:brol-decorated";
    sealed class Preferences : ICharacterSkinPreferences
    {
        internal readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        public string Read(string key) => Values.TryGetValue(key, out var v) ? v : "";
        public void Write(string key, string value) => Values[key] = value;
    }
    sealed class Binding : ICharacterSkinCommerceBinding, IOnlineMatchResolverIdentity
    {
        internal readonly Transport Transport = new Transport();
        internal readonly OnlineCharacterSkinSession Session;
        internal bool Current = true, Disposed, HoldRead, HoldPurchase;
        internal int Reads, Purchases;
        internal readonly TaskCompletionSource<bool> ReadGate = new TaskCompletionSource<bool>(), PurchaseGate = new TaskCompletionSource<bool>();
        public string PlayerId => "CommercePlayFixture";
        public string UserId => "ugs:" + PlayerId;
        public bool IsCurrent => Current && !Disposed;
        public event Action Revoked;
        internal Binding()
        {
            var units = GuestCharacterSkins.All.Select(d => new OnlineCanonicalUnit(d.CharacterId, d.CharacterId == "popow", Array.Empty<string>())).ToList();
            for (int i = 0; i < 39; i++) units.Add(new OnlineCanonicalUnit("fixture" + i.ToString("D2"), false, Array.Empty<string>()));
            Session = new OnlineCharacterSkinSession("https://fixture.invalid", this, new OnlineCanonicalCatalogue(Hash, units), Transport);
        }
        public Task<string> AccessTokenAsync(CancellationToken cancel)
        { cancel.ThrowIfCancellationRequested(); if (!IsCurrent) throw new InvalidOperationException("private-auth-double"); return Task.FromResult("fictional-play-token"); }
        public async Task<OnlineCharacterSkinView> ReadAsync(CancellationToken cancel)
        {
            Reads++; var view = await Session.ReadAsync(cancel);
            if (HoldRead) await ReadGate.Task; // Deliberately ignore cancellation AFTER validated response.
            return view;
        }
        public async Task<OnlineCharacterSkinSessionPurchase> PurchaseAsync(string item, CancellationToken cancel)
        {
            Purchases++; var result = await Session.PurchaseAsync(item, cancel);
            if (HoldPurchase) await PurchaseGate.Task; // Deliberately late delivery tests composition generation.
            return result;
        }
        internal void SignOut() { Current = false; Revoked?.Invoke(); }
        public void Dispose() { if (Disposed) return; Disposed = true; Session.Dispose(); Revoked = null; }
    }
    sealed class Transport : IOnlineAuthorityTransport
    {
        internal long Revision = 10, Balance = 80;
        internal bool Owned, FailRead, LoseReply;
        internal int Debits, AuthorizationFailure;
        internal readonly List<string> Requests = new List<string>();
        long receiptRevision, receiptBalance;
        string receiptRequest;
        static string Quote(string value) => "\"" + value + "\"";
        string Profile() => "{\"schema\":1,\"userId\":\"ugs:CommercePlayFixture\",\"catalogueSha256\":\"" + Hash +
            "\",\"revision\":" + Revision + ",\"trophies\":100,\"highestTrophies\":1800,\"earthkens\":25,\"sunkens\":30,\"earnedSaturnkens\":" + Balance +
            ",\"inventory\":{\"characterIds\":[" + string.Join(",", GuestCharacterSkins.All.Select(x => x.CharacterId).OrderBy(x => x, StringComparer.Ordinal).Select(Quote)) +
            "],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}},\"progress\":{\"level\":2,\"experience\":10,\"unlocks\":[],\"completedMatches\":[]},\"selectedLoadout\":null," +
            "\"migration\":{\"source\":\"owner-approved-legacy\",\"proposalSha256\":\"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\"},\"receipt\":null}";
        string Inventory() => "{\"schema\":1,\"userId\":\"ugs:CommercePlayFixture\",\"authority\":\"canonical-earned-saturnkens\",\"revision\":" + Revision +
            ",\"earnedSaturnkens\":" + Balance + ",\"entitlements\":[" + (Owned ? "{\"id\":\"skin:brol-decorated\",\"characterId\":\"arboreo\",\"active\":true}" : "") + "]}";
        static OnlineAuthorityResponse Json(string body) => new OnlineAuthorityResponse { Status = 200, ContentType = "application/json", Body = body };
        public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string body, int max, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested(); Assert.That(url, Does.StartWith("https://fixture.invalid/"));
            Assert.AreEqual("fictional-play-token", bearer);
            if (AuthorizationFailure != 0) return Task.FromResult(new OnlineAuthorityResponse {
                Status=AuthorizationFailure,ContentType="application/json",Body="{\"error\":\"authentication_required\"}" });
            if (!url.EndsWith("/purchase"))
            {
                if (FailRead) throw new InvalidOperationException("private-transport-double");
                return Task.FromResult(Json(url.EndsWith("/progress") ? Profile() : Inventory()));
            }
            // Closed request fields are asserted, never taken from a real profile or credential.
            Assert.That(body, Does.Contain("\"entitlementId\":\"skin:brol-decorated\""));
            Assert.That(body, Does.Contain("\"currency\":\"Saturnkens\"")); Requests.Add(body);
            string marker = "\"requestId\":\""; int start = body.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            string request = body.Substring(start, body.IndexOf('"', start) - start);
            bool replay = receiptRequest != null;
            if (replay) Assert.AreEqual(receiptRequest, request);
            else
            {
                Assert.IsFalse(Owned); Assert.GreaterOrEqual(Balance, 40); Balance -= 40; Revision++; Debits++; Owned = true;
                receiptRequest = request; receiptRevision = Revision; receiptBalance = Balance;
            }
            string result = Inventory(); result = result.Substring(0, result.Length - 1) + ",\"status\":\"" + (replay ? "ALREADY_APPLIED" : "COMMITTED") +
                "\",\"receipt\":{\"schema\":1,\"policy\":\"eronya-character-skins-v1-2026-12-10\",\"userId\":\"ugs:CommercePlayFixture\",\"requestId\":\"" + request +
                "\",\"entitlementId\":\"skin:brol-decorated\",\"characterId\":\"arboreo\",\"currency\":\"Saturnkens\",\"debitedSaturnkens\":40,\"profileRevision\":" + receiptRevision +
                ",\"earnedSaturnkensAfter\":" + receiptBalance + ",\"highestTrophiesAtPurchase\":1800,\"createdAt\":1000,\"status\":\"COMMITTED\"}}";
            if (LoseReply) { LoseReply = false; throw new InvalidOperationException("private-transport-double"); }
            return Task.FromResult(Json(result));
        }
        public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("No WSS.");
    }
    EronyaMapTestAccount account;
    LocalGameUI ui;
    Binding binding;
    Preferences preferences;
    bool spanish;
    IEnumerator Begin(bool failRead = false, bool holdRead = false)
    {
        spanish = GameText.Spanish; GameText.SetLanguage(true); account = new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity"); yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.NotNull(ui);
        float until = Time.realtimeSinceStartup + 20;
        while ((ui.Match == null || LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < until) yield return null;
        Assert.NotNull(ui.Match); ui.Match.enabled = false; binding = new Binding { HoldRead = holdRead };
        binding.Transport.FailRead = failRead; preferences = new Preferences();
        ui.ConfigureCharacterSkinCommerce(_ => Task.FromResult<ICharacterSkinCommerceBinding>(binding), preferences);
        ui.NavigateMenu(1); yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (ui != null) { ui.CloseModal(); ui.gameObject.SetActive(false); Object.Destroy(ui.gameObject); }
        binding?.ReadGate.TrySetResult(true); binding?.PurchaseGate.TrySetResult(true); yield return null;
        binding?.Dispose(); CharacterSkinRuntime.Clear(); account?.Dispose(); GameText.SetLanguage(spanish);
    }
    RectTransform Find(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(x => x.name == name);
    RectTransform Rack => Find("Character skin rack arboreo");
    Button ActionButton => Rack.Find("character-skin-action").GetComponent<Button>();
    string State(Transform tile)=>tile.Find("Skin equipped state").GetComponent<Text>().text;
    void Reveal(RectTransform target)
    {
        var scroll=target.GetComponentInParent<MenuCollectionScroll>();if(scroll==null)return;
        Canvas.ForceUpdateCanvases();var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.content,target);
        float offset=scroll.content.anchoredPosition.y,top=-bounds.max.y,bottom=-bounds.min.y;
        if(top<offset)offset=top;else if(bottom>offset+scroll.viewport.rect.height)offset=bottom-scroll.viewport.rect.height;
        scroll.StopMovement();scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
        Canvas.ForceUpdateCanvases();
    }
    IEnumerator OpenGallery(string id="arboreo")
    {
        ui.OpenLobbyCharacterDetails(id);yield return null;yield return null;
        yield return Tap(Find("character-skins-open-gallery").GetComponent<Button>());
    }
    IEnumerator OpenRack()
    {
        yield return OpenGallery();
        yield return Tap(Rack.Find("Skin thumbnail brol-decorated").GetComponent<Button>());
        Reveal((RectTransform)ActionButton.transform);yield return null;
    }
    IEnumerator Tap(Button button)
    {
        Assert.IsTrue(button.interactable); Reveal((RectTransform)button.transform);Canvas.ForceUpdateCanvases();
        var rect = (RectTransform)button.transform;
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left,
            position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)), eligibleForClick = true };
        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
        Assert.IsNotEmpty(hits); Assert.AreSame(button.gameObject, ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject));
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        yield return null; yield return null; Canvas.ForceUpdateCanvases();
    }
    bool DetailExists => ui != null && ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(x => x.name == "Character skins");

    [UnityTest] public IEnumerator BuyingKeepsDetailScrollBaseEquippedAndOnlyExplicitUseEquips()
    {
        yield return Begin(); yield return OpenRack(); var position = Rack.position;
        Assert.That(ActionButton.GetComponentInChildren<Text>().text, Does.Contain("40 Saturnkens"));
        yield return Tap(ActionButton); Assert.AreEqual(1, binding.Transport.Debits); Assert.AreEqual(1, binding.Purchases);
        Assert.IsTrue(DetailExists); Assert.AreEqual(position, Rack.position); Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo"));
        Assert.IsEmpty(preferences.Values); Assert.AreEqual("EN USO", State(Rack.Find("Skin thumbnail base")));
        Assert.AreEqual("USAR", ActionButton.GetComponentInChildren<Text>().text);
        Assert.AreEqual("Saldo: 40 Saturnkens", Find("Character skin canonical balance").GetComponent<Text>().text);
        yield return Tap(ActionButton); Assert.AreEqual("brol-decorated", CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        Assert.AreEqual("EN USO", State(Rack.Find("Skin thumbnail brol-decorated")));
        Assert.AreEqual(1, binding.Transport.Debits); Assert.AreEqual(1, binding.Purchases);
    }
    [UnityTest] public IEnumerator LoadFailureHasFriendlyInDetailRetryAndPreservesScroll()
    {
        yield return Begin(failRead: true); yield return OpenRack(); var position = Rack.position;
        Assert.AreEqual("REINTENTAR", ActionButton.GetComponentInChildren<Text>().text);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(x => x.text.Contains("private-")));
        binding.Transport.FailRead = false; yield return Tap(ActionButton);
        Assert.IsTrue(DetailExists); Assert.AreEqual(position, Rack.position); Assert.AreEqual(2, binding.Reads);
        Assert.AreEqual(0, binding.Purchases); Assert.AreEqual(0, binding.Transport.Debits); Assert.IsTrue(ActionButton.interactable);
    }
    [UnityTest] public IEnumerator GenuineReopeningRefreshesBalanceWhileInternalRedrawDoesNotRepeatReads()
    {
        yield return Begin(); yield return OpenRack(); yield return null; yield return null;
        Assert.AreEqual(1, binding.Reads); Assert.AreEqual(80, ui.CharacterSkinCommerce.View.Profile.EarnedSaturnkens);
        ui.CloseModal(); binding.Transport.Revision++; binding.Transport.Balance = 120;
        yield return OpenRack(); yield return null; yield return null;
        Assert.AreEqual(2, binding.Reads); Assert.AreEqual(120, ui.CharacterSkinCommerce.View.Profile.EarnedSaturnkens);
        Assert.AreEqual(0, binding.Purchases); Assert.IsTrue(DetailExists);
    }
    [UnityTest] public IEnumerator UncertainPurchaseRetriesSameReceiptWithoutLocalDebitOrAutoEquip()
    {
        yield return Begin(); binding.Transport.Balance = 40; binding.Transport.Revision++;
        yield return OpenRack(); binding.Transport.LoseReply = true; yield return Tap(ActionButton);
        Assert.IsNull(CharacterSkinRuntime.Selection); Assert.AreEqual(1, binding.Transport.Debits);
        Assert.AreEqual("REINTENTAR COMPRA", ActionButton.GetComponentInChildren<Text>().text); Assert.IsTrue(ActionButton.interactable);
        yield return Tap(ActionButton); Assert.AreEqual(1, binding.Transport.Debits); Assert.AreEqual(2, binding.Purchases);
        Assert.AreEqual(binding.Transport.Requests[0], binding.Transport.Requests[1]); Assert.AreEqual(0, ui.CharacterSkinCommerce.View.Profile.EarnedSaturnkens);
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo")); Assert.AreEqual("USAR", ActionButton.GetComponentInChildren<Text>().text);
    }
    [UnityTest] public IEnumerator ClosingDetailDuringLateReadNeverReopensIt()
    {
        yield return Begin(holdRead: true); yield return OpenGallery();
        Assert.IsTrue(ui.CharacterSkinCommerce.Busy); ui.CloseModal(); binding.ReadGate.SetResult(true); yield return null; yield return null;
        Assert.IsFalse(DetailExists); Assert.IsNull(ui.CharacterSkinCommerce.View); Assert.IsNull(CharacterSkinRuntime.Selection);
    }
    [UnityTest] public IEnumerator LatePurchaseAfterClosingRecoversOwnedViewOnReopenWithoutAnotherPurchase()
    {
        yield return Begin(); binding.HoldPurchase = true; yield return OpenRack(); yield return Tap(ActionButton);
        Assert.AreEqual(1, binding.Transport.Debits); ui.CloseModal(); binding.PurchaseGate.SetResult(true); yield return null; yield return null;
        Assert.IsFalse(DetailExists); Assert.IsNull(ui.CharacterSkinCommerce.View);
        yield return OpenRack(); Assert.IsTrue(DetailExists); Assert.AreEqual("USAR", ActionButton.GetComponentInChildren<Text>().text);
        Assert.AreEqual(1, binding.Purchases); Assert.AreEqual(1, binding.Transport.Debits); Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo"));
    }
    [UnityTest] public IEnumerator SceneOwnerDestructionDiscardsDelayedReadAndClearsOwnership()
    {
        yield return Begin(holdRead: true); yield return OpenGallery();
        var controller = ui.CharacterSkinCommerce; ui.gameObject.SetActive(false); Object.Destroy(ui.gameObject); yield return null;
        binding.ReadGate.SetResult(true); yield return null; yield return null;
        Assert.IsNull(controller.View); Assert.IsTrue(binding.Disposed); Assert.IsNull(CharacterSkinRuntime.Selection);
        LogAssert.NoUnexpectedReceived();
    }
    [UnityTest] public IEnumerator SignOutRevokesEquippedVariantAndKeepsSameDetailUsable()
    {
        yield return Begin(); binding.Transport.Owned = true;
        preferences.Write(CharacterSkinSelection.PreferenceKey(binding.UserId, "arboreo"), "brol-decorated");
        yield return OpenRack(); Assert.AreEqual("brol-decorated", CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        binding.SignOut(); Assert.IsNull(CharacterSkinRuntime.Selection); yield return null; yield return null;
        Assert.IsTrue(DetailExists); Assert.IsNull(ui.CharacterSkinCommerce.View);
        Assert.AreEqual("EN USO", State(Rack.Find("Skin thumbnail base")));
        Assert.AreEqual("REINTENTAR", ActionButton.GetComponentInChildren<Text>().text); Assert.IsTrue(ActionButton.interactable);
        Assert.AreEqual(0, binding.Purchases); Assert.IsTrue(binding.Disposed);
    }

    // Independent review proposals. Fictional binding and in-memory preferences only.
    [UnityTest] public IEnumerator ReviewShortSwipeRollbackKeepsPurchaseAttached()
    {
        yield return Begin(); yield return OpenRack();
        int origin = ui.MenuTab; var rackPosition = Rack.position;
        float scroll = Find("Character skins viewport").GetComponent<MenuCollectionScroll>().verticalNormalizedPosition;
        float width = ui.CanvasRoot.rect.width * ui.CanvasRoot.lossyScale.x;
        var drag = Vector2.right * (width * .10f);
        Assert.IsTrue(ui.BeginMenuSwipe(drag)); ui.EndMenuSwipe(drag);
        yield return new WaitForSecondsRealtime(.6f); yield return null;
        Assert.AreEqual(origin, ui.MenuTab); Assert.IsTrue(DetailExists);
        Assert.AreEqual(0, binding.Purchases); Assert.AreEqual(1, binding.Reads);
        Assert.AreEqual(rackPosition, Rack.position);
        Assert.AreEqual(scroll, Find("Character skins viewport").GetComponent<MenuCollectionScroll>().verticalNormalizedPosition);
        yield return Tap(ActionButton);
        Assert.AreEqual(1, binding.Purchases, "Rollback must preserve the live purchase binding.");
        Assert.AreEqual(1, binding.Transport.Debits);
    }

    [UnityTest] public IEnumerator ReviewCancelledSwipeKeepsPendingReadAttached()
    {
        yield return Begin(holdRead: true);
        yield return OpenGallery();
        Assert.IsTrue(ui.CharacterSkinCommerce.Busy); int origin = ui.MenuTab;
        Assert.IsTrue(ui.BeginMenuSwipe(Vector2.right * 20)); ui.CancelMenuSwipe();
        binding.ReadGate.TrySetResult(true); yield return null; yield return null;
        Assert.AreEqual(origin, ui.MenuTab); Assert.IsTrue(DetailExists);
        Assert.IsFalse(ui.CharacterSkinCommerce.Busy);
        Assert.NotNull(ui.CharacterSkinCommerce.View, "A cancelled navigation must keep the detail read alive.");
        Assert.AreEqual(0, binding.Purchases); Assert.AreEqual(0, binding.Transport.Debits);
    }

    [UnityTest] public IEnumerator ReviewBuyingDoesNotActivateUnownedPreference()
    {
        yield return Begin();
        preferences.Write(CharacterSkinSelection.PreferenceKey(binding.UserId, "arboreo"), "brol-decorated");
        yield return OpenRack();
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo"));
        Assert.AreEqual("EN USO", State(Rack.Find("Skin thumbnail base")));
        yield return Tap(ActionButton);
        Assert.AreEqual(1, binding.Purchases); Assert.AreEqual(1, binding.Transport.Debits);
        Assert.IsNull(CharacterSkinRuntime.Selection.Selected("arboreo"), "Only explicit USE may equip the newly bought skin.");
        Assert.AreEqual("USAR", ActionButton.GetComponentInChildren<Text>().text);
        Assert.AreEqual("EN USO", State(Rack.Find("Skin thumbnail base")));
    }
    [UnityTest] public IEnumerator ValidEquippedPreferenceSurvivesReadFailureAndRecoversWithoutBuying()
    {
        yield return Begin(); binding.Transport.Owned = true;
        string key = CharacterSkinSelection.PreferenceKey(binding.UserId, "arboreo");
        preferences.Write(key, "brol-decorated");
        yield return OpenRack();
        Assert.AreEqual("brol-decorated", CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        ui.CloseModal(); binding.Transport.FailRead = true;
        yield return OpenRack();
        Assert.IsNull(CharacterSkinRuntime.Selection);
        Assert.AreEqual("brol-decorated", preferences.Read(key));
        Assert.AreEqual("REINTENTAR", ActionButton.GetComponentInChildren<Text>().text);
        binding.Transport.FailRead = false; yield return Tap(ActionButton);
        Assert.AreEqual("brol-decorated", CharacterSkinRuntime.Selection.Selected("arboreo")?.Id);
        Assert.AreEqual("brol-decorated", preferences.Read(key));
        Assert.AreEqual("EN USO", State(Rack.Find("Skin thumbnail brol-decorated")));
        Assert.AreEqual(0, binding.Purchases); Assert.AreEqual(0, binding.Transport.Debits);
    }

    [UnityTest] public IEnumerator AllFiveActualWardrobeButtonsShowTheirApprovedPriceWithoutBuying()
    {
        yield return Begin();
        foreach(var skin in CharacterSkinCatalog.All)
        {
            ui.CloseModal();yield return OpenGallery(skin.CharacterId);
            var rack=Find("Character skin rack "+skin.CharacterId);
            yield return Tap(rack.Find("Skin thumbnail "+skin.Id).GetComponent<Button>());
            rack=Find("Character skin rack "+skin.CharacterId);
            var button=rack.Find("character-skin-action").GetComponent<Button>();
            string expected=skin.Id=="pombu-dragon"||skin.Id=="wudo-nutcracker"?"60":"40";
            Assert.AreEqual("COMPRAR · "+expected+" Saturnkens",button.GetComponentInChildren<Text>().text,skin.Id);
            Assert.IsTrue(button.interactable);Assert.AreEqual("EN USO",State(rack.Find("Skin thumbnail base")));
        }
        Assert.AreEqual(0,binding.Purchases);Assert.AreEqual(0,binding.Transport.Debits);Assert.IsEmpty(preferences.Values);
    }

    // Shared fictional transport exercises the real UI composition; no account or network access.
    sealed class LobbyBinding : ICanonicalLobbyProfileBinding
    {
        readonly Binding identity;
        readonly OnlineCanonicalProfileClient reader;
        bool disposed;
        public string UserId => identity.UserId;
        public bool IsCurrent => !disposed && identity.IsCurrent;
        public event Action Revoked { add { identity.Revoked += value; } remove { identity.Revoked -= value; } }
        internal LobbyBinding(Binding identity)
        {
            this.identity = identity;
            var units = GuestCharacterSkins.All.Select(d => new OnlineCanonicalUnit(d.CharacterId, d.CharacterId == "popow", Array.Empty<string>())).ToList();
            for (int i = 0; i < 39; i++) units.Add(new OnlineCanonicalUnit("fixture" + i.ToString("D2"), false, Array.Empty<string>()));
            reader = new OnlineCanonicalProfileClient("https://fixture.invalid", identity, new OnlineCanonicalCatalogue(Hash, units), identity.Transport);
        }
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => reader.ReadProgressAsync(cancel);
        public void Dispose() { if (disposed) return; disposed = true; reader.Dispose(); }
    }
    void AttachCanonicalLobby()
    {
        var lobbyBinding = new LobbyBinding(binding);
        ui.ConfigureCanonicalLobbyProjection(Hash, _ => Task.FromResult<ICanonicalLobbyProfileBinding>(lobbyBinding));
        Assert.IsTrue(ui.CanonicalLobbyProjection.UsesCanonicalProfile);
    }
    Text NamedText(string name) => ui.CanvasRoot.GetComponentsInChildren<Text>().Single(x => x.name == name);
    void AssertNoTechnicalLobbySource()
    {
        var labels = ui.CanvasRoot.GetComponentsInChildren<Text>();
        Assert.IsFalse(labels.Any(x => x.name == "Lobby progress source"), "The lobby must not expose its technical progress source.");
        Assert.IsFalse(labels.Any(x => x.text == "Progreso del servidor" || x.text == "Server progress" ||
            x.text.StartsWith("Modo local", StringComparison.Ordinal) || x.text.StartsWith("Local mode", StringComparison.Ordinal)));
    }

    [UnityTest] public IEnumerator CanonicalPurchaseAndRefreshKeepTheLiveDetailAndScroll()
    {
        yield return Begin(); AttachCanonicalLobby(); yield return null; yield return OpenRack();
        var rackPosition = Rack.position;
        var scroll = Find("Character skins viewport").GetComponent<MenuCollectionScroll>();
        float position = scroll.verticalNormalizedPosition;
        Assert.AreEqual(100, ui.AccountTrophies);
        yield return Tap(ActionButton);
        Assert.AreEqual(40, ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens);
        Assert.AreEqual(11, ui.CanonicalLobbyProjection.Profile.Revision);
        Assert.IsTrue(DetailExists); Assert.AreEqual(rackPosition, Rack.position);
        Assert.AreEqual(position, Find("Character skins viewport").GetComponent<MenuCollectionScroll>().verticalNormalizedPosition);
        binding.Transport.Revision++; binding.Transport.Balance = 140;
        var refresh = ui.RefreshCanonicalLobbyProfileAsync();
        float until = Time.realtimeSinceStartup + 10;
        while (!refresh.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
        Assert.IsTrue(refresh.IsCompletedSuccessfully); yield return null; yield return null;
        Assert.AreEqual(140, ui.CanonicalLobbyProjection.Profile.EarnedSaturnkens);
        Assert.IsTrue(DetailExists); Assert.AreEqual(rackPosition, Rack.position);
        Assert.AreEqual(position, Find("Character skins viewport").GetComponent<MenuCollectionScroll>().verticalNormalizedPosition);
        Assert.AreEqual(1, binding.Transport.Debits); Assert.AreEqual(1, binding.Purchases);
    }

    [UnityTest] public IEnumerator CanonicalShopShowsThreeBalancesAndRevocationRemovesThemImmediately()
    {
        yield return Begin(); ui.NavigateMenu(2); yield return null; yield return null;
        // Revoking the canonical projection restores the separate guest display;
        // it cannot retain the old account's amounts or modify either wallet.
        string guestEarth=NamedText("Lobby amount Earthkens").text,guestSun=NamedText("Lobby amount Sunkens").text;
        Assert.AreNotEqual("25",guestEarth);Assert.AreNotEqual("30",guestSun);
        ui.NavigateMenu(0); yield return null; yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(x => x.name.StartsWith("Canonical shop amount ")));
        AttachCanonicalLobby(); yield return null; yield return null; yield return null;
        Assert.AreEqual("25", NamedText("Canonical shop amount 0").text);
        Assert.AreEqual("30", NamedText("Canonical shop amount 1").text);
        Assert.AreEqual("80", NamedText("Canonical shop amount 2").text);
        ui.NavigateMenu(2); yield return null; yield return null;
        Assert.AreEqual("25", NamedText("Lobby amount Earthkens").text);
        Assert.AreEqual("30", NamedText("Lobby amount Sunkens").text);
        Assert.AreEqual(binding.UserId, ui.CanonicalLobbyProjection.Profile.UserId);
        Assert.AreEqual(10, ui.CanonicalLobbyProjection.Profile.Revision); Assert.AreEqual(100, ui.AccountTrophies);
        AssertNoTechnicalLobbySource();
        ui.NavigateMenu(0); yield return null; yield return null;
        var amounts = Enumerable.Range(0, 3).Select(i => NamedText("Canonical shop amount " + i)).ToArray();
        binding.SignOut();
        Assert.IsNull(ui.CanonicalLobbyProjection.Profile);
        Assert.AreEqual(CanonicalLobbyProfileState.SignInRequired, ui.CanonicalLobbyProjection.State);
        Assert.IsTrue(amounts.All(x => x.text == "—"), "Revocation must withdraw the old account even before the next Update.");
        ui.NavigateMenu(2); yield return null; yield return null;
        Assert.AreEqual(guestEarth, NamedText("Lobby amount Earthkens").text);
        Assert.AreEqual(guestSun, NamedText("Lobby amount Sunkens").text);
        AssertNoTechnicalLobbySource();
        Assert.AreEqual(0, binding.Purchases); Assert.AreEqual(0, binding.Transport.Debits);
    }

    [UnityTest] public IEnumerator CanonicalTrophyRoadPreservesHistoricalMaximumAndClosesOnRevocation()
    {
        yield return Begin(); AttachCanonicalLobby(); yield return null;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(LocalGameUI).GetMethod("OpenTrophyBoards", flags).Invoke(ui, null); yield return null;
        var screen = ui.GetComponentInChildren<MonsterPouch.Local.Boards.BoardProgressionScreen>();
        Assert.NotNull(screen);
        var state = (MonsterPouch.Local.Boards.BoardScreenState)typeof(MonsterPouch.Local.Boards.BoardProgressionScreen).GetField("state", flags).GetValue(screen);
        Assert.AreEqual(100, state.Trophies); Assert.AreEqual(1800, state.HighestTrophies);
        Assert.IsFalse(state.SelectionDefined); Assert.IsTrue(state.Options.All(x => !x.CanSelect));
        binding.SignOut(); yield return null;
        Assert.IsTrue(screen == null || !screen.isActiveAndEnabled);
        Assert.AreEqual(0, binding.Purchases);
    }

    [UnityTest] public IEnumerator RemoteAuthorizationRejectionWithdrawsBothUiViewsWithoutClosingTheDetail()
    {
        yield return Begin(); AttachCanonicalLobby(); yield return OpenRack();
        Assert.NotNull(ui.CanonicalLobbyProjection.Profile); Assert.NotNull(ui.CharacterSkinCommerce.View);
        binding.Transport.AuthorizationFailure=401;
        var refresh=ui.CharacterSkinCommerce.RefreshAsync();
        float until=Time.realtimeSinceStartup+10;
        while(!refresh.IsCompleted&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsTrue(refresh.IsCompletedSuccessfully); yield return null; yield return null;
        Assert.IsTrue(binding.Current,"The local SDK fixture has not announced sign-out.");
        Assert.IsNull(ui.CanonicalLobbyProjection.Profile); Assert.IsNull(ui.CharacterSkinCommerce.View);
        Assert.AreEqual(CanonicalLobbyProfileState.SignInRequired,ui.CanonicalLobbyProjection.State);
        Assert.AreEqual(CharacterSkinCommerceState.SignInRequired,ui.CharacterSkinCommerce.State);
        Assert.IsTrue(DetailExists); Assert.AreEqual("EN USO",State(Rack.Find("Skin thumbnail base")));
        Assert.AreEqual(0,binding.Purchases); Assert.AreEqual(0,binding.Transport.Debits);
    }
}
