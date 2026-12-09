using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using HitBoss.Authentication;
using UnityEngine;
using UnityEngine.Purchasing;

namespace HitBoss.Purchases
{
    [DisallowMultipleComponent]
    public sealed class GemPurchaseManager : MonoBehaviour
    {
        public static GemPurchaseManager Instance { get; private set; }
        [SerializeField] GemPurchaseBackend backend;
        StoreController store;
        readonly Dictionary<string, Product> products = new Dictionary<string, Product>();
        readonly Dictionary<string, PendingOrder> pending = new Dictionary<string, PendingOrder>();
        readonly HashSet<string> processing = new HashSet<string>();
        bool connecting, connected, busy;
        float nextRetry;
        public string Status { get; private set; } = "Gem purchases coming soon";
        public event Action Changed;
        public event Action<GemDelivery> Delivered;
        bool AccountReady => AuthenticationManager.Instance != null && AuthenticationManager.Instance.Ready && AuthenticationManager.Instance.HasLinkedAccount;
        bool BackendReady => backend != null && backend.Ready;
        AuthenticationManager auth;
        HitBossPurchaseBackend walletBackend;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            _ = ConnectAsync();
        }

        void Start()
        {
            auth = AuthenticationManager.Instance;
            if (auth != null) auth.Changed += OnAuthChanged;
            walletBackend = backend as HitBossPurchaseBackend;
            if (walletBackend != null) walletBackend.WalletChanged += OnAuthChanged;
        }

        void OnAuthChanged() => Changed?.Invoke();

        public async Task ConnectAsync()
        {
#if !UNITY_ANDROID || UNITY_EDITOR
            SetStatus("Gem purchases coming soon · Google Play Android build required");
            await Task.CompletedTask;
#else
            if (connecting) return;
            if (connected) { if (products.Count == 0) FetchCatalog(); return; }
            connecting = true;
            SetStatus("Connecting to Google Play...");
            try
            {
                if (store == null)
                {
                    store = UnityIAPServices.StoreController();
                    store.OnStoreConnected += Connected;
                    store.OnStoreDisconnected += Disconnected;
                    store.OnProductsFetched += ProductsFetched;
                    store.OnProductsFetchFailed += ProductsFailed;
                    store.OnPurchasesFetched += PurchasesFetched;
                    store.OnPurchasesFetchFailed += PurchasesFailed;
                    store.OnPurchasePending += PurchasePending;
                    store.OnPurchaseFailed += PurchaseFailed;
                    store.OnPurchaseDeferred += PurchaseDeferred;
                    store.OnPurchaseConfirmed += PurchaseConfirmed;
                    store.OnAuthAccountChanged += StoreAccountChanged;
                }
                await store.Connect();
            }
            catch { connecting = false; connected = false; SetStatus("Store unavailable. Open Currency again to retry."); }
#endif
        }

        public string Price(string id)
        {
            if (products.TryGetValue(id, out var p) && Valid(p))
                return p.metadata.isoCurrencyCode == "INR"
                    ? "INR " + p.metadata.localizedPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    : p.metadata.localizedPriceString;
            return connecting ? "LOADING..." : "UNAVAILABLE";
        }

        public bool CanBuy(string id) => !busy && pending.Count == 0 && connected && AccountReady && BackendReady && products.TryGetValue(id, out var p) && Valid(p);

        public string BuyLabel(string id)
        {
            if (CanBuy(id)) return "BUY NOW";
            if (busy || pending.Count > 0) return "PLEASE WAIT";
            if (connecting) return "LOADING";
            if (!connected || !products.TryGetValue(id, out var product) || !Valid(product)) return "UNAVAILABLE";
            if (!AccountReady) return "SIGN IN FIRST";
            return "STORE NOT READY";
        }

        public async void Buy(string id)
        {
            if (!CanBuy(id)) { SetStatus("Purchases will unlock after Google Play and protected-wallet setup."); return; }
            busy = true;
            bool dialogOpened = false;
            SetStatus("Checking purchase account...");
            try
            {
                string player = AuthenticationManager.Instance.PlayerId;
                if (!await backend.PreflightAsync(player)) { SetStatus("Payment verification unavailable. No payment started."); return; }
                if (!AccountReady || AuthenticationManager.Instance.PlayerId != player || !BackendReady || !connected) return;
                if (store.GooglePlayStoreExtendedService == null) { SetStatus("Google Play billing unavailable."); return; }
                store.GooglePlayStoreExtendedService.SetObfuscatedAccountId(AccountBinding(player));
                store.PurchaseProduct(products[id]);
                dialogOpened = true;
                SetStatus("Complete payment in Google Play...");
            }
            catch { SetStatus("Unable to start purchase. Please retry."); }
            finally { if (!dialogOpened) busy = false; Changed?.Invoke(); }
        }

