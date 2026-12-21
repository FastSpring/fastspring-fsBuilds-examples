import * as ugs from "../utils/ugs";
import * as crypto from "../utils/crypto";
import * as db from "../utils/db";
import { AuthError, describeError } from "../utils/errors";
import { createResponse } from "../utils/response";

// These end up inside the signed checkout payload, so only short strings are
// accepted.
const MAX_FIELD_LENGTH = 2048;

function isShortString(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0 && value.length <= MAX_FIELD_LENGTH;
}

export const handler = async (req) => {
  const accessToken = req.headers.Authorization;
  const body = JSON.parse(req.body) ?? {};
  const product = body.product;
  // Present only on the Android External Content Links steering path — see
  // Checkout.cs. Tagged onto the order so the order.completed webhook can
  // record the real transaction data against this token and report it to
  // Google, instead of trusting client-supplied amounts.
  const googleExternalTransactionToken = body.googleExternalTransactionToken;
  // Same idea, for the Android Billing Choice (UK, Australia, Japan) "go
  // external" outcome — see BillingChoiceFlow.cs. A given order only ever
  // carries one of these tokens, since a checkout only ever goes through one
  // billing flow.
  const googleBillingChoiceTransactionToken = body.googleBillingChoiceTransactionToken;
  // And for the alternative billing programs (EEA) — see UserChoiceFlow.cs and AlternativeBillingOnlyFlow.cs.
  const googleAlternativeBillingTransactionToken = body.googleAlternativeBillingTransactionToken;
  // Present only on the iOS External Purchase Link steering path — see
  // ShoppingManager.cs. Tagged onto the order so the order.completed webhook
  // can later match this purchase back to the tap(s) that started it. EU
  // storefronts carry two tokens (Acquisition + Services, per Apple's
  // guidance to request both); Japan carries one (LinkOut) — arrays here
  // are never longer than 2. FastSpring tags are flat key-value pairs, so
  // each token gets its own indexed tag rather than a nested structure.
  const externalPurchaseTokens: string[] = Array.isArray(body.externalPurchaseTokens) ? body.externalPurchaseTokens : [];
  const externalPurchaseTokenTypes: string[] = Array.isArray(body.externalPurchaseTokenTypes) ? body.externalPurchaseTokenTypes : [];

  if (!accessToken) {
    return createResponse({ success: false, reason: "Missing Authorization header" }, 400);
  }

  if (!isShortString(product)) {
    return createResponse({ success: false, reason: "Missing or invalid product in body" }, 400);
  }

  // The Unity client serializes an unused token as "" (JsonUtility turns a
  // null string into an empty one), so an empty value means "not present".
  const tokenFields = [googleExternalTransactionToken, googleBillingChoiceTransactionToken, googleAlternativeBillingTransactionToken];
  if (tokenFields.some((token) => token && !isShortString(token))) {
    return createResponse({ success: false, reason: "Invalid transaction token in body" }, 400);
  }

  let playerId;
  try {
    playerId = await ugs.validateUnityToken(accessToken);
  } catch (e) {
    if (e instanceof AuthError) {
      return createResponse({ success: false, reason: "Error validating token" }, 401);
    }
    throw e;
  }

  // External Content Links: following the link starts a 24-hour window for this
  // player, and any purchase they make inside it, by any route, is attributed to
  // Google under this token (see app/utils/attribution.ts and the webhook). The
  // token also rides on this order's tags, so the purchase made in this checkout
  // is reported without the window. Recording the click is best effort: the order
  // can still be reported from its own tag, so a slow or failing database must
  // not hold up or break the checkout.
  if (googleExternalTransactionToken) {
    try {
      await Promise.race([
        db.saveSteeringLink(playerId, googleExternalTransactionToken, 'external_content_link'),
        new Promise((_, reject) => setTimeout(() => reject(new Error('timed out after 3 seconds')), 3000))
      ]);
    } catch (e) {
      console.error(`[encode] Could not record the link click: ${describeError(e)}`);
    }
  }

  try {
    const externalPurchaseTags: Record<string, string> = {};
    externalPurchaseTokens.forEach((token, i) => {
      if (!token) return;
      externalPurchaseTags[`externalPurchaseToken${i + 1}`] = token;
      if (externalPurchaseTokenTypes[i]) {
        externalPurchaseTags[`externalPurchaseTokenType${i + 1}`] = externalPurchaseTokenTypes[i];
      }
    });

    const payload = {
      items: [
        {
          product: product
        }
      ],
      tags: {
        playerId: playerId,
        ...(googleExternalTransactionToken ? { googleExternalTransactionToken } : {}),
        ...(googleBillingChoiceTransactionToken ? { googleBillingChoiceTransactionToken } : {}),
        ...(googleAlternativeBillingTransactionToken ? { googleAlternativeBillingTransactionToken } : {}),
        ...externalPurchaseTags
      }
    };

    const aesKey = crypto.getAesKey();
    const securePayload = crypto.securePayload(aesKey, payload);
    const secureKey = crypto.secureKey(aesKey);

    return createResponse({ success: true, securePayload, secureKey }, 200);

  } catch (error) {
    return createResponse({ success: false, reason: "Error creating encoded payload" }, 500);
  }
};
