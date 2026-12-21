# fsBuilds | Google Alternative Billing Only [EEA Only]

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This page covers **[alternative billing only](https://support.google.com/googleplay/android-developer/answer/12348241).** The other Google programs each have their own page, linked from the [main README](../../README.md#programs).

Google's [alternative billing program](https://support.google.com/googleplay/android-developer/answer/12348241), offered without user choice, lets you sell to players in the European Economic Area (EEA) through your own billing system, with no Google Play billing option beside it.

FastSpring makes this easy by powering your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site), using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting, and running the payment inside your app.

## At a glance

Compliance with Google's alternative billing program, without user choice, for players in the European Economic Area

- Covers the 30 countries on [Google's EEA list](https://support.google.com/googleplay/android-developer/answer/12348241)
- Be registered as a business.
- [Enroll](https://support.google.com/googleplay/android-developer/answer/12348241) each app you want to include, in Play Console under Monetization settings, Alternative billing. Accept the Terms of Service, set up a payment profile, and opt each app in.
- Requires Play Billing Library 6.2.1 or higher. That is the program's floor: [Google's deprecation schedule](https://developer.android.com/google/play/billing/deprecation-faq) requires new apps and updates to use version 8 or later.
- Gaming and non-gaming apps on any form factor are eligible
- Offer your option only to players in EEA countries, and meet Google's user protection requirements.
- Choose either alternative billing only or [user choice billing](user-choice-billing-eea.md) for each country. Google's [pilot page](https://support.google.com/googleplay/android-developer/answer/12570971) says an app can take part in both programs, but can select only one at a time per country. Google Play Billing is not offered beside alternative billing only. To offer it, enroll in user choice billing instead.
- [External Offers](external-offers-eea.md) can run beside alternative billing only. [Google's external offers page](https://support.google.com/googleplay/android-developer/answer/14372887) says enrolled apps are only allowed to use alternative billing without user choice.
- Tell Google before changing your enrollment.
- Integrate Google's [alternative billing APIs](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app).
- Call for Google's information screen before starting the flow, every time. Google decides whether to show it. Once a player has acknowledged it, Google [typically does not show it again](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app), and it can return, for example after the player clears caches.
- The checkout must open within the app. Google's FAQ says the program allows web-based payments in an embedded webview within the app.
- Report every transaction from the backend [within 24 hours](https://support.google.com/googleplay/android-developer/answer/12348241), including [$0 transactions](https://developer.android.com/google/play/billing/outside-gpb-backend)
- Players who buy outside Google Play need a way to get support and to dispute unauthorized transactions. FastSpring [handles end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf.
- Refunds go through the developer, because [the provider of the billing system is the seller](https://support.google.com/googleplay/answer/11174377). Refunds are issued in the FastSpring app or [through the API](https://developer.fastspring.com/docs/refund-an-order).
- Meet PCI-DSS if card data is handled directly.
- Pay the applicable fees

## Before you start

Make sure you have the following. Each link is a place to start if you do not.

- A Google Play developer account and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app, at version 8 or later for any new app or update, although the program itself accepts 6.2.1 or higher. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- The existing experience for players this program does not cover. Google's [payments policy](https://support.google.com/googleplay/android-developer/answer/9858738) rules out sending them to another payment method.
- A FastSpring account with your products and a checkout. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring) and [Activate your store](https://developer.fastspring.com/docs/setup-checklist).
- A server that receives FastSpring webhooks and grants items to a player. See the [webhooks overview](https://developer.fastspring.com/reference/webhooks-overview) and [message security](https://developer.fastspring.com/reference/message-security).
- A way to identify the player and carry that identity into the checkout, so your server knows who to grant the purchased items to. See [secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request).
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started). The account needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).

## Dates

- The current EEA fee model started on 30 June 2026.
- Google says eligibility and requirements are subject to change. [Check Google's page](https://support.google.com/googleplay/android-developer/answer/12348241) before building on it.

## Fees

Fees depend on whether the install is new or existing. A new install is [a player's first install, or first update from Google Play, on or after 30 June 2026](https://support.google.com/googleplay/android-developer/answer/12348241).

| Type of sale | Subscriptions | Other items, new installs | Other items, existing installs |
|---|---|---|---|
| First US$1M a year in earnings | 10% | 10% | 10% |
| Standard | 10% | 20% | 25% |
| In [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) or the [Apps Experience program](https://developer.android.com/distribute/aep) | 10% | 15%* | 20%* |

\* The Apps & Games programs, including [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and the [Apps Experience program](https://developer.android.com/distribute/aep), are separate Google programs with their own enrollment. This build does not cover them.

## How alternative billing only works with FastSpring

The player browses your in-app store and taps **Buy**. They never leave the app: Google's information screen appears if Google decides to show it, then the FastSpring checkout opens inside the app. There is no link out. In [external offers](external-offers-eea.md), by contrast, the player is sent to your web store to pay.

1. At app launch, the app determines whether the player is eligible for alternative billing only, based on their Google Play Store country.
2. When the player chooses to buy, the app calls for Google's information screen, so the player knows billing will not be managed by Google Play. Google decides whether to show it: once the player has acknowledged it, Google typically does not show it again. The app asks every time and carries on whether or not the screen appears.
3. Google Play generates a unique token and passes it to the app.
4. FastSpring is launched inside the app, with the token carried inside the checkout URL.
5. The `order.completed` webhook tells the server which items to grant, and the server reports the sale to Google.

## How this build is set up

The reference game, EggBlast Arena, is a proof of concept. It is not a design recommendation. It is meant to demonstrate compliant implementation.

- **The purchase**
  - The build follows the order in Google's guide: availability, information screen, then token.
  - The checkout opens in a webview inside the app.
  - After payment, FastSpring's webhook payload tells the server which items to grant, and the server reports the sale to Google.
- **Libraries**
  - Play Billing Library: the program requires 6.2.1 or higher. One of Google's pages says 6.1 and another says 6.2.1, and the higher version satisfies both. This build uses 9.1.0 and the `enableAlternativeBillingOnly` API.
  - Unity: this build calls Google's Play Billing Library directly through Unity's `AndroidJavaObject` bridge, so the app snippets below do the same.

## Implementation documentation

This guide includes Unity C# and TypeScript snippets that can be adapted to your game. The app snippets call Google's Play Billing Library directly through `AndroidJavaObject`. In each snippet, a `// change:` comment marks a line or value you are expected to replace with your own.

### Determining Program Eligibility at App Launch

Read the player's Google Play Store country when the app starts, and use it to decide what to show before a purchase. The call is `BillingClient.getBillingConfigAsync`, which returns a `BillingConfig` with `getCountryCode()`. Do not cache the result, because [Google says the answer can change](https://developer.android.com/reference/com/android/billingclient/api/BillingClient). Read it again when the player starts a purchase. When you build the `BillingClient`, enable the program, then check availability.

**Enable the program and check availability**

```csharp
// Unity, calling Google's Play Billing Library through AndroidJavaObject.
// change: connection handling, timeouts and error messages are yours to choose.
builder.Call<AndroidJavaObject>("enableAlternativeBillingOnly");

client.Call("isAlternativeBillingOnlyAvailableAsync", availabilityListener);
```

**Possible Outcomes and Routing**

| Outcome | What it means | Route |
|---|---|---|
| `OK` | The player is eligible. | Continue to the information screen, the token and the checkout. |
| `BILLING_UNAVAILABLE` | The player is not in an eligible country, or the account is not enrolled. Google's [in-app guide](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app) says not to proceed. | Use your existing purchase flow. |
| `FEATURE_NOT_SUPPORTED` | The device's Play Store cannot run the program. | Use your existing purchase flow. |
| Network or service error | The check could not find out. That is not the same as "not covered". | Start nothing and let the player retry. |

### Initiating a Payment

**Notify the player that billing is not managed by Google Play**

Call for the information screen before every purchase flow. Google decides whether it appears: once the player has acknowledged it, Google [typically does not show it again](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app), and it can return, for example after the player clears caches. Continue when the call returns OK, whether or not the screen appeared.

```csharp
client.Call("showAlternativeBillingOnlyInformationDialog", activity, dialogListener);
// OK: continue.
// USER_CANCELED: do not continue, and call it again the next time the player tries to buy.
// ERROR: do not continue, and retry the dialog next time.
```

**Generate a token**

Generate a new token for each one-time purchase, each new subscription, and each subscription upgrade or [downgrade](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app).

```csharp
client.Call("createAlternativeBillingOnlyReportingDetailsAsync", tokenListener);
// In tokenListener: var token = details.Call<string>("getExternalTransactionToken");
```

### Building and Launching the FastSpring Checkout Experience

The token must be carried into the checkout, so the webhook can report the sale later. The server builds the FastSpring secure payload and puts the token in the order's tags. The payload travels in the checkout URL.

```ts
const payload = {
  items: [{ product }],                       // change: your FastSpring product ids
  tags: {
    playerId,                                 // change: however you identify the player
    googleAlternativeBillingTransactionToken  // the token from the app
  }
};
const securePayload = crypto.securePayload(aesKey, payload);
const secureKey = crypto.secureKey(aesKey);
// Send both back to the app; they go into the checkout URL.
```

Open the checkout in a webview inside the app. Google requires alternative billing to happen within the app, and its FAQ says the program [allows web-based payments in an embedded webview within the app](https://support.google.com/googleplay/android-developer/answer/12348241). There is no external browser option for this program.

This program does not offer Google Play billing beside your option. An app selects either alternative billing only or [user choice billing](user-choice-billing-eea.md) in each country, so to offer both, enroll in user choice billing for that country. A player the program does not cover still has to buy somewhere, and Google's payments policy rules out your checkout for them. This build gives them the native Google Play purchase.

## Reporting

Report every transaction, including $0 transactions, that goes through your option, within 24 hours of the payment being authorized.

The [24-hour deadline](https://support.google.com/googleplay/android-developer/answer/12348241) is for sending the report, counted from when the payment is authorized. It is not a click window: Google's program page describes none for this program, unlike the programs that link out.

- Report from the server through the Play Developer API's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) method, as described in Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- Use an `externalTransactionId`. FastSpring's order ID works, as does any ID that is 1 to 63 characters, unique per app and free of personal data.
- Google's pages don't say what happens if a report fails or arrives twice. Report as soon as the order completes, retry failed reports, and treat a 409 from Google as already reported. FastSpring redelivers a webhook your server fails on, which gives you a retry. The [example backend](../../Unity-UGS/Backend/README.md#reporting-to-google) shows one way to do this.
- Send the token in the request body. Google's reporting guide requires it for one-time purchases and for the first payment of a subscription. Later payments in a subscription, such as renewals and top-ups, do not need it.
- Send one request per order. It carries the pre-tax amount and the tax amount with their currency, the transaction time and the buyer's region code.
- Use the buyer's own country as the region code. Google rejects reports for players in countries the program does not cover.

Report the pre-tax amount the player paid, which is the order total minus tax. Send no program details field for alternative billing: only external offers and external content links use one.

```ts
// Your server: FastSpring calls this when the order completes.
const tags = event.data.tags;
await grantItems(event, tags.playerId);                      // change: your own grant
if (tags.googleAlternativeBillingTransactionToken) {
  await reportSaleToGoogle(event, tags.googleAlternativeBillingTransactionToken);
}
```

```ts
// What the player paid before tax: the order total minus tax.
const tax = event.data.tax ?? 0;
const preTaxAmount = Math.round((event.data.total - tax) * 100) / 100;

// POST https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{package}/externalTransactions
//      ?externalTransactionId={FastSpring order id}
const body = {
  originalPreTaxAmount: { priceMicros: toMicros(preTaxAmount), currency },
  originalTaxAmount:    { priceMicros: toMicros(tax), currency },
  transactionTime: new Date(completedAtMs).toISOString(),
  oneTimeTransaction: { externalTransactionToken: token },
  userTaxAddress: { regionCode }      // the buyer's country from the order, for example "DE"
};
// change: how you authenticate to Google (a service account with Play Developer API access)
```

## Refunds

- Report refunds with the same API, using the original `externalTransactionId`.
- Google accepts full and partial refunds. A partial refund needs the pre-tax amount refunded.
- Google's `TRANSACTION_CANCELED` state means a transaction was fully refunded.

FastSpring sends a `return.created` webhook for each [refund issued](https://developer.fastspring.com/docs/refund-an-order). Compare the total refunded with the original order total to decide whether the refund is full or partial. Compare totals because the subtotals can differ: with an order-level coupon the original order's subtotal is the price before the coupon, while the return's subtotal is what the player paid.

```ts
// Your server: FastSpring calls this when you refund an order.
const orderId = event.data.original.id;     // the original order, which is the externalTransactionId
const isFull = Math.abs(event.data.totalReturn - event.data.original.total) < 0.005;

// POST https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{package}/externalTransactions/{orderId}:refund
const body = isFull
  ? { refundTime, fullRefund: {} }
  : {
      refundTime,
      partialRefund: {
        refundId: toGoogleRefundId(event.data.return),   // FastSpring's return id; Google allows 1-63 of a-z 0-9 _ -
        refundPreTaxAmount: { priceMicros: toMicros(event.data.subtotal), currency }
      }
    };
```

## Sources

Google's documentation may leave open questions that this page does not cover. If something here is unclear for your game, ask Google through Play Console support.

| Page | Sections used |
|---|---|
| [Offering an alternative billing system for users in the EEA](https://support.google.com/googleplay/android-developer/answer/12348241) | Eligibility, Requirements, fee table, FAQ |
| [Enrolling in the user choice billing pilot](https://support.google.com/googleplay/android-developer/answer/12570971) | FAQ: one program at a time per country |
| [Learn about Google Play and alternative billing systems](https://support.google.com/googleplay/answer/11174377) | Users in EEA countries, FAQ |
| [In-app integration for alternative billing only](https://developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app) | Connect to Google Play, Information dialog for users, Reporting transactions to Google Play, Response handling |
| [Alternative billing APIs](https://developer.android.com/google/play/billing/alternative) | Offering alternative billing only |
| [Play Billing Library version deprecation](https://developer.android.com/google/play/billing/deprecation-faq) | Support timeline for different versions |
| [Backend integration for monetization outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend) | Report new external transactions, Report an initial transaction, Report purchase refunds |
| [Play Developer API: externaltransactions](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) | ExternalTransaction, TransactionState |
| [Understanding Google Play's Payments policy](https://support.google.com/googleplay/android-developer/answer/10281818) | FAQ: "Can I communicate with my users about alternative ways to pay?" |
| [Payments (policy text)](https://support.google.com/googleplay/android-developer/answer/9858738) | Payments, item 4 and the exceptions it names |
| [Support and resources (FastSpring)](https://developer.fastspring.com/docs/support-and-resources) | Support for end users, handled on your behalf |
| [Refund an order (FastSpring)](https://developer.fastspring.com/docs/refund-an-order) | Issuing refunds in the app and through the API |
