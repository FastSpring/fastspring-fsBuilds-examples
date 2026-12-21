#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// Bridge to Google Play Billing Library's "alternative billing only"
    /// (alternative billing without user choice) APIs: the player pays through
    /// FastSpring inside the app, with no Google Play Billing option shown. Unity
    /// IAP has no wrapper for these, so this uses the AndroidJavaObject /
    /// AndroidJavaProxy technique shared through BillingClientBase.
    ///
    /// The three calls and their listener callbacks, verified against Google's
    /// API reference (developer.android.com/reference/com/android/billingclient/api/):
    ///   BillingClient.Builder.enableAlternativeBillingOnly()
    ///   BillingClient.isAlternativeBillingOnlyAvailableAsync(AlternativeBillingOnlyAvailabilityListener)
    ///       -> onAlternativeBillingOnlyAvailabilityResponse(BillingResult)
    ///   BillingClient.showAlternativeBillingOnlyInformationDialog(Activity, AlternativeBillingOnlyInformationDialogListener)
    ///       -> onAlternativeBillingOnlyInformationDialogResponse(BillingResult)
    ///   BillingClient.createAlternativeBillingOnlyReportingDetailsAsync(AlternativeBillingOnlyReportingDetailsListener)
    ///       -> onAlternativeBillingOnlyTokenResponse(BillingResult, AlternativeBillingOnlyReportingDetails)
    ///   AlternativeBillingOnlyReportingDetails.getExternalTransactionToken()
    /// and the call order from Google's in-app guide
    /// (developer.android.com/google/play/billing/alternative/alternative-billing-without-user-choice-in-app):
    /// availability, information dialog (every time, before the flow), token.
    /// </summary>
    internal class AlternativeBillingClient : BillingClientBase
    {
        const string k_AvailabilityListenerInterfaceName = "com.android.billingclient.api.AlternativeBillingOnlyAvailabilityListener";
        const string k_InformationDialogListenerInterfaceName = "com.android.billingclient.api.AlternativeBillingOnlyInformationDialogListener";
        const string k_ReportingDetailsListenerInterfaceName = "com.android.billingclient.api.AlternativeBillingOnlyReportingDetailsListener";

        // This program never produces a Google Play purchase, so the purchase
        // listener the base class sets has nothing to hand results to. Google's
        // guide says a listener isn't required for it, but Builder.build()'s
        // reference lists a missing PurchasesUpdatedListener as an
        // IllegalArgumentException, so one is set rather than betting on which
        // of the two pages is right.
        internal AlternativeBillingClient()
        {
            BuildClient(
                "alternative billing only enabled",
                builder => builder.Call<AndroidJavaObject>("enableAlternativeBillingOnly").Dispose());
        }

        // BillingResponseCode.OK if alternative billing only is available;
        // BILLING_UNAVAILABLE means this country or app enrollment isn't
        // eligible (Google's in-app guide, "Response handling"). Not cached.
        internal void IsAvailableAsync(Action<GoogleBillingResponseCode> onResult)
        {
            var listener = new AvailabilityListenerProxy(
                billingResult =>
                {
                    LogIfNotOk("isAlternativeBillingOnlyAvailableAsync", billingResult);
                    onResult(ResponseCodeOf(billingResult));
                },
                Post
            );
            Client.Call("isAlternativeBillingOnlyAvailableAsync", listener);
        }

        // Google's required information screen. Must be shown before each
        // alternative billing flow; Play itself skips re-showing it once the
        // user has acknowledged it on this device. USER_CANCELED means don't
        // proceed.
        internal void ShowInformationDialog(Action<GoogleBillingResponseCode> onResult)
        {
            var listener = new InformationDialogListenerProxy(
                billingResult =>
                {
                    LogIfNotOk("showAlternativeBillingOnlyInformationDialog", billingResult);
                    onResult(ResponseCodeOf(billingResult));
                },
                Post
            );

            using var activity = UnityActivity();
            // The method also returns a BillingResult saying whether the
            // request was submitted to Play at all; if it wasn't, the listener
            // may never fire, so report that failure directly.
            using var submitResult = Client.Call<AndroidJavaObject>("showAlternativeBillingOnlyInformationDialog", activity, listener);
            var submitCode = ResponseCodeOf(submitResult);
            if (submitCode != GoogleBillingResponseCode.Ok)
            {
                LogIfNotOk("showAlternativeBillingOnlyInformationDialog (submit)", submitResult);
                onResult(submitCode);
            }
        }

        // The token goes to /encode (tagged onto the FastSpring order) so the
        // order.completed webhook can report the sale to Google. A new token
        // is needed for each purchase.
        internal void CreateReportingTokenAsync(Action<GoogleBillingResponseCode, string> onResult)
        {
            var listener = new ReportingDetailsListenerProxy(
                (billingResult, reportingDetails) =>
                {
                    LogIfNotOk("createAlternativeBillingOnlyReportingDetailsAsync", billingResult);
                    var responseCode = ResponseCodeOf(billingResult);
                    var token = responseCode == GoogleBillingResponseCode.Ok && reportingDetails != null
                        ? reportingDetails.Call<string>("getExternalTransactionToken")
                        : null;
                    onResult(responseCode, token);
                },
                Post
            );
            Client.Call("createAlternativeBillingOnlyReportingDetailsAsync", listener);
        }

        class AvailabilityListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal AvailabilityListenerProxy(Action<AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_AvailabilityListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onAlternativeBillingOnlyAvailabilityResponse(AndroidJavaObject billingResult)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult);
                    billingResult.Dispose();
                });
            }
        }

        class InformationDialogListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal InformationDialogListenerProxy(Action<AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_InformationDialogListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onAlternativeBillingOnlyInformationDialogResponse(AndroidJavaObject billingResult)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult);
                    billingResult.Dispose();
                });
            }
        }

        class ReportingDetailsListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject, AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal ReportingDetailsListenerProxy(Action<AndroidJavaObject, AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_ReportingDetailsListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onAlternativeBillingOnlyTokenResponse(AndroidJavaObject billingResult, AndroidJavaObject alternativeBillingOnlyReportingDetails)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult, alternativeBillingOnlyReportingDetails);
                    billingResult.Dispose();
                    alternativeBillingOnlyReportingDetails?.Dispose();
                });
            }
        }
    }
}
#endif
