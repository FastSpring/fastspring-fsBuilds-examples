#if UNITY_ANDROID && !UNITY_EDITOR
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// External Content Links, the US purchase: Google's information dialog, then the
    /// FastSpring checkout in the app's own window, tagged with Google's one-time token.
    /// It decides where the tap goes in one place, so no path can send an ineligible
    /// player to the web store:
    ///   the program clears this player             -> in-app checkout, with its token
    ///   the program says "not for this player"     -> Google Play Billing
    ///   the player backed out, or Google couldn't be reached -> nothing
    /// Google's Payments policy FAQ says an app may not lead users to a payment method
    /// other than Google Play's billing system unless one of the programs applies, so "no
    /// token" never means "open the web checkout anyway".
    /// </summary>
    internal sealed class ContentLinksFlow : PurchaseFlow
    {
        const int k_ConnectTimeoutMs = 10000;
        const int k_CallTimeoutMs = 20000;

        // Unity IAP's wrapper for External Content Links. It is hardcoded to
        // BillingProgram.EXTERNAL_CONTENT_LINK, which is why Billing Choice and the
        // alternative billing programs have their own clients.
        readonly UnityEngine.Purchasing.GoogleBilling.Models.ExternalBillingProgramClient m_Client;
        readonly BillingConnection m_Connection;

        // Where a player the program doesn't apply to goes: a plain Google Play purchase.
        readonly PurchaseFlow m_NativeFallback;

        internal ContentLinksFlow(PurchaseFlow nativeFallback)
        {
            m_NativeFallback = nativeFallback;
            m_Client = new UnityEngine.Purchasing.GoogleBilling.Models.ExternalBillingProgramClient();
            m_Connection = new BillingConnection(
                "content links client",
                done => m_Client.StartConnection(onConnected: () => done(true), onDisconnected: _ => done(false)));
        }

        public override void Dispose() => m_Client.EndConnection();

        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            // The token is fetched (and about to be tagged onto the order) before /encode
            // is called, not after: it has to already be in FastSpring's order tags for the
            // order.completed webhook to report the sale to Google (see webhook.ts). Google's
            // information dialog also needs a URL to show before the token is issued, and the
            // real one (with the encrypted payload) isn't built yet, so a provisional one
            // identifying the destination and product is used. The checkout always opens with
            // the real, complete URL regardless of what the dialog showed.
            var result = await GetTokenAsync(checkout.PreviewUrl(request.ProductId));

            switch (result.Outcome)
            {
                case ProgramOutcome.Ok:
                    // A transient failure here would burn Google's single-use token for nothing
                    // (it must never be cached or reused), which is why ICheckout.PrepareUrlAsync
                    // retries before giving up.
                    return await checkout.OpenInAppAsync(request.ProductId, new SteeringToken(SteeringProgram.ExternalContentLink, result.Token))
                        ? PurchaseOutcome.ExternalCheckoutOpened
                        : PurchaseOutcome.Failed;

                case ProgramOutcome.NotEligible:
                    // Whatever the shop showed from the player's store country, the web store is
                    // off the table, so they buy through Google Play instead.
                    Debug.Log($"[ContentLinksFlow] \"{request.ProductId}\": External Content Links doesn't apply to this player — using Google Play Billing instead of the web store.");
                    return await m_NativeFallback.PurchaseAsync(request, checkout);

                case ProgramOutcome.UserCanceled:
                    return PurchaseOutcome.None;

                default:
                    Debug.LogWarning($"[ContentLinksFlow] \"{request.ProductId}\": no purchase started (Google Play couldn't be reached). Not opening the web store.");
                    return PurchaseOutcome.Failed;
            }
        }

        /// <summary>
        /// Follows Google's External Content Links integration guide exactly:
        /// 1. Connect to Google Play Billing
        /// 2. Check user eligibility (isBillingProgramAvailableAsync)
        /// 3. Generate external transaction token (createBillingProgramReportingDetailsAsync)
        /// 4. Call launchExternalLink with CALLER_WILL_LAUNCH_LINK so Google shows
        ///    its information dialog, which is required for program compliance
        /// 5. Return the token only if all steps succeed
        /// </summary>
        async Task<ProgramResult> GetTokenAsync(string storeUrl)
        {
            // Step 1: Connect
            if (!await m_Connection.EnsureAsync(k_ConnectTimeoutMs))
            {
                Debug.LogWarning("[ContentLinksFlow] Failed to connect to Google Play Billing.");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            // Step 2: Check eligibility
            var (availabilityDone, availabilityResponse) = await WithTimeoutAsync(m_Client.IsBillingProgramAvailableAsync(), k_CallTimeoutMs);
            if (!availabilityDone)
            {
                Debug.LogWarning("[ContentLinksFlow] Timed out waiting for Google Play to answer the External Content Links availability check.");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            var availability = ProgramCheck.FromAvailability(availabilityResponse);
            if (availability != ProgramOutcome.Ok)
            {
                Debug.LogWarning($"[ContentLinksFlow] External content links not available. Response: {availabilityResponse}");
                return new ProgramResult(availability);
            }

            // Step 3: Generate token. Must be done immediately before linking out.
            var (reportingDone, reportingDetails) = await WithTimeoutAsync(m_Client.CreateBillingProgramReportingDetailsAsync(), k_CallTimeoutMs);
            if (!reportingDone)
            {
                Debug.LogWarning("[ContentLinksFlow] Timed out waiting for Google Play to create the reporting token.");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            if (reportingDetails.responseCode != GoogleBillingResponseCode.Ok)
            {
                Debug.LogError($"[ContentLinksFlow] Failed to create reporting details. Response: {reportingDetails.responseCode}");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            var token = reportingDetails.externalTransactionToken;
            Debug.Log("[ContentLinksFlow] Token generated.");

            // Step 4: launchExternalLink with CALLER_WILL_LAUNCH_LINK triggers
            // Google's required information dialog before we open the URL.
            var launchResponse = await m_Client.LaunchExternalLink(
                storeUrl,
                UnityEngine.Purchasing.GoogleBilling.Models.LinkType.LINK_TO_DIGITAL_CONTENT_OFFER,
                UnityEngine.Purchasing.GoogleBilling.Models.LaunchMode.CALLER_WILL_LAUNCH_LINK
            );

            if (launchResponse != GoogleBillingResponseCode.Ok)
            {
                Debug.LogWarning($"[ContentLinksFlow] LaunchExternalLink failed. Response: {launchResponse}");
                return new ProgramResult(launchResponse == GoogleBillingResponseCode.UserCanceled
                    ? ProgramOutcome.UserCanceled
                    : ProgramOutcome.Failed);
            }

            // Step 5: Google's dialog was shown, so the caller may now open the URL.
            return new ProgramResult(ProgramOutcome.Ok, token);
        }
    }
}
#endif
