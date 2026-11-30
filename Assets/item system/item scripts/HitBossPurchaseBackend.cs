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
        bool verifiedReady;
        string readyPlayer;
        public override bool Ready => protectedEconomyEnabled && verifiedReady &&
            AuthenticationManager.Instance != null && AuthenticationManager.Instance.Ready &&
            AuthenticationManager.Instance.PlayerId == readyPlayer;

        [Serializable] sealed class Readiness
        {
            public bool serverAuthenticationReady;
            public bool protectedWalletReady;
            public string playerId;
        }

        void Start()
        {
            var auth = AuthenticationManager.Instance;
            if (auth == null) return;
            auth.Authenticated += OnAuthenticated;
            auth.SignedOut += ResetReadiness;
            if (auth.Ready) OnAuthenticated();
        }
        async void OnAuthenticated()
        {
            if (!protectedEconomyEnabled) return;
            try { await PreflightAsync(AuthenticationManager.Instance.PlayerId); }
            catch { ResetReadiness(); }
        }
        void ResetReadiness() { verifiedReady = false; readyPlayer = null; }

        public override async Task<bool> PreflightAsync(string authenticatedPlayerId)
        {
            ResetReadiness();
            var auth = AuthenticationManager.Instance;
            if (!protectedEconomyEnabled || auth == null || !auth.Ready || !auth.HasLinkedAccount || auth.PlayerId != authenticatedPlayerId) return false;
            var result = await CloudCodeService.Instance.CallModuleEndpointAsync<Readiness>(Module,
                "GetPurchaseVerificationReadiness", new Dictionary<string, object>());
            if (auth == null || !auth.Ready || auth.PlayerId != authenticatedPlayerId || result == null ||
                result.playerId != authenticatedPlayerId || !result.serverAuthenticationReady || !result.protectedWalletReady) return false;
            verifiedReady = true;
            readyPlayer = authenticatedPlayerId;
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
            return delivery;
        }
        void OnDestroy()
        {
            var auth = AuthenticationManager.Instance;
            if (auth == null) return;
            auth.Authenticated -= OnAuthenticated;
            auth.SignedOut -= ResetReadiness;
        }
    }
}
