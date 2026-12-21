# Google Play Programs: Global Overview of Requirements

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

A comprehensive breakdown of the Google Play billing programs beyond traditional in-app purchases. Each program name links to its full guide. All of these are the programs Google offers as of December 2026.

## Where each program applies

| Program | Where it applies | What the player sees | Google Play Billing | Where the checkout opens |
|---|---|---|---|---|
| [US External Content Links](us-external-content-links.md) | United States and its territories | Players can buy with your checkout in place of Google Play billing or beside it. When a purchase is initiated, Google shows an information screen. The player continues to your web store, where your established flow lets them check out, return to the game and receive their items. | **Optional.** It can replace Google Play billing or sit beside it. If you offer Google Play billing, all players must be able to reach it consistently and reliably. | External browser or a webview in the app |
| [US Alternative Billing](us-alternative-billing.md) | United States and its territories | Players can buy with your checkout in place of Google Play billing or beside it. When a purchase is initiated, Google shows an information screen, or a choice screen if Google Play billing sits beside your option. The player pays in your checkout in the app and receives their items. | **Optional.** It can replace Google Play billing or sit beside it. If you offer Google Play billing, all players must be able to reach it consistently and reliably. | Within the app. Google's page doesn't mention webviews, and this build uses an embedded webview. |
| [Billing Choice](billing-choice-uk-au-jp.md) | United Kingdom, Australia and Japan | Players always choose between Google Play billing and your option. When a purchase is initiated, Google shows a choice screen. If the player picks your option, they follow a link out to your web store, where they check out and return to the game, or they pay in your checkout in the app. Then they receive their items. | **Required.** Players choose between it and your option. | For the link out: Google's pages don't say how it must open, and this build uses a webview in the app. For in-app billing: within the app. |
| [User Choice Billing](user-choice-billing-eea.md) | EEA: [30 countries](https://support.google.com/googleplay/android-developer/answer/12348241). A pilot: non-gaming apps can also enroll in Australia, Brazil, Indonesia, Japan, South Africa, the UK and the US. | Players choose between Google Play billing and your checkout. When a purchase is initiated, Google shows a choice screen. If the player picks your checkout, they pay in the app and receive their items. | **Required.** Players choose between it and your option. | Within the app. An embedded webview is allowed. |
| [Alternative Billing Only](alternative-billing-only-eea.md) | EEA: [30 countries](https://support.google.com/googleplay/android-developer/answer/12348241) | Players can buy only with your checkout, because Google Play billing is not offered. When a purchase is initiated, Google shows an information screen. The player pays in your checkout in the app and receives their items. | **Not offered.** Enrolled apps can't use Google Play billing or user choice billing. | Within the app. An embedded webview is allowed. |
| [External Offers](external-offers-eea.md) | EEA | Players can buy through your web store. Google Play Billing is not offered, so to sell inside the app as well, pair it with [alternative billing only](alternative-billing-only-eea.md). When a player follows a link, Google shows an information screen. The player continues to your web store, where they check out, return to the game and receive their items. | **Not offered.** Enrolled apps can't use Google Play billing or user choice billing. | External browser or a webview in the app |

## Fees, reporting and requirements

Google's program pages use 24 hours in two different ways.

- **Reporting deadline.** The pages for external offers, alternative billing only, user choice billing, US alternative billing and billing choice say to report each authorized transaction within 24 hours. The external content links page states no deadline in hours.
- **Fee window.** Fees apply to purchases completed within 24 hours of following a link. This is for the programs that link out: external content links, external offers and the billing choice external link. The pages for the in-app programs describe no such window.

Google's [reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend) says to include $0 transactions.

| Program | Service fees on other items | Play Billing Library | Combinations with other programs |
|---|---|---|---|
| [US External Content Links](us-external-content-links.md) | • Other items: 20% for new and existing installs<br>• Subscriptions: 10%<br>• First US$1M a year: 10%<br>• Fees apply to purchases within 24 hours of following a link | 8.2.1 or higher | Can be used with alternative billing (US) if the app meets both programs' requirements. |
| [US Alternative Billing](us-alternative-billing.md) | • Other items: 20% for new installs, 25% for existing installs<br>• Subscriptions: 10%<br>• First US$1M a year: 10% | 6.2.1 or higher | Can be used with external content links. |
| [Billing Choice](billing-choice-uk-au-jp.md) | • Other items, in-app billing: 20% for new installs, 25% for existing installs<br>• Other items, link out: 20%<br>• Subscriptions: 10%<br>• First US$1M a year: 10% | 9.1 or higher | Program applies in the UK, Australia and Japan, where the other programs do not. Replaces Japan's external payments program, which is closed to new enrollments. |
| [User Choice Billing](user-choice-billing-eea.md) | • Other items: 20% for new installs, 25% for existing installs<br>• Subscriptions: 10%<br>• First US$1M a year: 10% | 5.2 or higher | Not with alternative billing only in the same country. Google still calls it a pilot. |
| [Alternative Billing Only](alternative-billing-only-eea.md) | • Other items: 20% for new installs, 25% for existing installs<br>• Subscriptions: 10%<br>• First US$1M a year: 10% | 6.2.1 or higher | Not with user choice billing in the same country. External Offers can run beside it. |
| [External Offers](external-offers-eea.md) | • Other digital items: 20%, with no initial acquisition fee<br>• Subscriptions: 10%<br>• First US$1M a year: 10%<br>• Fees apply to purchases within 24 hours of following a link | 8.2.1 or higher | Can run beside alternative billing only. Not with Google Play billing or user choice billing. |

The Play Billing Library column lists each program's minimum. [Google's deprecation schedule](https://developer.android.com/google/play/billing/deprecation-faq) requires new apps and updates to use version 8 or later, so where a minimum is lower, treat it as a floor, not a version you can ship.

### Lower rates, billing fees and new installs

Lower rates apply in Google's [Play Games Level Up](https://support.google.com/googleplay/android-developer/answer/16501431) and [Apps Experience](https://developer.android.com/distribute/aep) programs: 15% for new installs and 20% for existing installs on other items. A transaction that uses Google Play billing carries an additional billing fee, currently 5% in launched markets, according to [Google's fees page](https://support.google.com/googleplay/android-developer/answer/16954621).

Not covered: South Korea and India (each has its own user choice billing program). Expect further programs and updates to existing ones. Always check Google's documentation for the current rules.

## Sources

[Payments policy](https://support.google.com/googleplay/android-developer/answer/9858738) · [Payments policy FAQ](https://support.google.com/googleplay/android-developer/answer/10281818) · [Understanding Google Play's lower service fees](https://support.google.com/googleplay/android-developer/answer/16954621) · [External content links program (US)](https://support.google.com/googleplay/android-developer/answer/16470497) · [Alternative billing (US)](https://support.google.com/googleplay/android-developer/answer/16497028) · [Billing choice program](https://support.google.com/googleplay/android-developer/answer/17161464) · [User choice billing pilot](https://support.google.com/googleplay/android-developer/answer/12570971) · [Alternative billing (EEA)](https://support.google.com/googleplay/android-developer/answer/12348241) · [External payments program (Japan)](https://support.google.com/googleplay/android-developer/answer/16787536) · [US policy update](https://support.google.com/googleplay/android-developer/answer/15582165) · [Play Billing Library version deprecation](https://developer.android.com/google/play/billing/deprecation-faq)
