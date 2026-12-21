# fsBuilds | Google Alternative Billing [US Only]

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This page covers **[alternative billing](https://support.google.com/googleplay/android-developer/answer/16497028).** The other Google programs each have their own page, linked from the [main README](../../README.md#programs).

Google's [alternative billing program](https://support.google.com/googleplay/android-developer/answer/16497028) for the United States lets you offer players in the US your own billing system inside your app, in place of Google Play billing or next to it.

FastSpring makes this easy by powering your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site), using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting, and running the [payment](https://developer.fastspring.com/docs/payment-methods-accepted-by-fastspring).

This build does not use alternative billing: its US players go through [external content links](us-external-content-links.md). Both programs can be used together, see [Using it with external content links](#using-it-with-external-content-links).

## At a glance

Compliance with Google's alternative billing program for players in the United States (and its territories)

- [Enroll](https://support.google.com/googleplay/android-developer/answer/16497028) each app you want to include in Play Console under Monetization settings, Alternative billing, and complete the onboarding steps. Opt each app in or out, and provide subscription management URLs.
- Gaming and non-gaming apps, on mobile or tablet, are eligible to offer alternative billing to players in the United States and its territories
- Including the traditional in-app purchase flow with Google Play billing is optional: your billing system can replace it or sit beside it.
- Use Google's standard information screen, or Google's choice screen if Google Play billing sits beside your option.
- The checkout must open within the app. Google's page doesn't say whether an embedded webview is allowed.
- Can be used together with [external content links](us-external-content-links.md)
- Uses Google's [alternative billing APIs](https://developer.android.com/google/play/billing/alternative): Play Billing Library 6.2.1 or higher to replace Google Play billing, 5.2 or higher to sit beside it. Those are the program's floors: [Google's deprecation schedule](https://developer.android.com/google/play/billing/deprecation-faq) requires new apps and updates to use version 8 or later.
- If Google Play billing is also offered, all players must be able to reach it consistently and reliably.
- Report every authorized transaction through the API [within 24 hours](https://support.google.com/googleplay/android-developer/answer/16497028), including [$0 transactions](https://developer.android.com/google/play/billing/outside-gpb-backend)
- Players who buy through your billing system need a way to get support and to dispute unauthorized transactions. FastSpring handles [end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf.
- Provide links that let players see their order history, manage subscriptions and start customer service and refund requests. FastSpring supports [refunds in the FastSpring app or through the API](https://developer.fastspring.com/docs/refund-an-order).
- If card data is handled directly, meet PCI-DSS and follow all applicable laws, including those that protect minors
- Pay the applicable fees

## Before you start

Make sure you have the following. Each link is a place to start if you do not.

- A Google Play developer account and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app, at version 8 or later for any new app or update, although the program itself accepts 6.2.1 or higher to replace Google Play billing, or 5.2 or higher to sit beside it. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- A FastSpring account with your products and a checkout. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring) and [Activate your store](https://developer.fastspring.com/docs/setup-checklist).
- A server that receives FastSpring webhooks and grants items to a player. See the [webhooks overview](https://developer.fastspring.com/reference/webhooks-overview) and [message security](https://developer.fastspring.com/reference/message-security).
- A way to identify the player and carry that identity into the checkout, so your server knows who to grant the purchased items to. See [secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request).
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started). The account needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).

## Dates

- The program [launched on 9 December 2025](https://support.google.com/googleplay/android-developer/answer/15582165).
- Reporting and fees started on 1 October 2026.
- Google offers the program in connection with a US court order and may change or end it if the order changes. [Check Google's page](https://support.google.com/googleplay/android-developer/answer/16497028) before building on it.

## Fees

Fees depend on whether the install is new or existing. A new install is a player's first install, or first update from Google Play, on or after [30 June 2026 for players in the US](https://support.google.com/googleplay/android-developer/answer/16497028).

| Type of sale | Subscriptions | Other items, new installs | Other items, existing installs |
|---|---|---|---|
| First US$1M a year in earnings | 10% | 10% | 10% |
| Standard | 10% | 20% | 25% |
| In [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) or the [Apps Experience program](https://developer.android.com/distribute/aep)* | 10% | 15% | 20% |

\* The Apps & Games programs, including [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and the [Apps Experience program](https://developer.android.com/distribute/aep), are separate Google programs with their own enrollment. This build does not cover them.

If Google Play billing is offered beside your option, transactions that use it carry an additional [billing fee](https://support.google.com/googleplay/android-developer/answer/16954621), currently 5% in launched markets.

## How alternative billing works with FastSpring

The player browses your in-app store and taps **Buy**, and the FastSpring checkout opens inside the app. There is no link out. [External Content Links](us-external-content-links.md) is the US program that sends the player to your web store to pay.

**To replace Google Play billing**

1. At app launch, the app determines whether the player is eligible for alternative billing, based on their Google Play Store country.
2. When the player chooses to buy, the app calls for Google's information screen, so the player knows billing will not be managed by Google Play. [Google's guide](https://developer.android.com/google/play/billing/alternative) says the message is not shown again on later purchases by the same player in your app on the same device. It can return, for example after the player clears caches.
3. Google Play generates a unique token and passes it to the app.
4. FastSpring is launched inside the app, with the token carried inside the checkout URL.
5. After payment, the `order.completed` webhook tells the server which items to grant, and the server reports the sale to Google.

**To sit beside Google Play billing**

1. When the app starts, it connects to Google Play with [user choice billing](user-choice-billing-eea.md) enabled.
2. When the player chooses to buy, the app starts a normal Google Play purchase.
3. Google Play shows its choice screen: Google Play billing or the FastSpring checkout.
4. If the player chooses Google Play billing, they pay through Google Play and the server verifies and grants the purchase.
5. If the player chooses FastSpring, Google Play passes a unique token to the app, and FastSpring is launched with the token carried inside the checkout URL.
6. After payment, the `order.completed` webhook tells the server which items to grant, and the server reports the sale to Google.

## Using it with external content links

Google's [external content links page](https://support.google.com/googleplay/android-developer/answer/16470497) says developers can take advantage of both programs if they satisfy the requirements and eligibility criteria of both. They do different jobs: external content links sends players to your web store, and alternative billing keeps the payment inside the app.

Check your Play Console enrollment before changing it.

## Implementation documentation

US Alternative Billing uses the same alternative billing APIs as the EEA programs, so the code in those guides applies. The country and eligibility checks are Google's. As in those guides, a `// change:` comment marks a line or value you are expected to replace with your own.

- To replace Google Play billing, follow [alternative billing only](alternative-billing-only-eea.md#implementation-documentation).
- To sit beside it, follow [user choice billing](user-choice-billing-eea.md#implementation-documentation).

The country and availability checks in those guides are written for the EEA. For the US, Google's availability check decides who is covered.

## Reporting

Report every transaction that goes through your billing system, including $0 transactions: new purchases, renewals, top-ups, upgrades and downgrades.

The 24 hours is a deadline for sending the report, [set on Google's program page](https://support.google.com/googleplay/android-developer/answer/16497028) and counted from when the transaction is authorized. It is not a click window: that page describes none for this program, unlike the programs that link out.

- Report from the server through the Play Developer API's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) method, as described in Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend), within 24 hours of the authorized transaction.
- Use an `externalTransactionId`. FastSpring's order ID works, as does any ID that is 1 to 63 characters, unique per app and free of personal data.
- Google's pages don't say what happens if a report fails or arrives twice. Report as soon as the order completes, retry failed reports, and treat a 409 from Google as already reported. FastSpring redelivers a webhook your server fails on, which gives you a retry. The [example backend](../../Unity-UGS/Backend/README.md#reporting-to-google) shows one way to do this.
- Send the token in the request body. Google's reporting guide requires it for one-time purchases and for the first payment of a recurring purchase. Later payments, such as renewals and top-ups, do not need it.
- Send one request per order. It carries the pre-tax amount and the tax amount with their currency, the transaction time and the buyer's region code.
- Use the buyer's own country as the region code. Google rejects reports for players in countries the program does not cover.

The request and the refund call have the same shape as in the EEA guides. See Reporting and Refunds in [alternative billing only](alternative-billing-only-eea.md#reporting).

## Refunds

- Report refunds with the same API, using the original `externalTransactionId`.
- Google accepts full and partial refunds. A partial refund needs the pre-tax amount refunded.

FastSpring sends a `return.created` webhook for each [refund issued](https://developer.fastspring.com/docs/refund-an-order). The refund snippet is in [alternative billing only](alternative-billing-only-eea.md#refunds).

## Sources

Google's documentation may leave open questions that this page does not cover. If something here is unclear for your game, ask Google through Play Console support.

| Page | Sections used |
|---|---|
| [Offering an alternative billing system for users in the United States](https://support.google.com/googleplay/android-developer/answer/16497028) | Availability, Requirements, Eligibility, Integrating with alternative billing APIs, FAQ |
| [Understanding user choice billing on Google Play](https://support.google.com/googleplay/android-developer/answer/13821247) | User choice billing, United States |
| [Enrolling in the external content links program for users in the US](https://support.google.com/googleplay/android-developer/answer/16470497) | FAQ: alternative billing and Google Play billing alongside external content links |
| [An update regarding Google Play's policies for developers serving users in the US](https://support.google.com/googleplay/android-developer/answer/15582165) | Policy list, program launch date |
| [Understanding Google Play's lower service fees](https://support.google.com/googleplay/android-developer/answer/16954621) | Changes to the service fee |
| [Alternative billing APIs](https://developer.android.com/google/play/billing/alternative) | Offering alternative billing only, Offering alternative billing with user choice |
| [Play Billing Library version deprecation](https://developer.android.com/google/play/billing/deprecation-faq) | Support timeline for different versions |
| [Backend integration for monetization outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend) | Report new external transactions, Report an initial transaction, Report purchase refunds |
| [Play Developer API: externaltransactions](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) | ExternalTransaction, TransactionState |
| [Support and resources (FastSpring)](https://developer.fastspring.com/docs/support-and-resources) | Support for end users, handled on your behalf |
| [Refund an order (FastSpring)](https://developer.fastspring.com/docs/refund-an-order) | Issuing refunds in the app and through the API |
