import * as nodeCrypto from "crypto";

// Hashing both sides first gives timingSafeEqual equal-length inputs and keeps the
// comparison from leaking how much of the key matched.
export function isValidApiKey(provided: string, expected: string): boolean {
  const providedHash = nodeCrypto.createHash('sha256').update(provided).digest();
  const expectedHash = nodeCrypto.createHash('sha256').update(expected).digest();
  return nodeCrypto.timingSafeEqual(providedHash, expectedHash);
}

export type ApiKeyCheck =
  | { ok: true }
  | { ok: false; status: 401 | 503; reason: string };

/**
 * Checks an `Authorization: Bearer <key>` header against a key kept in an
 * environment variable. With the variable unset the route is off (503), so
 * deploying the code opens nothing until a key is created.
 */
export function checkBearerApiKey(authorization: unknown, expectedKey: string | undefined, notEnabledReason: string): ApiKeyCheck {
  if (!expectedKey) {
    return { ok: false, status: 503, reason: notEnabledReason };
  }

  const provided = typeof authorization === 'string' && authorization.startsWith('Bearer ')
    ? authorization.slice('Bearer '.length)
    : '';
  if (!provided || !isValidApiKey(provided, expectedKey)) {
    return { ok: false, status: 401, reason: 'Not authorized' };
  }

  return { ok: true };
}
