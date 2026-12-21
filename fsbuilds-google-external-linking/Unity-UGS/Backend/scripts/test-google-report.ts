// Standalone test for Google's externalTransactions.create call — decouples
// "does Google accept this program's payload shape" from the full
// app+webhook pipeline. Mirrors app/utils/google.ts's reportTransactionToGoogle
// exactly (same endpoint, same request body construction, same auth), so a
// pass/fail here is a direct answer, not an approximation.
//
// Usage:
//   GOOGLE_SERVICE_ACCOUNT_JSON='<the full service account JSON>' \
//   npx ts-node scripts/test-google-report.ts --token <realExternalTransactionToken> [options]
//
// Required:
//   --token <token>            A real, unused externalTransactionToken from a
//                               live device (Play Billing's
//                               createBillingProgramReportingDetailsAsync). This
//                               cannot be fabricated — Google validates it
//                               server-side and single-use tokens can't be
//                               replayed, so each real run needs a fresh one.
//
// Optional (sensible test defaults if omitted):
//   --id <externalTransactionId>   Defaults to "test-<timestamp>"
//   --preTax <amount>              Defaults to 4.99
//   --tax <amount>                 Defaults to 0.40
//   --currency <code>              Defaults to USD
//   --regionCode <code>            Defaults to US — use the token's real
//                                   buyer country for --program billing_choice
//                                   (e.g. DE), since Google validates it
//                                   against the token's actual eligibility
//   --packageName <id>             Defaults to the GOOGLE_PACKAGE_NAME environment variable
//   --program <name>               external_content_link (default),
//                                   alternative_billing (EEA), or
//                                   billing_choice — decides which
//                                   program_details field (if any) is sent,
//                                   mirroring app/utils/google.ts exactly.
//                                   billing_choice currently sends none — see
//                                   that file's comment for why — so this is
//                                   exactly the call that answers whether
//                                   that hypothesis is right.
//
// Also requires GOOGLE_SERVICE_ACCOUNT_JSON in the environment (same variable
// the real backend uses) — either the raw JSON string, or set
// GOOGLE_SERVICE_ACCOUNT_JSON_PATH to a file containing it instead.

import { google } from 'googleapis';
import * as fs from 'fs';

function parseArgs(argv: string[]): Record<string, string> {
  const args: Record<string, string> = {};
  for (let i = 0; i < argv.length; i++) {
    if (argv[i].startsWith('--')) {
      const key = argv[i].slice(2);
      args[key] = argv[i + 1];
      i++;
    }
  }
  return args;
}

function toPriceMicros(amount: number): string {
  return String(Math.round(Number(amount) * 1_000_000));
}

async function main() {
  const args = parseArgs(process.argv.slice(2));

  if (!args.token) {
    console.error('Missing required --token <externalTransactionToken>.');
    console.error('This has to be a real, unused token from a live device — see the usage comment at the top of this script.');
    process.exit(1);
  }

  const packageName = args.packageName || process.env.GOOGLE_PACKAGE_NAME;
  if (!packageName) {
    throw new Error('Pass --packageName <id> or set GOOGLE_PACKAGE_NAME.');
  }
  const externalTransactionId = args.id || `test-${Date.now()}`;
  const preTaxAmount = Number(args.preTax ?? 4.99);
  const taxAmount = Number(args.tax ?? 0.40);
  const currency = args.currency || 'USD';
  const regionCode = args.regionCode || 'US';
  const completedAtMs = Date.now();
  const program = args.program || 'external_content_link';

  if (program !== 'external_content_link' && program !== 'alternative_billing' && program !== 'billing_choice') {
    console.error(`Unrecognized --program "${program}" — expected "external_content_link", "alternative_billing" or "billing_choice".`);
    process.exit(1);
  }

  let serviceAccountJsonRaw = process.env.GOOGLE_SERVICE_ACCOUNT_JSON;
  if (!serviceAccountJsonRaw && process.env.GOOGLE_SERVICE_ACCOUNT_JSON_PATH) {
    serviceAccountJsonRaw = fs.readFileSync(process.env.GOOGLE_SERVICE_ACCOUNT_JSON_PATH, 'utf8');
  }
  if (!serviceAccountJsonRaw) {
    console.error('Missing GOOGLE_SERVICE_ACCOUNT_JSON (or GOOGLE_SERVICE_ACCOUNT_JSON_PATH) in the environment.');
    process.exit(1);
  }

  const serviceAccountJson = JSON.parse(serviceAccountJsonRaw);
  const auth = new google.auth.GoogleAuth({
    credentials: serviceAccountJson,
    scopes: ['https://www.googleapis.com/auth/androidpublisher']
  });

  const client = await auth.getClient();
  const accessTokenResponse = await client.getAccessToken();
  const accessToken = accessTokenResponse?.token;
  if (!accessToken) {
    console.error('Failed to obtain a Google access token — check the service account JSON and its Play Console permissions.');
    process.exit(1);
  }

  // Identical construction to app/utils/google.ts's reportTransactionToGoogle
  // — keep these two in sync if either's request body ever changes.
  const requestBody: any = {
    originalPreTaxAmount: {
      priceMicros: toPriceMicros(preTaxAmount),
      currency
    },
    originalTaxAmount: {
      priceMicros: toPriceMicros(taxAmount),
      currency
    },
    transactionTime: new Date(completedAtMs).toISOString(),
    oneTimeTransaction: {
      externalTransactionToken: args.token
    },
    userTaxAddress: {
      regionCode
    }
  };

  if (program === 'external_content_link') {
    requestBody.externalContentLinkDetails = { linkType: 'LINK_TO_DIGITAL_CONTENT_OFFER' };
  }
  // alternative_billing: no program_details field, per Google's backend guide.
  // billing_choice: no program_details field. Verified on a device (UK, Australia and
  // Japan, November 2026): Google accepted the report. See app/utils/google.ts's comment.

  console.log(`--- Request (program: ${program}) ---`);
  console.log(`POST https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${packageName}/externalTransactions?externalTransactionId=${encodeURIComponent(externalTransactionId)}`);
  console.log(JSON.stringify(requestBody, null, 2));

  const response = await fetch(
    `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${packageName}/externalTransactions?externalTransactionId=${encodeURIComponent(externalTransactionId)}`,
    {
      method: 'POST',
      headers: {
        Authorization: `Bearer ${accessToken}`,
        'Content-Type': 'application/json'
      },
      body: JSON.stringify(requestBody)
    }
  );
  const data: any = await response.json();

  console.log('\n--- Response ---');
  console.log(`Status: ${response.status} ${response.ok ? '(OK)' : '(rejected)'}`);
  console.log(JSON.stringify(data, null, 2));

  if (response.ok) {
    console.log(`\nSuccess — the ${program} payload shape was accepted (transactionState: ${data?.transactionState}).`);
    if (program === 'billing_choice') {
      console.log('This confirms the no-program_details-field hypothesis in app/utils/google.ts — update that comment to say so.');
    }
  } else if (
    program === 'external_content_link' &&
    typeof data?.error?.message === 'string' &&
    data.error.message.includes('external_content_link_details must be set')
  ) {
    console.log('\nSame 400 as documented in README.md — still unresolved on Google\'s side for this app.');
  } else {
    console.log(`\nRejected for program "${program}" — read the message above before concluding anything (e.g. a missing program_details field, a wrong region for this token, or the account not being enrolled for this program).`);
  }
}

main().catch((err) => {
  console.error('Script failed:', err);
  process.exit(1);
});
