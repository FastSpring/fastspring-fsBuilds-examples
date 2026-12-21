#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// Google's user choice billing (Ireland here). launchBillingFlow shows Google's own choice
    /// screen: Google Play beside the app's FastSpring checkout. Picking Google
    /// Play pays through Google and is granted and consumed like the native
    /// purchase. Picking FastSpring opens the checkout in the app, and the
    /// checkout's return and the FastSpring webhook finish it (the sale is
    /// reported to Google from the webhook).
    ///
    /// Requires the app to be enrolled for "User choice billing" for the player's
    /// country in Play Console, and not enrolled in External Offers, which excludes
    /// it. Otherwise Google shows its standard purchase screen with no choice.
    /// </summary>
    internal sealed class UserChoiceFlow : PurchaseFlow
    {
        const int k_ConnectTimeoutMs = 30000;

        readonly PlayBillingClient m_Client;

        // Set while a purchase is waiting; the client calls it when the player picks
        // the developer's own checkout.
        Action<string> m_OnAlternativeSelected;

        internal UserChoiceFlow()
        {
            m_Client = new PlayBillingClient(token => m_OnAlternativeSelected?.Invoke(token));
        }

        internal override void PumpMainThreadCallbacks() => m_Client.PumpMainThreadCallbacks();

        public override void Dispose() => m_Client.Dispose();

        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            if (!await m_Client.EnsureConnectedAsync(k_ConnectTimeoutMs))
            {
                Debug.LogWarning("[UserChoiceFlow] Couldn't connect to Google Play to start the purchase.");
                return PurchaseOutcome.Failed;
            }

            using var productDetails = await PlayPurchase.FindProductAsync(m_Client, request.PlayProductId);
            if (productDetails == null) return PurchaseOutcome.Failed;

            // Whichever happens first wins: the player picks FastSpring (the user
            // choice listener fires) or finishes with Google (the purchase listener
            // fires). No timeout: the player may take a while on Google's screen.
            var outcome = new TaskCompletionSource<(string alternativeToken, GoogleBillingResponseCode code, AndroidJavaObject purchase)>();
            m_OnAlternativeSelected = token => outcome.TrySetResult((token, default, null));

            string alternativeToken;
            GoogleBillingResponseCode outcomeCode;
            AndroidJavaObject purchaseObject;
            try
            {
                m_Client.LaunchPurchaseFlow(
                    productDetails,
                    (code, purchase) =>
                    {
                        if (!outcome.TrySetResult((null, code, purchase))) purchase?.Dispose();
                    },
                    code => outcome.TrySetResult((null, code, null)));
                (alternativeToken, outcomeCode, purchaseObject) = await outcome.Task;
            }
            finally
            {
                m_OnAlternativeSelected = null;
            }

            if (!string.IsNullOrEmpty(alternativeToken))
            {
                Debug.Log("[UserChoiceFlow] The player chose the FastSpring checkout.");
                var steeringToken = new SteeringToken(SteeringProgram.AlternativeBilling, alternativeToken);
                return await checkout.OpenInAppAsync(request.ProductId, steeringToken)
                    ? PurchaseOutcome.ExternalCheckoutOpened
                    : PurchaseOutcome.Failed;
            }

            if (purchaseObject == null)
            {
                Debug.LogWarning($"[UserChoiceFlow] Purchase ended without a purchase. Response: {outcomeCode}" +
                    (outcomeCode == GoogleBillingResponseCode.UserCanceled ? " (the player backed out)" : ""));
                return outcomeCode == GoogleBillingResponseCode.UserCanceled ? PurchaseOutcome.None : PurchaseOutcome.Failed;
            }

            return await PlayPurchase.GrantAndConsumeAsync(request.PlayProductId, purchaseObject, m_Client);
        }
    }
}
#endif
