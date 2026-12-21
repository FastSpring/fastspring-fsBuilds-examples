#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// Bridge to Google Play Billing Library's Billing Choice APIs
    /// (BillingProgram.BILLING_CHOICE, DeveloperProvidedBillingListener,
    /// DeveloperBillingOptionParams). No version of Unity IAP (checked through
    /// 5.4.3, the latest published as of 2026-09) exposes these in C#: Unity's
    /// own ExternalBillingProgramClient wrapper is hardcoded to
    /// BillingProgram.EXTERNAL_CONTENT_LINK. This class uses the same
    /// AndroidJavaObject/AndroidJavaProxy technique, shared through
    /// BillingClientBase.
    ///
    /// Every constant and method signature below was verified against Google's
    /// API reference (developer.android.com/reference/com/android/billingclient/api/),
    /// not assumed.
    ///
    /// Covers both outcomes of the choice screen: the external-link branch
    /// (DeveloperProvidedBillingListener) and the "stayed on Google Play
    /// Billing" branch (product query, PurchasesUpdatedListener, consume), both
    /// routed through one launchBillingFlow call, per Google's Scenario 2A
    /// design (one choice screen presenting both options together, not two
    /// separate flows).
    /// </summary>
    internal class BillingChoiceClient : BillingClientBase
    {
        // BillingClient.BillingProgram constants — developer.android.com/reference/com/android/billingclient/api/BillingClient.BillingProgram
        const int k_BILLING_CHOICE = 5;

        // BillingProgramReportingDetailsParams.DeveloperBillingType — developer.android.com/reference/com/android/billingclient/api/BillingProgramReportingDetailsParams.DeveloperBillingType
        const int k_DEVELOPER_BILLING_TYPE_EXTERNAL_LINK = 2;

        // DeveloperBillingOptionParams.LaunchMode — developer.android.com/reference/com/android/billingclient/api/DeveloperBillingOptionParams.LaunchMode
        // CALLER_WILL_LAUNCH_LINK (not LAUNCH_IN_EXTERNAL_BROWSER_OR_APP) so the
        // external-link outcome opens in this app's own web view, like the other
        // programs' checkouts, instead of Play handing off to an external browser.
        const int k_LAUNCH_MODE_CALLER_WILL_LAUNCH_LINK = 2;

        const string k_EnableBillingProgramParamsClassName = "com.android.billingclient.api.EnableBillingProgramParams";
        const string k_BillingProgramReportingDetailsParamsClassName = "com.android.billingclient.api.BillingProgramReportingDetailsParams";
        const string k_DeveloperBillingOptionParamsClassName = "com.android.billingclient.api.DeveloperBillingOptionParams";
        const string k_BillingFlowParamsClassName = "com.android.billingclient.api.BillingFlowParams";
        const string k_ProductDetailsParamsClassName = "com.android.billingclient.api.BillingFlowParams$ProductDetailsParams";
        const string k_AndroidUriClassName = "android.net.Uri";
        const string k_DeveloperProvidedBillingListenerInterfaceName = "com.android.billingclient.api.DeveloperProvidedBillingListener";
        const string k_BillingProgramAvailabilityListenerInterfaceName = "com.android.billingclient.api.BillingProgramAvailabilityListener";
        const string k_BillingProgramReportingDetailsListenerInterfaceName = "com.android.billingclient.api.BillingProgramReportingDetailsListener";

        // Registered once, at BillingClient construction, and lives as long as the
        // client does. AndroidJavaProxy is not IDisposable, and the C# object is
        // held here so it can't be collected while Java still calls into it.
        readonly DeveloperProvidedBillingListenerProxy m_DeveloperBillingListener;

        // Set per launch by LaunchChoiceScreen. The DeveloperProvidedBillingListener
        // fires when the user picks the external-link option; the purchase result
        // (BillingClientBase.ExpectPurchaseResult) fires for everything else, a
        // real Google Play purchase but also the user backing out.
        Action<string, string> m_OnUserSelectedExternalLink;

        internal BillingChoiceClient()
        {
            m_DeveloperBillingListener = new DeveloperProvidedBillingListenerProxy(OnUserSelectedDeveloperBilling, Post);

            BuildClient(
                "BILLING_CHOICE enabled",
                builder =>
                {
                    using var enableParamsBuilder = new AndroidJavaClass(k_EnableBillingProgramParamsClassName)
                        .CallStatic<AndroidJavaObject>("newBuilder");
                    enableParamsBuilder.Call<AndroidJavaObject>("setBillingProgram", k_BILLING_CHOICE).Dispose();
                    enableParamsBuilder.Call<AndroidJavaObject>("setDeveloperProvidedBillingListener", m_DeveloperBillingListener).Dispose();
                    using var enableParams = enableParamsBuilder.Call<AndroidJavaObject>("build");
                    builder.Call<AndroidJavaObject>("enableBillingProgram", enableParams).Dispose();
                });
        }

        internal void IsBillingChoiceAvailableAsync(Action<GoogleBillingResponseCode> onResult)
        {
            var listener = new BillingProgramAvailabilityListenerProxy(
                billingResult =>
                {
                    LogIfNotOk("isBillingProgramAvailableAsync(BILLING_CHOICE)", billingResult);
                    onResult(ResponseCodeOf(billingResult));
                },
                Post
            );
            Client.Call("isBillingProgramAvailableAsync", k_BILLING_CHOICE, listener);
        }

        // The token must exist before building DeveloperBillingOptionParams:
        // Google's own docs for setExternalTransactionToken say it's "only
        // required when launching BillingProgram.BILLING_CHOICE with an
        // external link where the token is generated beforehand", so this is
        // called first, and the returned token goes to /encode (to be tagged
        // onto the FastSpring order) and into the store URL, before that URL
        // is handed to LaunchChoiceScreen below.
        internal void CreateExternalLinkReportingTokenAsync(Action<GoogleBillingResponseCode, string> onResult)
        {
            using var builder = new AndroidJavaClass(k_BillingProgramReportingDetailsParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            builder.Call<AndroidJavaObject>("setBillingProgram", k_BILLING_CHOICE).Dispose();
            builder.Call<AndroidJavaObject>("setDeveloperBillingType", k_DEVELOPER_BILLING_TYPE_EXTERNAL_LINK).Dispose();
            using var reportingParams = builder.Call<AndroidJavaObject>("build");

            var listener = new BillingProgramReportingDetailsListenerProxy(
                (billingResult, reportingDetails) =>
                {
                    LogIfNotOk("createBillingProgramReportingDetailsAsync", billingResult);
                    var responseCode = ResponseCodeOf(billingResult);
                    var token = responseCode == GoogleBillingResponseCode.Ok && reportingDetails != null
                        ? reportingDetails.Call<string>("getExternalTransactionToken")
                        : null;
                    onResult(responseCode, token);
                },
                Post
            );

            Client.Call("createBillingProgramReportingDetailsAsync", reportingParams, listener);
        }

        // Launches Google's own (Google-rendered) choice screen with BOTH
        // outcomes offered together: Google Play Billing for
        // inAppProductDetails, or the external link described by
        // storeUrlWithToken/externalTransactionToken. This is one
        // launchBillingFlow call presenting one screen, not two separate
        // flows: Google's Scenario 2A shows a single choice screen and routes
        // the result to whichever listener matches what the user picked.
        //
        // onPurchaseResult fires for every non-external outcome: Ok with a
        // purchase (the caller owns and must dispose it), or any other code
        // with a null purchase, most importantly UserCanceled.
        internal void LaunchChoiceScreen(
            AndroidJavaObject inAppProductDetails,
            string storeUrlWithToken,
            string externalTransactionToken,
            Action<string, string> onUserSelectedExternalLink,
            Action<GoogleBillingResponseCode, AndroidJavaObject /* purchase, null unless Ok */> onPurchaseResult,
            Action<GoogleBillingResponseCode> onLaunchFailed)
        {
            using var uri = new AndroidJavaClass(k_AndroidUriClassName)
                .CallStatic<AndroidJavaObject>("parse", storeUrlWithToken);

            using var optionBuilder = new AndroidJavaClass(k_DeveloperBillingOptionParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            optionBuilder.Call<AndroidJavaObject>("setBillingProgram", k_BILLING_CHOICE).Dispose();
            optionBuilder.Call<AndroidJavaObject>("setExternalTransactionToken", externalTransactionToken).Dispose();
            optionBuilder.Call<AndroidJavaObject>("setLinkUri", uri).Dispose();
            optionBuilder.Call<AndroidJavaObject>("setLaunchMode", k_LAUNCH_MODE_CALLER_WILL_LAUNCH_LINK).Dispose();
            using var developerBillingOption = optionBuilder.Call<AndroidJavaObject>("build");

            // Per Google's own integrate guide worked sample: even a basic,
            // single-price one-time product goes through the offer-token list
            // model now: getOneTimePurchaseOfferDetailsList() rather than a
            // flat price with no token.
            using var offerDetailsList = inAppProductDetails.Call<AndroidJavaObject>("getOneTimePurchaseOfferDetailsList");
            if (offerDetailsList == null || offerDetailsList.Call<int>("size") == 0)
            {
                // Google's docs say OfferDetails is only populated for one-time
                // products with multiple offers; if this ever comes back empty
                // for a plain product, say so instead of throwing from
                // list.get(0), and treat it as a failed launch.
                Debug.LogError("[BillingChoiceClient] getOneTimePurchaseOfferDetailsList() was empty for this product — can't get an offer token. Check how the product's purchase option is configured in Play Console.");
                onLaunchFailed(GoogleBillingResponseCode.DeveloperError);
                return;
            }
            using var offerDetails = offerDetailsList.Call<AndroidJavaObject>("get", 0);
            var offerToken = offerDetails.Call<string>("getOfferToken");

            using var productDetailsParams = new AndroidJavaClass(k_ProductDetailsParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder")
                .Call<AndroidJavaObject>("setProductDetails", inAppProductDetails)
                .Call<AndroidJavaObject>("setOfferToken", offerToken)
                .Call<AndroidJavaObject>("build");

            using var productDetailsParamsList = new AndroidJavaClass(k_JavaCollectionsClassName)
                .CallStatic<AndroidJavaObject>("singletonList", productDetailsParams);

            using var flowParamsBuilder = new AndroidJavaClass(k_BillingFlowParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            flowParamsBuilder.Call<AndroidJavaObject>("setProductDetailsParamsList", productDetailsParamsList).Dispose();
            flowParamsBuilder.Call<AndroidJavaObject>("enableDeveloperBillingOption", developerBillingOption).Dispose();
            using var flowParams = flowParamsBuilder.Call<AndroidJavaObject>("build");

            using var activity = UnityActivity();
            m_OnUserSelectedExternalLink = onUserSelectedExternalLink;
            using var billingResult = LaunchBillingFlow(activity, flowParams, onPurchaseResult);
            LogIfNotOk("launchBillingFlow", billingResult);
            var responseCode = ResponseCodeOf(billingResult);
            if (responseCode != GoogleBillingResponseCode.Ok)
            {
                // No screen was shown, so no result is coming (see PlayBillingClient).
                StopExpectingPurchaseResult();
                onLaunchFailed(responseCode);
            }
        }

        // Runs on the main thread (the proxy posts it there).
        void OnUserSelectedDeveloperBilling(AndroidJavaObject developerProvidedBillingDetails)
        {
            // getExternalTransactionToken() is documented null only when the
            // billing program is EXTERNAL_PAYMENTS, not BILLING_CHOICE, but it is
            // read defensively rather than assuming that holds for every Billing
            // Choice call shape.
            var token = developerProvidedBillingDetails.Call<string>("getExternalTransactionToken");
            var linkUri = developerProvidedBillingDetails.Call<string>("getLinkUri");
            // The player left Google Play Billing for the external link, so no
            // purchase result is coming for this launch; drop its handler.
            StopExpectingPurchaseResult();
            m_OnUserSelectedExternalLink?.Invoke(token, linkUri);
        }

        class DeveloperProvidedBillingListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject> m_OnSelected;
            readonly Action<Action> m_Post;

            internal DeveloperProvidedBillingListenerProxy(Action<AndroidJavaObject> onSelected, Action<Action> post)
                : base(k_DeveloperProvidedBillingListenerInterfaceName)
            {
                m_OnSelected = onSelected;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onUserSelectedDeveloperBilling(AndroidJavaObject details)
            {
                m_Post(() =>
                {
                    m_OnSelected(details);
                    details.Dispose();
                });
            }
        }

        class BillingProgramAvailabilityListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal BillingProgramAvailabilityListenerProxy(Action<AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_BillingProgramAvailabilityListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onBillingProgramAvailabilityResponse(AndroidJavaObject billingResult, AndroidJavaObject billingProgramAvailabilityDetails)
            {
                m_Post(() =>
                {
                    LogAvailabilityDetails(billingProgramAvailabilityDetails);
                    m_OnResponse(billingResult);
                    billingResult.Dispose();
                    billingProgramAvailabilityDetails?.Dispose();
                });
            }

            // Google's integration guide says to check the choice screen type and whether the
            // external link is available before launching. They are only logged for now, so a
            // device test shows what Google answers in each country. A failed read can't break
            // a purchase.
            static void LogAvailabilityDetails(AndroidJavaObject details)
            {
                if (details == null)
                {
                    Debug.Log("[BillingChoiceClient] Availability details: none.");
                    return;
                }

                try
                {
                    using var choice = details.Call<AndroidJavaObject>("getBillingChoiceAvailabilityDetails");
                    var screenType = choice.Call<int>("getChoiceScreenType");
                    var linkAvailable = choice.Call<bool>("isExternalLinkAvailable");
                    Debug.Log($"[BillingChoiceClient] Availability details: choiceScreenType={screenType}, externalLinkAvailable={linkAvailable}");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[BillingChoiceClient] Couldn't read the availability details: {e.Message}");
                }
            }
        }

        class BillingProgramReportingDetailsListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject, AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal BillingProgramReportingDetailsListenerProxy(Action<AndroidJavaObject, AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_BillingProgramReportingDetailsListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onCreateBillingProgramReportingDetailsResponse(AndroidJavaObject billingResult, AndroidJavaObject billingProgramReportingDetails)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult, billingProgramReportingDetails);
                    billingResult.Dispose();
                    billingProgramReportingDetails?.Dispose();
                });
            }
        }
    }
}
#endif
