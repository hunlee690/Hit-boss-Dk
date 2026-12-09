using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HitBoss.Authentication;
using Unity.Services.CloudCode;
using UnityEngine;

namespace HitBoss.Purchases
{
    public sealed class HitBossPurchaseBackend : GemPurchaseBackend
    {
        [Tooltip("Leave OFF until all gem spending/rewards use the protected wallet and the backend has been deployed/tested.")]
        [SerializeField] bool protectedEconomyEnabled;
        const string Module = "HitBossBackend";
        public static HitBossPurchaseBackend Instance { get; private set; }
        public bool UsesProtectedEconomy => protectedEconomyEnabled && CurrentWallet != null &&
            AuthenticationManager.Instance?.PlayerId == CurrentWallet.playerId;
        public ProtectedWalletBalance CurrentWallet { get; private set; }
        public event Action WalletChanged;
        bool verifiedReady;
        string readyPlayer;
        public override bool Ready => UsesProtectedEconomy && verifiedReady &&
            AuthenticationManager.Instance != null && AuthenticationManager.Instance.Ready &&
            AuthenticationManager.Instance.PlayerId == readyPlayer;

        [Serializable] sealed class Readiness
        {
            public bool serverAuthenticationReady;
            public bool protectedWalletReady;
            public string playerId;
        }

#if UNITY_EDITOR
        [ContextMenu("Test Cloud Purchase Readiness")]
        async void TestCloudPurchaseReadiness()
        {
            var auth = AuthenticationManager.Instance;
            if (!Application.isPlaying || auth == null || !auth.Ready)
            {
                Debug.LogWarning("Enter Play Mode and sign in before testing purchase readiness.", this);
                return;
            }

            string player = auth.PlayerId;
            try
            {
                var result = await CloudCodeService.Instance.CallModuleEndpointAsync<Readiness>(Module,
                    "GetPurchaseVerificationReadiness", new Dictionary<string, object>());
                if (!auth.Ready || auth.PlayerId != player || result == null || result.playerId != player)
                {
                    Debug.LogWarning("Purchase readiness response could not be matched to the current player.", this);
                    return;
                }

                Debug.Log($"Purchase readiness: Google Play={result.serverAuthenticationReady}, protected wallet={result.protectedWalletReady}.", this);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Purchase readiness request failed ({error.GetType().Name}).", this);
            }
        }
#endif

        [Serializable] public sealed class ProtectedWalletBalance
        {
            public string playerId;
            public bool initialized;
            public int coins;
            public int gems;
            public string[] ownedShopItems;
            public int rewardIndex;
            public int rewardCoins;
            public bool duplicate;
        }

        public Task<ProtectedWalletBalance> ReadProtectedWalletAsync() =>
            RequestWalletAsync("GetProtectedWallet", new Dictionary<string, object>());

        public Task<ProtectedWalletBalance> BuyProtectedShopItemAsync(string itemId) =>
            RequestWalletAsync("BuyProtectedShopItem", new Dictionary<string, object> { { "itemId", itemId } });

        public Task<ProtectedWalletBalance> PlayProtectedSpinAsync(int index, string operationId) =>
            RequestWalletAsync("PlayProtectedSpin", new Dictionary<string, object>
                { { "spinIndex", index }, { "operationId", operationId } });

        async Task<ProtectedWalletBalance> RequestWalletAsync(string endpoint, Dictionary<string, object> arguments)
        {
            var auth = AuthenticationManager.Instance;
            if (auth == null || !auth.Ready || !auth.HasLinkedAccount)
                throw new InvalidOperationException("LINKED_ACCOUNT_REQUIRED");

            string player = auth.PlayerId;
            var balance = await CloudCodeService.Instance.CallModuleEndpointAsync<ProtectedWalletBalance>(Module,
                endpoint, arguments);
            if (!auth.Ready || auth.PlayerId != player)
                throw new InvalidOperationException("WALLET_ACCOUNT_CHANGED");
            if (balance == null || !balance.initialized || balance.playerId != player || balance.coins < 0 || balance.gems < 0)
                throw new InvalidOperationException("INVALID_PROTECTED_WALLET_BALANCE");

            CurrentWallet = balance;
            WalletChanged?.Invoke();
            return balance;
        }

        void Awake() => Instance = this;

        void Start()
        {
            var auth = AuthenticationManager.Instance;
            if (auth == null) return;
            auth.Authenticated += OnAuthenticated;
            auth.SignedOut += ClearWallet;
            if (auth.Ready) OnAuthenticated();
        }
        async void OnAuthenticated()
        {
            ClearWallet();
            var auth = AuthenticationManager.Instance;
            if (!protectedEconomyEnabled || auth == null || !auth.Ready || !auth.HasLinkedAccount) return;
            string player = auth.PlayerId;
            try
            {
                await ReadProtectedWalletAsync();
                await PreflightAsync(player);
            }
            catch { ResetReadiness(); }
        }
        void ClearWallet()
        {
            ResetReadiness();
            CurrentWallet = null;
            WalletChanged?.Invoke();
        }
        void ResetReadiness() { verifiedReady = false; readyPlayer = null; }

        public override async Task<bool> PreflightAsync(string authenticatedPlayerId)
        {
            ResetReadiness();
            var auth = AuthenticationManager.Instance;
            if (!UsesProtectedEconomy || auth == null || !auth.Ready || !auth.HasLinkedAccount || auth.PlayerId != authenticatedPlayerId) return false;
            var result = await CloudCodeService.Instance.CallModuleEndpointAsync<Readiness>(Module,
                "GetPurchaseVerificationReadiness", new Dictionary<string, object>());
            if (auth == null || !auth.Ready || auth.PlayerId != authenticatedPlayerId || result == null ||
                result.playerId != authenticatedPlayerId || !result.serverAuthenticationReady || !result.protectedWalletReady) return false;
            verifiedReady = true;
            readyPlayer = authenticatedPlayerId;
            WalletChanged?.Invoke();
            return true;
        }

        public override async Task<GemDelivery> FulfillAsync(string productId, string purchaseToken)
        {
            if (!Ready || !GemProducts.Contains(productId)) throw new InvalidOperationException("PURCHASE_BACKEND_NOT_READY");
            string player = readyPlayer;
            var delivery = await CloudCodeService.Instance.CallModuleEndpointAsync<GemDelivery>(Module,
                "FulfillGooglePlayGemPurchase", new Dictionary<string, object> { { "productId", productId }, { "purchaseToken", purchaseToken } });
            if (!Ready || readyPlayer != player || delivery == null || delivery.playerId != player)
                throw new InvalidOperationException("PURCHASE_ACCOUNT_CHANGED");
            if (delivery.delivered && delivery.protectedWalletReady && delivery.gemsBalance >= 0)
            {
                CurrentWallet.gems = delivery.gemsBalance;
                WalletChanged?.Invoke();
            }
            return delivery;
        }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            var auth = AuthenticationManager.Instance;
            if (auth == null) return;
            auth.Authenticated -= OnAuthenticated;
            auth.SignedOut -= ClearWallet;
        }
    }
}
