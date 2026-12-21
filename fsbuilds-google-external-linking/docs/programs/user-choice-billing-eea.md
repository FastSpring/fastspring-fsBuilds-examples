# fsBuilds | Google User Choice Billing [EEA Only]

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This page covers **[user choice billing](https://support.google.com/googleplay/android-developer/answer/13821247).** The other Google programs each have their own page, linked from the [main README](../../README.md#programs).

Google's [user choice billing program](https://support.google.com/googleplay/android-developer/answer/13821247) lets players in the European Economic Area (EEA) choose between Google Play billing and your own payment option, on a choice screen that Google shows inside your app.

FastSpring makes this easy by powering your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site), using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting, and running the payment inside your app.

> **This is a pilot program.** Google runs user choice billing as an [opt-in pilot](https://support.google.com/googleplay/android-developer/answer/12570971) and says eligibility and requirements are subject to change. Games are eligible only in the EEA: Google's FAQ says that [in all other eligible markets, only non-gaming apps qualify](https://support.google.com/googleplay/android-developer/answer/12570971). Non-gaming apps can also enroll for players in Australia, Brazil, Indonesia, Japan, South Africa, the United Kingdom and the United States. Google's eligibility list words this differently for the US and Japan, where it says "an app or game", so confirm with Google before relying on either reading outside the EEA. This build covers the EEA only.

South Korea and India have their own user choice billing programs, which this build does not cover.

## At a glance

Compliance with Google's user choice billing program for players in the European Economic Area

- Covers the 30 countries on [Google's EEA list](https://support.google.com/googleplay/android-developer/answer/12348241)
- Be registered as a business.
- [Enroll](https://support.google.com/googleplay/android-developer/answer/13821247) each app you want to include, in Play Console under Monetization settings, Alternative billing. Accept the program's Terms of Service and set up a payment profile.
- Opt each app in, choose user choice billing, and pick the countries. The [enrollment steps](https://support.google.com/googleplay/android-developer/answer/14245100) cover the subscription management URL and a payment methods image.
- Requires Play Billing Library 5.2 or higher. That is the program's floor: [Google's deprecation schedule](https://developer.android.com/google/play/billing/deprecation-faq) requires new apps and updates to use version 8 or later.
- Games and non-gaming apps on any form factor are eligible in the EEA. In the other pilot markets, only non-gaming mobile or tablet apps are, as described above.
- Choose either user choice billing or [alternative billing only](alternative-billing-only-eea.md) for each country. [Google's pilot page](https://support.google.com/googleplay/android-developer/answer/12570971) says an app can take part in both programs, but can select only one at a time per country.
- Do not combine it with Google's [external offers program](https://support.google.com/googleplay/android-developer/answer/14372887) in the same app.
- Tell Google before changing your enrollment.
- Integrate Google's [alternative billing APIs](https://developer.android.com/google/play/billing/alternative/alternative-billing-with-user-choice-in-app).
- Including the traditional in-app purchase flow with Google Play billing is required: players choose between it and your option. This is what separates user choice billing from [alternative billing only](alternative-billing-only-eea.md).
- Use Google's standard choice screen, which Google shows inside your app.
- The checkout must open within the app. Google's FAQ says the program [allows web-based payments in an embedded webview within the app](https://support.google.com/googleplay/android-developer/answer/12570971).
- Upload a [payment methods image](https://developer.android.com/google/play/billing/alternative) for the choice screen: a PNG, 192dp by 20dp, with up to five payment cards.
- Report every transaction [within 24 hours of the payment being authorized](https://support.google.com/googleplay/android-developer/answer/12570971), including [$0 transactions](https://developer.android.com/google/play/billing/outside-gpb-backend)
- Players who buy outside Google Play need a way to get support and to dispute unauthorized transactions. FastSpring [handles end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf.
- Refunds go through the developer, because [the provider of the billing system is the seller](https://support.google.com/googleplay/answer/11174377). Refunds are issued in the FastSpring app or [through the API](https://developer.fastspring.com/docs/refund-an-order).
- Meet PCI-DSS if card data is handled directly.
- Pay the applicable fees

## Before you start

Make sure you have the following. Each link is a place to start if you do not.

- A Google Play developer account and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app, at version 8 or later for any new app or update, although the program itself accepts 5.2 or higher. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- A Google Play product for each item you sell, because Google Play billing is offered beside your option. See [Play Console](https://play.google.com/console/about/).
- A FastSpring account with your products and a checkout. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring) and [Activate your store](https://developer.fastspring.com/docs/setup-checklist).
- A server that receives FastSpring webhooks and grants items to a player. See the [webhooks overview](https://developer.fastspring.com/reference/webhooks-overview) and [message security](https://developer.fastspring.com/reference/message-security).
- A way to identify the player and carry that identity into the checkout, so your server knows who to grant the purchased items to. See [secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request).
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started). The account needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).

## Dates

- The current EEA fee model started on 30 June 2026.
- Google still calls the program a pilot and says eligibility and requirements are subject to change. [Check Google's page](https://support.google.com/googleplay/android-developer/answer/13821247) before building on it.
- Google's [billing choice page](https://support.google.com/googleplay/android-developer/answer/17161464) notes that in the EEA, user choice billing and the alternative billing program remain available.

## Fees

Fees depend on whether the install is new or existing. A new install is [a player's first install, or first update from Google Play, on or after 30 June 2026](https://support.google.com/googleplay/android-developer/answer/12570971).

Transactions that use Google Play billing carry an [additional billing fee](https://support.google.com/googleplay/android-developer/answer/16954621), currently 5% in launched markets.

| Type of sale | Subscriptions | Other items, new installs | Other items, existing installs |
|---|---|---|---|
| First US$1M a year in earnings | 10% | 10% | 10% |
| Standard | 10% | 20% | 25% |
| In [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) or the [Apps Experience program](https://developer.android.com/distribute/aep) | 10% | 15%* | 20%* |

\* The Apps & Games programs, including [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and the [Apps Experience program](https://developer.android.com/distribute/aep), are separate Google programs with their own enrollment. This build does not cover them.

### Web store purchases outside the app

The FastSpring blog on user choice billing shows 0% for a web store purchase outside the app. That figure is FastSpring's view, not a number from Google.

- Google's [fees page](https://support.google.com/googleplay/android-developer/answer/16954621) says the service fee applies on all transactions "regardless of whether the transaction uses Google Play billing, alternative billing or external web links."
- It does not address a purchase a player makes directly on your web store, without navigating from the app, such as from an email, a social post or an ad.
- In FastSpring's view, those purchases fall outside Google's programs. There is no link from the app, so there is no program transaction to report, and Google's pages describe no fee for them.
- Google's pages do not confirm this. Check Google's current terms before relying on it.

## How user choice billing works with FastSpring

1. When the app starts, it connects to Google Play with user choice billing enabled.
2. When the player chooses to buy, the app starts a normal Google Play purchase.
3. Google Play checks the player's country. In an enrolled country it shows its choice screen: Google Play billing or your FastSpring checkout.
4. If the player chooses Google Play billing, they pay through Google Play and the server verifies and grants the purchase.
5. If the player chooses FastSpring, Google Play passes a unique token to the app. FastSpring is launched, with the token carried inside the checkout URL.
6. The `order.completed` webhook tells the server which items to grant, and the server reports the sale to Google.

## How this build is set up

The reference game, EggBlast Arena, is a proof of concept. It is not a design recommendation. It is meant to demonstrate compliant implementation.

- **The choice screen**
  - Google renders it. The FastSpring option opens the checkout in a webview inside the app.
  - If the player chooses Google Play billing, the build's server verifies the purchase and grants the items, and the app consumes the purchase.
  - After payment through FastSpring, the webhook payload tells the server which items to grant, and the server reports the sale to Google.
- **Libraries**
  - Play Billing Library: the program requires 5.2 or higher. This build uses 9.1.0 and the `enableUserChoiceBilling` API. Google's billing choice page says user choice billing remains available in the EEA.
  - Unity: this build calls Google's Play Billing Library directly through Unity's `AndroidJavaObject` bridge, so the app snippets below do the same.

## Implementation documentation

This guide includes Unity C# and TypeScript snippets that can be adapted to your game. The app snippets call Google's Play Billing Library directly through `AndroidJavaObject`. In each snippet, a `// change:` comment marks a line or value you are expected to replace with your own.

### Determining Program Eligibility at App Launch

User Choice Billing has no separate availability check. When you build the `BillingClient`, enable the program and register a listener. When the purchase starts, [Google checks the player's Google Play country](https://developer.android.com/google/play/billing/alternative/alternative-billing-with-user-choice-in-app).

To decide what to show before a purchase starts, read the player's Google Play Store country when the app starts, and use it to decide what to show before a purchase. The call is `BillingClient.getBillingConfigAsync`, which returns a `BillingConfig` with `getCountryCode()`. Do not cache the result, because [Google says the answer can change](https://developer.android.com/reference/com/android/billingclient/api/BillingClient). Read it again when the player starts a purchase.

**Enable the program**

```csharp
// Unity, calling Google's Play Billing Library through AndroidJavaObject.
// change: connection handling, timeouts and error messages are yours to choose.
builder.Call<AndroidJavaObject>("enableUserChoiceBilling", userChoiceListener);
```

Google renamed this method in Billing Library 6.1 and removed the old names in 7.0.0, as the [release notes](https://developer.android.com/google/play/billing/release-notes) show.

**What the player sees**

Google decides which screen the player sees when the purchase starts:

- Choice screen: the player is eligible, because the country is enrolled and user choice billing is enabled. Continue with the program.
- Standard Google Play screen: the player is not covered by the program.
- Purchase not completed: the player backed out, or Google Play returned an error. Nothing is granted and nothing is reported. The player can try again.

Google's [payments policy](https://support.google.com/googleplay/android-developer/answer/9858738) says that an app may not lead players to a payment method other than Google Play's billing system, unless one of its programs applies. Google shows the choice screen only where the program applies, so a player it does not cover is never offered your option.

### Initiating a Payment

**Start the purchase**

Start the purchase exactly as you would for Google Play. Google decides whether to show the choice screen.

```csharp
// Look up the product, then launch the flow.
// change: your product ids and offer token.
client.Call("launchBillingFlow", activity, flowParams);
```

**Receive the player's choice and the token**

- **Google Play Billing:** the result arrives at the normal purchase listener. See [Google Play billing beside the program](#google-play-billing-beside-the-program).
- **FastSpring:** Google Play calls the `UserChoiceBillingListener` with the details of the choice. Read the token, send it to the server, and open the checkout.

```csharp
// UserChoiceBillingListener.userSelectedAlternativeBilling(userChoiceDetails)
var token = userChoiceDetails.Call<string>("getExternalTransactionToken");
// Send the token to your server with the order, then open your checkout.
```

Google's [listener reference](https://developer.android.com/reference/com/android/billingclient/api/UserChoiceBillingListener) says the app renders the purchase flow when this listener is called, and the developer grants and manages the entitlement. A subscription upgrade or downgrade skips the choice screen and needs a new token.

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

Open the checkout in a webview inside the app. Google requires alternative billing to happen within the app, and its FAQ says the program [allows web-based payments in an embedded webview within the app](https://support.google.com/googleplay/android-developer/answer/12570971). There is no external browser option for this program.

### Google Play Billing Beside the Program

Google Play Billing is required here. It is offered alongside your option, and that is what [separates this program from alternative billing only](https://support.google.com/googleplay/android-developer/answer/12570971). Players who pick it go through the familiar in-app purchase flow. In this build, the server verifies the purchase with Google before granting the item.

## Reporting

Report every transaction, including $0 transactions, from players who choose your option, within 24 hours of the payment being authorized.

The [24-hour deadline](https://support.google.com/googleplay/android-developer/answer/12570971) is for sending the report, counted from when the payment is authorized. It is not a click window: Google's program page describes none for this program, unlike the programs that link out.

- Report from the server through the Play Developer API's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) method, as described in Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- Use an `externalTransactionId`. FastSpring's order ID works, as does any ID that is 1 to 63 characters, unique per app and free of personal data.
- Google's pages don't say what happens if a report fails or arrives twice. Report as soon as the order completes, retry failed reports, and treat a 409 from Google as already reported. FastSpring redelivers a webhook your server fails on, which gives you a retry. The [example backend](../../Unity-UGS/Backend/README.md#reporting-to-google) shows one way to do this.
- Send the token in the request body. Google's reporting guide requires it for one-time purchases and for the first payment of a subscription. Later payments in a subscription, such as renewals and top-ups, do not need it.
- Send one request per order. It carries the pre-tax amount and the tax amount with their currency, the transaction time and the buyer's region code.
- Use the buyer's own country as the region code. Google rejects reports for players in countries the program does not cover.

Report the pre-tax amount the player paid, which is the order total minus tax. Send no program details field for user choice billing: only external offers and external content links use one.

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
  userTaxAddress: { regionCode }      // the buyer's country from the order, for example "IE"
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
| [Understanding user choice billing on Google Play](https://support.google.com/googleplay/android-developer/answer/13821247) | Explore our user choice billing programs, What to expect when onboarding |
| [Enrolling in the user choice billing pilot](https://support.google.com/googleplay/android-developer/answer/12570971) | Eligibility, Requirements, fee table, FAQ |
| [Offering an alternative billing system for users in the EEA](https://support.google.com/googleplay/android-developer/answer/12348241) | FAQ: "Which countries make up the European Economic Area (EEA)?" |
| [Enroll your app in alternative billing](https://support.google.com/googleplay/android-developer/answer/14245100) | To enroll your app, Manage alternative billing settings |
| [Enroll your app in the external offers program](https://support.google.com/googleplay/android-developer/answer/14372887) | Requirements, FAQ |
| [Enrolling in the billing choice program](https://support.google.com/googleplay/android-developer/answer/17161464) | User market availability and enrollment |
| [Understanding Google Play's lower service fees](https://support.google.com/googleplay/android-developer/answer/16954621) | Changes to the service fee, Timeline |
| [Alternative billing APIs](https://developer.android.com/google/play/billing/alternative) | User experience, Image asset for payment methods |
| [In-app integration for alternative billing with user choice](https://developer.android.com/google/play/billing/alternative/alternative-billing-with-user-choice-in-app) | Launch the user choice billing flow, Handle the user selection, Handle changes in subscription |
| [Backend integration for monetization outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend) | Report new external transactions, Report an initial transaction, Report purchase refunds |
| [Play Developer API: externaltransactions](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) | ExternalTransaction, TransactionState |
| [UserChoiceBillingListener reference](https://developer.android.com/reference/com/android/billingclient/api/UserChoiceBillingListener) | userSelectedAlternativeBilling |
| [Play Billing Library: BillingClient reference](https://developer.android.com/reference/com/android/billingclient/api/BillingClient) | getBillingConfigAsync |
| [Play Billing Library release notes](https://developer.android.com/google/play/billing/release-notes) | Release 7.0.0 |
| [Play Billing Library version deprecation](https://developer.android.com/google/play/billing/deprecation-faq) | Support timeline for different versions |
| [Learn about Google Play and alternative billing systems](https://support.google.com/googleplay/answer/11174377) | Users in EEA countries, FAQ |
| [Payments (policy text)](https://support.google.com/googleplay/android-developer/answer/9858738) | Payments, item 4 and the exceptions it names |
| [Support and resources (FastSpring)](https://developer.fastspring.com/docs/support-and-resources) | Support for end users, handled on your behalf |
| [Refund an order (FastSpring)](https://developer.fastspring.com/docs/refund-an-order) | Issuing refunds in the app and through the API |
