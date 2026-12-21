// External Content Links and Billing Choice's external link: which link-out a
// purchase belongs to.
//
// Google's fee applies when a user completes a transaction within 24 hours of
// following an external content link (Play Console Help, "Enrolling in the
// external content links program for users in the US", Play Service Fees) or an
// external web link (Play Console Help, "Enrolling in the billing choice
// program"). So a purchase is attributed to Google when it falls inside the 24
// hours that follow a link click, whatever route the user took to buy it.
//
// Every click creates its own token and starts its own window. A later click
// replaces the earlier window for purchases made after it. A purchase before
// the later click still belongs to the earlier one.
//
// Kept free of any database or network code so the rule can be checked on its own.

export const ATTRIBUTION_WINDOW_MS = 24 * 60 * 60 * 1000;

export interface SteeringLink {
  token: string;
  // When the user followed the link, as far as this server knows (when /encode
  // saw the token, seconds after the tap).
  createdAtMs: number;
}

/**
 * The link whose 24-hour window holds a purchase: the most recent click made at
 * or before the purchase, no more than 24 hours earlier. Null when the purchase
 * is outside every window (nothing is reported to Google).
 */
export function selectWindowLink<T extends SteeringLink>(links: T[], purchaseAtMs: number): T | null {
  let best: T | null = null;

  for (const link of links) {
    const age = purchaseAtMs - link.createdAtMs;
    if (age < 0 || age > ATTRIBUTION_WINDOW_MS) continue;
    if (!best || link.createdAtMs > best.createdAtMs) best = link;
  }

  return best;
}
