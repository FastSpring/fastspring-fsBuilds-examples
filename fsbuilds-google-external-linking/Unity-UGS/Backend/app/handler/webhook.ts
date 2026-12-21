import * as crypto from "crypto";
import * as ugs from "../utils/ugs";
import * as db from "../utils/db";
import { alpha2ToAlpha3 } from "../utils/iso-country-codes";
import type { GoogleReportingProgram } from "../utils/db";
import { reportTransactionToGoogle, refundTransactionToGoogle } from "../utils/google";
import { ATTRIBUTION_WINDOW_MS, selectWindowLink } from "../utils/attribution";
import { describeError, isOutcomeUnknown, isRetryableGoogleStatus } from "../utils/errors";
import { createResponse } from "../utils/response";

// FastSpring signs every webhook delivery: HMAC-SHA256 over the exact raw
// request body, base64-encoded, sent in the X-FS-Signature header. Without
// verifying this, anyone who can reach this endpoint could forge an
// order.completed-shaped body with an arbitrary playerId and item list and
// mint themselves currency — there was previously no check here at all.
const WEBHOOK_SECRET = process.env.FASTSPRING_WEBHOOK_SECRET;

function getHeader(headers: any, name: string): string | undefined {
  if (!headers) return undefined;
  const key = Object.keys(headers).find((k) => k.toLowerCase() === name.toLowerCase());
  return key ? headers[key] : undefined;
}

// Constant-time comparison via crypto.timingSafeEqual — a plain === would
// leak how many leading bytes matched through response timing.
function isValidSignature(rawBody: Buffer, signatureHeader: string | undefined): boolean {
  if (!WEBHOOK_SECRET || !signatureHeader) return false;

  const expected = crypto.createHmac('sha256', WEBHOOK_SECRET).update(rawBody).digest('base64');
  const expectedBuf = Buffer.from(expected, 'utf8');
  const actualBuf = Buffer.from(signatureHeader, 'utf8');

  return expectedBuf.length === actualBuf.length && crypto.timingSafeEqual(expectedBuf, actualBuf);
}

