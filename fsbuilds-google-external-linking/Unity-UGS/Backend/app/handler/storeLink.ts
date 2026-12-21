import { isValidApiKey } from "../utils/apiKey";
import { createStoreLink, isShortString } from "../utils/storeLink";
import { createResponse } from "../utils/response";

// A trusted server (the system that sends your emails) asks for a store link
// signed for one player. It authenticates with STORE_LINK_API_KEY, a long random
// value you create and give to that system. Until the variable is set the
// endpoint is off, so deploying this code opens nothing.

// STORE_BASE_URL if you set it, otherwise this project's production address,
// which Vercel provides.
function getStoreBaseUrl(): string | undefined {
  if (process.env.STORE_BASE_URL) return process.env.STORE_BASE_URL;
  if (process.env.VERCEL_PROJECT_PRODUCTION_URL) return `https://${process.env.VERCEL_PROJECT_PRODUCTION_URL}/`;
  return undefined;
}

export const handler = async (req) => {
  const expectedKey = process.env.STORE_LINK_API_KEY;
  if (!expectedKey) {
    return createResponse({ success: false, reason: "Store links are not enabled" }, 503);
  }

  const authorization = req.headers.Authorization;
  const providedKey = typeof authorization === 'string' && authorization.startsWith('Bearer ')
    ? authorization.slice('Bearer '.length)
    : '';
  if (!providedKey || !isValidApiKey(providedKey, expectedKey)) {
    return createResponse({ success: false, reason: "Not authorized" }, 401);
  }

  let body;
  try {
    body = JSON.parse(req.body) ?? {};
  } catch {
    return createResponse({ success: false, reason: "Body must be JSON" }, 400);
  }

  if (!isShortString(body.playerId) || !isShortString(body.product)) {
    return createResponse({ success: false, reason: "Missing or invalid playerId or product in body" }, 400);
  }

  const storeBaseUrl = getStoreBaseUrl();
  if (!storeBaseUrl) {
    return createResponse({ success: false, reason: "The store URL is not configured" }, 500);
  }

  try {
    const url = createStoreLink(storeBaseUrl, body.product, body.playerId);
    return createResponse({ success: true, url }, 200);
  } catch {
    return createResponse({ success: false, reason: "Error creating the store link" }, 500);
  }
};
