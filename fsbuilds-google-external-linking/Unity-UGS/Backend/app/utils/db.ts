import { Pool } from 'pg';
import crypto from 'crypto';

// The actual order data from FastSpring's order.completed webhook (signed,
// server-to-server, trusted), keyed by the Google external transaction token.
// Reporting never uses amounts computed on the client: a real $4.99 order
// reported as $15.00 because of a deep link query param was the bug this
// replaced. Durable, not a cache.
const SCHEMA = `
  CREATE TABLE IF NOT EXISTS google_external_transactions (
    token TEXT PRIMARY KEY,
    player_id TEXT NOT NULL,
    pre_tax_amount NUMERIC(12,2) NOT NULL,
    tax_amount NUMERIC(12,2) NOT NULL,
    currency TEXT NOT NULL,
    completed_at TIMESTAMPTZ NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now()
  );
  -- fastspring_order_id is used as Google's externalTransactionId (stable and
  -- already unique, instead of a fresh client-generated GUID per attempt), so a
  -- redelivered webhook reports idempotently on Google's side rather than risking
  -- a duplicate, and a refund finds its sale by it. reported_at records that the
  -- report already succeeded, so a redelivery skips re-reporting.
  ALTER TABLE google_external_transactions ADD COLUMN IF NOT EXISTS fastspring_order_id TEXT;
  ALTER TABLE google_external_transactions ADD COLUMN IF NOT EXISTS reported_at TIMESTAMPTZ;

  -- Added when the other Google programs (Billing Choice, alternative billing) joined External Content Links (US) as a
  -- second Google program reporting through this same table. 'program'
  -- decides which program_details field reportTransactionToGoogle sends
  -- (see app/utils/google.ts); 'region_code' is the buyer's actual country
  -- (FastSpring's data.address.country) instead of the old hardcoded 'US' —
  -- Content Links rows are always 'US' in practice, so the default keeps
  -- them correct without a backfill.
  ALTER TABLE google_external_transactions ADD COLUMN IF NOT EXISTS program TEXT NOT NULL DEFAULT 'external_content_link';
  ALTER TABLE google_external_transactions ADD COLUMN IF NOT EXISTS region_code TEXT NOT NULL DEFAULT 'US';

  -- /validateGooglePurchase previously had no record of which Play purchase
  -- tokens had already been granted, so the same valid token could be
  -- resubmitted and currency granted every time. status tracks the grant
  -- itself, not just the claim: an earlier version claimed the token (INSERT)
  -- before confirming the grant succeeded, so a UGS failure after the claim
  -- committed meant the player paid Google, the token was marked used
  -- forever, and no currency was ever granted with no way to retry. 'pending'
  -- reserves the token against concurrent double-processing; only a
  -- transition to 'granted' means currency was actually given; 'failed'
  -- means a retry with the same token should re-attempt the grant instead of
  -- being told it's already handled.
  CREATE TABLE IF NOT EXISTS google_play_purchases (
    purchase_token TEXT PRIMARY KEY,
    player_id TEXT NOT NULL,
    product_id TEXT NOT NULL,
    status TEXT NOT NULL DEFAULT 'pending',
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
  );

  -- FastSpring redelivers a webhook whenever the handler returns non-2xx.
  -- The Google-report side of that is made idempotent via reported_at (see
  -- markGoogleTransactionReported above), but the currency-grant side
  -- (ugs.virtualPurchase) has no such guard on its own — this table dedupes
  -- by FastSpring's own per-delivery event id (event.id, not event.data.id,
  -- the order id) so a redelivery of an event already fully granted skips
  -- re-granting instead of minting currency a second time. status follows
  -- the same pending/granted/failed shape as google_play_purchases and for
  -- the same reason: only mark an event granted after every item in it has
  -- actually been granted, so a failure partway through an item list can be
  -- reclaimed and retried by a later redelivery instead of the whole event
  -- being silently marked done.
  CREATE TABLE IF NOT EXISTS fastspring_processed_events (
    event_id TEXT PRIMARY KEY,
    status TEXT NOT NULL DEFAULT 'pending',
    processed_at TIMESTAMPTZ NOT NULL DEFAULT now()
  );

  -- Refunds look a sale up by FastSpring's order id.
  CREATE INDEX IF NOT EXISTS google_external_transactions_order_id_idx
    ON google_external_transactions (fastspring_order_id);
`;

