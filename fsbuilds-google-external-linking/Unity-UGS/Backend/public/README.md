# Checkout page: secure checkout with FastSpring

> **Note:** This README was written by AI and may contain errors. Check it against the code and the linked documentation before relying on it.

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This frontend script handles rendering a secure FastSpring embedded checkout based on query parameters sent from Unity. It is responsible for:

- Validating and decoding the checkout payload
- Initializing the FastSpring secure session
- Customizing the UI for each product
- Handling post-checkout success or cancellation
- Returning to the game via deep link or URL scheme

---

## Expected URL Parameters

The store expects the following URL parameters to be passed by Unity:

| Parameter       | Required | Description |
|----------------|----------|-------------|
| `product`       | Yes | Product identifier (e.g. `coinpack-150`) |
| `securePayload` | Yes | Base64-encoded and URL-escaped encrypted payload |
| `secureKey`     | Yes | Base64-encoded and URL-escaped encryption key |
| `returnUrl`     | No | App URL to redirect to after checkout (e.g. `fastspring://shop-return`). Only the app's own scheme is accepted. Without a valid value the page does not redirect |

---

## Payload Decoding and FastSpring Secure Initialization

```js
const decodedPayload = decodeURIComponent(securePayload);
const decodedKey = decodeURIComponent(secureKey);

fastspring.builder.secure(decodedPayload, decodedKey);
```

## Returning to the game

When the checkout finishes, the page redirects to `returnUrl`. A completed purchase returns with the product's coin `amount`, for example `fastspring://shop-return?amount=150`. A player who backs out returns with `status=cancelled`, so the game does not show a thank-you. Only `fastspring://` return URLs are accepted.

The coin amounts live in the `validProducts` table at the top of `store.js`. They must match what each product grants in your player economy.

## Configure the HTML with your storefront

Two attributes in `index.html` point the page at your FastSpring store:

```
data-storefront="USE_YOUR_URL/embedded-store"
data-access-key="USE_YOUR_ACCESS_KEY"
```

The values checked into `index.html` point at a FastSpring test store and must be replaced with your own. You can find both under **Developer Tools → Store Builder Library** in FastSpring. The steps to set up the store are in the [Unity-UGS README](../../README.md#fastspring).
