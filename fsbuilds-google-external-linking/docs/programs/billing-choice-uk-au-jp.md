# fsBuilds | Google Billing Choice [UK, Australia and Japan Only]

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This page covers **[billing choice](https://support.google.com/googleplay/android-developer/answer/17161464).** The other Google programs each have their own page, linked from the [main README](../../README.md#programs).

Google's [billing choice program](https://support.google.com/googleplay/android-developer/answer/17161464) lets players in the United Kingdom, Australia and Japan choose between Google Play billing and your own payment option, which can be a link out to your web store or in-app alternative billing.

FastSpring makes this easy by powering your [web store](https://fastspring.com/docs/web-storefronts), using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting, and running your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site).

## At a glance

Compliance with Google's billing choice program for players in the United Kingdom, Australia and Japan

- [Enroll](https://support.google.com/googleplay/android-developer/answer/17161464) each app you want to include in Play Console and accept the [Terms of Service](https://support.google.com/googleplay/android-developer/answer/17161090). Enrollment is per app.
- Offer billing choice only to players in the markets where it is available, and offer alternatives only through this program.
- Requires [Play Billing Library 9.1 or higher](https://developer.android.com/google/play/billing/billingchoice) and the [billing choice APIs](https://developer.android.com/google/play/billing/billingchoice/integration)
- Gaming and non-gaming apps are eligible
- Including the traditional in-app purchase flow with Google Play billing is required: players choose between it and your option.
- The option can be an external web link to your web store, or in-app alternative billing. For an external web link, update your external web link preferences in Play Console before you link out, and send players only to your own offers.
- The link out starts from the choice screen: the player picks your option there. There is no separate link elsewhere in the app.
- Google's billing choice pages do not say how a link out must open, so it can open in an external browser or in a webview inside the app. For in-app billing, the checkout opens within the app.
- On a choice screen you build, Google's [UX guidelines](https://developer.android.com/google/play/billing/billingchoice/ux-guidelines) let you present differentiated offers for each option, as long as Google Play's loyalty benefits are shown in an equivalent manner.
- The choice screen can be rendered by Google or built by you to Google's [UX guidelines](https://developer.android.com/google/play/billing/billingchoice/ux-guidelines). If you build your own, set that preference in Play Console.
- Submit changes to your enrollment, choice screen or link preferences in Play Console before you update the app.
- Report every authorized transaction through the API [within 24 hours](https://support.google.com/googleplay/android-developer/answer/17161464), including [$0 transactions](https://developer.android.com/google/play/billing/outside-gpb-backend). For the link out, this covers any purchase by a player who visited your web store from a link in your app in the 24 hours after the click, even if the purchase is made later and not directly from the click.
- Players who buy outside Google Play need a way to get support and to dispute unauthorized transactions. FastSpring [handles end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf.
- Offer refunds, unless it was explicitly called out before the purchase that it is non-refundable. Refunds are issued in the FastSpring app or [through the API](https://developer.fastspring.com/docs/refund-an-order).
- Provide links for order history, subscription management, support and refund requests.
- Meet PCI-DSS if you handle card data yourself.
- Pay the applicable fees

## Before you start

Make sure you have the following. Each link is a place to start if you do not.

- A Google Play developer account and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app, at version 9.1 or higher. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- A FastSpring account with your products and a web store. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring) and [Activate your store](https://developer.fastspring.com/docs/setup-checklist).
- A server that receives FastSpring webhooks and grants items to a player. See the [webhooks overview](https://developer.fastspring.com/reference/webhooks-overview) and [message security](https://developer.fastspring.com/reference/message-security).
- A way to identify the player and carry that identity into the checkout, so your server knows who to grant the purchased items to. See [secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request).
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started). The account needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- A purchase path for Google Play billing, because billing choice requires it alongside your option.

## Dates

- Billing Choice started on 30 June 2026 in the United Kingdom and on 30 September 2026 in Australia and Japan.
- The billing choice Terms of Service took effect on 17 June 2026.
- Japan's separate external payments program stopped accepting new enrollments on 30 September 2026 and is discontinued after 31 March 2027. Billing Choice [replaces it](https://support.google.com/googleplay/android-developer/answer/16787536).
- Google says eligibility and requirements are subject to change. [Check Google's page](https://support.google.com/googleplay/android-developer/answer/17161464) before building on it.

## Fees

Fees depend on where the player pays and on whether the install is new or existing. A new install is a player's first install, or first update from Google Play, on or after the date billing choice starts in their market: 30 June 2026 in the United Kingdom, 30 September 2026 in Australia and Japan, as [Google's billing choice page](https://support.google.com/googleplay/android-developer/answer/17161464) lists.

**External web link** (purchases completed ["within 24 hours of following an external web link"](https://support.google.com/googleplay/android-developer/answer/17161464))

| Type of sale | Subscriptions | Other items (new and existing installs) |
|---|---|---|
| First US$1M a year in earnings | 10% | 10% |
| Standard | 10% | 20% |
| In [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) or the [Apps Experience program](https://developer.android.com/distribute/aep) | 10% | 15%* |

**In-app alternative billing**

| Type of sale | Subscriptions | Other items, new installs | Other items, existing installs |
|---|---|---|---|
| First US$1M a year in earnings | 10% | 10% | 10% |
| Standard | 10% | 20% | 25% |
| In Level Up or Apps Experience | 10% | 15%* | 20%* |

\* The Apps & Games programs, including [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and the [Apps Experience program](https://developer.android.com/distribute/aep), are separate Google programs with their own enrollment. This build does not cover them.

Transactions that use Google Play billing carry an additional [billing fee](https://support.google.com/googleplay/android-developer/answer/16954621), currently 5% in launched markets.

## How billing choice works with FastSpring

The link out from the choice screen to your web store is the primary path. In-app alternative billing is the other option and is covered briefly below.

1. At app launch, the app determines whether the player is eligible for billing choice, based on their Google Play Store country.
2. When the player chooses to buy, the app asks Google Play for a unique token and sends it to the server.
3. The server builds the FastSpring checkout with the token on the order and returns the link.
4. Google Play shows its choice screen: Google Play billing or your FastSpring web store, side by side.
5. If the player chooses Google Play billing, they pay through Google Play and the server verifies and grants the purchase.
6. If the player chooses FastSpring, the app opens the checkout, with the token carried inside the checkout URL. The app also tells the server the link was followed, which starts a 24-hour window for that player.
7. After payment, the `order.completed` webhook tells the server which items to grant and reports the sale to Google.
8. If the same player buys again within 24 hours of that click by another route, such as a link in an email, the webhook reports that purchase too, under the click's token.

## How this build is set up

The reference game, EggBlast Arena, is a proof of concept. It is not a design recommendation. It is meant to demonstrate compliant implementation.

- **The choice screen**
  - Google renders the screen, and the FastSpring option is an external web link to your web store (scenario 2A in Google's [integration guide](https://developer.android.com/google/play/billing/billingchoice/integration)).
  - The screen needs the link before it appears, so the token is generated first and the checkout is prepared with the token on the order.
  - The app opens the link itself, in a webview inside the app. Google's library reference says the external link billing type covers linking out of the app and embedded in-app web browsing, so the build reports it as an external link.
  - After payment, FastSpring's webhook payload tells the server which items to grant, and the server reports the sale to Google.
- **Libraries**
  - Play Billing Library: the program requires 9.1 or higher. This build uses 9.1.0.
  - Unity: Unity IAP has no billing choice wrapper. This build calls Google's Play Billing Library directly from C# through `AndroidJavaObject`, Unity's bridge to Java classes, so the snippets below use Google's own class and method names.

## Implementation documentation

This guide includes Unity C# and TypeScript snippets that can be adapted to your game. In each snippet, a `// change:` comment marks a line or value you are expected to replace with your own.

### Determining Program Eligibility at App Launch

Read the player's Google Play Store country when the app starts, and use it to decide what to show before a purchase. The call is `BillingClient.getBillingConfigAsync`, which returns a `BillingConfig` with `getCountryCode()`. Do not cache the result, because [Google says the answer can change](https://developer.android.com/reference/com/android/billingclient/api/BillingClient). Read it again when the player starts a purchase.

**Enable the program and check availability**

```csharp
const int BILLING_CHOICE = 5;   // BillingClient.BillingProgram.BILLING_CHOICE
// change: connection handling, timeouts and error messages are yours to choose.

// When you build the BillingClient, enable the program and register your listener.
var enableParams = new AndroidJavaClass("com.android.billingclient.api.EnableBillingProgramParams")
    .CallStatic<AndroidJavaObject>("newBuilder");
enableParams.Call<AndroidJavaObject>("setBillingProgram", BILLING_CHOICE);
enableParams.Call<AndroidJavaObject>("setDeveloperProvidedBillingListener", developerBillingListener);
builder.Call<AndroidJavaObject>("enableBillingProgram", enableParams.Call<AndroidJavaObject>("build"));

// Is Billing Choice available for this player?
client.Call("isBillingProgramAvailableAsync", BILLING_CHOICE, availabilityListener);
```

**Possible Outcomes and Routing**

| Outcome | What it means | Route |
|---|---|---|
| `OK` | The player is eligible. Google also returns details: who renders the choice screen and whether an external link is available. | Continue to the token, the checkout and the choice screen. |
| `BILLING_UNAVAILABLE` | For example, a player in an unsupported country, as Google's [response code reference](https://developer.android.com/reference/com/android/billingclient/api/BillingClient.BillingResponseCode) describes it. Google's integration guide says to fall back to other available programs. | Use your existing purchase flow. |
| `FEATURE_NOT_SUPPORTED` | The device's Play Store cannot run the program. | Use your existing purchase flow. |
| Network or service error | The check could not find out. That is not the same as "not covered". | Start nothing and let the player retry. |

### Initiating a Payment

**Generate a token**

Create the token when the player shows the [intention to buy](https://developer.android.com/google/play/billing/billingchoice/integration). The token records whether the sale is an in-app purchase or an external link, so Google can [apply the right fee](https://developer.android.com/google/play/billing/billingchoice).

```csharp
const int EXTERNAL_LINK = 2;   // DeveloperBillingType: the FastSpring option is a link out

var reportingParams = new AndroidJavaClass("com.android.billingclient.api.BillingProgramReportingDetailsParams")
    .CallStatic<AndroidJavaObject>("newBuilder");
reportingParams.Call<AndroidJavaObject>("setBillingProgram", BILLING_CHOICE);
reportingParams.Call<AndroidJavaObject>("setDeveloperBillingType", EXTERNAL_LINK);
client.Call("createBillingProgramReportingDetailsAsync",
    reportingParams.Call<AndroidJavaObject>("build"), tokenListener);

// In tokenListener: var token = details.Call<string>("getExternalTransactionToken");
```

### Building and Launching the FastSpring Checkout Experience

The token must be carried into the checkout, so the webhook can report the sale later. The server builds the FastSpring secure payload and puts the token in the order's tags. The payload travels in the checkout URL.

```ts
const payload = {
  items: [{ product }],                  // change: your FastSpring product ids
  tags: {
    playerId,                            // change: however you identify the player
    googleBillingChoiceTransactionToken  // the token from the app
  }
};
const securePayload = crypto.securePayload(aesKey, payload);
const secureKey = crypto.secureKey(aesKey);
// Send both back to the app; they go into the checkout URL.
```

The choice screen needs the link first, so show it after the server has returned the checkout URL. Add the option to the same `launchBillingFlow` call used for a Google Play purchase. The snippet uses `CALLER_WILL_LAUNCH_LINK`: Google Play hands the link back and the app opens it.

```csharp
const int CALLER_WILL_LAUNCH_LINK = 2;   // Google Play hands the link back and your app opens it

var option = new AndroidJavaClass("com.android.billingclient.api.DeveloperBillingOptionParams")
    .CallStatic<AndroidJavaObject>("newBuilder");
option.Call<AndroidJavaObject>("setBillingProgram", BILLING_CHOICE);
option.Call<AndroidJavaObject>("setExternalTransactionToken", token);
option.Call<AndroidJavaObject>("setLinkUri", checkoutUri);                  // change: the URL your server returned
option.Call<AndroidJavaObject>("setLaunchMode", CALLER_WILL_LAUNCH_LINK);

flowParams.Call<AndroidJavaObject>("enableDeveloperBillingOption", option.Call<AndroidJavaObject>("build"));
client.Call("launchBillingFlow", activity, flowParams.Call<AndroidJavaObject>("build"));
```

In-app alternative billing is the other way to answer the choice screen (scenarios 1A and 1B in Google's [integration guide](https://developer.android.com/google/play/billing/billingchoice/integration)). It keeps the payment in the app and skips the link.

What happens next depends on the player's choice:

- **Google Play Billing:** the result arrives at the normal purchase listener. See [Google Play billing in billing choice](#google-play-billing-in-billing-choice).
- **FastSpring:** Google Play calls the `DeveloperProvidedBillingListener` with the token and the link, and the app opens the checkout.

```csharp
// DeveloperProvidedBillingListener.onUserSelectedDeveloperBilling(details)
var linkUri = details.Call<AndroidJavaObject>("getLinkUri")?.Call<string>("toString");
OpenInAppWebview(string.IsNullOrEmpty(linkUri) ? checkoutUrl : linkUri);   // change: your webview
```

A player who backs out of the choice screen arrives at the purchase listener as `USER_CANCELED`. Start nothing.

Google's billing choice pages do not say how the link must open. The other launch mode, `LAUNCH_IN_EXTERNAL_BROWSER_OR_APP`, has Google Play [open the link in an external browser or eligible app](https://developer.android.com/reference/com/android/billingclient/api/LaunchExternalLinkParams.LaunchMode).

## Reporting

Report every transaction, including $0 transactions, from players who pick your option on the choice screen, within 24 hours of the authorized transaction.

Two separate 24-hour rules apply to the link out. The [report is due within 24 hours](https://support.google.com/googleplay/android-developer/answer/17161464) of the authorized transaction. Separately, [fees apply](https://support.google.com/googleplay/android-developer/answer/17161464) to purchases completed within 24 hours of following the external web link. The fee window is tied to the link, not to paying in the app.

- Report from the server through the Play Developer API's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) method, as described in Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- Use an `externalTransactionId`. FastSpring's order ID works, as does any ID that is 1 to 63 characters, unique per app and free of personal data.
- Google's pages don't say what happens if a report fails or arrives twice. Report as soon as the order completes, retry failed reports, and treat a 409 from Google as already reported. FastSpring redelivers a webhook your server fails on, which gives you a retry. The [example backend](../../Unity-UGS/Backend/README.md#reporting-to-google) shows one way to do this.
- Send the token in the request body. Google's reporting guide requires it for one-time purchases and for the first payment of a recurring purchase. Later payments in a subscription, such as renewals and top-ups, do not need it.
- Send one request per order. It carries the pre-tax amount and the tax amount with their currency, the transaction time and the buyer's region code.
- Use the buyer's own country as the region code. Google rejects reports for players in countries the program does not cover.
- For a subscription upgrade or downgrade, generate a new token and report a new transaction with it. The [choice screen is not shown again](https://developer.android.com/google/play/billing/billingchoice/integration).

Report the pre-tax amount the player paid, which is the order total minus tax. Send no program details field for billing choice: only external offers and external content links use one.

**The 24 hours after a click.** For the link out, [Google's fee](https://support.google.com/googleplay/android-developer/answer/17161464) covers any purchase completed within 24 hours of following the external web link, whatever route the player takes to make it. One token covers every purchase made while that window is open, so report each order as its own transaction under that click's token. To do that:

1. When the player picks the FastSpring option, call your backend with the token and save the click. The example backend uses `POST /linkFollowed`. Save it at this point, not earlier: the checkout is prepared before the choice screen, when the player may still pick Google Play billing.
2. The order made in that checkout carries the token and is reported as usual.
3. A later order from the same player that carries no token, made within 24 hours of the click, is reported as its own transaction under that click's token. Its `externalTransactionId` is its own FastSpring order ID.
4. When the player picks the link out again, generate a new token. That click starts a new 24-hour window.

```ts
// Your server: FastSpring calls this when the order completes.
const tags = event.data.tags;
await grantItems(event, tags.playerId);                      // change: your own grant
if (tags.googleBillingChoiceTransactionToken) {
  await reportSaleToGoogle(event, tags.googleBillingChoiceTransactionToken);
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
  userTaxAddress: { regionCode }      // the buyer's country from the order, for example "GB"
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

## Google Play Billing in billing choice

Google Play Billing is not optional here. Players must be offered a choice of Google Play billing alongside your option, as [Google's billing choice page](https://support.google.com/googleplay/android-developer/answer/17161464) requires. A player who picks it goes through the familiar Google Play purchase flow, and the server verifies the purchase with Google before granting the item.

## Sources

Google's documentation may leave open questions that this page does not cover. If something here is unclear for your game, ask Google through Play Console support.

| Page | Sections used |
|---|---|
| [Enrolling in the billing choice program](https://support.google.com/googleplay/android-developer/answer/17161464) | User market availability and enrollment, Requirements, Eligibility, Service fees, FAQ |
| [Developer Terms of Service for billing choice Program](https://support.google.com/googleplay/android-developer/answer/17161090) | Effective date |
| [Understanding Google Play's lower service fees](https://support.google.com/googleplay/android-developer/answer/16954621) | Changes to the service fee, Timeline |
| [Enrolling in the external payments program (Japan)](https://support.google.com/googleplay/android-developer/answer/16787536) | Top paragraph |
| [Billing choice overview](https://developer.android.com/google/play/billing/billingchoice) | Prerequisites, User experience, Reporting |
| [Billing choice integration guide](https://developer.android.com/google/play/billing/billingchoice/integration) | Handle scenarios 1A, 1B, 2A and 2B, Billing choice during subscription replacement |
| [Billing choice UX guidelines](https://developer.android.com/google/play/billing/billingchoice/ux-guidelines) | External web links |
| [Backend integration for monetization outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend) | Report new external transactions, Report an initial transaction, Report purchase refunds |
| [Play Developer API: externaltransactions](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) | ExternalTransaction, TransactionState |
| [Play Billing Library: BillingClient reference](https://developer.android.com/reference/com/android/billingclient/api/BillingClient) | isBillingProgramAvailableAsync, BillingResponseCode |
| [Play Billing Library: LaunchExternalLinkParams.LaunchMode](https://developer.android.com/reference/com/android/billingclient/api/LaunchExternalLinkParams.LaunchMode) | LAUNCH_IN_EXTERNAL_BROWSER_OR_APP, CALLER_WILL_LAUNCH_LINK |
| [Play Billing Library: DeveloperBillingType](https://developer.android.com/reference/com/android/billingclient/api/BillingProgramReportingDetailsParams.DeveloperBillingType) | EXTERNAL_LINK, IN_APP |
| [Understanding Google Play's Payments policy](https://support.google.com/googleplay/android-developer/answer/10281818) | FAQ: "Can I communicate with my users about alternative ways to pay?" |
| [Payments (policy text)](https://support.google.com/googleplay/android-developer/answer/9858738) | Payments, item 4 and the exceptions it names |
| [Support and resources (FastSpring)](https://developer.fastspring.com/docs/support-and-resources) | Support for end users, handled on your behalf |
| [Refund an order (FastSpring)](https://developer.fastspring.com/docs/refund-an-order) | Issuing refunds in the app and through the API |