// Kept apart from SCHEMA on purpose: these tables only serve the 24-hour window
// for External Content Links. If creating them ever fails, that feature stops
// and every other purchase path keeps working, instead of one broken statement
// taking the whole schema (and with it every grant and report) down.
const WINDOW_SCHEMA = `
  -- External Content Links: every link-out starts a 24-hour window, and any
  -- purchase by that player inside it is attributed to Google, whichever route
  -- it came by. /encode records each click here (one row per token), and the
  -- webhook looks the player's most recent click up for an order that carries
  -- no token of its own. See app/utils/attribution.ts.
  CREATE TABLE IF NOT EXISTS google_steering_links (
    token TEXT PRIMARY KEY,
    player_id TEXT NOT NULL,
    program TEXT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now()
  );
  CREATE INDEX IF NOT EXISTS google_steering_links_player_idx
    ON google_steering_links (player_id, program, created_at DESC);

  -- google_external_transactions is keyed by token, so it holds one order per
  -- token: the purchase made in the checkout the link opened. An order reported
  -- under an earlier click's token (a later purchase inside the window) can't go
  -- there, so it is kept here, keyed by FastSpring's order id. The columns match
  -- google_external_transactions, so a refund finds either one the same way.
  CREATE TABLE IF NOT EXISTS google_window_orders (
    fastspring_order_id TEXT PRIMARY KEY,
    token TEXT NOT NULL,
    player_id TEXT NOT NULL,
    pre_tax_amount NUMERIC(12,2) NOT NULL,
    tax_amount NUMERIC(12,2) NOT NULL,
    currency TEXT NOT NULL,
    completed_at TIMESTAMPTZ NOT NULL,
    reported_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    program TEXT NOT NULL DEFAULT 'external_content_link',
    region_code TEXT NOT NULL
  );
`;

// Apple's 7-day link-out commission window starts the moment the player taps
// through the disclosure notice — Apple never sees that tap, so it has to be
// recorded here. Every token also has to be reportable later even if it never
// converts to a sale, so this is a durable table, not a cache: no TTL, no
// eviction. `order_reference` and `reported_at` stay null until later build
// steps (Webhook Listener, Apple Reporting) start filling them in.
const APPLE_SCHEMA = `
  CREATE TABLE IF NOT EXISTS apple_external_purchase_taps (
    id TEXT PRIMARY KEY,
    player_id TEXT NOT NULL,
    token TEXT NOT NULL,
    token_type TEXT NOT NULL,
    tapped_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    order_reference TEXT,
    reported_at TIMESTAMPTZ
  );
  CREATE INDEX IF NOT EXISTS idx_apple_ext_purchase_taps_token
    ON apple_external_purchase_taps (token);
  -- Added when the Webhook Listener started matching completed FastSpring
  -- orders back to taps. IF NOT EXISTS so this runs safely against a table
  -- created before these columns existed.
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS order_completed_at TIMESTAMPTZ;
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS within_commission_window BOOLEAN;
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS order_total NUMERIC(12,2);
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS order_tax NUMERIC(12,2);
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS order_currency TEXT;
  -- Added for Apple Reporting's required taxCountry field (three-letter code
  -- expected — see app/utils/iso-country-codes.ts for the alpha-2 -> alpha-3
  -- conversion applied before storing).
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS order_tax_country TEXT;
  -- Which product was being bought when the tap happened — needed for Apple
  -- Reporting's required productIdentifier field. Nothing upstream captured
  -- this before Apple Reporting needed it.
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS product_id TEXT;
  -- EU storefronts request BOTH an Acquisition and a Services token per
  -- purchase attempt (see AppleExternalPurchaseManager.GetExternalPurchaseTokens),
  -- recorded as two separate rows here. This ties them back together so
  -- Apple Reporting can tell "these two tokens are the same purchase" apart
  -- from "these are two different taps that just happen to be close in
  -- time" -- tapped_at alone isn't a safe correlation key across two
  -- sequential inserts. Japan's single-token flow still gets one, covering
  -- a group of exactly one row.
  ALTER TABLE apple_external_purchase_taps ADD COLUMN IF NOT EXISTS purchase_attempt_id TEXT;
  CREATE INDEX IF NOT EXISTS idx_apple_ext_purchase_taps_attempt
    ON apple_external_purchase_taps (purchase_attempt_id);
`;

let pool: Pool | null = null;
let schemaReady: Promise<void> | null = null;
let windowSchemaReady: Promise<void> | null = null;
let appleSchemaReady: Promise<void> | null = null;

