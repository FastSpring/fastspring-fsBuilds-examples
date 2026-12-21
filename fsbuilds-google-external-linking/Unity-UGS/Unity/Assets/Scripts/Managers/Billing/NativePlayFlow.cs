#if UNITY_ANDROID && !UNITY_EDITOR
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// The native Google Play Buy button, and where a player no Google program
    /// covers ends up: Google Play Billing with no program enabled. Also answers
    /// which country Google Play considers the player to be in (BillingClient
    /// getBillingConfigAsync), which is what decides what the shop shows
    /// (see StoreRegion). That needs no program enrollment and shows no dialog.
    ///
    /// Google notes the country "can change and should not be cached", so callers
    /// ask again rather than remember it.
    /// </summary>
    internal sealed class NativePlayFlow : PurchaseFlow
    {
        const int k_PurchaseConnectTimeoutMs = 30000;
        const int k_CountryConnectTimeoutMs = 15000;
        const int k_CountryTimeoutMs = 10000;

        readonly PlayBillingClient m_Client = new();

        internal override void PumpMainThreadCallbacks() => m_Client.PumpMainThreadCallbacks();

        public override void Dispose() => m_Client.Dispose();

        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            if (!await m_Client.EnsureConnectedAsync(k_PurchaseConnectTimeoutMs))
            {
                Debug.LogWarning("[NativePlayFlow] Couldn't connect to Google Play to start the purchase.");
                return PurchaseOutcome.Failed;
            }

            using var productDetails = await PlayPurchase.FindProductAsync(m_Client, request.PlayProductId);
            if (productDetails == null) return PurchaseOutcome.Failed;

            // No timeout: the player may take a while in Google's purchase dialog.
            var purchaseResult = new TaskCompletionSource<(GoogleBillingResponseCode code, AndroidJavaObject purchase)>();
            m_Client.LaunchPurchaseFlow(
                productDetails,
                (code, purchase) => purchaseResult.TrySetResult((code, purchase)),
                code => purchaseResult.TrySetResult((code, null)));
            var (response, purchaseObject) = await purchaseResult.Task;
            if (purchaseObject == null)
            {
                Debug.LogWarning($"[NativePlayFlow] Play purchase ended without a purchase. Response: {response}" +
                    (response == GoogleBillingResponseCode.UserCanceled ? " (the player backed out)" : ""));
                return response == GoogleBillingResponseCode.UserCanceled ? PurchaseOutcome.None : PurchaseOutcome.Failed;
            }

            return await PlayPurchase.GrantAndConsumeAsync(request.PlayProductId, purchaseObject, m_Client);
        }

        /// <summary>
        /// The player's Google Play country (ISO-3166-1 alpha2, e.g. "US", "GB"), or
        /// null if Google can't be reached.
        /// </summary>
        internal async Task<string> GetPlayCountryAsync()
        {
            if (!await m_Client.EnsureConnectedAsync(k_CountryConnectTimeoutMs))
            {
                Debug.LogWarning("[NativePlayFlow] Couldn't connect to Google Play to read the store country.");
                return null;
            }

            var (completed, result) = await WithTimeoutAsync(m_Client.GetCountryAsync(), k_CountryTimeoutMs);
            if (!completed)
            {
                Debug.LogWarning("[NativePlayFlow] Timed out asking Google Play for the store country.");
                return null;
            }

            if (result.code != GoogleBillingResponseCode.Ok)
            {
                Debug.LogWarning($"[NativePlayFlow] Couldn't read the store country. Response: {result.code}");
                return null;
            }

            return string.IsNullOrEmpty(result.country) ? null : result.country.ToUpperInvariant();
        }
    }
}
#endif
