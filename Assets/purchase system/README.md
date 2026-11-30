# Hit Boss gem purchases — preparation status

## Prepared in the game

- Unity IAP 5.4.4; one scripted store manager, no codeless auto-initialization.
- Google Play consumables: `gems_200` -> 200 gems, `gems_450` -> 450 gems, `gems_1000` -> 1,000 gems.
- Currency shop cards, country-specific prices from store metadata, unavailable/loading/cancelled/deferred/pending states.
- Signed-in linked-account requirement, account binding, verification preflight before starting payment.
- Pending orders stay unconfirmed until a backend confirms durable protected-wallet delivery. No client gem grant or local purchase ledger.
- Concrete `HitBossPurchaseBackend` adapter is attached with protected economy activation OFF. It checks both server credentials and migrated-wallet readiness before any payment.
- Local `HitBossBackendCCM` module implements Google verification, credential loading from Unity Secrets, a protected wallet read, and an idempotent receipt/balance update under one write lock. It is compiled but NOT deployed.
- Editor never opens the fake store or grants pretend paid gems. Confirmed consumables are never re-granted by a restore button.

## Still required before enabling payment

1. Create/activate the three products in the Falling Up Play Console app; choose prices, countries and tester accounts. These catalog tasks can be done before public release when the console permits them.
2. Upload a signed AAB to internal testing and install it through Play for actual billing tests. Public release is not required.
3. Configure a Hit Boss service account with Play Developer API purchase-verification access. Keep its credential only in Unity Secrets as `HITBOSS_GOOGLE_PLAY_SERVICE_ACCOUNT`; never reuse/export Ghosty's credential into the client.
4. Move the authoritative wallet and ALL gem spending/rewards (item purchases, spins, ads) to protected Cloud Save through Cloud Code. The current `social_profile_v1` wallet remains client-writable and must not receive paid gems.
5. Deploy the prepared `HitBossBackend` module and enable its attached adapter only after protected-wallet integration is complete.
6. Test purchase, cancellation, deferred approval, offline delivery, duplicate callbacks, restart, account changes, refund handling and confirmation recovery using Play license testers.

## Required backend contract

- Preflight must verify credentials and protected-wallet readiness, not just return a configuration flag.
- Proposed module `HitBossBackend`, endpoints `GetPurchaseVerificationReadiness` and `FulfillGooglePlayGemPurchase`.
- Fulfillment input: product ID and Google purchase token. Derive player identity from authenticated execution context, never from a client-supplied owner or amount.
- Expected package: `com.fallingupstudios.hitbossdk`.
- Google obfuscated account ID = lowercase SHA-256 hex of UTF-8 `hitboss-play-v1:` + Unity authenticated player ID.
- Verify purchased state, expected product/package, quantity one, refund/consumption status, environment test policy and bound account with Google Play Developer API.
- Receipt hashes and product ownership are stored alongside the balance in the same protected wallet. New receipts must pass Google's immutable account binding before any write, preventing the same token from being credited to another player. Existing duplicate records are checked against wallet owner and product. Compare-and-swap conflicts/ambiguous responses re-read the same protected item before retrying.
- Durable response `GemDelivery`: delivered, protectedWalletReady, playerId, productId, receiptId (64-character hash), gemsBalance, gemsAdded. A duplicate returns delivered with gemsAdded=0 and the original owner only.
- Confirm through Unity IAP ONLY after the server commits wallet + delivery record. Fetch authoritative wallet for display afterward; never copy a paid balance into the current public profile.
- Do not log purchase tokens, receipts, OAuth tokens or private keys.

## Verification performed for this preparation

Game scripts and the backend module compile. 28 local purchase-rule checks pass (account/product mismatch, pending/cancelled/refunded/consumed purchases, duplicates, overflow and wallet migration gating). These tests use synthetic responses; they do not verify live Google access or actual Cloud Save concurrency.

No actual purchase, payment collection, deployment, server credential setup or protected-wallet migration has been performed. Current balances remain in the existing system until a reviewed migration switches every gem operation together.
