import * as ugs from "../utils/ugs";
import * as db from "../utils/db";
import { AuthError, describeError } from "../utils/errors";
import { createResponse } from "../utils/response";

// Billing Choice (UK, Australia, Japan): the player picked the FastSpring option
// on Google's choice screen, which is the moment they follow the external link.
// Google's fee covers any purchase completed within 24 hours of that click, so the
// click is recorded here and the webhook attributes a later purchase to it (see
// app/utils/attribution.ts).
//
// /encode can't record it: the checkout is prepared before the choice screen is
// shown, so at that point the player may still pick Google Play Billing, and a
// click that never happened must not start a window. The app calls this only
// after the player has chosen the link.
const MAX_TOKEN_LENGTH = 2048;

export const handler = async (req) => {
  const accessToken = req.headers.Authorization;
  if (!accessToken) {
    return createResponse({ success: false, reason: "Missing Authorization header" }, 400);
  }

  let body;
  try {
    body = JSON.parse(req.body) ?? {};
  } catch {
    return createResponse({ success: false, reason: "Body must be JSON" }, 400);
  }

  const token = body.googleBillingChoiceTransactionToken;
  if (typeof token !== 'string' || token.length === 0 || token.length > MAX_TOKEN_LENGTH) {
    return createResponse({ success: false, reason: "Missing or invalid Billing Choice token in body" }, 400);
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

  try {
    // The same token can arrive twice (the app retries), so the first time wins.
    await db.saveSteeringLink(playerId, token, 'billing_choice');
  } catch (e) {
    // A 500 lets the app retry; the order made in this checkout is reported from
    // its own tag either way.
    console.error(`[linkFollowed] Could not record the link click: ${describeError(e)}`);
    return createResponse({ success: false, reason: "Could not record the link click" }, 500);
  }

  return createResponse({ success: true }, 200);
};
