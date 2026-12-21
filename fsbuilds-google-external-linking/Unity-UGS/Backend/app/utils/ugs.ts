import { createPublicKey } from 'crypto';
import { AuthError } from './errors';

const axios = require('axios');
const jwt = require('jsonwebtoken');

const UNITY_JWKS_URL = 'https://api.prd.identity.corp.unity3d.com/.well-known/jwks.json';
const JWKS_CACHE_MS = 4 * 60 * 60 * 1000;
// An unknown key id forces a refetch of Unity's keys. Anyone can send one, so
// refetching is limited to this often, and a flood of bad tokens costs one
// request to Unity a minute instead of one per request.
const JWKS_MIN_REFETCH_MS = 60 * 1000;
// Every call to Unity gets a limit, so a stalled service ends the request
// instead of holding the function until the platform cuts it off.
const REQUEST_TIMEOUT_MS = 10 * 1000;

// Read when used, not when the module loads, so they don't depend on dotenv
// having run first.
const projectId = () => process.env.UGS_PROJECT_ID;
const bearer = (accessToken: string) => ({
  headers: { Authorization: `Bearer ${accessToken}` },
  timeout: REQUEST_TIMEOUT_MS
});

export async function tokenExchange() {
  const url = `https://services.api.unity.com/auth/v1/token-exchange?projectId=${projectId()}&environmentId=${process.env.UGS_ENV_ID}`;
  const res = await axios.post(url, {}, {
    headers: { Authorization: `Basic ${process.env.UGS_SERVICE_ACCOUNT_SECRET}` },
    timeout: REQUEST_TIMEOUT_MS
  });

  return res.data;
}

// Runs one of the project's Cloud Code scripts as the service account. The
// scripts live in the Unity dashboard, not in this repo.
async function runCloudCodeScript(scriptName: string, accessToken: string, params: Record<string, unknown>) {
  const url = `https://cloud-code.services.api.unity.com/v1/projects/${projectId()}/scripts/${scriptName}`;
  const res = await axios.post(url, { params }, bearer(accessToken));
  return res.data;
}

export const virtualPurchase = (accessToken: string, playerId: string, productId: string) =>
  runCloudCodeScript('VirtualPurchase', accessToken, { playerId, productId });

export const spendCoins = (accessToken: string, playerId: string, amount: number) =>
  runCloudCodeScript('SpendCoins', accessToken, { playerId, amount });

export const earnCoins = (accessToken: string, playerId: string, amount: number) =>
  runCloudCodeScript('EarnCoins', accessToken, { playerId, amount });

export const earnEggs = (accessToken: string, playerId: string, score: number) =>
  runCloudCodeScript('EarnEggs', accessToken, { playerId, score });

export const checkLevelUp = (accessToken: string, playerId: string, xpEarned: number) =>
  runCloudCodeScript('CheckLevelUp', accessToken, { playerId, xpEarned });

export async function grantCurrency(accessToken: string, playerId: string, currencyId: string, amount: number) {
  const url = `https://economy.services.api.unity.com/v2/projects/${projectId()}/players/${encodeURIComponent(playerId)}/currencies/${encodeURIComponent(currencyId)}/increment`;
  const res = await axios.post(url, { amount }, bearer(accessToken));
  return res.data;
}

let cachedJwks: { keys: any[] } | null = null;
let jwksFetchedAt = 0;
let jwksAttemptedAt = 0;

async function getJwks(forceRefresh = false): Promise<{ keys: any[] }> {
  if (cachedJwks) {
    const age = Date.now() - jwksFetchedAt;
    if (!forceRefresh && age < JWKS_CACHE_MS) return cachedJwks;
    // Limited by the last ATTEMPT, not the last success, so a failing key service
    // isn't hit once per request either.
    if (forceRefresh && Date.now() - jwksAttemptedAt < JWKS_MIN_REFETCH_MS) return cachedJwks;
  }

  jwksAttemptedAt = Date.now();
  try {
    const response = await axios.get(UNITY_JWKS_URL, { timeout: REQUEST_TIMEOUT_MS });
    cachedJwks = response.data as { keys: any[] };
    jwksFetchedAt = Date.now();
    return cachedJwks;
  } catch (error) {
    throw new Error('Failed to fetch JWKS from Unity identity service');
  }
}

// Returns the player id (the token's sub). Throws AuthError for anything the
// caller got wrong (not a JWT, unknown key, bad signature or expired), and a
// plain Error when Unity's key service can't be reached.
export async function validateUnityToken(token: string): Promise<string> {
  const decoded = typeof token === 'string' ? jwt.decode(token, { complete: true }) : null;
  const kid = decoded?.header?.kid;
  if (!kid) {
    throw new AuthError('Not a Unity access token');
  }

  // A key id that isn't in the cached set may just mean Unity rotated its
  // keys, so look once more with a fresh copy before refusing the token.
  let key = (await getJwks()).keys.find((k) => k.kid === kid);
  if (!key) {
    key = (await getJwks(true)).keys.find((k) => k.kid === kid);
  }
  if (!key) {
    throw new AuthError('Unknown signing key');
  }

  try {
    // Pin the allowed algorithm explicitly rather than letting jwt.verify
    // infer it from the token's own header: the classic algorithm-confusion
    // attack relies on that inference.
    const payload = jwt.verify(token, createPublicKey({ key, format: 'jwk' }), { algorithms: ['RS256'] });
    return payload.sub;
  } catch (error) {
    throw new AuthError('Invalid or expired token');
  }
}
