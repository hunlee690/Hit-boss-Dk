using System.Net.Http.Headers;
using Newtonsoft.Json;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudSave.Model;
using HitBoss.Purchases;

namespace HitBoss.Backend;

public sealed class GemPurchaseEndpoints(IGameApiClient api)
{
    const string PlayPurchasesUrl = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/" + PurchaseRules.Package + "/purchases/";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    static void RequirePlayer(IExecutionContext c)
    {
        if (string.IsNullOrWhiteSpace(c.PlayerId)) throw new InvalidOperationException("SIGN_IN_REQUIRED");
        if (c.ProjectId != "be94cacf-e340-4876-a27b-010fde25a520") throw new InvalidOperationException("WRONG_UNITY_PROJECT");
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
        var walletCheck = CheckWalletReadiness(c);
        var googleCheck = CheckGoogleReadiness(c);
        return new
        {
            serverAuthenticationReady = await googleCheck,
            protectedWalletReady = await walletCheck,
            playerId = c.PlayerId
        };
    }

    async Task<bool> CheckWalletReadiness(IExecutionContext c)
    {
        try
        {
            await Read(c);
            return true;
        }
        catch { return false; }
    }

    static async Task<bool> CheckGoogleReadinessCore(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, PlayPurchasesUrl + "voidedpurchases?maxResults=1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        return response.IsSuccessStatusCode;
    }

    async Task<bool> CheckGoogleReadiness(IExecutionContext c)
    {
        try
        {
            // An OAuth token alone does not prove access to this app's purchase data.
            string token = await new GooglePlayCredentials(api).AccessToken(c);
            return await CheckGoogleReadinessCore(token);
        }
        catch { return false; }
    }
    [CloudCodeFunction("GetProtectedWallet")]
    public async Task<object> Wallet(IExecutionContext c)
    {
        var (wallet, _) = await Read(c);
        return new { playerId = c.PlayerId, initialized = true, coins = wallet.coins, gems = wallet.gems, ownedShopItems = wallet.ownedShopItems };
    }

    [CloudCodeFunction("BuyProtectedShopItem")]
    public async Task<object> BuyProtectedShopItem(IExecutionContext c, string itemId)
    {
        var (wallet, _) = await UpdateWallet(c, current => PurchaseRules.BuyShopItem(current, c.PlayerId!, itemId));
        return new { playerId = c.PlayerId, initialized = true, coins = wallet.coins, gems = wallet.gems, ownedShopItems = wallet.ownedShopItems };
    }
    [CloudCodeFunction("PlayProtectedSpin")]
    public async Task<object> PlayProtectedSpin(IExecutionContext c, int spinIndex, string operationId)
    {
        RequirePlayer(c);
        if (!Guid.TryParseExact(operationId, "N", out var operation)) throw new InvalidOperationException("INVALID_SPIN_REQUEST");
        string id = operation.ToString("N");
        double roll = ProtectedSpins.RandomFraction();
        var (wallet, _) = await UpdateWallet(c, current => ProtectedSpins.Apply(current, spinIndex, id, roll));
        var outcome = wallet.spins[id];
        return new { playerId = c.PlayerId, initialized = true, coins = wallet.coins, gems = wallet.gems,
            ownedShopItems = wallet.ownedShopItems, rewardIndex = outcome.RewardIndex,
            rewardCoins = outcome.Coins, duplicate = outcome.Duplicate };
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
        using var request = new HttpRequestMessage(HttpMethod.Get, PlayPurchasesUrl + "productsv2/tokens/" + Uri.EscapeDataString(purchaseToken));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth);
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("PLAY_VERIFICATION_FAILED");
        VerifiedPurchase verified;
        try { verified = PurchaseRules.ValidateGoogleResponse(await response.Content.ReadAsStringAsync(), c.PlayerId!, productId, purchaseToken, initial.Wallet.allowTestPurchases); }
        catch { throw new InvalidOperationException("PURCHASE_REJECTED"); }
        var (savedWallet, added) = await UpdateWallet(c, wallet => PurchaseRules.Apply(wallet, c.PlayerId!, verified));
        return Result(c.PlayerId!, productId, receipt, savedWallet.gems, added);
    }

    // Apply the mutation again to fresh state after an ambiguous write. Mutations must be idempotent.
    async Task<(ProtectedWallet Wallet, int Added)> UpdateWallet(IExecutionContext c, Func<ProtectedWallet, int> apply)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var (wallet, writeLock) = await Read(c);
            int added = apply(wallet);
            if (added == 0) return (wallet, 0);
            try
            {
                // Ledger and balance are a SINGLE protected item guarded by the same write lock.
                await api.CloudSaveData.SetProtectedItemAsync(c, c.ServiceToken, c.ProjectId, c.PlayerId!, new SetItemBody(PurchaseRules.WalletKey, wallet, writeLock));
                return (wallet, added);
            }
            catch when (attempt < 3) { /* Re-read after conflicts or an ambiguous saved response. */ }
        }
        throw new InvalidOperationException("DELIVERY_NOT_COMMITTED");
    }
    static object Result(string player, string product, string receipt, int balance, int added) =>
        new { delivered = true, protectedWalletReady = true, playerId = player, productId = product, receiptId = receipt, gemsBalance = balance, gemsAdded = added };
}