function getPool(): Pool {
  if (!pool) {
    if (!process.env.DATABASE_URL) {
      throw new Error('DATABASE_URL is not set — cannot record a Google external transaction without persistent storage.');
    }

    // Judged from the host alone: the word could just as well appear in the password.
    const isLocalhost = ['localhost', '127.0.0.1', '[::1]'].includes(new URL(process.env.DATABASE_URL).hostname);

    pool = new Pool({
      connectionString: process.env.DATABASE_URL,
      // A hosted Postgres (Neon etc.) requires TLS, and its certificate is
      // checked against Node's trust store. Local Postgres on localhost
      // doesn't speak TLS, so skip SSL there.
      ssl: isLocalhost ? undefined : true,
      // One function instance serves one request at a time or a few, and
      // every instance holds its own pool against the database's connection limit.
      max: 5,
      // Without limits a suspended or unreachable database holds a request until the
      // platform cuts the function off.
      connectionTimeoutMillis: 10000,
      query_timeout: 15000
    });

    // A pooled connection that the server drops while idle (a serverless
    // database suspending, a timeout) emits 'error' on the pool. With no
    // listener Node treats that as an uncaught exception and ends the process,
    // possibly in the middle of a request. The pool discards the dead
    // connection by itself and opens a new one on the next query.
    pool.on('error', (error) => {
      console.error(`[db] Idle connection error: ${error.message}`);
    });
  }
  return pool;
}

async function ensureSchema(): Promise<void> {
  if (!schemaReady) {
    schemaReady = getPool()
      .query(SCHEMA)
      .then(() => undefined)
      .catch((err) => {
        // A transient failure here (DB unreachable at cold start, a brief
        // network blip) must not permanently disable reporting for the rest
        // of the process's life — clear the cached promise so the next call
        // retries instead of re-throwing this same stale rejection forever.
        schemaReady = null;
        throw err;
      });
  }
  return schemaReady;
}

async function ensureWindowSchema(): Promise<void> {
  if (!windowSchemaReady) {
    windowSchemaReady = getPool()
      .query(WINDOW_SCHEMA)
      .then(() => undefined)
      .catch((err) => {
        windowSchemaReady = null;
        throw err;
      });
  }
  return windowSchemaReady;
}

// Kept apart from the Google schema on purpose: the Apple tables serve only the iOS
// External Purchase Link flow, so a failure creating them must not stop Google
// reporting, and the other way round.
async function ensureAppleSchema(): Promise<void> {
  if (!appleSchemaReady) {
    appleSchemaReady = getPool()
      .query(APPLE_SCHEMA)
      .then(() => undefined)
      .catch((err) => {
        appleSchemaReady = null;
        throw err;
      });
  }
  return appleSchemaReady;
}

// For /health: proves the database is reachable (and, on a hosted one, that
// the TLS handshake and certificate check pass).
export async function checkDatabase(): Promise<void> {
  await getPool().query('SELECT 1');
}

export type GoogleReportingProgram = 'external_content_link' | 'billing_choice' | 'alternative_billing';

export interface GoogleTransactionRecord {
  fastspringOrderId: string;
  preTaxAmount: number;
  taxAmount: number;
  currency: string;
  completedAtMs: number;
  program: GoogleReportingProgram;
  regionCode: string;
}

// Upserts on token — FastSpring can redeliver a webhook for the same order,
// and this should just overwrite with the same (or corrected) values rather
// than error.
export async function saveGoogleTransactionRecord(
  playerId: string,
  token: string,
  record: GoogleTransactionRecord
): Promise<void> {
  await ensureSchema();

  await getPool().query(
    `INSERT INTO google_external_transactions (token, player_id, fastspring_order_id, pre_tax_amount, tax_amount, currency, completed_at, program, region_code)
     VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)
     ON CONFLICT (token) DO UPDATE SET
       player_id = EXCLUDED.player_id,
       fastspring_order_id = EXCLUDED.fastspring_order_id,
       pre_tax_amount = EXCLUDED.pre_tax_amount,
       tax_amount = EXCLUDED.tax_amount,
       currency = EXCLUDED.currency,
       completed_at = EXCLUDED.completed_at,
       program = EXCLUDED.program,
       region_code = EXCLUDED.region_code`,
    [token, playerId, record.fastspringOrderId, record.preTaxAmount, record.taxAmount, record.currency, new Date(record.completedAtMs), record.program, record.regionCode]
  );
}

