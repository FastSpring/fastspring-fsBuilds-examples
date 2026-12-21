# fsBuilds | Google External Offers [EEA Only]

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This page covers **[external offers](https://support.google.com/googleplay/android-developer/answer/14372887).** The other Google programs each have their own page, linked from the [main README](../../README.md#programs).

Google's [external offers program](https://support.google.com/googleplay/android-developer/answer/14372887) lets developers lead players in the EEA to external offers, such as in-app features or services sold outside the app.

FastSpring makes this easy by powering your [web store](https://fastspring.com/docs/web-storefronts), using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting, and running your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site).

This build does not implement external offers. The flow is the same as the other link-out programs, so the code below is modeled on the [US external content links](us-external-content-links.md) snippets.

## At a glance

Compliance with Google's external offers program for players in the EEA

- [Enroll](https://support.google.com/googleplay/android-developer/answer/14372887) each app you want to include, along with any linked external apps. Enrollment is per app and per EEA country.
- Enroll in Play Console under Manage account, Play apps settings, Monetization settings, External offers. Accept the [Terms of Service](https://support.google.com/googleplay/android-developer/answer/14539286) and set up a payment profile as required.
- Register as a business. The app must not target only children.
- Limit external offers to players in the EEA.
- External Offers is designed for sending players outside the app to purchase.
- The checkout may open in an external browser or in a webview inside the app.
- Requires [Play Billing Library 8.2.1 or higher](https://developer.android.com/google/play/billing/external/integration)
- Including the traditional in-app purchase flow with Google Play billing is not offered, and enrolled apps may not use [user choice billing](user-choice-billing-eea.md). To sell items natively inside the app, use [alternative billing only](alternative-billing-only-eea.md).
- Use Google's standard information screen, or follow Google's design requirements and include a screen that explains players will be temporarily visiting your web store to make a purchase.
- Links must meet Google's [destination requirements](https://support.google.com/googleplay/android-developer/answer/14372887): tell players where a link goes and why.
- Report every authorized transaction through the API [within 24 hours](https://support.google.com/googleplay/android-developer/answer/14372887), including [$0 transactions](https://developer.android.com/google/play/billing/outside-gpb-backend). This covers any purchase by a player who visited your web store from a link in your app in the 24 hours after the click, even if the purchase is made later and not directly from the click.
- Players who buy outside Google Play need a way to get support and to dispute unauthorized transactions. FastSpring [handles end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf.
- Offer refunds, unless it was explicitly called out before the purchase that it is non-refundable. Refunds are issued in the FastSpring app or [through the API](https://developer.fastspring.com/docs/refund-an-order).
- Pay the applicable fees

## Before you start

Make sure you have the following. Each link is a place to start if you do not.

- A Google Play developer account, registered as a business, and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app, at version 8.2.1 or higher. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- A FastSpring account with your products and a web store. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring) and [Activate your store](https://developer.fastspring.com/docs/setup-checklist).
- A server that receives FastSpring webhooks and grants items to a player. See the [webhooks overview](https://developer.fastspring.com/reference/webhooks-overview) and [message security](https://developer.fastspring.com/reference/message-security).
- A way to identify the player and carry that identity into the checkout, so your server knows who to grant the purchased items to. See [secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request).
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started). The account needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).

## Dates

- Developers enrolled before 19 August 2025 had until 30 November 2025 to adopt the limit to [alternative billing only](alternative-billing-only-eea.md).
- Dynamic external links through the updated APIs became available on 9 December 2025.
- Developers enrolled before 9 December 2025 had until 28 January 2026 to adopt the updated requirements and APIs for purchase links.
- Updated fees took effect on 4 June 2026.
- Google may change the requirements. [Check Google's page](https://support.google.com/googleplay/android-developer/answer/14372887) before building on it.

## Fees

Fees apply when a player completes a transaction ["within 24 hours of following an external content link"](https://support.google.com/googleplay/android-developer/answer/14372887). There is no initial acquisition fee.

| Type of sale | Subscriptions | Other digital items | App downloads |
|---|---|---|---|
| Standard | 10% | 20% | €1.20 per install, subject to periodic adjustments |
| In Google's [Apps & Games programs](https://support.google.com/googleplay/android-developer/answer/16954621) | 10%* | 15%* |  |
| First US$1M a year in earnings | 10% | 10% |  |

\* The Apps & Games programs, including [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and the [Apps Experience program](https://developer.android.com/distribute/aep), are separate Google programs with their own enrollment. This build does not cover them.

## How external offers works with FastSpring

The player browses your in-app store and taps **Buy**, as in any program. The difference from [alternative billing only](alternative-billing-only-eea.md) is how the player gets to payment. Instead of an in-app checkout, the app starts Google's link-out flow: Google generates a token, shows its information screen, and the app opens the link to your FastSpring checkout for that item. The player pays on your web store, which can open in an external browser or in a webview in the app.

1. At app launch, the app checks whether external offers is available for the player, based on their Google Play Store country.
2. When the player starts the purchase process, Google Play generates a new token immediately before the link to your FastSpring checkout. Tokens are not cached.
3. Google's information screen tells the player they are being directed outside of the app. Google's integration guide does not say it appears on every purchase, and Google Play may show additional dialogs depending on the player's settings.
4. The player reaches your FastSpring web store with the token carried in the checkout.
5. After payment, the `order.completed` webhook tells the server which items to grant, and the server reports the sale to Google within 24 hours.

## How this build is set up

The reference game, EggBlast Arena, does not implement external offers. Fundamentally, external offers works like the [US external content links](us-external-content-links.md) program, except that enrolled apps cannot offer Google Play billing.

- **Same purchase flow.** The player's location is verified, and if they are eligible, a fresh token is generated when they start a purchase. A webhook then reports the sale.
- **Its own code.** Unity IAP's wrapper covers only [external content links](us-external-content-links.md), so external offers needs its own calls to Google's Play Billing Library, using `BillingProgram.EXTERNAL_OFFER`. [Billing Choice](billing-choice-uk-au-jp.md), [user choice billing](user-choice-billing-eea.md) and [alternative billing only](alternative-billing-only-eea.md) do the same.
- **Different reporting.** External Offers reports `externalOfferDetails`, and Google rejects that field for the other programs' tokens. [External Content Links](us-external-content-links.md) reports `externalContentLinkDetails`, and the rest send no program details field.

## Implementation documentation

This guide includes Unity C# and TypeScript snippets that can be adapted to your game. In each snippet, a `// change:` comment marks a line or value you are expected to replace with your own. These snippets follow Google's [in-app integration guide](https://developer.android.com/google/play/billing/external/integration) and the same pattern as the [external content links guide](us-external-content-links.md).

### Determining Program Eligibility at App Launch

Eligibility works the same way as in the [external content links guide](us-external-content-links.md#determining-program-eligibility-at-app-launch). When the app starts, read the player's Google Play Store country (`BillingClient.getBillingConfigAsync`) and check whether the program is available. Check again when the player starts a purchase, and do not cache the result. The one difference is the program constant, `BillingProgram.EXTERNAL_OFFER`. Unity IAP's `ExternalBillingProgramClient` is built for external content links only, so these calls go to Google's Play Billing Library directly, the way the [billing choice snippets](billing-choice-uk-au-jp.md#implementation-documentation) do.

```csharp
const int EXTERNAL_OFFER = 3;   // BillingClient.BillingProgram.EXTERNAL_OFFER
// change: connection handling, timeouts and error messages are yours to choose.

// When you build the BillingClient, enable the program.
var enableParams = new AndroidJavaClass("com.android.billingclient.api.EnableBillingProgramParams")
    .CallStatic<AndroidJavaObject>("newBuilder");
enableParams.Call<AndroidJavaObject>("setBillingProgram", EXTERNAL_OFFER);
builder.Call<AndroidJavaObject>("enableBillingProgram", enableParams.Call<AndroidJavaObject>("build"));

// Is External Offers available for this player?
client.Call("isBillingProgramAvailableAsync", EXTERNAL_OFFER, availabilityListener);
```

**Possible Outcomes and Routing**

The outcomes and routing are the same as [external content links](us-external-content-links.md#determining-program-eligibility-at-app-launch). `OK` means the player is eligible. `BILLING_UNAVAILABLE` means the player is not in an eligible country or the account is not enrolled. `FEATURE_NOT_SUPPORTED` means the device's Play Store cannot run the program. Network or service errors mean the check could not find out.

No call hides Google Play purchasing. For an eligible player, the app simply shows no button or message that implies a Google Play purchase exists, because enrolled apps may not use Google Play billing. A player the program does not cover gets the app's existing experience.

### Initiating a Payment

**Generate a token**

Generate a new token immediately before each link out, and never cache it.

```csharp
var reportingParams = new AndroidJavaClass("com.android.billingclient.api.BillingProgramReportingDetailsParams")
    .CallStatic<AndroidJavaObject>("newBuilder");
reportingParams.Call<AndroidJavaObject>("setBillingProgram", EXTERNAL_OFFER);
client.Call("createBillingProgramReportingDetailsAsync",
    reportingParams.Call<AndroidJavaObject>("build"), tokenListener);

// In tokenListener: var token = details.Call<string>("getExternalTransactionToken");
```

**Notify the player they are leaving the app**

Calling `launchExternalLink` asks Google Play to show its information screen. Google's [integration guide](https://developer.android.com/google/play/billing/external/integration) does not say it appears on every purchase, and Google Play may show additional dialogs depending on the player's settings. With `CALLER_WILL_LAUNCH_LINK`, Google Play hands the link back and the app opens it, in a webview or a browser. If the player backs out, do not open the site.

```csharp
var launchParams = new AndroidJavaClass("com.android.billingclient.api.LaunchExternalLinkParams")
    .CallStatic<AndroidJavaObject>("newBuilder");
launchParams.Call<AndroidJavaObject>("setBillingProgram", EXTERNAL_OFFER);
launchParams.Call<AndroidJavaObject>("setLinkUri", checkoutUri);   // change: the URL you will open
launchParams.Call<AndroidJavaObject>("setLinkType", (int)LinkType.LINK_TO_DIGITAL_CONTENT_OFFER);
launchParams.Call<AndroidJavaObject>("setLaunchMode", (int)LaunchMode.CALLER_WILL_LAUNCH_LINK);
client.Call("launchExternalLink", activity, launchParams.Call<AndroidJavaObject>("build"), launchListener);
// OK: go ahead and open the checkout. USER_CANCELED: stop.
```

### Building and Launching the FastSpring Checkout Experience

This is the same thing the [external content links guide](us-external-content-links.md#building-and-launching-the-fastspring-checkout-experience) does. The token must be carried into the checkout, so the webhook can report the sale later. The server builds the FastSpring secure payload and puts the token in the order's tags.

```ts
const payload = {
  items: [{ product }],                  // change: your FastSpring product ids
  tags: {
    playerId,                            // change: however you identify the player
    googleExternalOfferToken             // change: the tag name is yours to choose
  }
};
const securePayload = crypto.securePayload(aesKey, payload);
const secureKey = crypto.secureKey(aesKey);
// Send both back to the app; they go into the checkout URL.
```

## Reporting

Report every authorized transaction, including $0 transactions, within 24 hours of the external transaction.

Two separate 24-hour rules apply to this program. The [report is due within 24 hours](https://support.google.com/googleplay/android-developer/answer/14372887) of the external transaction. Separately, [fees apply](https://support.google.com/googleplay/android-developer/answer/14372887) to purchases a player completes within 24 hours of following your link.

- Report from the server through the Play Developer API's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) method, as described in Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- Use an `externalTransactionId`. FastSpring's order ID works. Any ID that is 1 to 63 characters, unique per app and free of personal data also works.
- Google's pages don't say what happens if a report fails or arrives twice. Report as soon as the order completes, retry failed reports, and treat a 409 from Google as already reported. FastSpring redelivers a webhook your server fails on, which gives you a retry. The [example backend](../../Unity-UGS/Backend/README.md#reporting-to-google) shows one way to do this.
- Send the token in the request body. Google's reporting guide requires it for one-time purchases and for the first payment of a subscription.
- Google's integration guide says that if a player makes several purchases after one link out, the same token can be used to report each one. Still generate a new token for each link out.
- Set `externalOfferDetails` for one-time purchases and the first payment of a subscription, with a link type of `LINK_TO_DIGITAL_CONTENT_OFFER` for digital content.
- Use the buyer's own country as the region code. Google rejects reports for players in countries the program does not cover.

The report is the same as in the [external content links guide](us-external-content-links.md#reporting), with one difference: it sets `externalOfferDetails`, and Google rejects that field for the other programs' tokens.

```ts
const body = {
  originalPreTaxAmount: { priceMicros: toMicros(preTaxAmount), currency },
  originalTaxAmount:    { priceMicros: toMicros(tax), currency },
  transactionTime: new Date(completedAtMs).toISOString(),
  oneTimeTransaction: { externalTransactionToken: token },
  userTaxAddress: { regionCode },     // the buyer's country from the order, for example "DE"
  externalOfferDetails: { linkType: 'LINK_TO_DIGITAL_CONTENT_OFFER' }
};
// change: how you authenticate to Google (a service account with Play Developer API access)
```

## Refunds

- Report refunds with the same API, using the original `externalTransactionId`.
- Google accepts full and partial refunds. A partial refund needs the pre-tax amount refunded.

FastSpring sends a `return.created` webhook for each [refund issued](https://developer.fastspring.com/docs/refund-an-order). The refund snippet in the [external content links guide](us-external-content-links.md#refunds) shows one way to decide between a full and a partial refund.

## Sources

Google's documentation may leave open questions that this page does not cover. If something here is unclear for your game, ask Google through Play Console support.

| Page | Sections used |
|---|---|
| [Enroll your app in the external offers program](https://support.google.com/googleplay/android-developer/answer/14372887) | Requirements, Enroll your app, Service fees, Destination requirements, FAQ |
| [External offers (Play Billing)](https://developer.android.com/google/play/billing/external) | Information screen for users |
| [In-app integration guidance for the external offers program](https://developer.android.com/google/play/billing/external/integration) | Play Billing Library setup, Check availability, Prepare an external transaction token, Launch external offer flow, Report transactions, Response handling |
| [Backend integration for monetization outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend) | Report an initial transaction, External offer details |
| [Play Developer API: externaltransactions](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) | ExternalTransaction, TransactionState |
| [Support and resources (FastSpring)](https://developer.fastspring.com/docs/support-and-resources) | Support for end users, handled on your behalf |
| [Refund an order (FastSpring)](https://developer.fastspring.com/docs/refund-an-order) | Issuing refunds in the app and through the API |
