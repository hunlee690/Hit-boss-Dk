using System.Text.Json.Nodes;
using HitBoss.Backend;
using HitBoss.Purchases;

int passed = 0;
void Check(string name, Action test) { test(); passed++; Console.WriteLine("PASS " + name); }
void Reject(Action test)
{
    try { test(); } catch { return; }
    throw new Exception("Expected rejection");
}
void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
JsonObject Payload() => new()
{
    ["purchaseStateContext"] = new JsonObject { ["purchaseState"] = "PURCHASED" },
    ["obfuscatedExternalAccountId"] = PurchaseRules.AccountBinding("player-A"),
    ["acknowledgementState"] = "ACKNOWLEDGEMENT_STATE_PENDING",
    ["productLineItem"] = new JsonArray(new JsonObject
    {
        ["productId"] = GemProducts.Small,
        ["productOfferDetails"] = new JsonObject
        {
            ["quantity"] = 1, ["refundableQuantity"] = 1,
            ["consumptionState"] = "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"
        }
    })
};
VerifiedPurchase Validate(JsonObject value, bool tests = false) => PurchaseRules.ValidateGoogleResponse(value.ToJsonString(), "player-A", GemProducts.Small, "fake-test-token", tests);
JsonObject Offer(JsonObject p) => p["productLineItem"]![0]!["productOfferDetails"]!.AsObject();
ProtectedWallet Wallet() => new() { playerId = "player-A", gems = 100, coins = 300, economyMigrationComplete = true };

Check("valid Google purchase", () => Assert(Validate(Payload()).ProductId == GemProducts.Small));
Check("catalog mappings", () => Assert(GemProducts.Ids.Select(GemProducts.Amount).SequenceEqual(new[] { 200, 450, 1000 })));
Check("client/server account hash", () => Assert(PurchaseRules.AccountBinding("player-A") == PurchaseRules.Hash("hitboss-play-v1:player-A")));
foreach (string state in new[] { "PENDING", "CANCELLED", "UNSPECIFIED" })
    Check("reject " + state, () => { var p = Payload(); p["purchaseStateContext"]!["purchaseState"] = state; Reject(() => Validate(p)); });
Check("reject other account", () => { var p = Payload(); p["obfuscatedExternalAccountId"] = PurchaseRules.AccountBinding("player-B"); Reject(() => Validate(p)); });
Check("reject missing account binding", () => { var p = Payload(); p.Remove("obfuscatedExternalAccountId"); Reject(() => Validate(p)); });
Check("reject wrong product", () => { var p = Payload(); p["productLineItem"]![0]!["productId"] = GemProducts.Large; Reject(() => Validate(p)); });
Check("reject unknown SKU", () => Reject(() => PurchaseRules.ValidateGoogleResponse(Payload().ToJsonString(), "player-A", "gems_fake", "token", false)));
Check("reject consumed token without ledger", () => { var p = Payload(); Offer(p)["consumptionState"] = "CONSUMPTION_STATE_CONSUMED"; Reject(() => Validate(p)); });
Check("reject refunded purchase", () => { var p = Payload(); Offer(p)["refundableQuantity"] = 0; Reject(() => Validate(p)); });
Check("reject multi quantity", () => { var p = Payload(); Offer(p)["quantity"] = 2; Reject(() => Validate(p)); });
Check("reject multiple products", () => { var p = Payload(); p["productLineItem"]!.AsArray().Add(p["productLineItem"]![0]!.DeepClone()); Reject(() => Validate(p)); });
Check("reject test in production policy", () => { var p = Payload(); p["testPurchaseContext"] = new JsonObject(); Reject(() => Validate(p)); });
Check("accept explicitly allowed test", () => { var p = Payload(); p["testPurchaseContext"] = new JsonObject(); Assert(Validate(p, true).PlayerId == "player-A"); });
foreach (string offer in new[] { "rentOfferDetails", "preorderOfferDetails" })
    Check("reject " + offer, () => { var p = Payload(); Offer(p)[offer] = new JsonObject(); Reject(() => Validate(p)); });
