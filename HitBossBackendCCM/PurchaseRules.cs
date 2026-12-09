using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HitBoss.Purchases;

namespace HitBoss.Backend;

public sealed class ProtectedWallet
{
    public int version = 1;
    public string playerId = "";
    public int coins;
    public int gems;
    // Set by a reviewed server migration, never by a client request.
    public bool economyMigrationComplete;
    public bool allowTestPurchases;
    public Dictionary<string, string> purchaseCredits = new();
    public HashSet<string> ownedShopItems = new(StringComparer.Ordinal);
    public Dictionary<string, SpinOutcome> spins = new();
}

public sealed record VerifiedPurchase(string PlayerId, string ProductId, string ReceiptId);
public sealed record SpinOutcome(int SpinIndex, int RewardIndex, int Coins, bool Duplicate);

public static class PurchaseRules
{
    // Published offers from the main menu shop. Prices are enforced on the server.
    static readonly Dictionary<string, int> ShopCoinPrices = new(StringComparer.Ordinal)
    {
        ["head.glasses"] = 2000,
        ["head.helmet"] = 4500,
        ["bag.bag"] = 2500,
        ["body.08af9112a1a6467e9ee63072f9d39644"] = 3500,
        ["body.7ee693eec4e14f0e8e3cf6a472594c19"] = 3500,
        ["head.item-1"] = 1500,
        ["bag.teal-backpack"] = 4000,
        ["skates.azure-skates"] = 4500
    };

    static readonly Dictionary<string, int> ShopGemPrices = new(StringComparer.Ordinal)
    {
        ["head.gold-shades"] = 40,
        ["head.gold-helmet"] = 60,
        ["body.gold-racer"] = 100,
        ["skates.gold-skates"] = 75
    };

    public static int BuyShopItem(ProtectedWallet wallet, string player, string itemId)
    {
        ValidateWallet(wallet, player);
        if (string.IsNullOrWhiteSpace(itemId)) throw new InvalidOperationException("SHOP_OFFER_UNAVAILABLE");
        bool usesGems = ShopGemPrices.TryGetValue(itemId, out int price);
        if (!usesGems && !ShopCoinPrices.TryGetValue(itemId, out price))
            throw new InvalidOperationException("SHOP_OFFER_UNAVAILABLE");
        if (wallet.ownedShopItems.Contains(itemId)) return 0;
        if (usesGems && wallet.gems < price) throw new InvalidOperationException("INSUFFICIENT_GEMS");
        if (!usesGems && wallet.coins < price) throw new InvalidOperationException("INSUFFICIENT_COINS");

        wallet.ownedShopItems.Add(itemId);
        if (usesGems) wallet.gems -= price;
        else wallet.coins -= price;
        return price;
    }
    public const string Package = "com.fallingupstudios.hitbossdk";
    public const string WalletKey = "hitboss_wallet_v1";
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    public static string AccountBinding(string playerId) => Hash("hitboss-play-v1:" + playerId);
    public static void ValidateWallet(ProtectedWallet w, string player)
    {
        if (string.IsNullOrWhiteSpace(player) || w.version != 1 || w.playerId != player || w.coins < 0 || w.gems < 0 || w.purchaseCredits == null)
            throw new InvalidOperationException("INVALID_PROTECTED_WALLET");
        if (!w.economyMigrationComplete) throw new InvalidOperationException("WALLET_MIGRATION_REQUIRED");
    }
    public static bool AlreadyDelivered(ProtectedWallet w, string player, string productId, string receiptId)
    {
        ValidateWallet(w, player);
        if (!GemProducts.Contains(productId)) throw new ArgumentException("INVALID_PRODUCT");
        if (!w.purchaseCredits.TryGetValue(receiptId, out var prior)) return false;
        if (prior != productId) throw new InvalidOperationException("PURCHASE_PRODUCT_MISMATCH");
        return true;
    }
    public static int Apply(ProtectedWallet w, string player, VerifiedPurchase p)
    {
        if (p.PlayerId != player || p.ReceiptId.Length != 64 || p.ReceiptId.Any(c => !Uri.IsHexDigit(c)))
            throw new InvalidOperationException("INVALID_VERIFIED_OWNER");
        if (AlreadyDelivered(w, player, p.ProductId, p.ReceiptId)) return 0;
        if (w.purchaseCredits.Count >= 1000) throw new InvalidOperationException("PURCHASE_LEDGER_MAINTENANCE_REQUIRED");
        int amount = GemProducts.Amount(p.ProductId);
        int total = checked(w.gems + amount);
        w.purchaseCredits.Add(p.ReceiptId, p.ProductId);
        w.gems = total;
        return amount;
    }

    public static VerifiedPurchase ValidateGoogleResponse(string json, string player, string product, string token, bool allowTests)
    {
        if (!GemProducts.Contains(product) || string.IsNullOrWhiteSpace(player) || string.IsNullOrWhiteSpace(token) || token.Length > 4096 || json.Length > 65536)
            throw new InvalidOperationException("INVALID_PURCHASE_INPUT");
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement;
        if (data.GetProperty("purchaseStateContext").GetProperty("purchaseState").GetString() != "PURCHASED") throw new InvalidOperationException("PAYMENT_NOT_COMPLETED");
        if (!data.TryGetProperty("obfuscatedExternalAccountId", out var owner) || owner.GetString() != AccountBinding(player)) throw new InvalidOperationException("PURCHASE_OWNER_MISMATCH");
        if (data.TryGetProperty("testPurchaseContext", out _) && !allowTests) throw new InvalidOperationException("TEST_PURCHASES_DISABLED");
        var lines = data.GetProperty("productLineItem");
        if (lines.GetArrayLength() != 1 || lines[0].GetProperty("productId").GetString() != product) throw new InvalidOperationException("PURCHASE_PRODUCT_MISMATCH");
        var offer = lines[0].GetProperty("productOfferDetails");
        if (offer.GetProperty("quantity").GetInt32() != 1 || offer.GetProperty("refundableQuantity").GetInt32() != 1) throw new InvalidOperationException("INVALID_PURCHASE_QUANTITY");
        if (offer.TryGetProperty("rentOfferDetails", out _) || offer.TryGetProperty("preorderOfferDetails", out _)) throw new InvalidOperationException("UNSUPPORTED_PURCHASE_OFFER");
        if (offer.GetProperty("consumptionState").GetString() != "CONSUMPTION_STATE_YET_TO_BE_CONSUMED") throw new InvalidOperationException("PURCHASE_ALREADY_CONSUMED");
        var ack = data.GetProperty("acknowledgementState").GetString();
        if (ack != "ACKNOWLEDGEMENT_STATE_PENDING" && ack != "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED") throw new InvalidOperationException("INVALID_ACKNOWLEDGEMENT");
        return new VerifiedPurchase(player, product, Hash(token));
    }
}