export const handler = async (req) => {
  if (!WEBHOOK_SECRET) {
    // Fail closed, not open: a "verification" that silently no-ops when
    // unconfigured isn't a real control. This does mean webhook processing
    // halts entirely until FASTSPRING_WEBHOOK_SECRET is set to match the
    // secret configured on this store's webhook in the FastSpring dashboard.
    console.error('[webhook] FASTSPRING_WEBHOOK_SECRET is not set — refusing to process any webhook until it is configured.');
    return createResponse({ success: false, reason: 'Webhook signing secret not configured' }, 500);
  }

  // rawBody is the exact bytes captured before JSON parsing (see server.ts's
  // express.json({ verify })) — re-stringifying the already-parsed req.body
  // could differ byte-for-byte (key order, whitespace, unicode escaping) from
  // what FastSpring actually signed. If a caller passes the body as the raw
  // string, it doubles as the raw body directly.
  const rawBody: Buffer = req.rawBody instanceof Buffer ? req.rawBody : Buffer.from(req.body, 'utf8');
  const signatureHeader = getHeader(req.headers, 'x-fs-signature');

  if (!isValidSignature(rawBody, signatureHeader)) {
    console.error('[webhook] Rejected: missing or invalid X-FS-Signature header.');
    return createResponse({ success: false, reason: 'Invalid signature' }, 401);
  }

  // Parsed from the same bytes that were just verified.
  const events = JSON.parse(rawBody.toString('utf8')).events;

  if (!Array.isArray(events)) {
    return createResponse({ success: false }, 400);
  }

  // Fetched on first use: a delivery of only refunds (or events that are ignored)
  // never needs Unity, so a Unity outage must not hold up reporting them.
  let serviceToken: Promise<{ accessToken: string }> | undefined;
  const getServiceToken = () => (serviceToken ??= ugs.tokenExchange());

  try {
    for (const event of events) {
      // A refund or return isn't an order: it carries no tags and must never
      // reach the grant below. Coins already granted are left alone; how a
      // game treats a refunded purchase is that game's call.
      if (event.type === 'return.created') {
        const shouldRetry = await reportGoogleRefund(event);
        if (shouldRetry) {
          return createResponse({ success: false, reason: 'Google refund report failed, retry' }, 500);
        }
        continue;
      }

      // Only completed orders carry what the grant and the Google report need.
      // Anything else the webhook is subscribed to is acknowledged and ignored.
      if (event.type !== 'order.completed') {
        console.log(`[webhook] Ignoring ${event.type} event.`);
        continue;
      }

      const playerId = event.data?.tags?.playerId;
      if (!playerId) {
        // A retry can't fix an order that was never tagged with a player.
        console.error(`[webhook] order ${event.data?.id} has no playerId tag, skipping.`);
        continue;
      }

      const tags = event.data.tags;
      const reports: Array<[string | undefined, GoogleReportingProgram]> = [
        [tags.googleExternalTransactionToken, 'external_content_link'],
        [tags.googleAlternativeBillingTransactionToken, 'alternative_billing'],
        [tags.googleBillingChoiceTransactionToken, 'billing_choice']
      ];

      // Granting currency and reporting to Google read from the same event but
      // don't depend on each other, so they run together. Exactly one of the
      // three tags is set per order (which billing flow the checkout took
      // decides which), but all are checked so a report can't be dropped if
      // that ever changes.
      //
      // allSettled, not all: if the grant fails the Google report must still be
      // allowed to finish (a serverless function can be frozen once the response
      // is sent), and a Unity outage must not hold up the report either, so the
      // token is fetched inside the grant half.
      //
      // An order that carries none of the three tokens may still follow a link click
      // made in the previous 24 hours (External Content Links, or Billing Choice's
      // external link), so that is checked too.
      const carriesToken = reports.some(([googleToken]) => googleToken);
      // iOS orders carry Apple's External Purchase tokens instead of a Google one
      // (see the Apple attribution below), so they never belong to a Google window.
      const appleTokens = [tags.externalPurchaseToken1, tags.externalPurchaseToken2].filter(Boolean);
      const results = await Promise.allSettled([
        getServiceToken().then(({ accessToken }) => grantItems(event, playerId, accessToken)),
        ...reports.map(([googleToken, program]) =>
          googleToken ? reportGoogleTransaction(playerId, googleToken, program, event) : false
        ),
        carriesToken || appleTokens.length > 0 ? false : reportGoogleWindowTransaction(playerId, event)
      ]);

      const rejected = results.find((r): r is PromiseRejectedResult => r.status === 'rejected');
      if (rejected) throw rejected.reason;
      const retryNeeded = results.map((r) => (r as PromiseFulfilledResult<boolean>).value);

      // Both halves are safe to run again on redelivery: the grant is claimed
      // once per event id and a report already made is skipped.
      if (retryNeeded.some(Boolean)) {
        return createResponse({ success: false, reason: 'Grant or Google report not finished, retry' }, 500);
      }

      // Apple External Purchase Link attribution: encode.ts tags the order with
      // externalPurchaseToken1 (and, on EU storefronts, externalPurchaseToken2 —
      // Acquisition + Services, since Apple wants both requested and both
      // accounted for) only when this checkout was reached via the iOS steering
      // path. Those taps, not this webhook, are what actually started Apple's
      // 7-day commission window — this just matches each one up and records the
      // facts (order total/tax/currency, whether it landed inside the window).
      // What to report to Apple, and which of a paired Acquisition/Services
      // token the actual sale attaches to, is decided later by the reporting
      // job — currency was already granted above regardless of whether this
      // matching succeeds.
      for (const externalPurchaseToken of appleTokens) {
        try {
          const match = await db.matchTapToOrder(
            externalPurchaseToken,
            event.data.id,
            new Date(event.data.changed),
            event.data.total,
            event.data.tax,
            event.data.currency,
            alpha2ToAlpha3(event.data.address?.country)
          );
          if (!match) {
            console.warn('[webhook] externalPurchaseToken tag present but no matching tap record found — nothing to attribute.');
          }
        } catch (e) {
          console.error('[webhook] Failed to match tap to order:', e);
        }
      }
    }
  } catch (e) {
    console.error(`[webhook] Error handling the delivery: ${describeError(e)}`);
    return createResponse({ success: false, reason: "Error handling the webhook" }, 500);
  }

  return createResponse({ success: true }, 200);
};

