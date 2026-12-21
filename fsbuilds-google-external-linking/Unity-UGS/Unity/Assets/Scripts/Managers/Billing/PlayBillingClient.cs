#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// A Google Play BillingClient with no billing program enabled, or, when
    /// built with an onUserSelectedAlternativeBilling callback, with user choice
    /// billing enabled. It answers "which country does Google Play consider this
    /// player to be in" (see StoreRegion) and runs the native Google Play
    /// Billing purchase (product lookup, launchBillingFlow) behind the shop's
    /// native Buy button.
    ///
    /// With user choice billing, launchBillingFlow shows Google's choice screen
    /// in countries where the app is enrolled for it (Ireland here), offering Google Play beside the developer's own checkout.
    /// Picking Google Play continues as a normal purchase; picking the
    /// developer's checkout calls UserChoiceBillingListener.userSelectedAlternativeBilling
    /// with a token (UserChoiceDetails.getExternalTransactionToken), verified
    /// against developer.android.com/reference/com/android/billingclient/api/
    /// and the in-app guide for alternative billing with user choice.
    /// </summary>
    internal class PlayBillingClient : BillingClientBase
    {
        const string k_UserChoiceBillingListenerInterfaceName = "com.android.billingclient.api.UserChoiceBillingListener";
        const string k_BillingFlowParamsClassName = "com.android.billingclient.api.BillingFlowParams";
        const string k_ProductDetailsParamsClassName = "com.android.billingclient.api.BillingFlowParams$ProductDetailsParams";

        // Only set when built with user choice billing; held so it can't be collected.
        readonly UserChoiceBillingListenerProxy m_UserChoiceListener;

        // onUserSelectedAlternativeBilling: pass a callback to build the client with
        // user choice billing; it receives the external transaction token (on the
        // main thread) when the player picks the developer's own checkout. Leave it
        // null for a plain Google Play client.
        internal PlayBillingClient(Action<string> onUserSelectedAlternativeBilling = null)
        {
            if (onUserSelectedAlternativeBilling != null)
            {
                // The player left Google Play Billing for the developer's checkout, so
                // no purchase result is coming for this launch; drop its handler.
                m_UserChoiceListener = new UserChoiceBillingListenerProxy(
                    token =>
                    {
                        StopExpectingPurchaseResult();
                        onUserSelectedAlternativeBilling(token);
                    },
                    Post);
            }

            BuildClient(
                m_UserChoiceListener != null ? "user choice billing enabled" : "no billing program enabled",
                builder =>
                {
                    if (m_UserChoiceListener != null)
                    {
                        builder.Call<AndroidJavaObject>("enableUserChoiceBilling", m_UserChoiceListener).Dispose();
                    }
                });
        }

        // Launches Google's purchase dialog for a one-time product.
        // onPurchaseResult fires for every outcome: Ok with a purchase (the
        // caller owns and must dispose it), or any other code with a null
        // purchase, most importantly UserCanceled, so a caller awaiting an
        // outcome isn't left hanging when the player backs out.
        internal void LaunchPurchaseFlow(
            AndroidJavaObject productDetails,
            Action<GoogleBillingResponseCode, AndroidJavaObject /* purchase, null unless Ok */> onPurchaseResult,
            Action<GoogleBillingResponseCode> onLaunchFailed)
        {
            // Google's integrate guide uses the offer-token list model even for
            // a plain single-price one-time product. If a product comes back
            // with no offer, launch without a token rather than failing.
            string offerToken = null;
            using (var offerDetailsList = productDetails.Call<AndroidJavaObject>("getOneTimePurchaseOfferDetailsList"))
            {
                if (offerDetailsList != null && offerDetailsList.Call<int>("size") > 0)
                {
                    using var offerDetails = offerDetailsList.Call<AndroidJavaObject>("get", 0);
                    offerToken = offerDetails.Call<string>("getOfferToken");
                }
            }

            using var productParamsBuilder = new AndroidJavaClass(k_ProductDetailsParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            productParamsBuilder.Call<AndroidJavaObject>("setProductDetails", productDetails).Dispose();
            if (!string.IsNullOrEmpty(offerToken))
            {
                productParamsBuilder.Call<AndroidJavaObject>("setOfferToken", offerToken).Dispose();
            }
            using var productDetailsParams = productParamsBuilder.Call<AndroidJavaObject>("build");

            using var productDetailsParamsList = new AndroidJavaClass(k_JavaCollectionsClassName)
                .CallStatic<AndroidJavaObject>("singletonList", productDetailsParams);

            using var flowParamsBuilder = new AndroidJavaClass(k_BillingFlowParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            flowParamsBuilder.Call<AndroidJavaObject>("setProductDetailsParamsList", productDetailsParamsList).Dispose();
            using var flowParams = flowParamsBuilder.Call<AndroidJavaObject>("build");

            using var activity = UnityActivity();
            using var billingResult = LaunchBillingFlow(activity, flowParams, onPurchaseResult);
            LogIfNotOk("launchBillingFlow", billingResult);
            var responseCode = ResponseCodeOf(billingResult);
            if (responseCode != GoogleBillingResponseCode.Ok)
            {
                // No dialog was shown, so no result is coming. A handler left in
                // place would run for a later purchase made through this client.
                StopExpectingPurchaseResult();
                onLaunchFailed(responseCode);
            }
        }

        class UserChoiceBillingListenerProxy : AndroidJavaProxy
        {
            readonly Action<string> m_OnSelected;
            readonly Action<Action> m_Post;

            internal UserChoiceBillingListenerProxy(Action<string> onSelected, Action<Action> post)
                : base(k_UserChoiceBillingListenerInterfaceName)
            {
                m_OnSelected = onSelected;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void userSelectedAlternativeBilling(AndroidJavaObject userChoiceDetails)
            {
                m_Post(() =>
                {
                    var token = userChoiceDetails.Call<string>("getExternalTransactionToken");
                    userChoiceDetails.Dispose();
                    m_OnSelected(token);
                });
            }
        }
    }
}
#endif