        public static string AccountBinding(string playerId)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("hitboss-play-v1:" + playerId))).Replace("-", "").ToLowerInvariant();
        }

        void Connected() { connecting = false; connected = true; FetchCatalog(); }
        void FetchCatalog()
        {
            connecting = true; products.Clear(); SetStatus("Loading store prices...");
            store.FetchProducts(GemProducts.Ids.Select(id => new ProductDefinition(id, ProductType.Consumable)).ToList());
        }
        void Disconnected(StoreConnectionFailureDescription _) { connecting = false; connected = false; busy = false; products.Clear(); SetStatus("Store offline. Please retry later."); }
        static bool Valid(Product p) => p != null && p.availableToPurchase && p.definition.type == ProductType.Consumable && GemProducts.Contains(p.definition.id) && p.metadata != null && p.metadata.localizedPrice > 0 && !string.IsNullOrWhiteSpace(p.metadata.localizedPriceString);
        void ProductsFetched(List<Product> fetched)
        {
            connecting = false;
            products.Clear(); foreach (var p in fetched) if (Valid(p)) products[p.definition.id] = p;
            SetStatus(BackendReady ? "Google Play prices loaded" : "Prices loaded · purchases coming soon");
            store.FetchPurchases();
        }
        void ProductsFailed(ProductFetchFailed _) { connecting = false; SetStatus("Gem packs are not available on Google Play yet."); }
        void PurchasesFetched(Orders _) { Changed?.Invoke(); }
        void PurchasesFailed(PurchasesFetchFailureDescription _) { SetStatus("Pending purchase check unavailable. Retry when online."); }
        void StoreAccountChanged() { busy = false; pending.Clear(); processing.Clear(); FetchCatalog(); }
        void PurchasePending(PendingOrder order)
        {
            busy = false;
            string token = order?.Info?.Google?.PurchaseToken;
            if (string.IsNullOrEmpty(token)) { SetStatus("Purchase requires Google Play verification."); return; }
            pending[token] = order;
            _ = VerifyAsync(token, order);
        }
        async Task VerifyAsync(string token, PendingOrder order)
        {
            if (!BackendReady || !AccountReady) { SetStatus("Pending purchase saved by Google Play. Sign in to finish verification."); return; }
            var cart = order.CartOrdered.Items().ToList();
            if (cart.Count != 1 || cart[0].Quantity != 1 || !GemProducts.Contains(cart[0].Product.definition.id)) return;
            if (!processing.Add(token)) return;
            string player = AuthenticationManager.Instance.PlayerId;
            try
            {
                SetStatus("Verifying payment...");
                string productId = cart[0].Product.definition.id;
                var result = await backend.FulfillAsync(productId, token);
                if (result == null || !result.delivered || !result.protectedWalletReady || result.playerId != player || result.productId != productId || result.gemsBalance < 0 ||
                    string.IsNullOrWhiteSpace(result.receiptId) || result.receiptId.Length != 64 || (result.gemsAdded != 0 && result.gemsAdded != GemProducts.Amount(productId)))
                    throw new InvalidOperationException("Delivery not confirmed");
                if (!AccountReady || AuthenticationManager.Instance.PlayerId != player) return;
                // Only the server grants gems and commits the dedupe record before this point.
                store.ConfirmPurchase(order);
                pending.Remove(token);
                SetStatus("Purchase saved to your account");
                Delivered?.Invoke(result);
            }
            catch { SetStatus("Verification will retry. Your order stays pending."); }
            finally { processing.Remove(token); nextRetry = Time.unscaledTime + 30; Changed?.Invoke(); }
        }
        bool wasCheckoutReady;

        void Update()
        {
            bool checkoutReady = AccountReady && BackendReady;
            if (checkoutReady != wasCheckoutReady)
            {
                wasCheckoutReady = checkoutReady;
                Changed?.Invoke();
            }
            if (!BackendReady || !AccountReady || Time.unscaledTime < nextRetry || pending.Count == 0) return;
            nextRetry = Time.unscaledTime + 30;
            foreach (var pair in pending.ToArray()) _ = VerifyAsync(pair.Key, pair.Value);
        }
        void PurchaseFailed(FailedOrder _) { busy = false; SetStatus("Purchase cancelled or failed. Reopen the shop to check status."); }
        void PurchaseDeferred(DeferredOrder _) { busy = false; SetStatus("Payment pending approval. Gems arrive after verification."); }
        void PurchaseConfirmed(Order order) { if (order is FailedOrder) { SetStatus("Confirmation pending. Please reconnect."); } }
        void SetStatus(string value) { Status = value; Changed?.Invoke(); }
        void OnDestroy()
        {
            if (walletBackend != null) walletBackend.WalletChanged -= OnAuthChanged;
            if (auth != null) auth.Changed -= OnAuthChanged;
            if (store != null)
            {
                store.OnStoreConnected -= Connected; store.OnStoreDisconnected -= Disconnected;
                store.OnProductsFetched -= ProductsFetched; store.OnProductsFetchFailed -= ProductsFailed;
                store.OnPurchasesFetched -= PurchasesFetched; store.OnPurchasesFetchFailed -= PurchasesFailed;
                store.OnPurchasePending -= PurchasePending; store.OnPurchaseFailed -= PurchaseFailed;
                store.OnPurchaseDeferred -= PurchaseDeferred; store.OnPurchaseConfirmed -= PurchaseConfirmed;
                store.OnAuthAccountChanged -= StoreAccountChanged;
            }
            if (Instance == this) Instance = null;
        }
    }
}
