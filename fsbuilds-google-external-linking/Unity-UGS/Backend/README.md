# Backend FastSpring integration: Node.js and TypeScript

> **Note:** This README was written by AI and may contain errors. Check it against the code and the linked documentation before relying on it.

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This is an example of how to integrate FastSpring from a backend.

For this example we are using:
- Node.js and TypeScript, with Express
- Unity Gaming Services (UGS)

Alternatively you can use any other setup more familiar to you.

## Setup
### UGS
In UGS Economy, you need to define the [Virtual Purchase](https://docs.unity.com/ugs/manual/economy/manual/add-virtual-purchase) that we will use.

For this example, we need to make sure that the Resource ID of Virtual Purchase matches the Product SKU in the FastSpring Catalog, written in capitals. The server upper-cases the SKU before it calls UGS. This data is sent in the [webhook callback](https://developer.fastspring.com/reference/ordercompleted) and used by this example to know which product to grant in UGS

### Environment
Set the values below with your own details and credentials. Locally they can live in a `.env` file.

You can find `UGS_PROJECT_ID` and `UGS_ENV_ID` in your Unity Gaming Services account. `UGS_SERVICE_ACCOUNT_SECRET` is the credential for the token exchange, sent as `Authorization: Basic <value>`. Unity's [service account authentication](https://services.docs.unity.com/docs/service-account-auth/) page defines that value as the Base64 encoding of `KEY_ID:SECRET_KEY`, using the key ID and secret key from the service account's key.

`PEM_PRIVATE_KEY` is the one you need to generate and store in order to have [FastSpring secure payload](https://developer.fastspring.com/reference/pass-a-secure-request#set-up-encryption)

| Variable | Used for |
|---|---|
| `UGS_PROJECT_ID`, `UGS_ENV_ID`, `UGS_SERVICE_ACCOUNT_SECRET` | Unity Gaming Services calls |
| `PEM_PRIVATE_KEY` | Signing the FastSpring secure payload |
| `FASTSPRING_WEBHOOK_SECRET` | Verifying FastSpring's webhook signature. Without it every webhook is refused |
| `DATABASE_URL` | Postgres (grant and Google-report state). Use TLS for any host other than localhost |
| `GOOGLE_PACKAGE_NAME` | Your Android app's package name, for example `com.yourcompany.yourgame`. Every call to Google goes to this package. Google calls fail with a clear error until it is set |
| `GOOGLE_SERVICE_ACCOUNT_JSON` | Google Play Developer API (validating purchases, reporting sales and refunds) |
| `STORE_LINK_API_KEY` | Optional. A long random secret that turns on `POST /storeLink`. Unset, the route answers 503. Replace it if it is ever exposed |
| `STORE_BASE_URL` | Optional. Overrides the address used in `/storeLink` links |
| `DEBUG_GOOGLE_REPORTING` | `true` logs full Google request and response bodies. Leave off |

The server listens on `PORT`, which defaults to 8080.

A change to a variable needs a restart or redeploy of the server.

## Endpoints
### UGS
#### VirtualPurchase
We use this endpoint to grant the purchase to the player.

Usage
```
curl https://cloud-code.services.api.unity.com/v1/projects/<YOUR_UGS_PROJECT_ID>/scripts/VirtualPurchase \
--request POST \
--header 'Authorization: <exchange_token>' \
--header 'Content-Type: application/json' \
--data '{
    "params": {
        "playerId": "<target_player_id>",
        "productId":"<purchased_item_id>"
    }
}'
```
Where:
- `YOUR_UGS_PROJECT_ID` is your UGS project id
- `exchange_token` is the token obtained using [this API](https://services.docs.unity.com/auth/v1/#tag/Authentication/operation/exchangeToStateless)
- `target_player_id` is the Unity player to grant the items/currencies
- `purchased_item_id` is the [Virtual Purchase id](https://docs.unity.com/ugs/manual/economy/manual/add-virtual-purchase) defined on UGS

### This server
| Route | What it does |
|---|---|
| `POST /encode` | Identifies the player from the Unity token and returns the encrypted FastSpring payload, following FastSpring's [secure payload documentation](https://developer.fastspring.com/reference/pass-a-secure-request#secure-payloads) |
| `POST /linkFollowed` | Billing Choice only: the player picked the FastSpring option on Google's choice screen. Records the click, which starts the 24-hour window a later purchase by another route is reported under |
| `POST /webhook` | FastSpring `order.completed` (grants the items, reports the sale to Google) and `return.created` (reports the refund to Google), as described in FastSpring's [webhooks documentation](https://developer.fastspring.com/reference/webhooks-overview) |
| `GET /health` | 200 when the database answers (use it to check a deploy) |
| `POST /validateGooglePurchase` | Checks a Google Play purchase with Google, then grants it once per purchase token |
| `POST /storeLink` | Returns a store link signed for one player. Off until `STORE_LINK_API_KEY` is set |
| `POST /spend`, `/earn`, `/earnEggs`, `/checkLevelUp` | Gameplay economy calls. They trust the amount the client sends, within a fixed ceiling. This is a demo, not an anti-cheat |

## Reporting to Google

The webhook reports each sale and refund to Google's [`externaltransactions`](https://developers.google.com/android-publisher/api-ref/rest/v3/externaltransactions) API. Where Google's pages are silent, this is how the backend behaves.

- **Permission.** The service account in `GOOGLE_SERVICE_ACCOUNT_JSON` needs the **Manage orders and subscriptions** permission in Play Console, at the account level or for the app. See "Configure Play Console permissions" in [Google's reporting guide](https://developer.android.com/google/play/billing/outside-gpb-backend).
- **Timing.** Google's pages for external offers, alternative billing only, user choice billing, US alternative billing and billing choice say to report within 24 hours of the transaction. The external content links page states no deadline in hours. The webhook reports as soon as FastSpring's `order.completed` arrives.
- **Duplicates.** Google's reporting guide requires a unique `externalTransactionId` with no personal data, and does not describe duplicate reports. The backend uses FastSpring's order ID, skips an order it has already marked reported, and treats a 409 from Google as already reported. Google's docs don't cover this specific case.
- **Failures.** Google's pages don't say what to do when a report fails. If Google can't be reached, answers 5xx, 408, 429, 401 or 403, or the record can't be saved, the webhook answers 500 and relies on FastSpring redelivering it. Any other rejection, such as a 400, is logged and dropped, because a retry would get the same answer. Nothing else re-sends an unreported sale: no job sweeps records whose `reported_at` is unset. This README doesn't state how long FastSpring keeps redelivering, so check [FastSpring's webhook documentation](https://developer.fastspring.com/reference/webhooks-overview). If you need a stronger guarantee, add a scheduled job that re-sends unreported records.

## Deployment

### UGS
You can deploy the `VirtualPurchase` script directly on [UGS Cloud Code Dashboard](https://cloud.unity.com/). Only `VirtualPurchase` is in this repo (`ugs/`). The `SpendCoins`, `EarnCoins`, `EarnEggs` and `CheckLevelUp` scripts live in the Unity dashboard.

### This server
`server.ts` is an Express app. Run it locally with:

```
npm install && npm run build && npm start
```

It listens on port 8080 by default. Any host that can run Node.js works.
