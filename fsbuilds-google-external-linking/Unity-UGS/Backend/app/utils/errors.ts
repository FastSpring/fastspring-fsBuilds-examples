// Thrown when a caller's Unity token can't be trusted, so routes answer 401
// instead of treating it as a server fault.
export class AuthError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'AuthError';
  }
}

// What is safe to log about a failure. An axios or gaxios error carries the
// request it made, headers included, so logging the object itself would put
// the UGS service credential or a Google access token into the runtime logs.
export function describeError(error: any): string {
  const status = error?.response?.status;
  const data = error?.response?.data;
  const parts = [error?.message ?? String(error)];
  if (status) parts.push(`status ${status}`);
  if (data) parts.push(typeof data === 'string' ? data : JSON.stringify(data));
  return parts.join(' | ');
}

// Whether a failed call to a service we depend on is worth repeating. A 5xx,
// 408 (timeout) and 429 (slow down) can pass on their own; every other 4xx
// means the request or our credentials are wrong, which a retry won't fix.
export function isRetryableStatus(status: number): boolean {
  return status >= 500 || status === 408 || status === 429;
}

// The same for Google's reporting API. A 401 or 403 there is OUR credentials or
// permissions (a rotated service-account key, a permission removed in Play Console), and
// the sale is still owed to Google within 24 hours, so those are retried too: dropping them
// would acknowledge the webhook and leave the sale unreported with nothing to retry it.
export function isRetryableGoogleStatus(status: number): boolean {
  return isRetryableStatus(status) || status === 401 || status === 403;
}

// True when a call failed without Unity or Google ever answering (a timeout, a reset
// connection): the request may or may not have taken effect, so the caller must not
// assume it didn't.
export function isOutcomeUnknown(error: any): boolean {
  return !error?.response;
}
