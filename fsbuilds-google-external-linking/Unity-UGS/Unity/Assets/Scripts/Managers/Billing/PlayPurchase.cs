#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Purchasing.Models;
using Utils;

namespace Managers
{
    /// <summary>
    /// What happens to a Google Play purchase after Google's dialog, the same for
    /// every program that can end in one (plain Google Play, user choice billing,
    /// Billing Choice): grant first, then consume.
    ///
    /// The backend verifies the purchase with Google and records its token, so
    /// repeating the call can't grant twice, and a failed consume can't leave a
    /// paid-for purchase with nothing granted. If the grant fails the purchase is
    /// left unconsumed (Google refunds an unacknowledged purchase after three days,
    /// and the next attempt will see "already owned"). Google's rule that a
    /// purchase be consumed, acknowledged or refunded applies whichever program it
    /// came through.
    /// </summary>
    internal static class PlayPurchase
    {
        // Long on purpose: this call grants what the player just paid for. If the
        // app gives up on a slow backend (a cold start, say) while the server still
        // finishes the grant, the purchase is left unconsumed and the next Buy of
        // that product fails as "already owned".
        const int k_ValidateTimeoutSeconds = 60;
        const int k_ConsumeTimeoutMs = 30000;
        const int k_PurchaseStatePurchased = 1; // Purchase.PurchaseState.PURCHASED
        const int k_PurchaseStatePending = 2; // Purchase.PurchaseState.PENDING

        [Serializable]
        class ValidateRequest
        {
            public string productId;
            public string purchaseToken;
        }

        /// <summary>
        /// Looks up the Play product, or null (with a log line saying where to look)
        /// if Google doesn't know it. The caller owns, and must dispose, the result.
        /// </summary>
        internal static async Task<AndroidJavaObject> FindProductAsync(BillingClientBase client, string playProductId)
        {
            var productDetails = await client.QueryProductDetailsAsync(playProductId);
            if (productDetails == null)
            {
                Debug.LogWarning($"[PlayPurchase] Play product \"{playProductId}\" wasn't found. Check it exists, is active, and is available in this account's country in Play Console.");
            }
            return productDetails;
        }

        /// <summary>
        /// Grants and consumes a purchase the player just made. Takes ownership of
        /// purchaseObject. Returns PlayPurchaseGranted once the backend has
        /// granted, PaymentPending while Google is still processing the payment, and Failed otherwise.
        /// </summary>
        internal static async Task<PurchaseOutcome> GrantAndConsumeAsync(string playProductId, AndroidJavaObject purchaseObject, BillingClientBase client)
        {
            string purchaseToken;
            int purchaseState;
            using (purchaseObject)
            {
                purchaseToken = purchaseObject.Call<string>("getPurchaseToken");
                purchaseState = purchaseObject.Call<int>("getPurchaseState");
            }

            if (purchaseState != k_PurchaseStatePurchased)
            {
                Debug.LogWarning($"[PlayPurchase] Purchase is in state {purchaseState}, not PURCHASED — nothing to grant yet.");
                return purchaseState == k_PurchaseStatePending ? PurchaseOutcome.PaymentPending : PurchaseOutcome.Failed;
            }

            if (!await ValidateWithBackendAsync(playProductId, purchaseToken))
            {
                Debug.LogError("[PlayPurchase] The backend didn't grant this purchase, so it was left unconsumed. Not consuming.");
                return PurchaseOutcome.Failed;
            }

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                // Bounded: nothing else would end a consume Google never answers, and
                // the shop's tap guard would hold until the app restarted.
                var (answered, consumeResult) = await PurchaseFlow.WithTimeoutAsync(client.ConsumeAsync(purchaseToken), k_ConsumeTimeoutMs);
                if (answered && consumeResult == GoogleBillingResponseCode.Ok)
                {
                    Debug.Log("[PlayPurchase] Purchase granted and consumed.");
                    return PurchaseOutcome.PlayPurchaseGranted;
                }

                Debug.LogWarning(answered
                    ? $"[PlayPurchase] Consume attempt {attempt} returned {consumeResult}."
                    : $"[PlayPurchase] Consume attempt {attempt} timed out.");
            }

            // Already granted (the backend recorded the token), so the player
            // has what they paid for; only the consume is outstanding.
            Debug.LogError("[PlayPurchase] Granted, but the purchase could not be consumed. It may show as already owned on the next attempt.");
            return PurchaseOutcome.PlayPurchaseGranted;
        }

        // /validateGooglePurchase (server.ts) re-verifies the purchase against
        // Google's own API before granting, and grants what the matching
        // FastSpring product grants.
        static async Task<bool> ValidateWithBackendAsync(string productId, string purchaseToken)
        {
            var accessToken = AuthManager.Instance?.AccessToken;
            if (string.IsNullOrEmpty(accessToken))
            {
                Debug.LogError("[PlayPurchase] No Unity access token — cannot validate purchase with backend.");
                return false;
            }

            var jsonBody = JsonUtility.ToJson(new ValidateRequest { productId = productId, purchaseToken = purchaseToken });

            using var request = new UnityWebRequest($"{StoreConfig.BackendBaseUrl}/validateGooglePurchase", "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", accessToken);
            request.timeout = k_ValidateTimeoutSeconds;

            await request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success && request.responseCode == 200)
            {
                Debug.Log($"[PlayPurchase] Purchase validated and granted: {request.downloadHandler.text}");
                return true;
            }

            // 202 means the backend is already processing this token; anything
            // else is a failure. Either way nothing was confirmed as granted.
            Debug.LogError($"[PlayPurchase] /validateGooglePurchase did not confirm the grant (HTTP {request.responseCode}): {request.error} — {request.downloadHandler?.text}");
            return false;
        }
    }
}
#endif
