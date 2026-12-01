# HitBossBackend (not deployed)

Server-only .NET 9 Cloud Code module. Never copy this directory, its dependencies or service credentials into Unity Assets.

Target Unity project: `be94cacf-e340-4876-a27b-010fde25a520` (linked in Unity Project Settings). Target Google Cloud project: `hit-boss-dk` (Falling Up). Play package: `com.fallingupstudios.hitbossdk`.

Build: `dotnet build HitBossBackendCCM/HitBossBackend.csproj`

Local domain checks: `dotnet run --project HitBossBackendTests/HitBossBackendTests.csproj` (requires .NET 10 SDK). No actual network/payment is used by those checks.

Endpoints: `GetPurchaseVerificationReadiness`, `GetProtectedWallet`, `FulfillGooglePlayGemPurchase`.

The module does NOT create/reset player wallets or import client-provided balances. Missing wallets and incomplete migrations fail closed. Current client economy remains unchanged. Do not enable the Unity adapter until ALL gem spending/rewards, server-side shop/spin catalog validation and authoritative wallet display are migrated together.

Protected key `hitboss_wallet_v1` contains: version (1), authenticated playerId, coins, gems, economyMigrationComplete, allowTestPurchases, purchaseCredits (receipt hash -> product ID). Only trusted server/admin migration may create the initial record. Keep test purchases disabled for production policy. Never accept a player-provided migration-complete flag or balance snapshot as authoritative. Existing balances require a reviewed migration source; do not blindly import `social_profile_v1`.

Store the actual service-account JSON only in Unity Secrets as `HITBOSS_GOOGLE_PLAY_SERVICE_ACCOUNT`. The identity must belong to Google Cloud `hit-boss-dk` and have Play Developer API access for this app. No credential is bundled here.

New receipts are verified against Google's productsv2 API: completed payment, immutable authenticated-account binding, correct product/package, quantity, refund status, consumption and test policy. Only then are the balance and receipt ledger saved in one conditional protected write. No response containing credentials/tokens is logged. Duplicates return zero gems added. The ledger is never pruned automatically; maintenance is required at 1,000 purchase receipts.

Pending before launch: real API permission checks, protected-economy migration, deployment, Play internal-test purchases, restart/reconnect/account-change/confirmation tests, refund/revocation reconciliation and a package vulnerability audit with registry access. A successful local build is not payment certification.

References: [Google productsv2](https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.productsv2), [Cloud Save access classes](https://docs.unity.com/en-us/cloud-save/tutorials/cloud-code), [write locks](https://docs.unity.com/en-us/cloud-save/concepts/write-locks).