// FastSpring redelivers a webhook whenever the handler returns non-2xx, and
// ugs.virtualPurchase has no idempotency of its own, so the grant is claimed
// once per FastSpring order (see claimKey below).
// Claiming only reserves the order: it is marked granted after every item
// succeeds, and marked failed if one doesn't, so a redelivery can reclaim it
// (the same shape as the Google Play purchases in server.ts). A reclaim
// repeats the whole item list, so an order with several items would grant the
// ones that had already succeeded a second time; checkout sends one item per
// order, which is why that is acceptable here.
//
// Returns true when another delivery of this event is still mid-grant: the
// webhook then answers 500 so FastSpring redelivers, and once that attempt is
// older than the stale cutoff (see db.ts) a later delivery takes it over.
async function grantItems(event: any, playerId: string, accessToken: string): Promise<boolean> {
  const grantAll = async () => {
    for (const item of event.data.items ?? []) {
      const productId = item.sku || item.product;
      if (productId) {
        await ugs.virtualPurchase(accessToken, playerId, productId.toUpperCase());
      }
    }
  };

  // The order id is the claim key: FastSpring's automatic redeliveries reuse the event
  // id, but a manual retry from its dashboard is documented to get a new one, and the
  // order is the same for both. The event id is only the fallback.
  const claimKey = event.data?.id ? `order:${event.data.id}` : event.id;
  if (!claimKey) {
    await grantAll();
    return false;
  }

  const claim = await db.claimFastSpringEventForGrant(claimKey);
  if (claim !== 'grant') {
    console.log(`[webhook] Skipping event ${claimKey} (${claim})`);
    return claim === 'already_pending';
  }

  try {
    await grantAll();
  } catch (e) {
    // If Unity answered with an error the grant did not happen, so the claim can be
    // retried at once. If it never answered (a timeout) the grant may have gone
    // through, so the claim stays pending and is only taken over once it goes stale
    // (db.ts), giving the first attempt time to finish.
    if (!isOutcomeUnknown(e)) {
      try {
        await db.markFastSpringEventFailed(claimKey);
      } catch (markError) {
        console.error(`[webhook] Could not mark ${claimKey} failed: ${describeError(markError)}`);
      }
    }
    throw e;
  }

  // Outside the try: if only this write fails the items were already given,
  // so the event must not be marked failed. It stays pending, and a redelivery
  // is told to wait. That holds until the pending claim goes stale (see db.ts),
  // after which a redelivery grants again: the remaining double-grant window,
  // which needs this one write to fail.
  await db.markFastSpringEventGranted(claimKey);
  return false;
}

// The sale as FastSpring's signed order.completed event states it. Reporting
// never uses amounts computed on the client, and the in-session report and the
// window report below read them the same way.
function readOrderAmounts(event: any) {
  // Default rather than let an INSERT into a NOT NULL column throw and
  // silently drop the whole record - a zero-tax or fully-discounted
  // order might omit these fields rather than send an explicit
  // 0/currency code.
  const taxAmount = event.data.tax ?? 0;
  // What the buyer paid before tax, so Google's fee is taken from the
  // discounted price. subtotal can't be used on its own: an item-level coupon
  // is already out of it, but an order-level coupon is not (verified on test
  // orders 2026-11-13: subtotal 1.99, total 1.58, tax 0.09, with the coupon
  // only in orderLevelCouponAmount). total minus tax is right for both.
  const preTaxAmount =
    typeof event.data.total === 'number'
      ? Math.round((event.data.total - taxAmount) * 100) / 100
      : (event.data.subtotal ?? 0);

  return {
    preTaxAmount,
    taxAmount,
    currency: event.data.currency as string | undefined,
    completedAtMs: (event.data.changed ?? Date.now()) as number,
    // FastSpring's own field for the buyer's billing country (ISO-3166-1
    // alpha-2, e.g. "US", "DE"). Programs outside the US report the buyer's
    // real country, so it is never guessed.
    regionCode: event.data.address?.country as string | undefined
  };
}