// The actual shape a SELECT * returns — pg driver column names, not the
// camelCase GoogleTransactionRecord callers write with. Typed explicitly so
// reading a field is a compile-time-checked access, not a guess at a string
// key on an `any`.
export interface GoogleTransactionRow {
  token: string;
  player_id: string;
  fastspring_order_id: string | null;
  pre_tax_amount: string;
  tax_amount: string;
  currency: string;
  completed_at: Date;
  reported_at: Date | null;
  created_at: Date;
  program: GoogleReportingProgram;
  region_code: string;
}

export async function getGoogleTransactionRecord(token: string): Promise<GoogleTransactionRow | null> {
  await ensureSchema();

  const result = await getPool().query<GoogleTransactionRow>(
    `SELECT * FROM google_external_transactions WHERE token = $1`,
    [token]
  );
  return result.rows[0] || null;
}

// A FastSpring return carries the original order's id, not the Google token,
// so a refund finds its sale by the id that doubles as externalTransactionId.
export async function getGoogleTransactionByOrderId(orderId: string): Promise<GoogleTransactionRow | null> {
  await ensureSchema();

  const result = await getPool().query<GoogleTransactionRow>(
    `SELECT * FROM google_external_transactions WHERE fastspring_order_id = $1`,
    [orderId]
  );
  if (result.rows[0]) return result.rows[0];

  // An order reported inside a click's 24-hour window (see google_window_orders).
  // Its own try: if that table is unavailable, an ordinary order's refund above
  // is unaffected.
  try {
    await ensureWindowSchema();
    const windowed = await getPool().query<GoogleTransactionRow>(
      `SELECT * FROM google_window_orders WHERE fastspring_order_id = $1`,
      [orderId]
    );
    return windowed.rows[0] || null;
  } catch (e) {
    console.error(`[db] Could not look the order up among window orders: ${e instanceof Error ? e.message : String(e)}`);
    return null;
  }
}

// Records that a user followed an external content link: the start of a 24-hour
// window for that player. The same token can arrive more than once (the app
// retries /encode), so the first time wins.
export async function saveSteeringLink(
  playerId: string,
  token: string,
  program: GoogleReportingProgram
): Promise<void> {
  await ensureWindowSchema();

  await getPool().query(
    `INSERT INTO google_steering_links (token, player_id, program) VALUES ($1, $2, $3)
     ON CONFLICT (token) DO NOTHING`,
    [token, playerId, program]
  );
}

// The player's recent link clicks, newest first. selectWindowLink (see
// app/utils/attribution.ts) picks the one whose window holds a purchase.
export async function getRecentSteeringLinks(
  playerId: string,
  program: GoogleReportingProgram,
  sinceMs: number
): Promise<{ token: string; createdAtMs: number }[]> {
  await ensureWindowSchema();

  const result = await getPool().query<{ token: string; created_at: Date }>(
    `SELECT token, created_at FROM google_steering_links
     WHERE player_id = $1 AND program = $2 AND created_at >= $3
     ORDER BY created_at DESC
     LIMIT 50`,
    [playerId, program, new Date(sinceMs)]
  );
  return result.rows.map((row) => ({ token: row.token, createdAtMs: row.created_at.getTime() }));
}

// Upserts on the order id, like saveGoogleTransactionRecord does on the token: a
// redelivered webhook overwrites the row with the same values.
export async function saveWindowOrder(
  playerId: string,
  token: string,
  record: GoogleTransactionRecord
): Promise<void> {
  await ensureWindowSchema();

  await getPool().query(
    `INSERT INTO google_window_orders (fastspring_order_id, token, player_id, pre_tax_amount, tax_amount, currency, completed_at, program, region_code)
     VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)
     ON CONFLICT (fastspring_order_id) DO UPDATE SET
       token = EXCLUDED.token,
       player_id = EXCLUDED.player_id,
       pre_tax_amount = EXCLUDED.pre_tax_amount,
       tax_amount = EXCLUDED.tax_amount,
       currency = EXCLUDED.currency,
       completed_at = EXCLUDED.completed_at,
       program = EXCLUDED.program,
       region_code = EXCLUDED.region_code`,
    [record.fastspringOrderId, token, playerId, record.preTaxAmount, record.taxAmount, record.currency, new Date(record.completedAtMs), record.program, record.regionCode]
  );
}

