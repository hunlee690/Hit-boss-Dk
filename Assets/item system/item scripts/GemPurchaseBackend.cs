using System;
using System.Threading.Tasks;
using UnityEngine;

namespace HitBoss.Purchases
{
    // Attach a concrete adapter only after protected-wallet migration and server deployment.
    // No service credentials, client wallet writes or local receipt ledger belong here.
    public abstract class GemPurchaseBackend : MonoBehaviour
    {
        public abstract bool Ready { get; }
        public abstract Task<bool> PreflightAsync(string authenticatedPlayerId);
        public abstract Task<GemDelivery> FulfillAsync(string productId, string purchaseToken);
    }

    [Serializable]
    public sealed class GemDelivery
    {
        public bool delivered;
        public bool protectedWalletReady;
        public string playerId;
        public string productId;
        public string receiptId;
        public int gemsBalance;
        public int gemsAdded;
    }
}
