using System.Security.Cryptography;
using System.Text.Json;

namespace HitBoss.Backend;

internal static class ProtectedSpins
{
    sealed record Reward(int Type, string ItemId, int Amount, int DuplicateCoins, double Weight);
    sealed record Spin(int Currency, int Cost, bool Available, Reward[] Rewards);

    static readonly Spin[] Catalog = LoadCatalog();

    static Spin[] LoadCatalog()
    {
        using var stream = typeof(ProtectedSpins).Assembly.GetManifestResourceStream("SpinCatalog.json")!;
        return JsonSerializer.Deserialize<Spin[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    internal static int Apply(ProtectedWallet wallet, int index, string operationId, double random)
    {
        if (wallet.spins.TryGetValue(operationId, out var existing))
        {
            if (existing.SpinIndex != index) throw new InvalidOperationException("SPIN_REQUEST_MISMATCH");
            return 0;
        }
        if (wallet.spins.Count >= 1000) throw new InvalidOperationException("SPIN_LEDGER_FULL");
        if (index < 0 || index >= Catalog.Length || !Catalog[index].Available)
            throw new InvalidOperationException("SPIN_UNAVAILABLE");

        var spin = Catalog[index];
        int coinCost = spin.Currency == 0 ? spin.Cost : 0;
        int gemCost = spin.Currency == 1 ? spin.Cost : 0;
        if (wallet.coins < coinCost || wallet.gems < gemCost)
            throw new InvalidOperationException("SPIN_INSUFFICIENT_BALANCE");

        double roll = random * spin.Rewards.Sum(reward => reward.Weight);
        int winner = 0;
        while (winner < spin.Rewards.Length - 1 && (roll -= spin.Rewards[winner].Weight) >= 0) winner++;
        var reward = spin.Rewards[winner];
        bool duplicate = reward.Type == 0 && wallet.ownedShopItems.Contains(reward.ItemId);
        int coins = duplicate ? reward.DuplicateCoins : reward.Type == 1 ? reward.Amount : 0;
        int gems = reward.Type == 2 ? reward.Amount : 0;
        int nextCoins = checked(wallet.coins - coinCost + coins);
        int nextGems = checked(wallet.gems - gemCost + gems);

        if (reward.Type == 0) wallet.ownedShopItems.Add(reward.ItemId);
        wallet.coins = nextCoins;
        wallet.gems = nextGems;
        wallet.spins.Add(operationId, new SpinOutcome(index, winner, coins, duplicate));
        return 1;
    }

    internal static double RandomFraction() => RandomNumberGenerator.GetInt32(int.MaxValue) / (double)int.MaxValue;
}