export async function getWindowOrder(orderId: string): Promise<GoogleTransactionRow | null> {
  await ensureWindowSchema();

  const result = await getPool().query<GoogleTransactionRow>(
    `SELECT * FROM google_window_orders WHERE fastspring_order_id = $1`,
    [orderId]
  );
  return result.rows[0] || null;
}

export async function markWindowOrderReported(orderId: string): Promise<void> {
  await ensureWindowSchema();

  await getPool().query(
    `UPDATE google_window_orders SET reported_at = now() WHERE fastspring_order_id = $1`,
    [orderId]
  );
}

export async function markGoogleTransactionReported(token: string): Promise<void> {
  await ensureSchema();

  await getPool().query(
    `UPDATE google_external_transactions SET reported_at = now() WHERE token = $1`,
    [token]
  );
}

// A grant that has been 'pending' this long was abandoned (the function was
// cut off mid-grant), not still running: every call a grant makes to Unity or
// Google times out after 10-15 seconds, so a live one finishes in well under a
// minute. Without this a crash between claim and mark leaves the row pending
// forever, every redelivery is told "already pending", and a paid order never
// gets its items.
const STALE_PENDING = "interval '10 minutes'";

export type GooglePlayPurchaseClaim = 'grant' | 'already_granted' | 'already_pending';

// Decides what the caller should do next for this purchaseToken, without
// ever marking it as granted itself — that only happens via
// markGooglePlayPurchaseGranted, once the currency grant actually succeeds.
// - 'grant': first time this token has ever been seen, OR a previous
//   attempt failed (or was abandoned mid-grant, see STALE_PENDING) and this
//   call atomically reclaimed it (the UPDATE is itself the race-safe guard for
//   reclaiming — only one concurrent caller can flip the row back to 'pending').
//   The caller must attempt the grant and then call
//   markGooglePlayPurchaseGranted/Failed with the outcome.
// - 'already_granted': currency was already given for this token; do
//   nothing further.
// - 'already_pending': another request is currently mid-grant for this
//   token (a real concurrent race, not a retry after failure) — the caller
//   should tell the client to retry shortly, not grant anything.
export async function claimGooglePlayPurchaseForGrant(
  purchaseToken: string,
  playerId: string,
  productId: string
): Promise<GooglePlayPurchaseClaim> {
  await ensureSchema();

  const inserted = await getPool().query(
    `INSERT INTO google_play_purchases (purchase_token, player_id, product_id, status)
     VALUES ($1, $2, $3, 'pending')
     ON CONFLICT (purchase_token) DO NOTHING`,
    [purchaseToken, playerId, productId]
  );
  if ((inserted.rowCount ?? 0) > 0) {
    return 'grant';
  }

  const reclaimed = await getPool().query(
    `UPDATE google_play_purchases SET status = 'pending', updated_at = now()
     WHERE purchase_token = $1
       AND (status = 'failed' OR (status = 'pending' AND updated_at < now() - ${STALE_PENDING}))`,
    [purchaseToken]
  );
  if ((reclaimed.rowCount ?? 0) > 0) {
    return 'grant';
  }

  const existing = await getPool().query<{ status: string }>(
    `SELECT status FROM google_play_purchases WHERE purchase_token = $1`,
    [purchaseToken]
  );
  return existing.rows[0]?.status === 'granted' ? 'already_granted' : 'already_pending';
}

export async function markGooglePlayPurchaseGranted(purchaseToken: string): Promise<void> {
  await ensureSchema();
  await getPool().query(
    `UPDATE google_play_purchases SET status = 'granted', updated_at = now() WHERE purchase_token = $1`,
    [purchaseToken]
  );
}

export async function markGooglePlayPurchaseFailed(purchaseToken: string): Promise<void> {
  await ensureSchema();
  await getPool().query(
    `UPDATE google_play_purchases SET status = 'failed', updated_at = now() WHERE purchase_token = $1`,
    [purchaseToken]
  );
}

export type FastSpringEventClaim = 'grant' | 'already_granted' | 'already_pending';

