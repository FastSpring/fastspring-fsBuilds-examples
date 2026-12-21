#if UNITY_ANDROID && !UNITY_EDITOR
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// Alternative billing without user choice: Google's information screen, then the
    /// FastSpring checkout in the app's own window, tagged with Google's one-time token.
    /// Google Play Billing isn't offered beside it, so the player pays through FastSpring
    /// only. The app uses it in the countries StoreRegion lists for it (the EEA except
    /// Ireland here, to show this program next to the others). Which countries use which
    /// program is the developer's choice, and Google allows one program per country.
    ///
    /// A player Google says is not in the program (the country isn't enrolled for it, or
    /// this device's Play Store can't do it) buys through Google Play instead, never through
    /// the web store. Google's guide order: availability, information dialog (every time,
    /// before the flow), token.
    /// </summary>
    internal sealed class AlternativeBillingOnlyFlow : PurchaseFlow
    {
        const int k_ConnectTimeoutMs = 15000;
        const int k_CallTimeoutMs = 20000;

        readonly AlternativeBillingClient m_Client = new();

        // Where a player the program doesn't apply to goes: a plain Google Play purchase.
        readonly PurchaseFlow m_NativeFallback;

        internal AlternativeBillingOnlyFlow(PurchaseFlow nativeFallback)
        {
            m_NativeFallback = nativeFallback;
        }

        internal override void PumpMainThreadCallbacks() => m_Client.PumpMainThreadCallbacks();

        public override void Dispose() => m_Client.Dispose();

        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            var result = await GetTokenAsync();

            switch (result.Outcome)
            {
                case ProgramOutcome.Ok:
                    return await checkout.OpenInAppAsync(request.ProductId, new SteeringToken(SteeringProgram.AlternativeBilling, result.Token))
                        ? PurchaseOutcome.ExternalCheckoutOpened
                        : PurchaseOutcome.Failed;

                case ProgramOutcome.NotEligible:
                    Debug.Log($"[AlternativeBillingOnlyFlow] \"{request.ProductId}\": alternative billing doesn't apply to this player — using Google Play Billing instead of the web store.");
                    return await m_NativeFallback.PurchaseAsync(request, checkout);

                case ProgramOutcome.UserCanceled:
                    return PurchaseOutcome.None;

                default:
                    Debug.LogWarning($"[AlternativeBillingOnlyFlow] \"{request.ProductId}\": no purchase started (Google Play couldn't be reached). Not opening the web store.");
                    return PurchaseOutcome.Failed;
            }
        }

        // Connect, check eligibility, show Google's information dialog, then generate the
        // external transaction token. Unlike Content Links there is no link to launch: the
        // caller opens the FastSpring checkout inside the app.
        async Task<ProgramResult> GetTokenAsync()
        {
            if (!await m_Client.EnsureConnectedAsync(k_ConnectTimeoutMs))
            {
                Debug.LogWarning("[AlternativeBillingOnlyFlow] Failed to connect to Google Play Billing for alternative billing.");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            var availabilityResult = new TaskCompletionSource<GoogleBillingResponseCode>();
            m_Client.IsAvailableAsync(code => availabilityResult.TrySetResult(code));
            var (availabilityDone, availabilityResponse) = await WithTimeoutAsync(availabilityResult.Task, k_CallTimeoutMs);
            if (!availabilityDone)
            {
                Debug.LogWarning("[AlternativeBillingOnlyFlow] Timed out waiting for Google Play to answer the alternative billing availability check.");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            var availability = ProgramCheck.FromAvailability(availabilityResponse);
            if (availability != ProgramOutcome.Ok)
            {
                Debug.LogWarning($"[AlternativeBillingOnlyFlow] Alternative billing not available. Response: {availabilityResponse}");
                return new ProgramResult(availability);
            }

            // No timeout: the dialog waits on the player.
            var dialogResult = new TaskCompletionSource<GoogleBillingResponseCode>();
            m_Client.ShowInformationDialog(code => dialogResult.TrySetResult(code));
            var dialogResponse = await dialogResult.Task;
            if (dialogResponse != GoogleBillingResponseCode.Ok)
            {
                // USER_CANCELED means don't proceed; Google's guide says show the dialog again
                // the next time the user tries to purchase.
                Debug.LogWarning($"[AlternativeBillingOnlyFlow] Alternative billing information dialog did not complete. Response: {dialogResponse}");
                return new ProgramResult(dialogResponse == GoogleBillingResponseCode.UserCanceled
                    ? ProgramOutcome.UserCanceled
                    : ProgramOutcome.Failed);
            }

            var tokenResult = new TaskCompletionSource<(GoogleBillingResponseCode code, string token)>();
            m_Client.CreateReportingTokenAsync((code, created) => tokenResult.TrySetResult((code, created)));
            var (tokenDone, tokenAnswer) = await WithTimeoutAsync(tokenResult.Task, k_CallTimeoutMs);
            if (!tokenDone)
            {
                Debug.LogWarning("[AlternativeBillingOnlyFlow] Timed out waiting for Google Play to create the alternative billing reporting token.");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            var (tokenResponse, token) = tokenAnswer;
            if (tokenResponse != GoogleBillingResponseCode.Ok || string.IsNullOrEmpty(token))
            {
                Debug.LogError($"[AlternativeBillingOnlyFlow] Failed to create alternative billing reporting token. Response: {tokenResponse}");
                return new ProgramResult(ProgramOutcome.Failed);
            }

            Debug.Log("[AlternativeBillingOnlyFlow] Alternative billing token generated.");
            return new ProgramResult(ProgramOutcome.Ok, token);
        }
    }
}
#endif