// Google reporting (External Content Links, Billing Choice and the
// alternative billing programs): encode.ts tags the order with whichever
// token field matches the billing flow the checkout went through (see
// Checkout.cs and the flows under Managers/Billing). The webhook already has
// everything the report needs, so it reports right away, with no help from the
// app: a failed report is retried by FastSpring redelivering the webhook.
//
// Never throws, so the report can't block the item grant it runs beside.
// Returns true when the failure is worth a redelivery (Google unreachable, a
// 5xx, 408, 429, 401/403 which are our own credentials, or the record couldn't
// be saved); any other rejection won't succeed on retry, so it is logged and dropped.
async function reportGoogleTransaction(
  playerId: string,
  externalTransactionToken: string,
  program: GoogleReportingProgram,
  event: any
): Promise<boolean> {
  try {
    // A redelivery of an event already reported must not report again.
    const existing = await db.getGoogleTransactionRecord(externalTransactionToken);
    if (existing?.reported_at) {
      return false;
    }

    // FastSpring's own order id doubles as Google's externalTransactionId —
    // stable and already unique, so a redelivered webhook reports
    // idempotently on Google's side instead of needing a fresh id
    // generated per attempt.
    const fastspringOrderId = event.data.id;

    const { preTaxAmount, taxAmount, currency, completedAtMs, regionCode } = readOrderAmounts(event);

    // Google's records are the ones the fee is calculated from, so a missing
    // currency or country is logged and left out rather than replaced with a
    // guess. A redelivery would carry the same order, so it isn't retried.
    if (!currency || !regionCode) {
      console.error(`[webhook] order ${fastspringOrderId} has no currency or buyer country, so it was not reported to Google (${program}).`);
      return false;
    }

    await db.saveGoogleTransactionRecord(playerId, externalTransactionToken, {
      fastspringOrderId,
      preTaxAmount,
      taxAmount,
      currency,
      completedAtMs,
      program,
      regionCode
    });

    const result = await reportTransactionToGoogle({
      externalTransactionToken,
      externalTransactionId: fastspringOrderId,
      preTaxAmount,
      taxAmount,
      currency,
      completedAtMs,
      program,
      regionCode
    });

    if (result.ok) {
      await db.markGoogleTransactionReported(externalTransactionToken);
      return false;
    }

    // 409 Conflict: Google already holds a transaction under this id (a redelivery whose
    // first report succeeded but whose mark was lost), so the sale IS reported.
    if (result.status === 409) {
      await db.markGoogleTransactionReported(externalTransactionToken);
      return false;
    }

    console.error(`[webhook] Google reporting rejected (${program}):`, result.status, JSON.stringify(result.data));
    return isRetryableGoogleStatus(result.status);
  } catch (e) {
    // reported_at stays unset, so the redelivery reports it again.
    console.error(`[webhook] Failed to record/report Google transaction (${program}): ${describeError(e)}`);
    return true;
  }
}

// The programs that send the player out of the app by a link, so a click starts a
// 24-hour window: External Content Links (US) and Billing Choice's external link
// (UK, Australia, Japan). The in-app programs have no link to follow.
const LINK_OUT_PROGRAMS: GoogleReportingProgram[] = ['external_content_link', 'billing_choice'];

// External Content Links and Billing Choice's external link: an order that carries
// no Google token of its own (a purchase made by another route, such as a signed
// link in an email) is still attributed to Google when the player followed a link
// in the app within the 24 hours before it. The most recent such click, across
// both programs, supplies the token and the program it is reported under; each
// click has its own token and its own window (see app/utils/attribution.ts).
//
// Same contract as reportGoogleTransaction: never throws, and returns true only
// when a redelivery is worth having. Whether Google accepts one token for more
// than one order is the part Google's pages don't say; a rejection is logged and
// dropped like any other.
async function reportGoogleWindowTransaction(playerId: string, event: any): Promise<boolean> {
  try {
    const fastspringOrderId = event.data.id;

    // A redelivery of an order already reported must not report again.
    const existing = await db.getWindowOrder(fastspringOrderId);
    if (existing?.reported_at) {
      return false;
    }

    const { preTaxAmount, taxAmount, currency, completedAtMs, regionCode } = readOrderAmounts(event);

    const sinceMs = completedAtMs - ATTRIBUTION_WINDOW_MS;
    const clicks = await Promise.all(
      LINK_OUT_PROGRAMS.map(async (program) =>
        (await db.getRecentSteeringLinks(playerId, program, sinceMs)).map((click) => ({ ...click, program }))
      )
    );
    const link = selectWindowLink(clicks.flat(), completedAtMs);
    if (!link) {
      // No click in the 24 hours before this order: not a steered purchase.
      return false;
    }

    if (!currency || !regionCode) {
      console.error(`[webhook] order ${fastspringOrderId} has no currency or buyer country, so it was not reported to Google (${link.program} window).`);
      return false;
    }

    console.log(`[webhook] order ${fastspringOrderId} falls inside the 24-hour window of a ${link.program} link the player followed, reporting it under that link's token.`);

    await db.saveWindowOrder(playerId, link.token, {
      fastspringOrderId,
      preTaxAmount,
      taxAmount,
      currency,
      completedAtMs,
      program: link.program,
      regionCode
    });

    const result = await reportTransactionToGoogle({
      externalTransactionToken: link.token,
      externalTransactionId: fastspringOrderId,
      preTaxAmount,
      taxAmount,
      currency,
      completedAtMs,
      program: link.program,
      regionCode
    });

    if (result.ok || result.status === 409) {
      await db.markWindowOrderReported(fastspringOrderId);
      return false;
    }

    console.error(`[webhook] Google reporting rejected (${link.program} window):`, result.status, JSON.stringify(result.data));
    return isRetryableGoogleStatus(result.status);
  } catch (e) {
    console.error(`[webhook] Failed to record/report a window order to Google: ${describeError(e)}`);
    return true;
  }
}