Check("reject unknown acknowledgment", () => { var p = Payload(); p["acknowledgementState"] = "UNKNOWN"; Reject(() => Validate(p)); });
Check("reject oversized token", () => Reject(() => PurchaseRules.ValidateGoogleResponse(Payload().ToJsonString(), "player-A", GemProducts.Small, new string('x', 4097), false)));
Check("grant exactly once", () => { var w = Wallet(); var p = Validate(Payload()); Assert(PurchaseRules.Apply(w, "player-A", p) == 200); Assert(PurchaseRules.Apply(w, "player-A", p) == 0); Assert(w.gems == 300 && w.purchaseCredits.Count == 1); });
Check("reject cross-account delivery", () => Reject(() => PurchaseRules.Apply(Wallet(), "player-B", Validate(Payload()))));
Check("reject remapped duplicate SKU", () => { var w = Wallet(); var p = Validate(Payload()); PurchaseRules.Apply(w, "player-A", p); Reject(() => PurchaseRules.Apply(w, "player-A", p with { ProductId = GemProducts.Large })); });
Check("block unmigrated wallet", () => { var w = Wallet(); w.economyMigrationComplete = false; Reject(() => PurchaseRules.Apply(w, "player-A", Validate(Payload()))); Assert(w.gems == 100); });
Check("reject overflow without ledger write", () => { var w = Wallet(); w.gems = int.MaxValue; Reject(() => PurchaseRules.Apply(w, "player-A", Validate(Payload()))); Assert(w.purchaseCredits.Count == 0); });
Check("reject negative wallet", () => { var w = Wallet(); w.gems = -1; Reject(() => PurchaseRules.ValidateWallet(w, "player-A")); });
Check("block full ledger without pruning", () => { var w = Wallet(); for (int i = 0; i < 1000; i++) w.purchaseCredits[PurchaseRules.Hash(i.ToString())] = GemProducts.Small; Reject(() => PurchaseRules.Apply(w, "player-A", Validate(Payload()))); Assert(w.gems == 100); });
Check("safe CAS retry model", () => { var verified = Validate(Payload()); var firstRead = Wallet(); var competingRead = Wallet(); PurchaseRules.Apply(firstRead, "player-A", verified); PurchaseRules.Apply(competingRead, "player-A", verified); var committed = firstRead; Assert(PurchaseRules.Apply(committed, "player-A", verified) == 0); Assert(committed.gems == 300); });
Check("shop charges server price once", () =>
{
    var wallet = Wallet();
    wallet.coins = 3200;
    Assert(PurchaseRules.BuyShopItem(wallet, "player-A", "head.glasses") == 2000);
    Assert(PurchaseRules.BuyShopItem(wallet, "player-A", "head.glasses") == 0);
    Assert(wallet.coins == 1200 && wallet.ownedShopItems.SetEquals(new[] { "head.glasses" }));
});
Check("shop rejects unavailable and unaffordable offers", () =>
{
    var wallet = Wallet();
    Reject(() => PurchaseRules.BuyShopItem(wallet, "player-A", "head.unknown"));
    Reject(() => PurchaseRules.BuyShopItem(wallet, "player-A", "head.glasses"));
    Assert(wallet.coins == 300 && wallet.ownedShopItems.Count == 0);
});
Check("gem shop spends gems once and preserves coins", () =>
{
    var wallet = Wallet();
    Assert(PurchaseRules.BuyShopItem(wallet, "player-A", "head.gold-shades") == 40);
    Assert(PurchaseRules.BuyShopItem(wallet, "player-A", "head.gold-shades") == 0);
    Reject(() => PurchaseRules.BuyShopItem(wallet, "player-A", "body.gold-racer"));
    Assert(wallet.gems == 60 && wallet.coins == 300 && wallet.ownedShopItems.Count == 1);
});
Check("spin cost and reward commit once", () =>
{
    var wallet = Wallet();
    Assert(ProtectedSpins.Apply(wallet, 0, "spin-1", 0.999) == 1);
    Assert(wallet.gems == 98 && wallet.spins["spin-1"].RewardIndex == 7);
    Assert(ProtectedSpins.Apply(wallet, 0, "spin-1", 0) == 0 && wallet.gems == 98);
    Reject(() => ProtectedSpins.Apply(wallet, 1, "spin-1", 0));
});
Console.WriteLine($"{passed} purchase-rule checks passed. No real network, wallet writes or payments performed.");
