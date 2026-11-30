using System.Net.Http.Headers;
using Newtonsoft.Json;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudSave.Model;
using HitBoss.Purchases;

namespace HitBoss.Backend;

public sealed class GemPurchaseEndpoints(IGameApiClient api)
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    static void RequirePlayer(IExecutionContext c)
    {
        if (string.IsNullOrWhiteSpace(c.PlayerId)) throw new InvalidOperationException("SIGN_IN_REQUIRED");
        if (c.ProjectId != "d1e43084-437d-4311-a82d-7ab10ff2ed1e") throw new InvalidOperationException("WRONG_UNITY_PROJECT");
    }
    async Task<(ProtectedWallet Wallet, string Lock)> Read(IExecutionContext c)
    {
        RequirePlayer(c);
        var response = await api.CloudSaveData.GetProtectedItemsAsync(c, c.ServiceToken, c.ProjectId, c.PlayerId!, new List<string> { PurchaseRules.WalletKey });
        var item = response.Data.Results.SingleOrDefault() ?? throw new InvalidOperationException("WALLET_MIGRATION_REQUIRED");
        if (string.IsNullOrWhiteSpace(item.WriteLock)) throw new InvalidOperationException("WALLET_LOCK_REQUIRED");
        var wallet = JsonConvert.DeserializeObject<ProtectedWallet>(JsonConvert.SerializeObject(item.Value)) ?? throw new InvalidOperationException("INVALID_PROTECTED_WALLET");
        PurchaseRules.ValidateWallet(wallet, c.PlayerId!);
        return (wallet, item.WriteLock);
    }
    [CloudCodeFunction("GetPurchaseVerificationReadiness")]
    public async Task<object> Readiness(IExecutionContext c)
    {
        RequirePlayer(c);
        try { await Read(c); await new GooglePlayCredentials(api).AccessToken(c); return new { serverAuthenticationReady = true, protectedWalletReady = true, playerId = c.PlayerId }; }
        catch { return new { serverAuthenticationReady = false, protectedWalletReady = false, playerId = c.PlayerId }; }
    }
    [CloudCodeFunction("GetProtectedWallet")]
    public async Task<object> Wallet(IExecutionContext c)
    {
        var (wallet, _) = await Read(c);
        return new { playerId = c.PlayerId, initialized = true, coins = wallet.coins, gems = wallet.gems };
    }
    [CloudCodeFunction("FulfillGooglePlayGemPurchase")]
    public async Task<object> Fulfill(IExecutionContext c, string productId, string purchaseToken)
    {
        RequirePlayer(c);
        if (!GemProducts.Contains(productId) || string.IsNullOrWhiteSpace(purchaseToken) || purchaseToken.Length > 4096) throw new InvalidOperationException("INVALID_PURCHASE_INPUT");
        string receipt = PurchaseRules.Hash(purchaseToken);
        var initial = await Read(c);
        if (PurchaseRules.AlreadyDelivered(initial.Wallet, c.PlayerId!, productId, receipt)) return Result(c.PlayerId!, productId, receipt, initial.Wallet.gems, 0);
        string auth = await new GooglePlayCredentials(api).AccessToken(c);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/" + PurchaseRules.Package + "/purchases/productsv2/tokens/" + Uri.EscapeDataString(purchaseToken));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth);
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("PLAY_VERIFICATION_FAILED");
        VerifiedPurchase verified;
        try { verified = PurchaseRules.ValidateGoogleResponse(await response.Content.ReadAsStringAsync(), c.PlayerId!, productId, purchaseToken, initial.Wallet.allowTestPurchases); }
        catch { throw new InvalidOperationException("PURCHASE_REJECTED"); }
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var (wallet, writeLock) = await Read(c);
            int added = PurchaseRules.Apply(wallet, c.PlayerId!, verified);
            if (added == 0) return Result(c.PlayerId!, productId, receipt, wallet.gems, 0);
            try
            {
                // Ledger and balance are a SINGLE protected item guarded by the same write lock.
                await api.CloudSaveData.SetProtectedItemAsync(c, c.ServiceToken, c.ProjectId, c.PlayerId!, new SetItemBody(PurchaseRules.WalletKey, wallet, writeLock));
                return Result(c.PlayerId!, productId, receipt, wallet.gems, added);
            }
            catch when (attempt < 3) { /* Re-read after conflicts or an ambiguous saved response. */ }
        }
        throw new InvalidOperationException("DELIVERY_NOT_COMMITTED");
    }
    static object Result(string player, string product, string receipt, int balance, int added) =>
        new { delivered = true, protectedWalletReady = true, playerId = player, productId = product, receiptId = receipt, gemsBalance = balance, gemsAdded = added };
}
