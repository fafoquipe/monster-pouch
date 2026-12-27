using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Purchasing;

namespace MonsterPouch.Local
{
    public sealed class GooglePlayShopService : MonoBehaviour
    {
        [Serializable] sealed class Wallet { public long paidSaturnkens, earnedSaturnkens; public string authority, userId, obfuscatedAccountId; public bool purchasesEnabled; }
        [Serializable] sealed class VerifyRequest { public string packageName, productId, purchaseToken; }
        [Serializable] sealed class Verification { public string status, fulfillment, purchaseId, authority, userId; public long creditedSaturnkens, paidSaturnkens, earnedSaturnkens; }
        public enum StoreStatus { NotConfigured, Offline, SignInRequired, Loading, Ready, Processing, Pending, Completed, Retry, Canceled }
        static GooglePlayShopService instance;
        public static GooglePlayShopService Instance {
            get {
                if (instance == null) {
                    var root = new GameObject("MoE Google Play purchases"); DontDestroyOnLoad(root);
                    instance = root.AddComponent<GooglePlayShopService>();
                }
                return instance;
            }
        }
        public StoreStatus Status { get; private set; }
        // Serialized/API name retained for existing views. This is a temporary alias
        // of the ONE canonical balance, never an extra wallet or a local grant.
        public long PaidSaturnkens { get; private set; }
        public long CanonicalSaturnkens => PaidSaturnkens;
        internal static bool IsCanonicalSnapshot(string authority, string userId, long displayed, long canonical, string owner) =>
            authority == "canonical-saturnkens-v1" && !string.IsNullOrEmpty(owner) && userId == "ugs:" + owner &&
            displayed >= 0 && displayed <= 9007199254740991L && displayed == canonical;
        public bool Busy => sheetInFlight || verifying.Count > 0 || spendInFlight;
        public bool RemoteCommerceConfigured => config != null && config.CommerceConfigured &&
            Application.identifier == MonetizationConfiguration.PlayerPackage;
        public bool CheckingInventory => preparing != null || inventoryRefresh != null;
        public string CommerceAccountId => SameAccount && linkedAccount ? account : null;
        public bool InventoryKnown => SameAccount && linkedAccount && inventory.Known(account, DateTime.UtcNow);
        public bool CanPurchaseMapLocally(string id) => RemoteCommerceConfigured && SameAccount && linkedAccount &&
            inventory.CanPurchaseLocally(account, "map:" + id, DateTime.UtcNow);
        public bool HasRemoteMap(string id) => SameAccount && linkedAccount && inventory.Owns(account, "map:" + id, DateTime.UtcNow);
        public bool CanSpendPaid(long amount) => RemoteCommerceConfigured && SameAccount && linkedAccount && wallet != null && wallet.purchasesEnabled &&
            inventory.CanSpend(account, amount, DateTime.UtcNow) && !Busy;
        readonly CommerceInventoryProjection inventory = new CommerceInventoryProjection();
        bool linkedAccount, spendInFlight;
        Task inventoryRefresh;
        string inventoryRefreshOwner;
        int inventoryEpoch;
        bool sheetInFlight;
        int purchaseAttempt;
        string sheetBinding;
        public event Action Changed;
        // A full canonical profile read can refresh the lobby after a committed
        // commerce mutation. Subscribers must keep the supplied identity binding.
        public event Action<string> CanonicalBalanceChanged;
        MonetizationConfiguration config;
        PurchasingController controller;
        Wallet wallet;
        string account;
        string preparingOwner;
        Task preparing;
        readonly HashSet<string> verifying = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, Product> products = new Dictionary<string, Product>(StringComparer.Ordinal);
        ShopSaturnProductCatalogue catalogue;
        const string Store = GooglePlay.Name;
        internal const int MaxCommerceResponseBytes = 32768;
        void Awake()
        {
            config = MonetizationConfiguration.Load();
            var text = Resources.Load<TextAsset>("MonsterPouch/Economy/SaturnProducts");
            catalogue = text == null ? null : JsonUtility.FromJson<ShopSaturnProductCatalogue>(text.text);
            catalogue?.Validate(); Status = StoreStatus.NotConfigured;
        }
        bool SameAccount => UnityServices.State == ServicesInitializationState.Initialized &&
            AuthenticationService.Instance.IsSignedIn && account == AuthenticationService.Instance.PlayerId;
        public string Price(string id) => products.TryGetValue(id, out var product) ? product.metadata.localizedPriceString : null;
        public bool CanBuy(string id) => SameAccount && linkedAccount && InventoryKnown && !Busy && wallet != null && wallet.purchasesEnabled &&
            Application.internetReachability != NetworkReachability.NotReachable && products.TryGetValue(id, out var product) && product.availableToPurchase;
        void Publish(StoreStatus status) { Status = status; Changed?.Invoke(); }
        public Task PrepareAsync(bool forceInventory = false)
        {
            string current = UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : null;
            // Confirmation must not retain cached permission if wallet/link checks fail.
            // Keep a same-account request already in flight eligible to finish.
            if (forceInventory) InvalidateInventory();
            if (preparing != null) return current == preparingOwner ? preparing : PrepareAfter(preparing, forceInventory);
            // Opening/browsing uses the same-account 60s projection. Only an explicit
            // refresh/confirmation bypasses it; expiry and Changed never fetch.
            if (!forceInventory && InventoryKnown && wallet != null) return Task.CompletedTask;
            preparingOwner = current;
            preparing = PrepareCore(current, inventoryEpoch); return preparing;
        }
        async Task PrepareAfter(Task previous, bool forceInventory) { await previous; await PrepareAsync(forceInventory); }
        bool PreparationCurrent(string owner, int epoch) => owner != null && epoch == inventoryEpoch &&
            UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn &&
            AuthenticationService.Instance.PlayerId == owner;
        async Task PrepareCore(string owner, int epoch)
        {
            // Force an asynchronous boundary so the finally cannot clear before PrepareAsync assigns.
            await Task.Yield();
            try {
#if !UNITY_ANDROID || UNITY_EDITOR
                Publish(StoreStatus.NotConfigured); return;
#else
                if (!config.CommerceConfigured || Application.identifier != MonetizationConfiguration.PlayerPackage || catalogue == null)
                { Publish(StoreStatus.NotConfigured); return; }
                if (Application.internetReachability == NetworkReachability.NotReachable) { Publish(StoreStatus.Offline); return; }
                // Never create or replace an identity from a shop click. Account bootstrap owns linking.
                if (UnityServices.State != ServicesInitializationState.Initialized || !AuthenticationService.Instance.IsSignedIn)
                { Publish(StoreStatus.SignInRequired); return; }
                // Bind this action to its original identity and suspension generation.
                if (!PreparationCurrent(owner, epoch)) return;
                var current = owner;
                if (account != null && current != account) { ResetAccount(); epoch = inventoryEpoch; }
                account = current; Publish(StoreStatus.Loading);
                var info = await AuthenticationService.Instance.GetPlayerInfoAsync();
                if (!PreparationCurrent(owner, epoch)) return;
                if (!SameAccount || string.IsNullOrEmpty(info.GetGooglePlayGamesId()))
                { linkedAccount = false; InvalidateInventory(); Publish(StoreStatus.SignInRequired); return; }
                linkedAccount = true;
                var freshWallet = await Request<Wallet>("/v1/commerce/wallet", null, owner);
                if (!PreparationCurrent(owner, epoch)) return;
                if (!IsCanonicalSnapshot(freshWallet.authority, freshWallet.userId, freshWallet.paidSaturnkens, freshWallet.earnedSaturnkens, owner))
                    throw new InvalidOperationException("Canonical commerce required.");
                wallet = freshWallet;
                if (!SameAccount) { wallet = null; Publish(StoreStatus.SignInRequired); return; }
                PaidSaturnkens = wallet.paidSaturnkens;
                await RefreshInventoryAsync();
                if (!PreparationCurrent(owner, epoch)) return;
                if (!wallet.purchasesEnabled || wallet.obfuscatedAccountId == null || wallet.obfuscatedAccountId.Length != 64)
                { Publish(StoreStatus.NotConfigured); return; }
                if (controller == null) {
                    controller = new PurchasingController(Store);
                    controller.OnStoreConnected += OnConnected;
                    controller.OnStoreDisconnected += OnDisconnected;
                    controller.OnProductsFetched += OnProducts;
                    controller.OnProductsFetchFailed += OnProductsFailed;
                    controller.OnPurchasePending += OnPending;
                    controller.OnPurchaseFailed += OnFailed;
                    controller.OnPurchaseDeferred += OnDeferred;
                    controller.OnPurchasesFetched += OnRestored;
                    controller.OnPurchasesFetchFailed += OnRestoreFailed;
                    controller.ProcessPendingOrdersOnPurchasesFetched(false, Store);
                }
                controller.GooglePlayStoreExtendedService.SetObfuscatedAccountId(wallet.obfuscatedAccountId);
                await controller.Connect(Store);
#endif
            } catch (Exception) { Publish(StoreStatus.Retry); }
            finally { preparing = null; }
        }
        void OnConnected(string store) => controller.FetchProducts(catalogue.Products.Select(p => new ProductDefinition(p.ProductId, ProductType.Consumable)).ToList(), Store);
        void OnDisconnected(string store, StoreConnectionFailureDescription failure) { sheetInFlight = false; products.Clear(); Publish(StoreStatus.Offline); }
        void OnProducts(string store, List<Product> loaded)
        {
            if (!SameAccount || wallet == null) return;
            products.Clear();
            foreach (var product in loaded.Where(p => catalogue.Products.Any(x => x.ProductId == p.definition.id))) products[product.definition.id] = product;
            Publish(StoreStatus.Ready); controller.FetchPurchases(Store);
        }
        void OnProductsFailed(string store, ProductFetchFailed failure) => Publish(StoreStatus.Retry);
        void OnRestoreFailed(string store, PurchasesFetchFailureDescription failure) => Publish(StoreStatus.Retry);
        void OnFailed(string store, FailedOrder order) { sheetInFlight = false; Publish(order.FailureReason == PurchaseFailureReason.UserCancelled ? StoreStatus.Canceled : StoreStatus.Retry); }
        void OnDeferred(string store, DeferredOrder order) { sheetInFlight = false; Publish(StoreStatus.Pending); }
        void OnRestored(string store, Orders orders) { foreach (var order in orders.PendingOrders) OnPending(store, order); }
        public async void Buy(string id)
        {
            if (!CanBuy(id)) return;
            var owner = account;
            var epoch = inventoryEpoch;
            var attempt = ++purchaseAttempt;
            sheetInFlight = true; sheetBinding = wallet.obfuscatedAccountId; Publish(StoreStatus.Processing);
            var binding = sheetBinding;
            try {
                // Re-check the kill switch/account immediately before opening the payment sheet.
                var freshWallet = await Request<Wallet>("/v1/commerce/wallet", null, owner);
                // Suspension or an observed account switch cancels this gesture, even
                // if the player has resumed or switched back before the response arrives.
                if (attempt != purchaseAttempt) return;
                if (!PreparationCurrent(owner, epoch) || !SameAccount) {
                    sheetInFlight = false;
                    if (SameAccount) Publish(StoreStatus.Retry);
                    return;
                }
                if (freshWallet == null || !IsCanonicalSnapshot(freshWallet.authority, freshWallet.userId, freshWallet.paidSaturnkens, freshWallet.earnedSaturnkens, owner) || freshWallet.obfuscatedAccountId != binding || binding == null || binding.Length != 64) {
                    sheetInFlight = false; wallet = null; Publish(StoreStatus.NotConfigured); return;
                }
                wallet = freshWallet;
                if (!wallet.purchasesEnabled) { sheetInFlight = false; Publish(StoreStatus.NotConfigured); return; }
                controller.GooglePlayStoreExtendedService.SetObfuscatedAccountId(wallet.obfuscatedAccountId);
                controller.PurchaseProduct(id, Store);
            } catch (Exception) {
                if (attempt == purchaseAttempt) {
                    sheetInFlight = false;
                    if (owner == account) Publish(StoreStatus.Retry);
                }
            }
        }
        async void OnPending(string store, PendingOrder order)
        {
            var items = order.CartOrdered.Items().ToArray();
            string token = order.Info.Google?.PurchaseToken;
            if (order.Info.Google?.ObfuscatedAccountId == sheetBinding) sheetInFlight = false;
            if (store != Store || !SameAccount || wallet == null || order.Info.Google?.ObfuscatedAccountId != wallet.obfuscatedAccountId ||
                items.Length != 1 || string.IsNullOrWhiteSpace(token) || !catalogue.Products.Any(p => p.ProductId == items[0].Product.definition.id)) {
                Changed?.Invoke(); return;
            }
            var owner = account; var epoch = inventoryEpoch; string key = owner + ":" + token;
            if (!verifying.Add(key)) return;
            Publish(StoreStatus.Processing);
            try {
                var result = await Request<Verification>("/v1/commerce/google-play/verify", JsonUtility.ToJson(new VerifyRequest {
                    packageName = MonetizationConfiguration.PlayerPackage, productId = items[0].Product.definition.id, purchaseToken = token
                }), owner);
                if (!SameAccount || owner != account || epoch != inventoryEpoch) return;
                if (!IsCanonicalSnapshot(result.authority, result.userId, result.paidSaturnkens, result.earnedSaturnkens, owner))
                    throw new InvalidOperationException("Canonical commerce required.");
                if (result.status == "CREDITED" && !string.IsNullOrWhiteSpace(result.purchaseId)) {
                    PaidSaturnkens = result.paidSaturnkens;
                    await RefreshInventoryAsync();
                    if (!SameAccount || owner != account || epoch != inventoryEpoch) return;
                    // Server owns durable credit AND consumption; never award local free currency or consume twice.
                    CanonicalBalanceChanged?.Invoke("ugs:" + owner);
                    Publish(result.fulfillment == "CONSUMED" ? StoreStatus.Completed : StoreStatus.Pending);
                } else Publish(result.status == "PENDING" ? StoreStatus.Pending : StoreStatus.Canceled);
            } catch (Exception) { if (owner == account) { InvalidateInventory(); Publish(StoreStatus.Retry); } }
            finally { verifying.Remove(key); Changed?.Invoke(); }
        }
        public Task RefreshInventoryAsync()
        {
            if (inventoryRefresh != null) return inventoryRefreshOwner == account ? inventoryRefresh : RefreshInventoryAfter(inventoryRefresh);
            inventoryRefreshOwner = account;
            inventoryRefresh = RefreshInventoryCore(account, inventoryEpoch); return inventoryRefresh;
        }
        async Task RefreshInventoryAfter(Task previous) { try { await previous; } catch (Exception) { } await RefreshInventoryAsync(); }
        async Task RefreshInventoryCore(string owner, int epoch)
        {
            await Task.Yield();
            try {
                if (epoch != inventoryEpoch || owner != account || !RemoteCommerceConfigured || !SameAccount || !linkedAccount) return;
                var snapshot = await Request<CommerceInventorySnapshot>("/v1/commerce/inventory", null, owner);
                if (!SameAccount || owner != account || epoch != inventoryEpoch) return;
                if (!IsCanonicalSnapshot(snapshot.authority, snapshot.userId, snapshot.paidSaturnkens, snapshot.earnedSaturnkens, owner))
                    throw new InvalidOperationException("Canonical commerce required.");
                inventory.Apply(owner, snapshot, DateTime.UtcNow); PaidSaturnkens = snapshot.paidSaturnkens;
            } catch {
                if (owner == account && epoch == inventoryEpoch) InvalidateInventory();
                throw;
            } finally { inventoryRefresh = null; Changed?.Invoke(); }
        }
        public async Task<CommerceSpendResult> SpendPaidAsync(string requestId, string offerId)
        {
            if (offerId != "map.lounge" && offerId != "map.casino-night") throw new ArgumentException("Unknown commerce offer.");
            if (!RemoteCommerceConfigured || !SameAccount || !linkedAccount || !InventoryKnown || Busy)
                throw new InvalidOperationException("Commerce unavailable.");
            var owner = account; var epoch = inventoryEpoch; spendInFlight = true; Publish(StoreStatus.Processing);
            try {
                var result = await Request<CommerceSpendResult>("/v1/commerce/spend",
                    JsonUtility.ToJson(new CommerceSpendRequest { requestId = requestId, offerId = offerId }), owner);
                if (!SameAccount || owner != account || epoch != inventoryEpoch || !IsCanonicalSnapshot(result.authority, result.userId, result.paidSaturnkens, result.earnedSaturnkens, owner) || result.requestId != requestId || result.offerId != offerId ||
                    (result.status != "COMMITTED" && result.status != "ALREADY_APPLIED" && result.status != "ALREADY_OWNED") ||
                    result.entitlementId != "map:" + offerId.Substring("map.".Length) || result.debitedSaturnkens < 0)
                    throw new InvalidOperationException("Commerce result changed.");
                inventory.Apply(owner, result, DateTime.UtcNow); PaidSaturnkens = result.paidSaturnkens;
                CanonicalBalanceChanged?.Invoke("ugs:" + owner);
                Publish(StoreStatus.Completed); return result;
            } catch {
                // A failed/ambiguous response must not leave a stale spendable balance.
                if (owner == account) { InvalidateInventory(); Publish(StoreStatus.Retry); }
                throw;
            } finally { spendInFlight = false; Changed?.Invoke(); }
        }
        async Task<T> Request<T>(string path, string body, string owner)
        {
            if (!SameAccount || owner != account) throw new InvalidOperationException("Account changed.");
            using (var response = new OnlineResponseBody(MaxCommerceResponseBytes))
            using (var request = new UnityWebRequest(config.CommerceBaseUrl.TrimEnd('/') + path, body == null ? "GET" : "POST")) {
                request.downloadHandler = response; request.disposeDownloadHandlerOnDispose = false;
                request.timeout = 25; request.redirectLimit = 0;
                if (body != null) { request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)); request.SetRequestHeader("Content-Type", "application/json"); }
                request.SetRequestHeader("Authorization", "Bearer " + AuthenticationService.Instance.AccessToken);
                await OnlineRequest.SendAsync(request, CancellationToken.None);
                return DecodeResponse<T>(response, request.result == UnityWebRequest.Result.Success, SameAccount && owner == account);
            }
        }
        // A valid JSON prefix is never authority when reception failed or exceeded
        // the byte budget. In particular, do not expose it to receipt processing.
        internal static T DecodeResponse<T>(OnlineResponseBody response, bool succeeded, bool accountCurrent)
        {
            if (response.Exceeded || !succeeded || !accountCurrent)
                throw new InvalidOperationException("Commerce request unavailable.");
            var result = JsonUtility.FromJson<T>(response.Text);
            if (result == null) throw new InvalidOperationException("Commerce response unavailable.");
            return result;
        }
        void InvalidateInventory() { inventoryEpoch++; inventory.Clear(); PaidSaturnkens = 0; }
        // Returning focus is not a network action. Suspension discards authority even
        // if an older request completes afterwards; the next user action can verify.
        void OnApplicationPause(bool paused) { if (paused) { InvalidateInventory(); Changed?.Invoke(); } }
        void OnApplicationFocus(bool focused) { if (focused) Changed?.Invoke(); }
        void ResetAccount() { InvalidateInventory(); purchaseAttempt++; linkedAccount = false; wallet = null; PaidSaturnkens = 0; products.Clear(); sheetInFlight = false; sheetBinding = null; verifying.Clear(); account = null; }
        void Update() { if (account != null && !SameAccount) { ResetAccount(); Publish(StoreStatus.SignInRequired); } }
    }
}
