# Google Play billing in EggBlast

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

## Purpose

When a player taps Buy, the app works out which Google program applies to them and runs that program's flow. Whichever program it is, the flow ends in one of two places:

- the **FastSpring checkout opens inside the app**, with Google's one-time external transaction token tagged onto the order, or
- a **Google Play purchase** is verified with Google by the backend, granted, then consumed.

The app remembers nothing about either. The FastSpring webhook grants the coins, reports the sale to Google (when the order carries a token, or otherwise under the player's most recent external content links click from the previous 24 hours) and reports any later refund.

---

## Structure

| File | Role |
|---|---|
| `Managers/ShoppingManager.cs` | The Buy buttons' entry point. Picks a flow from the player's Google Play country (`StoreRegion`), runs it, and shows the thank-you popup if the player paid through Google Play. |
| `Managers/GoogleBillingManager.cs` | Owns one flow per way of buying and their shared lifecycle (create, drain callbacks every frame, dispose). A flow whose client fails to initialize is replaced by one that logs why and does nothing, so one broken path never takes the others down. |
| `Managers/Checkout.cs` | The FastSpring side, the same for every flow: ask the backend (`/encode`) to sign the payload and tag the order with the token, build the store URL, open it. |
| `Managers/StoreRegion.cs` | Country → which shop layout and flow (below). |
| `Managers/Billing/PurchaseFlow.cs` | The shared vocabulary: `PurchaseFlow`, `PurchaseOutcome`, `SteeringToken`, `ICheckout`. |
| `Managers/Billing/NativePlayFlow.cs` | Plain Google Play billing (the native Buy button, and the fallback for players no program covers). Also reads the Play country. |
| `Managers/Billing/UserChoiceFlow.cs` | User choice billing: Google's choice screen, Google Play beside FastSpring. |
| `Managers/Billing/BillingChoiceFlow.cs` | Billing Choice: Google's choice screen, Google Play beside FastSpring (UK, Australia, Japan). |
| `Managers/Billing/ContentLinksFlow.cs` | External Content Links (US): Google's information dialog, then the FastSpring checkout. |
| `Managers/Billing/AlternativeBillingOnlyFlow.cs` | Alternative billing without user choice: Google's information screen, then the FastSpring checkout, with no Google Play option. |
| `Managers/Billing/ProgramCheck.cs` | What "did the program clear this player" can answer (`Ok`, `NotEligible`, `UserCanceled`, `Failed`), shared by the three program flows (`ContentLinksFlow`, `BillingChoiceFlow`, `AlternativeBillingOnlyFlow`). |
| `Managers/Billing/PlayPurchase.cs` | What happens to any Google Play purchase after Google's dialog: backend verifies and grants, then consume. Written once. |
| `Managers/Billing/BillingClientBase.cs` | What the Java-bridge clients share: building the client, the main-thread callback queue, country lookup, product lookup, consume, and the common listener proxies. |
| `Managers/Billing/PlayBillingClient.cs`, `BillingChoiceClient.cs`, `AlternativeBillingClient.cs` | The three bridges to Google Play Billing Library. Each switches on its own billing program and adds that program's calls. |
| `Managers/Billing/BillingConnection.cs` | Connects a client once, with a timeout, and lets a retry join an attempt still in flight. |

## Which flow a player gets

| Google Play country | Surface (`StoreRegion`) | Flow |
|---|---|---|
| US | `ContentLinksAndNative` | `ContentLinksFlow` (web) and `NativePlayFlow` (native button) |
| UK, Australia, Japan | `BillingChoice` | `BillingChoiceFlow` |
| Ireland | `UserChoiceBilling` | `UserChoiceFlow` |
| The rest of the EEA (29 countries) | `AlternativeBillingOnly` | `AlternativeBillingOnlyFlow` |
| Anywhere else | `NativeOnly` | `NativePlayFlow` |

Which program each country uses is the developer's decision: this build assigns each country exactly one program, chosen in Play Console and mirrored in the lists at the top of `StoreRegion` (this table is what the reference build assigns, not a recommendation). The table has to match what the app is enrolled in for each country. Each purchase still asks Google at tap time: the country is "can change and should not be cached", so the table only decides what to draw.

`ContentLinksFlow`, `BillingChoiceFlow` and `AlternativeBillingOnlyFlow` each decide their route in one place (through `ProgramCheck`), so no path can send an ineligible player to the web store: the program clears the player -> in-app checkout with its token (billing choice: Google's choice screen); the program says "not for this player" -> Google Play billing; the player backed out or Google couldn't be reached -> nothing. "No token" never means "open the web checkout anyway".

---

## Adding a flow

Implement `PurchaseFlow.PurchaseAsync` and return a `PurchaseOutcome`. Get Google's token however the program requires, then hand off to `checkout.OpenInAppAsync(productId, token)`; or, if the player picked Google Play, to `PlayPurchase.GrantAndConsumeAsync`. Register it in `GoogleBillingManager.Awake` and route to it in `ShoppingManager.BuySingle`. Nothing else changes: the backend and the checkout are the same for every program.

---

## Platform guards

The flows and clients use Android-only types, so they are wrapped in `#if UNITY_ANDROID && !UNITY_EDITOR`. `GoogleBillingManager` itself is always compiled, so it can be attached in the Editor; there the Google flows are replaced by `UnavailableFlow`, and the places of `ContentLinksFlow` and `AlternativeBillingOnlyFlow` are taken by `DirectCheckoutFlow`, which opens the web checkout with no token so the shop can be tried.

**The Editor's own compile skips every guarded file.** A clean compile in the Editor says nothing about the Google Play code. To compile it the way an Android build does, without building anything, use **Tools → Compile Android Player Scripts** (`Editor/CompileCheck.cs`), or `-executeMethod Editor.CompileCheck.Android` in batch mode.

## Namespace notes

`GoogleBillingResponseCode` is defined in `UnityEngine.Purchasing.Models`, not `UnityEngine.Purchasing.GoogleBilling.Models` as the file location suggests. The wrong namespace is a compile error:

```csharp
using UnityEngine.Purchasing.Models;
```

## Assembly references required

`Main.asmdef` needs two Unity IAP assembly references (their GUIDs are in the `.meta` files beside the `.asmdef` files in the package cache):

| Assembly | GUID |
|---|---|
| `Unity.Purchasing.Stores` | `08d1c582746949b40ba6a45cdb776bdf` |
| `Unity.Purchasing` | `60bfecf5cb232594891bc622f40d6bed` |

## Scene setup

`GoogleBillingManager` must be attached to a GameObject in the scene, under the `Systems` hierarchy beside `AuthManager` and `ShoppingManager`.

---

## Dependencies

| Dependency | Notes |
|---|---|
| Unity IAP (`com.unity.purchasing`) 5.2+ | Only for `ExternalBillingProgramClient` (external content links) and the response types. The other programs are reached through `BillingClientBase`'s Java bridge, because Unity IAP has no C# wrapper for them. |
| Google Play Billing Library | See `mainTemplate.gradle`; billing choice needs 9.1+ (8.3.0 threw on construction). |
| Play Console enrollment | Each program, per country. Without it Google answers `BillingUnavailable` or shows its standard purchase screen with no choice. |

## Reference links

- [External Content Links integration guide](https://developer.android.com/google/play/billing/externalcontentlinks/integration)
- [Billing Choice integration guide](https://developer.android.com/google/play/billing/billingchoice/integration)
- [Alternative billing without user choice, in-app](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app)
