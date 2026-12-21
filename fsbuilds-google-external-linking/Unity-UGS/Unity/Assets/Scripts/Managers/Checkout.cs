using System;
using System.Text;
using System.Threading.Tasks;
using Providers;
using UnityEngine;
using UnityEngine.Networking;
using Utils;

namespace Managers
{
    /// <summary>
    /// The FastSpring side of a purchase, identical whichever Google program steered
    /// the player. The backend (/encode) signs the checkout payload for the player
    /// and tags the order with Google's steering token, if there is one, and this
    /// builds the store URL from the result and opens it.
    ///
    /// The tag is the whole hand-off: the order carries Google's token, and the
    /// FastSpring order.completed webhook (webhook.ts) reports the sale to Google,
    /// and any refund later, with no further involvement from the app.
    /// </summary>
    internal sealed class Checkout : ICheckout
    {
        const int k_EncodeAttempts = 3;
        const int k_EncodeRetryDelayMs = 1000;
        const int k_EncodeTimeoutSeconds = 20;
        const int k_LinkFollowedAttempts = 2;

        readonly StoreConfig m_Config;

        internal Checkout(StoreConfig config)
        {
            m_Config = config;
        }

        public string PreviewUrl(string productId) => $"{m_Config.storeBaseUrl}?product={productId}";

        public Task<string> PrepareUrlAsync(string productId, SteeringToken? token) =>
            PrepareUrlCoreAsync(productId, token, null, null);

        public Task<string> PrepareAppleUrlAsync(string productId, string[] externalPurchaseTokens, string[] externalPurchaseTokenTypes) =>
            PrepareUrlCoreAsync(productId, null, externalPurchaseTokens, externalPurchaseTokenTypes);

        async Task<string> PrepareUrlCoreAsync(
            string productId, SteeringToken? token, string[] externalPurchaseTokens, string[] externalPurchaseTokenTypes)
        {
            // Google's token is single-use and must never be cached or reused. A
            // transient failure here used to burn it for nothing and silently abort
            // the whole purchase with just a log line, so a short retry means that
            // only happens for a genuinely failing backend, not a one-off network blip.
            var response = await EncodeWithRetryAsync(productId, token, externalPurchaseTokens, externalPurchaseTokenTypes);
            if (response is not { success: true }) return null;

            return $"{m_Config.storeBaseUrl}?" +
                $"product={productId}&" +
                $"securePayload={UnityWebRequest.EscapeURL(response.securePayload)}&" +
                $"secureKey={UnityWebRequest.EscapeURL(response.secureKey)}&" +
                $"returnUrl={m_Config.returnUrl}";
        }

        public void Open(string url)
        {
            IShopProvider shopProvider;
#if UNITY_EDITOR
            shopProvider = new WebController();
#elif UNITY_ANDROID
            // Every Google program's checkout opens in the app's own window: alternative
            // billing has to happen inside the app (Google's EEA alternative billing page:
            // "Only offer alternative billing systems within the app"), and External
            // Content Links allows purchase links to open "in a webview" (Play Console
            // Help, answer 16470497).
            shopProvider = new WebViewProvider();
#elif IOS_SIMULATOR || IOS_DEVICE
            shopProvider = new SafariWebViewController();
#else
            shopProvider = new WebController();
#endif
            shopProvider.OpenStore(url);
        }

        public async Task RecordExternalPurchaseTapAsync(string token, string tokenType, string productId, string purchaseAttemptId)
        {
            try
            {
                var unityAccessToken = AuthManager.Instance.AccessToken;
                if (string.IsNullOrEmpty(unityAccessToken))
                {
                    Debug.LogWarning("[Checkout] No Unity access token, so the external purchase tap was not recorded.");
                    return;
                }

                var json = JsonUtility.ToJson(new ExternalPurchaseTapRequest
                {
                    externalPurchaseToken = token,
                    externalPurchaseTokenType = tokenType,
                    productId = productId,
                    purchaseAttemptId = purchaseAttemptId
                });

                using var request = new UnityWebRequest($"{StoreConfig.BackendBaseUrl}/recordExternalPurchaseTap", "POST");
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", unityAccessToken);
                request.timeout = k_EncodeTimeoutSeconds;

                var operation = request.SendWebRequest();
                while (!operation.isDone)
                    await Task.Yield();

                if (request.result != UnityWebRequest.Result.Success)
                    Debug.LogWarning($"[Checkout] Failed to record the external purchase tap: {request.error}");
                else
                    Debug.Log($"[Checkout] External purchase tap recorded: {request.downloadHandler.text}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Checkout] Error recording the external purchase tap: {ex.Message}");
            }
        }

