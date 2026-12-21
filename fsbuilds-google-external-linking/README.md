# FSBuilds: Google Play Global Billing Programs with FastSpring

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This is a working reference implementation for selling in-game currency through a **FastSpring web checkout** while staying compliant with the Google Play programs that support it. It covers players in the United States, the United Kingdom, Australia, Japan and the European Economic Area (EEA). Players elsewhere keep the traditional in-app purchase flow.

FastSpring makes this easy by powering your [web store](https://fastspring.com/docs/web-storefronts), running your [checkout](https://developer.fastspring.com/docs/add-checkout-to-your-site) and using [webhooks](https://developer.fastspring.com/reference/webhooks-overview) for compliant reporting to Google.

The app created for these builds, EggBlast Arena, is a Unity game backed by Unity Gaming Services (UGS) for auth and the player economy, with an Express backend that grants currency and reports sales and refunds to Google.

This project lives inside FastSpring's [fastspring-fsBuilds-examples](https://github.com/FastSpring/fastspring-fsBuilds-examples) repo, alongside other FSBuilds projects. Each build should be considered a standalone example demonstrating options for specific FastSpring integrations.

---

## Programs

Each program is unique and operates with requirements specific to the geographical area. Please refer to the individual guides, linked in the program column, for more specifics.

| Program | Where it applies | Player experience | Developer changes |
|---|---|---|---|
| [External Content Links](docs/programs/us-external-content-links.md) | United States and its territories | Unique buttons direct players to your web store, with or without Google Play in-app purchases alongside. | Enroll each app. Play Billing Library 8.2.1 or higher. Check eligibility, generate a token, show Google's information screen and launch your checkout. Report each sale from your server. |
| [Alternative Billing](docs/programs/us-alternative-billing.md) | United States and its territories | Players pay with your checkout inside the app, in place of Google Play billing or beside it. | Enroll each app. Play Billing Library 6.2.1 or higher to replace Google Play billing, 5.2 or higher to sit beside it. Keep payment in the app. Report each sale from your server. Not implemented in this build. |
| [Billing Choice](docs/programs/billing-choice-uk-au-jp.md) | United Kingdom, Australia, Japan | Google's choice screen shows your billing option next to Google Play billing. Your option links players out to your web store from the choice screen. Payment in the app is the alternative. | Enroll each app. Play Billing Library 9.1 or higher. Integrate the billing choice APIs and keep Google Play billing alongside. Report each sale from your server. |
| [User Choice Billing](docs/programs/user-choice-billing-eea.md) | EEA: [30 countries](https://support.google.com/googleplay/android-developer/answer/12348241). A pilot: non-gaming apps can also enroll in Australia, Brazil, Indonesia, Japan, South Africa, the UK and the US. | Google's choice screen in the app: Google Play billing or your checkout, with payment in the app. | Enroll each app and pick countries. Play Billing Library 5.2 or higher. Keep payment in the app and Google Play billing alongside. Report each sale from your server. |
| [Alternative Billing Only](docs/programs/alternative-billing-only-eea.md) | EEA | Google's information screen, then your checkout in the app, with no Google Play option beside it. | Enroll each app. Play Billing Library 6.2.1 or higher. Call for Google's information screen before each purchase and keep payment in the app. Report each sale from your server. |
| [External Offers](docs/programs/external-offers-eea.md) | EEA | Players follow a link from the app to your web store, after Google's information screen. | Enroll each app. Play Billing Library 8.2.1 or higher. Check eligibility, generate a token and launch the link. Report each sale from your server. Not implemented in this build. |
| No program | Everywhere else, and any player a program does not cover | Whatever your game does today. | None. Keep your game's existing purchase flow. |

**Enrollment is outlined in each guide.** Typically, an app enrolls in one billing program besides Google's own in-app payments, with limited exceptions. In the US external content links and alternative billing can be used together if an app meets all the [qualifications](https://support.google.com/googleplay/android-developer/answer/16470497). In the EEA, external offers can be used with alternative billing only.

**Library versions.** The Play Billing Library versions in the table are each program's minimum. [Google's deprecation schedule](https://developer.android.com/google/play/billing/deprecation-faq) requires new apps and updates to use version 8 or later, so a program's older minimum is a floor, not a version you can ship.

**Not covered here:** South Korea and India each have their own user choice billing program with unique APIs. As billing practices continue to be examined, we expect Google to release additional programs and update existing ones. FastSpring will continue to explore new rules as they're released, but Google's documentation will always be the source of truth.

**Apple.** You will see Apple code in this repo, such as `apple.ts` in the backend and the `Apple*` scripts in the Unity project. It is not part of the Google programs these guides cover. Apple has its own programs and rules, and they are changing. We will update this repo as they do.

For a comprehensive breakdown of fees, dates and requirements side by side, see the [global overview of requirements](docs/programs/global-overview.md).

---

## How it works

Each program has its own implementation, but a few basic steps hold true for all of them.

1. At app launch, and again when a purchase is initiated, the app determines the player's eligibility for any programs you have successfully implemented.
2. Google Play generates a unique token and passes it to the app. The token is what Google uses to [tie the sale to the program](https://developer.android.com/google/play/billing/outside-gpb-backend) when it is reported.
3. Google displays an information screen when a purchase is initiated to inform the player that their transaction may happen outside of Google.
4. The player enters the program flow, either through your web store with the token carried inside the URL, or by using alternative payment options rather than the native Google Pay option.
5. After payment, FastSpring's `order.completed` webhook reaches your server. Your server grants the items as usual then reports the sale to Google.

### Notes

- **Granting and records.** FastSpring's webhook tells your server which items to grant and triggers the report to Google. The report is a compliance step that is separate from the purchase. This step never blocks or reverses purchases, it takes place outside of the purchase itself. The FastSpring order is tagged with the token information before checkout, so the webhook handles everything after that - even if the app is closed.
- **Reporting.** The webhook reports FastSpring's order ID as Google's `externalTransactionId` and the pre-tax amount from the country where the player paid.
- **Refunds.** FastSpring [handles end-player billing and transaction inquiries](https://developer.fastspring.com/docs/support-and-resources) on your behalf, and refunds are issued in the FastSpring app or [through the API](https://developer.fastspring.com/docs/refund-an-order). When a refund is completed, FastSpring sends a `return.created` webhook reporting the refund to Google as full or partial. Revoking the purchased items is not part of this flow automatically, however, you can set up your server to revoke them.
- **Disqualified Players.** A player can fall outside a program for various reasons. Most commonly, they are not in a country where a program is enrolled. In these cases, Google's [payments policy](https://support.google.com/googleplay/android-developer/answer/9858738) does not allow apps to lead players to a payment method other than Google Play's billing system. For these players, continue the purchase flow your game uses today. Typically, the native Google Play purchase flow.

---

## Before you start

Each guide opens with its own "Before you start" section. In general, these builds expect you to already have the following, so they can slot into your existing infrastructure.

- A Google Play developer account and an app on Google Play. See [Play Console](https://play.google.com/console/about/).
- The Play Billing Library in your app. See [Integrate the Google Play Billing Library](https://developer.android.com/google/play/billing/integrate).
- A FastSpring account with your products and a web store. See [Welcome to FastSpring](https://developer.fastspring.com/docs/welcome-to-fastspring).
- A server that receives FastSpring webhooks and grants items to a player.
- A Google Cloud service account with Play Developer API access, for reporting. See [Getting started with the Google Play Developer API](https://developers.google.com/android-publisher/getting_started).

---

## Using this repo

You can use this repo as a reference while you build into your own game and backend.

- Start with the guide for the program you want to use. It lists what Google requires and shows the flow for that program.
- Compare the snippets in the guide with your own code. Each snippet marks the lines you are expected to change.
- For a fuller picture, read how the example build wires a program end to end: the purchase flows in `Unity-UGS/Unity/Assets/Scripts/Managers/Billing/` and the webhook handler in `Unity-UGS/Backend/app/handler/webhook.ts`.
- Take only the pieces that fit your stack. Your backend, store and player identity will differ from the example's.

---

## Repository layout

```
.
├── Unity-UGS/                  The main build: Unity game + Node backend + web checkout page
│   ├── Unity/                  Unity 6000.0.59f2 project (EggBlast Arena)
│   └── Backend/                Express/TypeScript server (static files in public/)
│       ├── server.ts           All HTTP routes
│       ├── app/handler/        encode, webhook, linkFollowed and storeLink handlers (reused by server.ts)
│       ├── app/utils/          UGS auth/economy helpers, FastSpring payload encryption, Google reporting, Postgres
│       ├── ugs/                Cloud Code script deployed to UGS (VirtualPurchase.js)
│       └── public/             The checkout page, served by the backend from the same origin
├── docs/                       The program guides (docs/programs) and notes
└── .github/workflows/          Manual "Generate Build" workflow
```

Per-folder READMEs go deeper:
[Unity-UGS](Unity-UGS/README.md) ·
[Unity client](Unity-UGS/Unity/README.md) ·
[Backend](Unity-UGS/Backend/README.md) ·
[Checkout page](Unity-UGS/Backend/public/README.md)

---

## Components of the example build

Each program has its own requirements. Review the guide for the program you want to use before reading the components below.

### Unity client (`Unity-UGS/Unity`)

Unity **6000.0.59f2**, Unity IAP **5.4.3**, UGS Authentication **3.6.1**, UGS Economy **3.5.3**, Google Play Billing Library **9.1.0**.

| Script | Role |
|---|---|
| `Managers/ShoppingManager.cs` | The Buy buttons' entry point. Picks a purchase flow from the player's Google Play country and runs it. |
| `Managers/StoreRegion.cs` | Maps the player's Google Play country to a program, in one editable list per program. |
| `Managers/GoogleBillingManager.cs` | Owns one purchase flow per way of buying: native Google Play, user choice billing, billing choice, external content links and alternative billing only. The flows live in `Managers/Billing/`; see its [documentation](Unity-UGS/Unity/Assets/Scripts/Managers/GoogleBillingManager-documentation.md). |

### Backend (`Unity-UGS/Backend`)

In this build, the backend is an Express 5 and TypeScript server. Your own backend will differ. The routes below show the responsibilities a backend takes on for these programs.

| Route | What it does |
|---|---|
| `POST /encode` | Validates the player and encrypts the items and tags (the player and the Google token) into a FastSpring secure payload. For external content links it also records the click that starts the player's 24-hour window. |
| `POST /linkFollowed` | Billing Choice only: records that the player picked the FastSpring option on Google's choice screen, which starts the 24-hour window for later purchases by that player. |
| `POST /webhook` | Verifies FastSpring's signature, then handles `order.completed` and `return.created`. Grants currency and reports the sale or refund to Google. An order with no Google token of its own is reported under the player's most recent external content links click from the previous 24 hours, if there is one. |
| `POST /validateGooglePurchase` | Verifies a native Google Play billing purchase directly against Google and grants currency. Independent of the other programs. |

Validate purchases on the server. In this build the grant goes through a UGS Economy virtual purchase, which Unity validates against a definition configured in the UGS dashboard, so the amount is never trusted from the client.

### Server configuration

Every program needs the same few things on the server, whatever the backend:

- **FastSpring webhook secret.** Verify the signature on every webhook before acting on it.
- **FastSpring secure payload key.** Sign the checkout payload so price and product cannot be tampered with.
- **Google service account with Play Developer API access.** Report sales and refunds to Google.

---

## Testing

This repo does not include a test plan, and these programs have no check that tells you an implementation is ready. Create your own testing process.

- Most game teams already have a process for testing billing in other countries. Programs apply by country, so test each program in a country it covers and in one it does not.
- If your team has not used it, [Play Billing Lab](https://developer.android.com/google/play/billing/test) is Google's app for testing billing integrations.

---

## Security

Secure the webhook endpoint and the checkout payload before going live. FastSpring's documentation covers both: [Message security](https://developer.fastspring.com/reference/message-security) for webhooks and [Secure payloads](https://developer.fastspring.com/reference/pass-a-secure-request) for the checkout.

Do not use anything from this repo's earlier commits. Treat any keys or credentials in that history as exposed. Generate your own keys and credentials.

---

## Related resources

**Program guides in this repo**

- [Global overview of requirements](docs/programs/global-overview.md)
- [External Content Links (US)](docs/programs/us-external-content-links.md)
- [Alternative Billing (US)](docs/programs/us-alternative-billing.md)
- [Billing Choice (UK, Australia and Japan)](docs/programs/billing-choice-uk-au-jp.md)
- [User Choice Billing (EEA)](docs/programs/user-choice-billing-eea.md)
- [Alternative Billing Only (EEA)](docs/programs/alternative-billing-only-eea.md)
- [External Offers (EEA)](docs/programs/external-offers-eea.md)

**FastSpring**

- [Secure Payloads](https://developer.fastspring.com/reference/pass-a-secure-request)
- [Webhooks overview](https://developer.fastspring.com/reference/webhooks-overview)
- [Message security](https://developer.fastspring.com/reference/message-security)
- [Support and resources](https://developer.fastspring.com/docs/support-and-resources)
- [Refund an order](https://developer.fastspring.com/docs/refund-an-order)
- [Unity/UGS and FastSpring checkout integration with Steer Safe™](https://developer.fastspring.com/docs/fastspring-checkout-integration-with-steer-safe)

**Google**

- [Payments policy](https://support.google.com/googleplay/android-developer/answer/9858738) and its [FAQ](https://support.google.com/googleplay/android-developer/answer/10281818)
- [External Content Links](https://developer.android.com/google/play/billing/externalcontentlinks)
- [Billing Choice](https://developer.android.com/google/play/billing/billingchoice)
- [Alternative billing APIs](https://developer.android.com/google/play/billing/alternative)
- [Backend integration for reporting outside Google Play billing](https://developer.android.com/google/play/billing/outside-gpb-backend)
- [Understanding Google Play's lower service fees](https://support.google.com/googleplay/android-developer/answer/16954621)

**Unity**

- [Unity Gaming Services Economy: Virtual Purchases](https://docs.unity.com/ugs/manual/economy/manual/add-virtual-purchase)
