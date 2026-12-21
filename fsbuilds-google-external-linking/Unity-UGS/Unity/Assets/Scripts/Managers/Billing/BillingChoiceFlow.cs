#if UNITY_ANDROID && !UNITY_EDITOR
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// Billing Choice, the UK, Australia and Japan purchase. It checks eligibility,
    /// generates the reporting token, queries the product and shows Google's choice
    /// screen, then handles both outcomes: the external link (opens the FastSpring
    /// checkout, reported from the webhook) and Google Play Billing (granted by
    /// /validateGooglePurchase, then consumed). Verified on a device in all three
    /// countries. A player Google says is not in the program buys through Google
    /// Play instead (that fallback is new and not yet run on a device).
    ///
    /// Unlike user choice billing, Billing Choice needs the checkout URL before the
    /// choice screen is shown (it is handed to Google as the link behind the
    /// FastSpring option), so the token is generated first, sent to /encode to be
    /// tagged onto the order, and only then is the screen launched.
    /// </summary>
    internal sealed class BillingChoiceFlow : PurchaseFlow
    {
        const int k_ConnectTimeoutMs = 30000;
        const int k_CallTimeoutMs = 20000;

        readonly BillingChoiceClient m_Client = new();

        // Where a player Billing Choice doesn't apply to goes: a plain Google Play purchase.
        readonly PurchaseFlow m_NativeFallback;

        internal BillingChoiceFlow(PurchaseFlow nativeFallback)
        {
            m_NativeFallback = nativeFallback;
        }

        internal override void PumpMainThreadCallbacks() => m_Client.PumpMainThreadCallbacks();

        public override void Dispose() => m_Client.Dispose();

        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            if (!await m_Client.EnsureConnectedAsync(k_ConnectTimeoutMs))
            {
                Debug.LogWarning("[BillingChoiceFlow] The Billing Choice client didn't connect to Google Play (it failed or timed out).");
                return PurchaseOutcome.Failed;
            }

            var availabilityResult = new TaskCompletionSource<GoogleBillingResponseCode>();
            m_Client.IsBillingChoiceAvailableAsync(code => availabilityResult.TrySetResult(code));
            var (availabilityDone, availability) = await WithTimeoutAsync(availabilityResult.Task, k_CallTimeoutMs);
            if (!availabilityDone)
            {
                Debug.LogWarning("[BillingChoiceFlow] Timed out waiting for Google Play to answer the Billing Choice availability check.");
                return PurchaseOutcome.Failed;
            }

            if (availability != GoogleBillingResponseCode.Ok)
            {
                if (ProgramCheck.FromAvailability(availability) == ProgramOutcome.NotEligible)
                {
                    Debug.Log($"[BillingChoiceFlow] \"{request.ProductId}\": Billing Choice doesn't apply to this player ({availability}) — using Google Play Billing.");
                    return await m_NativeFallback.PurchaseAsync(request, checkout);
                }

                Debug.LogWarning($"[BillingChoiceFlow] Billing Choice check failed. Response: {availability}");
                return PurchaseOutcome.Failed;
            }

            var (productDone, productDetails) = await WithTimeoutAsync(m_Client.QueryProductDetailsAsync(request.PlayProductId), k_CallTimeoutMs);
            if (!productDone)
            {
                Debug.LogWarning($"[BillingChoiceFlow] Timed out waiting for Google Play to return product \"{request.PlayProductId}\".");
                return PurchaseOutcome.Failed;
            }

            using (productDetails)
            {
                if (productDetails == null)
                {
                    Debug.LogWarning($"[BillingChoiceFlow] Product \"{request.PlayProductId}\" not found or failed to fetch — check it exists and is available in this account's country in Play Console.");
                    return PurchaseOutcome.Failed;
                }

                var tokenResult = new TaskCompletionSource<(GoogleBillingResponseCode code, string token)>();
                m_Client.CreateExternalLinkReportingTokenAsync((code, createdToken) => tokenResult.TrySetResult((code, createdToken)));
                var (tokenDone, tokenResponse) = await WithTimeoutAsync(tokenResult.Task, k_CallTimeoutMs);
                if (!tokenDone)
                {
                    Debug.LogWarning("[BillingChoiceFlow] Timed out waiting for Google Play to create the Billing Choice reporting token.");
                    return PurchaseOutcome.Failed;
                }

                if (tokenResponse.code != GoogleBillingResponseCode.Ok || string.IsNullOrEmpty(tokenResponse.token))
                {
                    Debug.LogWarning($"[BillingChoiceFlow] Failed to create Billing Choice reporting token. Response: {tokenResponse.code}");
                    return PurchaseOutcome.Failed;
                }

                var token = tokenResponse.token;
                Debug.Log("[BillingChoiceFlow] Billing Choice token generated.");

                var storeUrl = await checkout.PrepareUrlAsync(request.ProductId, new SteeringToken(SteeringProgram.BillingChoice, token));
                if (string.IsNullOrEmpty(storeUrl))
                {
                    Debug.LogWarning("[BillingChoiceFlow] Could not build the store URL (the /encode step failed) — not launching the choice screen, since the external-link option would have nothing to open.");
                    return PurchaseOutcome.Failed;
                }

                return await ShowChoiceScreenAsync(request, checkout, productDetails, storeUrl, token);
            }
        }

        // No timeout: a real player may take a while to decide, and every outcome
        // (link, purchase, back out, launch failure) completes the task, so no
        // branch can wait forever.
        async Task<PurchaseOutcome> ShowChoiceScreenAsync(
            PurchaseRequest request, ICheckout checkout, AndroidJavaObject productDetails, string storeUrl, string token)
        {
            var outcome = new TaskCompletionSource<PurchaseOutcome>();

            m_Client.LaunchChoiceScreen(
                productDetails,
                storeUrl,
                token,
                onUserSelectedExternalLink: (selectedToken, selectedLinkUri) =>
                {
                    Debug.Log($"[BillingChoiceFlow] The player chose the FastSpring checkout. Token matches: {selectedToken == token}.");

                    // Following the link starts the 24-hour window Google's fee covers.
                    // Recorded here, not in /encode, because the checkout was prepared
                    // before the player picked it. Best effort and not awaited: it never
                    // throws, and the order made in this checkout is reported from its
                    // own tag whatever happens.
                    _ = checkout.RecordLinkFollowedAsync(new SteeringToken(SteeringProgram.BillingChoice, token));

                    // CALLER_WILL_LAUNCH_LINK means Play hands the link back and the
                    // app opens it; Play doesn't. Falls back to the URL we built if
                    // the details come back without one (Google's PBL 9.0 notes say
                    // getLinkUri can be null/empty in some external-payments cases;
                    // unconfirmed for Billing Choice on 8.3.0, so don't depend on it).
                    //
                    // Opens in the app's own web view, like the other programs'
                    // checkouts. Neither of Google's billing choice pages (Play
                    // Console Help answer 17161464, developer guide billingchoice)
                    // says how the link must open, so this rests on their silence,
                    // not on an explicit allowance.
                    var urlToOpen = string.IsNullOrEmpty(selectedLinkUri) ? storeUrl : selectedLinkUri;
                    try
                    {
                        checkout.Open(urlToOpen);
                        outcome.TrySetResult(PurchaseOutcome.ExternalCheckoutOpened);
                    }
                    catch (System.Exception e)
                    {
                        // Without this the flow would wait here forever.
                        Debug.LogException(e);
                        outcome.TrySetResult(PurchaseOutcome.Failed);
                    }
                },
                onPurchaseResult: async (code, purchase) =>
                {
                    // Every non-external outcome lands here, not just a successful
                    // purchase: notably UserCanceled when the player backs out of the
                    // choice screen or Google's purchase dialog.
                    if (purchase == null)
                    {
                        Debug.LogWarning($"[BillingChoiceFlow] The choice screen ended without a purchase. Response: {code}" +
                            (code == GoogleBillingResponseCode.UserCanceled ? " (the player backed out)" : ""));
                        outcome.TrySetResult(code == GoogleBillingResponseCode.UserCanceled ? PurchaseOutcome.None : PurchaseOutcome.Failed);
                        return;
                    }

                    // This lambda is async void, so an exception here would be lost
                    // and the flow would never finish.
                    try
                    {
                        outcome.TrySetResult(await PlayPurchase.GrantAndConsumeAsync(request.PlayProductId, purchase, m_Client));
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogException(e);
                        outcome.TrySetResult(PurchaseOutcome.Failed);
                    }
                },
                onLaunchFailed: code =>
                {
                    Debug.LogWarning($"[BillingChoiceFlow] Failed to launch the Billing Choice screen. Response: {code}");
                    outcome.TrySetResult(PurchaseOutcome.Failed);
                });

            return await outcome.Task;
        }
    }
}
#endif