// Same shape and reasoning as claimGooglePlayPurchaseForGrant: claiming an
// event id does not itself mean granted — only markFastSpringEventGranted
// does, once every item in the event has actually been granted. A failed or
// abandoned attempt (see STALE_PENDING) can be reclaimed by a later
// redelivery instead of the event being silently treated as done.
export async function claimFastSpringEventForGrant(eventId: string): Promise<FastSpringEventClaim> {
  await ensureSchema();

  const inserted = await getPool().query(
    `INSERT INTO fastspring_processed_events (event_id, status) VALUES ($1, 'pending') ON CONFLICT (event_id) DO NOTHING`,
    [eventId]
  );
  if ((inserted.rowCount ?? 0) > 0) {
    return 'grant';
  }

  const reclaimed = await getPool().query(
    `UPDATE fastspring_processed_events SET status = 'pending', processed_at = now()
     WHERE event_id = $1
       AND (status = 'failed' OR (status = 'pending' AND processed_at < now() - ${STALE_PENDING}))`,
    [eventId]
  );
  if ((reclaimed.rowCount ?? 0) > 0) {
    return 'grant';
  }

  const existing = await getPool().query<{ status: string }>(
    `SELECT status FROM fastspring_processed_events WHERE event_id = $1`,
    [eventId]
  );
  return existing.rows[0]?.status === 'granted' ? 'already_granted' : 'already_pending';
}

export async function markFastSpringEventGranted(eventId: string): Promise<void> {
  await ensureSchema();
  await getPool().query(
    `UPDATE fastspring_processed_events SET status = 'granted', processed_at = now() WHERE event_id = $1`,
    [eventId]
  );
}

export async function markFastSpringEventFailed(eventId: string): Promise<void> {
  await ensureSchema();
  await getPool().query(
    `UPDATE fastspring_processed_events SET status = 'failed', processed_at = now() WHERE event_id = $1`,
    [eventId]
  );
}

// ---- Apple External Purchase Link (iOS) ----

export async function recordExternalPurchaseTap(
  playerId: string,
  token: string,
  tokenType: string,
  productId: string,
  purchaseAttemptId: string | null = null
) {
  await ensureAppleSchema();

  const id = crypto.randomUUID();
  const result = await getPool().query(
    `INSERT INTO apple_external_purchase_taps (id, player_id, token, token_type, product_id, purchase_attempt_id)
     VALUES ($1, $2, $3, $4, $5, $6)
     RETURNING id, tapped_at`,
    [id, playerId, token, tokenType, productId, purchaseAttemptId]
  );

  return result.rows[0];
}

// Matches a completed FastSpring order back to the tap that started it, using
// the Apple external purchase token as the correlation key (threaded through
// FastSpring's own tags mechanism — see encode.ts and webhook.ts). Returns
// null when no tap is found for that token, which is expected for any order
// that isn't part of the Apple External Purchase Link flow, not an error.
export async function matchTapToOrder(
  token: string,
  orderReference: string,
  orderCompletedAt: Date,
  total: number,
  tax: number,
  currency: string,
  taxCountryAlpha3: string | null
) {
  await ensureAppleSchema();

  const existing = await getPool().query(
    `SELECT id, tapped_at FROM apple_external_purchase_taps WHERE token = $1`,
    [token]
  );

  if (existing.rows.length === 0) {
    return null;
  }

  const { id, tapped_at } = existing.rows[0];
  const sevenDaysMs = 7 * 24 * 60 * 60 * 1000;
  const withinCommissionWindow = orderCompletedAt.getTime() - new Date(tapped_at).getTime() <= sevenDaysMs;

  await getPool().query(
    `UPDATE apple_external_purchase_taps
     SET order_reference = $1, order_completed_at = $2, within_commission_window = $3,
         order_total = $4, order_tax = $5, order_currency = $6, order_tax_country = $7
     WHERE id = $8`,
    [orderReference, orderCompletedAt, withinCommissionWindow, total, tax, currency, taxCountryAlpha3, id]
  );

  return { id, withinCommissionWindow };
}

// Reads back every tap whose order has been matched (order_reference is set)
// but hasn't been sent to Apple yet (reported_at is still null) — this is
// exactly the queue the next build step (Apple Reporting) needs to send in
// its monthly batch. Also returns unmatched taps older than a grace period,
// since Apple requires reporting tokens that never converted to a sale too.
export async function getUnreportedTaps() {
  await ensureAppleSchema();

  const result = await getPool().query(
    `SELECT * FROM apple_external_purchase_taps WHERE reported_at IS NULL ORDER BY tapped_at ASC`
  );
  return result.rows;
}

export async function markTapReported(id: string) {
  await ensureAppleSchema();
  await getPool().query(
    `UPDATE apple_external_purchase_taps SET reported_at = now() WHERE id = $1`,
    [id]
  );
}