// FastSpring return.created -> Google externalTransactions.refund. The sale
// is found by FastSpring's order id (original.id), which is also the
// externalTransactionId it was reported under. A purchase made through
// native Google Play billing has no row here, and Google handles those
// refunds itself. Refunds are issued by the seller in FastSpring; a
// chargeback arrives through the same event (data.type) and is reported the
// same way. Returns true only when Google couldn't be reached or answered
// with something that can pass (5xx, 408, 429, 401/403), so the webhook answers 500 and
// FastSpring redelivers; any other rejection won't succeed on retry, so it is
// logged and the event is dropped.
async function reportGoogleRefund(event: any): Promise<boolean> {
  const kind = event.data?.type || 'RETURN';
  try {
    const orderId = event.data?.original?.id ?? event.data?.original?.order;
    if (!orderId) {
      console.error(`[webhook] return.created (${kind}) without an original order id, nothing to refund.`);
      return false;
    }

    const sale = await db.getGoogleTransactionByOrderId(orderId);
    if (!sale) {
      console.log(`[webhook] ${kind} for order ${orderId}: no Google-reported sale on record, skipping.`);
      return false;
    }

    // Full when the return covers the whole order, otherwise a partial refund
    // keyed on the return id so a redelivery is idempotent. The totals are
    // compared, not the subtotals: with an order-level coupon the original's
    // subtotal is the price before the coupon (1.99) while the return's is what
    // was paid (1.49), so a full refund looked partial (seen 2026-11-13). Totals
    // matched (1.58 and 1.58). The sale's stored pre-tax amount is the fallback.
    const refundedSubtotal = event.data.subtotal ?? 0;
    const refundedTotal = event.data.totalReturn;
    const originalTotal = event.data.original?.total;
    const isFull =
      typeof refundedTotal === 'number' && typeof originalTotal === 'number'
        ? Math.abs(refundedTotal - originalTotal) < 0.005
        : Math.abs(refundedSubtotal - Number(sale.pre_tax_amount)) < 0.005;

    // The return id is Google's idempotency key for a partial refund. Without
    // one the refund can't be reported safely, and no redelivery will add it.
    if (!isFull && !event.data.return) {
      console.error(`[webhook] partial ${kind} for order ${orderId} has no return id, not reported to Google.`);
      return false;
    }

    console.log(
      `[webhook] ${kind} for order ${orderId}: reporting a ${isFull ? 'full' : 'partial'} refund to Google (returned total ${refundedTotal}, original total ${originalTotal}, pre-tax ${refundedSubtotal}).`
    );

    const result = await refundTransactionToGoogle({
      externalTransactionId: orderId,
      refundedAtMs: event.data.changed ?? Date.now(),
      partial: isFull
        ? undefined
        : {
            refundId: event.data.return,
            preTaxAmount: refundedSubtotal,
            currency: event.data.currency || sale.currency
          }
    });

    if (!result.ok) {
      console.error(`[webhook] Google refund rejected (${kind}, order ${orderId}):`, result.status, JSON.stringify(result.data));
      return isRetryableGoogleStatus(result.status);
    }
    return false;
  } catch (e) {
    console.error(`[webhook] Failed to report ${kind} to Google: ${describeError(e)}`);
    return true;
  }
}
