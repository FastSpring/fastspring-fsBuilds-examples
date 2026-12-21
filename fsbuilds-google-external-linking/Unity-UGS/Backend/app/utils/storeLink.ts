import * as crypto from "./crypto";

// These end up inside the signed checkout payload, so only short strings are
// accepted (the same limit encode.ts applies).
export const MAX_FIELD_LENGTH = 2048;

export function isShortString(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0 && value.length <= MAX_FIELD_LENGTH;
}

/**
 * A store link signed for one player, for places the game itself does not open it:
 * an email, a push message, a social post. It is the same URL the app builds in
 * Checkout.cs, minus the app-return link, and the order is tagged with the player
 * exactly as /encode tags it, so the webhook grants the items to that player.
 *
 * It carries no Google token. An External Content Links purchase made through it
 * is still attributed to Google when the player followed a link in the app in the
 * 24 hours before (see app/utils/attribution.ts).
 *
 * Whoever holds the link can buy for that player, and the link does not expire.
 */
export function createStoreLink(storeBaseUrl: string, product: string, playerId: string): string {
  const url = new URL(storeBaseUrl);
  if (url.protocol !== 'https:') {
    throw new Error('The store URL must be https.');
  }
  if (!isShortString(product) || !isShortString(playerId)) {
    throw new Error('A product and a player id are required.');
  }

  const payload = {
    items: [{ product }],
    tags: { playerId }
  };

  const aesKey = crypto.getAesKey();
  url.searchParams.set('product', product);
  url.searchParams.set('securePayload', crypto.securePayload(aesKey, payload));
  url.searchParams.set('secureKey', crypto.secureKey(aesKey));
  return url.toString();
}