        public async Task RecordLinkFollowedAsync(SteeringToken token)
        {
            // External Content Links records its click in /encode, which runs when the
            // player taps the link. Billing Choice can't: its checkout is prepared before
            // the choice screen, when the player may still pick Google Play Billing.
            if (token.Program != SteeringProgram.BillingChoice) return;

            try
            {
                var unityAccessToken = AuthManager.Instance.AccessToken;
                if (string.IsNullOrEmpty(unityAccessToken))
                {
                    Debug.LogWarning("[Checkout] Unity access token is missing, so the link click was not recorded.");
                    return;
                }

                var baseUrl = string.IsNullOrEmpty(m_Config.backendBaseUrl)
                    ? StoreConfig.BackendBaseUrl
                    : m_Config.backendBaseUrl.TrimEnd('/');
                var json = JsonUtility.ToJson(new LinkFollowedRequest { googleBillingChoiceTransactionToken = token.Value });

                for (var attempt = 1; attempt <= k_LinkFollowedAttempts; attempt++)
                {
                    using var request = new UnityWebRequest($"{baseUrl}/linkFollowed", "POST");
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.SetRequestHeader("Authorization", unityAccessToken);
                    request.timeout = k_EncodeTimeoutSeconds;

                    var operation = request.SendWebRequest();
                    while (!operation.isDone)
                        await Task.Yield();

                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        Debug.Log("[Checkout] Recorded the link click.");
                        return;
                    }

                    Debug.LogWarning($"[Checkout] Recording the link click failed (attempt {attempt}): {request.error}");
                    if (attempt < k_LinkFollowedAttempts) await Task.Delay(k_EncodeRetryDelayMs);
                }
            }
            catch (Exception e)
            {
                // Best effort: the purchase must not depend on this.
                Debug.LogException(e);
            }
        }

        async Task<EncodedPayloadResponse> EncodeWithRetryAsync(
            string productId, SteeringToken? token, string[] externalPurchaseTokens, string[] externalPurchaseTokenTypes)
        {
            for (var attempt = 1; attempt <= k_EncodeAttempts; attempt++)
            {
                var response = await EncodeAsync(productId, token, externalPurchaseTokens, externalPurchaseTokenTypes);
                if (response is { success: true }) return response;

                if (attempt < k_EncodeAttempts) await Task.Delay(k_EncodeRetryDelayMs);
            }

            return null;
        }

        async Task<EncodedPayloadResponse> EncodeAsync(
            string productId, SteeringToken? token, string[] externalPurchaseTokens, string[] externalPurchaseTokenTypes)
        {
            var unityAccessToken = AuthManager.Instance.AccessToken;
            if (string.IsNullOrEmpty(unityAccessToken))
            {
                Debug.LogError("[Checkout] Unity access token is missing.");
                return null;
            }

            var body = new ProductRequest
            {
                product = productId,
                externalPurchaseTokens = externalPurchaseTokens,
                externalPurchaseTokenTypes = externalPurchaseTokenTypes
            };
            if (token.HasValue)
            {
                // /encode tags whichever of these is set onto the FastSpring order, and
                // the order.completed webhook reports the sale to Google for that program.
                switch (token.Value.Program)
                {
                    case SteeringProgram.ExternalContentLink:
                        body.googleExternalTransactionToken = token.Value.Value;
                        break;
                    case SteeringProgram.AlternativeBilling:
                        body.googleAlternativeBillingTransactionToken = token.Value.Value;
                        break;
                    case SteeringProgram.BillingChoice:
                        body.googleBillingChoiceTransactionToken = token.Value.Value;
                        break;
                }
            }

            using var request = new UnityWebRequest(m_Config.purchaseCreatorEndpoint, "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", unityAccessToken);
            request.timeout = k_EncodeTimeoutSeconds;

            var operation = request.SendWebRequest();
            while (!operation.isDone)
                await Task.Yield();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[Checkout] Encode request failed: {request.error}");
                return null;
            }

            Debug.Log("[Checkout] Encode response received.");
            return JsonUtility.FromJson<EncodedPayloadResponse>(request.downloadHandler.text);
        }

        [Serializable]
        class ProductRequest
        {
            public string product;
            public string googleExternalTransactionToken;
            public string googleAlternativeBillingTransactionToken;
            public string googleBillingChoiceTransactionToken;
            // iOS: Apple's External Purchase tokens, which /encode tags onto the order.
            public string[] externalPurchaseTokens;
            public string[] externalPurchaseTokenTypes;
        }

        [Serializable]
        class ExternalPurchaseTapRequest
        {
            public string externalPurchaseToken;
            public string externalPurchaseTokenType;
            public string purchaseAttemptId;
            public string productId;
        }

        [Serializable]
        class LinkFollowedRequest
        {
            public string googleBillingChoiceTransactionToken;
        }

        [Serializable]
        class EncodedPayloadResponse
        {
            public bool success;
            public string securePayload;
            public string secureKey;
        }
    }
}
