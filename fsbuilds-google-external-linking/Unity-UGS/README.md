# EggBlast Arena: Unity, backend and web checkout

> **Note:** This README was written by AI and may contain errors. Check it against the code and the linked documentation before relying on it.

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This folder holds the components of the EggBlast Arena example build: a Unity game, a Node.js backend and a web checkout page. Together they show how Google Play's billing programs hook up to a FastSpring checkout. Each program has its own requirements, so start with the [main README](../README.md#programs) and the guide for the program you want to use.

> **Apple.** This folder also contains Apple code, such as `Backend/app/utils/apple.ts` and the `Apple*` scripts under `Unity/Assets/Scripts/Managers`. It is separate from the Google programs described here. See the note in the [main README](../README.md#programs).

## Flow in this build

The details differ by program, and each guide lists its own steps. In this build the main path is:

1. The player taps Buy in the Unity game.
2. The app determines which program applies, based on the player's Google Play Store country.
3. Where the program uses one, Google Play generates a token and Google shows its information or choice screen.
4. The backend validates the player's UGS token and encrypts the FastSpring session, with the token tagged onto the order.
5. The FastSpring checkout opens in the app's own WebView.
6. After payment, FastSpring fires a webhook to the backend.
7. The backend credits the player's coin balance through Unity Gaming Services (UGS) and reports the sale to Google.
8. The player returns to the game by deep link.

---

## Project structure

- [`Backend`](Backend/README.md): Node.js and Express backend that validates UGS tokens, encrypts FastSpring payloads, and processes purchase webhooks.
- [`Backend/public`](Backend/public/README.md): static HTML and JavaScript page that renders the FastSpring embedded checkout. The backend serves it.
- [`Unity`](Unity/README.md): the Unity project, which handles authentication, the checkout window, the Google Play billing flows, and post-purchase balance updates.

---

## Before you start

The example expects you to have the following.

### FastSpring

1. A [FastSpring](https://fastspring.com/) account with a product for each item you sell (for example `coinpack-150`) under **Catalog → Products**.
2. An embedded checkout under **Checkouts → Embedded Checkouts**, with the product assigned to it. Note the storefront URL.
3. A public certificate uploaded under **Developer Tools → Store Builder Library**. [`Backend/public/certs/how_to_generate_certs.txt`](Backend/public/certs/how_to_generate_certs.txt) has the generation steps. The private key stays on the backend, and is never committed. A store has one certificate for the whole store, so upload yours to a store that nobody else signs against.
4. One webhook under **Developer Tools → Webhooks**, pointing at your backend's `/webhook` endpoint, with the `order.completed` and `return.created` events (the second reports refunds to Google) and an HMAC SHA256 secret. A second webhook would grant coins twice.

### Unity Gaming Services

This build uses three UGS services:

- [Authentication](https://docs.unity.com/ugs/manual/authentication/manual/overview): anonymous sign-in to identify players.
- [Economy](https://docs.unity.com/ugs/manual/economy/manual): stores and updates player coin balances.
- [Cloud Code](https://docs.unity.com/ugs/manual/cloud-code/manual): a script that credits the player's balance after a purchase. The example is `VirtualPurchase`, and yours can grant whatever your economy needs.

To set them up:

1. Create a UGS project at [cloud.unity.com](https://cloud.unity.com) and note the project ID and environment ID.
2. Under **Administration → Service Accounts**, create a service account and a key, and give it the project roles it needs to run Cloud Code scripts and call Economy.
3. Under **LiveOps → Economy**, create a currency with Resource ID `COINS` and publish it.
4. For each product, create an Economy virtual purchase whose ID is the FastSpring SKU in capitals, such as `COINPACK-150`, and publish it.
5. Publish your Cloud Code script under **Cloud Code → Scripts**. The example script is [`Backend/ugs/VirtualPurchase.js`](Backend/ugs/VirtualPurchase.js).

### Google Play

1. An app in Play Console with a signed build.
2. Enrollment in the program that applies to each country you sell in, following that program's guide in [`docs/programs`](../docs/programs).
3. A Google Cloud service account with Play Developer API access, granted access to the app in Play Console. The backend uses it to report sales and refunds.

### Backend

The backend is a Node.js and Express server, and any host that runs Node.js works. [`Backend/README.md`](Backend/README.md) lists its configuration and routes. It needs a real database, not an in-memory store, because each sale is stored so that a later refund can be matched to it.

---

## Notes on the Unity wrapper

Google's documentation shows the external content links flow in Kotlin and Java. In Unity, this build uses Unity IAP's `ExternalBillingProgramClient` class, which exposes the same calls to C#.

- It lives in the `UnityEngine.Purchasing.GoogleBilling.Models` namespace. `GoogleBillingResponseCode` lives in `UnityEngine.Purchasing.Models`.
- Assembly definitions that use it need references to the Unity IAP assemblies.
- Keep the platform guard (`#if UNITY_ANDROID && !UNITY_EDITOR`) inside the class, so the component can still be attached in the Unity Editor.

[`Unity/Assets/Scripts/Managers/GoogleBillingManager-documentation.md`](Unity/Assets/Scripts/Managers/GoogleBillingManager-documentation.md) has the implementation details.

## Checkout window

The store opens in the app's own WebView (`WebViewActivity`), not a Chrome Custom Tab or the external browser. Google requires payment to stay in the app for the EEA programs and allows a webview for external content links. For billing choice, Google's pages don't say how the link must open, and this build uses the webview there too. No scripting define is needed on Android.
