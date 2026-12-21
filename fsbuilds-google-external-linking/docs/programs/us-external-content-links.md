# fsBuilds | Google External Content Links [US Only]

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This page covers **[external content links](https://support.google.com/googleplay/android-developer/answer/16470497).** The other Google programs each have their own page, linked from the [main README](../../README.md#programs).

[External Content Links](https://support.google.com/googleplay/android-developer/answer/16470497) provides players in the US a direct route to your web store to buy digital items.

FastSpring makes this easy by powering your [web store](https://fastspring.com/docs/web-storefronts), using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting, and running your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site).

## At a glance

Compliance with Google's external content links program for players in the US (and its territories)

- [Enroll](https://support.google.com/googleplay/android-developer/answer/16470497) each app you want to include. Enrollment is per app.
- Limit links to players in the US and its territories.
- Requires [Play Billing Library 8.2.1 or higher](https://developer.android.com/google/play/billing/release-notes)
- Gaming and non-gaming apps are eligible
- Including the traditional in-app purchase flow with Google Play billing is optional
- The checkout may open in an external browser or in a webview inside the app
- Use Google's standard information screen, or follow [Google's design requirements](https://developer.android.com/google/play/billing/externalcontentlinks) and include a screen that explains players will be temporarily visiting your web store to make a purchase.
- Links must meet Google's [destination requirements](https://support.google.com/googleplay/android-developer/answer/16470497): no personal data unless protected, and no misleading or redirecting links.
- Follow all applicable Google Play Developer Policies.
- [Report every transaction](https://developer.android.com/google/play/billing/outside-gpb-backend) through the API for any player who visited your web store from a link in your app, for 24 hours after the click. This applies even if the purchase is made later and not directly from the click, and it includes $0 transactions.
- Players who buy outside Google Play need a way to get support and to dispute unauthorized transactions. FastSpring [handles end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf.
- Offer refunds, unless it was explicitly called out before the purchase that it is non-refundable. Refunds are issued in the FastSpring app or [through the API](https://developer.fastspring.com/docs/refund-an-order).
- Pay the applicable fees

## Before you start

Make sure you have the following. Each link is a place to start if you do not.

- A Google Play developer account and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app, at version 8.2.1 or higher. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- A FastSpring account with your products and a web store. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring) and [Activate your store](https://developer.fastspring.com/docs/setup-checklist).
- A server that receives FastSpring webhooks and grants items to a player. See the [webhooks overview](https://developer.fastspring.com/reference/webhooks-overview) and [message security](https://developer.fastspring.com/reference/message-security).
- A way to identify the player and carry that identity into the checkout, so your server knows who to grant the purchased items to. See [secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request).
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started). The account needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).

## Dates

- The program [launched on 9 December 2025](https://support.google.com/googleplay/android-developer/answer/15582165).
- Per Google's [July 22, 2026 update](https://support.google.com/googleplay/android-developer/answer/16470497), reporting and fees started on 1 October 2026.
- Google offers the program [in connection with a US District Court order](https://support.google.com/googleplay/android-developer/answer/16470497) and reserves the right to modify or end it if the order changes. Check Google's page before building on it.

## Fees

Fees apply when a player completes a transaction ["within 24 hours of following an external content link"](https://support.google.com/googleplay/android-developer/answer/16470497).

| Type of sale | Rate |
|---|---|
| Subscriptions | 10% |
| First US$1M a year in earnings, other items (new and existing installs) | 10% |
| Standard, other items (new and existing installs) | 20% |
| In [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) or the [Apps Experience program](https://developer.android.com/distribute/aep), other items (new and existing installs) | 15%* |

\* The Apps & Games programs, including [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and the [Apps Experience program](https://developer.android.com/distribute/aep), are separate Google programs with their own enrollment. This build does not cover them.

## How external content links works with FastSpring

The player browses your in-app store and taps the button for your web store. The app starts Google's link-out flow and opens the link to your FastSpring checkout for that item, so the player pays on your web store rather than in an in-app checkout. [Alternative Billing](us-alternative-billing.md) keeps the checkout inside the app instead.

1. At app launch, the app determines whether the player is eligible for external content links, based on their Google Play Store country.
2. When the player chooses to visit your web store, Google Play generates a unique token and passes it to the app.
3. Google's information screen tells the player they are being directed to an experience outside of the app. Google's integration guide does not say it appears on every purchase, and Google Play may show additional dialogs depending on the player's settings.
4. FastSpring is launched, with the token carried inside the checkout URL.
5. If the player makes a purchase, during this session or any time in the 24 hours after clicking the link in the app, the `order.completed` webhook tells the server which items to grant, and the server reports the sale to Google.

## How this build is set up

The reference game, EggBlast Arena, is a proof of concept. It is not a design recommendation. It is meant to demonstrate compliant implementation.

- **Libraries**
  - Play Billing Library: the program requires 8.2.1 or higher. This build uses 9.1.0.
  - Unity: this build uses the external content links wrapper in Unity's in-app purchasing package (Unity IAP 5.4.3). It is a C# class, `ExternalBillingProgramClient`, that exposes Google's external content links calls (eligibility check, token and link launch) to game code, so the game needs no hand-written Android code for them.

## Implementation documentation

This guide includes Unity C# and TypeScript snippets that can be adapted to your game. In each snippet, a `// change:` comment marks a line or value you are expected to replace with your own.

### Determining Program Eligibility at App Launch

Read the player's Google Play Store country when the app starts, and use it to decide what to show before a purchase. The call is `BillingClient.getBillingConfigAsync`, which returns a `BillingConfig` with `getCountryCode()`. Do not cache the result, because [Google says the answer can change](https://developer.android.com/reference/com/android/billingclient/api/BillingClient). Read it again when the player starts a purchase.

Google covers the US "and its territories" without listing them. If you keep your own country list to decide which button to show, include the territory country codes you serve (for example `PR`, `GU`, `VI`, `AS` and `MP`). Google's availability check below is the final answer.

**Check program availability**

```csharp
// Unity, with Unity IAP's wrapper for External Content Links. With Google's own Play
// Billing Library the same call is isBillingProgramAvailableAsync.
// change: connection handling, timeouts and error messages are yours to choose.
var client = new ExternalBillingProgramClient();
client.StartConnection(onConnected: () => { /* ready */ }, onDisconnected: _ => { });

var availability = await client.IsBillingProgramAvailableAsync();
```

**Possible Outcomes and Routing**

| Outcome | What it means | Route |
|---|---|---|
| `OK` | The player is eligible. | Continue to the token and the checkout. |
| `BILLING_UNAVAILABLE` | The player is not in an eligible country, or the account is not enrolled. Google's [integration guide](https://developer.android.com/google/play/billing/externalcontentlinks/integration) says not to proceed under the program. | Use your existing purchase flow. |
| `FEATURE_NOT_SUPPORTED` | The device's Play Store cannot run the program. | Use your existing purchase flow. |
| Network or service error | The check could not find out. That is not the same as "not covered". | Start nothing and let the player retry. |

### Initiating a Payment

**Generate a token**

Generate a new token each time a player goes to an external site, immediately before linking out, and never cache it, as the [integration guide](https://developer.android.com/google/play/billing/externalcontentlinks/integration) describes.

```csharp
// With Google's own Play Billing Library the call is createBillingProgramReportingDetailsAsync.
var details = await client.CreateBillingProgramReportingDetailsAsync();
var token = details.externalTransactionToken;
```

**Notify the player they are leaving the app**

Calling `launchExternalLink` asks Google Play to show an information screen, so the player knows they are going to an experience outside the app. Google's guide does not say it appears on every purchase, and Google Play may show additional dialogs depending on the player's settings. If the player backs out, do not open the site.

The screen's content is Google's. The parameters the app sets are the link type, the URL and the launch mode. This build uses Google's native screen.

```csharp
var launch = await client.LaunchExternalLink(
    checkoutPreviewUrl,                       // change: the URL you will open
    LinkType.LINK_TO_DIGITAL_CONTENT_OFFER,
    LaunchMode.CALLER_WILL_LAUNCH_LINK);
// OK: go ahead and open the checkout. UserCanceled: stop.
```

### Building and Launching the FastSpring Checkout Experience

The token must be carried into the checkout, so the webhook can report the sale later. The server builds the FastSpring secure payload and puts the token in the order's tags. The payload travels in the checkout URL.

```ts
const payload = {
  items: [{ product }],                  // change: your FastSpring product ids
  tags: {
    playerId,                            // change: however you identify the player
    googleExternalTransactionToken       // the token from the app
  }
};
const securePayload = crypto.securePayload(aesKey, payload);
const secureKey = crypto.secureKey(aesKey);
// Send both back to the app; they go into the checkout URL.
```

The launch mode in the snippet is `CALLER_WILL_LAUNCH_LINK`: Google Play hands the link back and the app opens it, here in a webview inside the app. Google's [requirements page](https://support.google.com/googleplay/android-developer/answer/16470497) says the destination can open in a browser, in a webview or in another app store already installed, so a browser works too. For that, use `LAUNCH_IN_EXTERNAL_BROWSER_OR_APP` and Google Play opens the link itself. Both modes are described in Google's [integration guide](https://developer.android.com/google/play/billing/externalcontentlinks/integration).

Traditional in-app purchases work alongside external content links. [Google does not require them](https://support.google.com/googleplay/android-developer/answer/15582165) in US apps, but Google Play billing continues to be a consistent and reliable option for players. If it is offered, all players must be able to reach it consistently and reliably.

## Reporting

Report every transaction, including $0 transactions, from players who follow an external content link in the app, made within the 24 hours after the click.

The 24 hours here is the window in which a purchase counts as coming from your link, the same window the fees use. Google's [program page](https://support.google.com/googleplay/android-developer/answer/16470497) does not state a separate deadline in hours for sending the report. Report as soon as the order completes.

- Report from the server through the Play Developer API's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) method, as described in Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- Use an `externalTransactionId`. FastSpring's order ID works, as does any ID that is 1 to 63 characters, unique per app and free of personal data.
- Google's pages don't say what happens if a report fails or arrives twice. Report as soon as the order completes, retry failed reports, and treat a 409 from Google as already reported. FastSpring redelivers a webhook your server fails on, which gives you a retry. The [example backend](../../Unity-UGS/Backend/README.md#reporting-to-google) shows one way to do this.
- Send the token in the request body. Google's reporting guide requires it for one-time purchases and for the first payment of a subscription. Later payments in a subscription, such as renewals and top-ups, do not need it.
- Send one request per order. It carries the pre-tax amount and the tax amount with their currency, the transaction time and the buyer's region code.
- Use the buyer's own country as the region code. Google rejects reports for players in countries the program does not cover.
- One token covers every purchase the player makes while its 24-hour window is open. Report each order as its own transaction under that token. When the player follows a link in the app again, generate a new token: that starts a new window. See [Purchases not directly initiated from the app](#purchases-not-directly-initiated-from-the-app).
- For this program, Google's REST reference defines `externalContentLinkDetails`, with a link type of `LINK_TO_DIGITAL_CONTENT_OFFER` for a purchase.

Report the pre-tax amount the player paid, which is the order total minus tax.

```ts
// Your server: FastSpring calls this when the order completes.
const tags = event.data.tags;
await grantItems(event, tags.playerId);                      // change: your own grant
if (tags.googleExternalTransactionToken) {
  await reportSaleToGoogle(event, tags.googleExternalTransactionToken);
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
  userTaxAddress: { regionCode },     // the buyer's country from the order, for example "US"
  externalContentLinkDetails: { linkType: 'LINK_TO_DIGITAL_CONTENT_OFFER' }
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

## Purchases not directly initiated from the app

Purchases going directly to the web store, outside of the attribution window, [do not incur fees](https://support.google.com/googleplay/android-developer/answer/16470497).

Purchases made within the 24-hour window are reported to Google and incur fees, even if the web store is launched outside of the app, such as from an email. Every link click in the app has its own token and starts its own 24-hour window. When the player logs back into the game and follows a link again, that click starts a new window and needs a new token.

To report a purchase made inside the window, the system has to tie the purchase to the player's earlier click and its token. Use whatever method you already use to associate a player with an external link. Your server reports based on what your system provides.

## Sources

Google's documentation may leave open questions that this page does not cover. If something here is unclear for your game, ask Google through Play Console support.

| Page | Sections used |
|---|---|
| [Enrolling in the external content links program for users in the US](https://support.google.com/googleplay/android-developer/answer/16470497) | Availability, Requirements, Eligibility, Enroll your app, Play Service Fees (including the July 22, 2026 update note), FAQ |
| [External content links (Play Billing)](https://developer.android.com/google/play/billing/externalcontentlinks) | Link to external content, Configure in Play Console |
| [External content links integration guide](https://developer.android.com/google/play/billing/externalcontentlinks/integration) | Initialize the billing client, Check user eligibility, Prepare an external transaction token, Launch the external link, Response handling |
| [Backend integration for monetization outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend) | Report new external transactions, Report an initial transaction, Report purchase refunds |
| [Play Developer API: externaltransactions](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) | ExternalTransaction, ExternalContentLinkDetails, TransactionState |
| [An update regarding Google Play's policies for developers serving users in the US](https://support.google.com/googleplay/android-developer/answer/15582165) | Policy list, program launch date |
| [Play Billing Library: BillingClient reference](https://developer.android.com/reference/com/android/billingclient/api/BillingClient) | isBillingProgramAvailableAsync |
| [Play Billing Library release notes](https://developer.android.com/google/play/billing/release-notes) | Releases 8.2.0 and 8.2.1 |
| [Understanding Google Play's Payments policy](https://support.google.com/googleplay/android-developer/answer/10281818) | FAQ: "Can I communicate with my users about alternative ways to pay?" |
| [Payments (policy text)](https://support.google.com/googleplay/android-developer/answer/9858738) | Payments, item 4 and the exceptions it names |
| [Support and resources (FastSpring)](https://developer.fastspring.com/docs/support-and-resources) | Support for end users, handled on your behalf |
| [Refund an order (FastSpring)](https://developer.fastspring.com/docs/refund-an-order) | Issuing refunds in the app and through the API |
