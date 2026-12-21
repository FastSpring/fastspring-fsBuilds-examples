#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// What the three hand-written bridges to Google Play Billing Library
    /// (PlayBillingClient, AlternativeBillingClient, BillingChoiceClient) have in
    /// common. Unity IAP has no C# wrapper for these programs, so each one talks
    /// to the Java BillingClient through AndroidJavaObject/AndroidJavaProxy. They
    /// differ only in which billing program they switch on when the client is
    /// built and in the program's own calls; everything else lives here:
    /// building the client, connecting, reading the Play country, product
    /// lookup, consuming, and getting Java's callbacks onto the main thread.
    ///
    /// Threading: Java calls every listener back on a binder thread. Like Unity
    /// IAP's own listeners, each proxy posts its whole body to the main thread
    /// (Post, drained by PumpMainThreadCallbacks) before touching any
    /// AndroidJavaObject it was handed, so everything downstream, including the
    /// callbacks passed in by the purchase flows, runs on the main thread.
    ///
    /// API shapes verified against Google's reference
    /// (developer.android.com/reference/com/android/billingclient/api/):
    ///   BillingClient.getBillingConfigAsync -> BillingConfig.getCountryCode()
    ///     (ISO-3166-1 alpha2; Google notes it "can change and should not be cached")
    ///   BillingClient.queryProductDetailsAsync, BillingClient.consumeAsync
    ///   PurchasesUpdatedListener.onPurchasesUpdated(BillingResult, List&lt;Purchase&gt;)
    /// </summary>
    internal abstract class BillingClientBase : IDisposable
    {
        const string k_BillingClientClassName = "com.android.billingclient.api.BillingClient";
        const string k_PendingPurchasesParamsClassName = "com.android.billingclient.api.PendingPurchasesParams";
        const string k_GetBillingConfigParamsClassName = "com.android.billingclient.api.GetBillingConfigParams";
        const string k_QueryProductDetailsParamsClassName = "com.android.billingclient.api.QueryProductDetailsParams";
        const string k_ProductClassName = "com.android.billingclient.api.QueryProductDetailsParams$Product";
        const string k_ConsumeParamsClassName = "com.android.billingclient.api.ConsumeParams";
        // Collections.singletonList(x) rather than Arrays.asList(x...): a single
        // plain-object argument, so no dependence on how Unity marshals a C#
        // array into a Java varargs parameter.
        protected const string k_JavaCollectionsClassName = "java.util.Collections";
        // BillingClient.ProductType.INAPP, a string constant
        const string k_ProductTypeInApp = "inapp";

        const string k_PurchasesUpdatedListenerInterfaceName = "com.android.billingclient.api.PurchasesUpdatedListener";
        const string k_BillingClientStateListenerInterfaceName = "com.android.billingclient.api.BillingClientStateListener";
        const string k_BillingConfigResponseListenerInterfaceName = "com.android.billingclient.api.BillingConfigResponseListener";
        const string k_ProductDetailsResponseListenerInterfaceName = "com.android.billingclient.api.ProductDetailsResponseListener";
        const string k_ConsumeResponseListenerInterfaceName = "com.android.billingclient.api.ConsumeResponseListener";

        readonly ConcurrentQueue<Action> m_MainThreadQueue = new();
        readonly BillingConnection m_Connection;

        // Held in a field so the C# object can't be collected while Java still
        // holds a reference to it. AndroidJavaProxy isn't IDisposable.
        PurchasesUpdatedListenerProxy m_PurchasesUpdatedListener;

        // Set per purchase by ExpectPurchaseResult; Google reports the outcome of
        // the purchase dialog (including the player backing out) through the
        // client-wide PurchasesUpdatedListener.
        Action<GoogleBillingResponseCode, AndroidJavaObject /* purchase, null unless Ok */> m_OnPurchaseResult;

        protected BillingClientBase()
        {
            m_Connection = new BillingConnection(GetType().Name, StartConnection);
        }

        /// <summary>The Java BillingClient. Set by BuildClient.</summary>
        protected AndroidJavaObject Client { get; private set; }

        /// <summary>
        /// Builds the Java BillingClient; each subclass calls it once from its own
        /// constructor. configureBuilder switches on the subclass's billing program.
        /// </summary>
        protected void BuildClient(string description, Action<AndroidJavaObject> configureBuilder = null)
        {
            // BillingClient.Builder.build() needs a PurchasesUpdatedListener and
            // pending-purchase support set. The listener forwards each purchase
            // dialog outcome to whichever flow is waiting; with none waiting
            // there is nothing to hand it to, so it's disposed.
            m_PurchasesUpdatedListener = new PurchasesUpdatedListenerProxy(OnPurchasesUpdated, Post);

            // enableOneTimeProducts() is how an app acknowledges that it handles
            // pending one-time purchases (no entitlement before payment is secured).
            using var pendingPurchasesBuilder = new AndroidJavaClass(k_PendingPurchasesParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            pendingPurchasesBuilder.Call<AndroidJavaObject>("enableOneTimeProducts").Dispose();
            using var pendingPurchasesParams = pendingPurchasesBuilder.Call<AndroidJavaObject>("build");

            using var activity = UnityActivity();
            using var builder = new AndroidJavaClass(k_BillingClientClassName)
                .CallStatic<AndroidJavaObject>("newBuilder", activity);
            builder.Call<AndroidJavaObject>("setListener", m_PurchasesUpdatedListener).Dispose();
            builder.Call<AndroidJavaObject>("enablePendingPurchases", pendingPurchasesParams).Dispose();
            configureBuilder?.Invoke(builder);

            Client = builder.Call<AndroidJavaObject>("build");
            Debug.Log($"[{GetType().Name}] BillingClient built: {description}.");
        }

        // ----- main-thread plumbing -----

        // Called from Java's binder thread by the proxies below; ConcurrentQueue
        // makes this safe from any thread.
        protected void Post(Action action) => m_MainThreadQueue.Enqueue(action);

        // Drained every frame from GoogleBillingManager.Update(). This exists only
        // because these clients are standalone app code, not part of Unity IAP's own
        // DI-wired pipeline, whose IUtil.RunOnMainThread app code can't obtain.
        internal void PumpMainThreadCallbacks()
        {
            while (m_MainThreadQueue.TryDequeue(out var action))
            {
                // One callback that throws must not stop the rest of the queue from running.
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        protected static AndroidJavaObject UnityActivity()
        {
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            return unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
        }

        protected static GoogleBillingResponseCode ResponseCodeOf(AndroidJavaObject billingResult) =>
            (GoogleBillingResponseCode)billingResult.Call<int>("getResponseCode");

        // Google puts the reason for a failure in BillingResult.getDebugMessage(); the
        // response code alone (a bare "FatalError", say) isn't enough to diagnose it.
        // Must run on the main thread, like all Java object access here.
        protected static void LogIfNotOk(string operation, AndroidJavaObject billingResult)
        {
            var code = ResponseCodeOf(billingResult);
            if (code == GoogleBillingResponseCode.Ok) return;
            var message = billingResult.Call<string>("getDebugMessage");
            Debug.LogWarning($"[Billing] {operation} returned {code} ({(int)code}). Google's debug message: \"{message}\"");
        }

        // ----- connection -----

        /// <summary>True once connected to Google Play; connects on the first call and reuses the connection (see BillingConnection).</summary>
        internal Task<bool> EnsureConnectedAsync(int timeoutMs) => m_Connection.EnsureAsync(timeoutMs);

        // onConnected(true) once setup succeeds; onConnected(false) if setup
        // fails or the service later disconnects.
        void StartConnection(Action<bool> onConnected)
        {
            var listener = new BillingClientStateListenerProxy(
                onConnected: () => onConnected(true),
                onDisconnected: () => onConnected(false),
                post: Post
            );
            Client.Call("startConnection", listener);
        }

        // ----- calls every flow uses -----

        /// <summary>The country Google Play considers this player to be in (null unless the response is Ok), with the response code.</summary>
        internal Task<(GoogleBillingResponseCode code, string country)> GetCountryAsync()
        {
            var result = new TaskCompletionSource<(GoogleBillingResponseCode, string)>();
            StartGetCountry((code, country) => result.TrySetResult((code, country)));
            return result.Task;
        }

        /// <summary>The product's ProductDetails, or null on failure or if it wasn't found. The caller owns (and must dispose) it.</summary>
        internal Task<AndroidJavaObject> QueryProductDetailsAsync(string productId)
        {
            var result = new TaskCompletionSource<AndroidJavaObject>();
            StartQueryProductDetails(productId, details => result.TrySetResult(details));
            return result.Task;
        }

        /// <summary>Consumes a purchase, completing it and letting the player buy the product again.</summary>
        internal Task<GoogleBillingResponseCode> ConsumeAsync(string purchaseToken)
        {
            var result = new TaskCompletionSource<GoogleBillingResponseCode>();
            StartConsume(purchaseToken, code => result.TrySetResult(code));
            return result.Task;
        }

        // The country Google Play considers this player to be in. Null country
        // unless the response is Ok. Eligibility for every program is decided per
        // country, and the Play Billing Lab override is otherwise invisible from
        // in here.
        void StartGetCountry(Action<GoogleBillingResponseCode, string> onResult)
        {
            using var paramsBuilder = new AndroidJavaClass(k_GetBillingConfigParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            using var configParams = paramsBuilder.Call<AndroidJavaObject>("build");

            var listener = new BillingConfigResponseListenerProxy(
                (billingResult, billingConfig) =>
                {
                    LogIfNotOk("getBillingConfigAsync", billingResult);
                    var responseCode = ResponseCodeOf(billingResult);
                    var country = responseCode == GoogleBillingResponseCode.Ok && billingConfig != null
                        ? billingConfig.Call<string>("getCountryCode")
                        : null;
                    onResult(responseCode, country);
                },
                Post
            );

            Client.Call("getBillingConfigAsync", configParams, listener);
        }

        // The Play-Console-configured product's ProductDetails, or null on
        // failure or if the product wasn't found. The caller owns (and must
        // dispose) the returned object.
        void StartQueryProductDetails(string productId, Action<AndroidJavaObject /* productDetails, or null */> onResult)
        {
            using var productBuilder = new AndroidJavaClass(k_ProductClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            productBuilder.Call<AndroidJavaObject>("setProductId", productId).Dispose();
            productBuilder.Call<AndroidJavaObject>("setProductType", k_ProductTypeInApp).Dispose();
            using var product = productBuilder.Call<AndroidJavaObject>("build");

            using var productList = new AndroidJavaClass(k_JavaCollectionsClassName)
                .CallStatic<AndroidJavaObject>("singletonList", product);

            using var queryBuilder = new AndroidJavaClass(k_QueryProductDetailsParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            queryBuilder.Call<AndroidJavaObject>("setProductList", productList).Dispose();
            using var queryParams = queryBuilder.Call<AndroidJavaObject>("build");

            var listener = new ProductDetailsResponseListenerProxy(
                (billingResult, productDetailsResult) =>
                {
                    LogIfNotOk("queryProductDetailsAsync", billingResult);
                    var responseCode = ResponseCodeOf(billingResult);
                    AndroidJavaObject productDetails = null;
                    if (responseCode == GoogleBillingResponseCode.Ok && productDetailsResult != null)
                    {
                        using var list = productDetailsResult.Call<AndroidJavaObject>("getProductDetailsList");
                        if (list.Call<int>("size") > 0)
                        {
                            productDetails = list.Call<AndroidJavaObject>("get", 0);
                        }
                    }
                    onResult(productDetails);
                },
                Post
            );

            Client.Call("queryProductDetailsAsync", queryParams, listener);
        }

        // Consuming a consumable product both completes the purchase (an
        // unacknowledged purchase is refunded by Google) and lets the player
        // buy it again.
        void StartConsume(string purchaseToken, Action<GoogleBillingResponseCode> onResult)
        {
            using var consumeBuilder = new AndroidJavaClass(k_ConsumeParamsClassName)
                .CallStatic<AndroidJavaObject>("newBuilder");
            consumeBuilder.Call<AndroidJavaObject>("setPurchaseToken", purchaseToken).Dispose();
            using var consumeParams = consumeBuilder.Call<AndroidJavaObject>("build");

            var listener = new ConsumeResponseListenerProxy(
                (billingResult, _) =>
                {
                    LogIfNotOk("consumeAsync", billingResult);
                    onResult(ResponseCodeOf(billingResult));
                },
                Post
            );

            Client.Call("consumeAsync", consumeParams, listener);
        }

        // ----- purchase results -----

        void OnPurchasesUpdated(GoogleBillingResponseCode code, AndroidJavaObject purchase)
        {
            if (m_OnPurchaseResult != null) m_OnPurchaseResult(code, purchase);
            else purchase?.Dispose();
        }

        /// <summary>
        /// Registers who gets the next purchase dialog outcome: Ok with a purchase
        /// (the handler owns and must dispose it), or any other code with a null
        /// purchase, most importantly UserCanceled, so a caller awaiting an
        /// outcome isn't left hanging when the player backs out. One-shot: Play
        /// delivers purchase updates to every billing client in the app, so a
        /// handler left in place would also run for a later purchase made
        /// through another client.
        /// </summary>
        protected void ExpectPurchaseResult(Action<GoogleBillingResponseCode, AndroidJavaObject> handler)
        {
            m_OnPurchaseResult = (code, purchase) =>
            {
                m_OnPurchaseResult = null;
                handler(code, purchase);
            };
        }

        /// <summary>No purchase result is coming for the current launch (the player took another route).</summary>
        protected void StopExpectingPurchaseResult() => m_OnPurchaseResult = null;

        /// <summary>
        /// Hands the prepared flow to Google with the handler armed only for this
        /// call. If it throws, no dialog was shown and no result is coming, so the
        /// handler is dropped rather than left to run for a later purchase.
        /// </summary>
        protected AndroidJavaObject LaunchBillingFlow(
            AndroidJavaObject activity,
            AndroidJavaObject flowParams,
            Action<GoogleBillingResponseCode, AndroidJavaObject> onPurchaseResult)
        {
            ExpectPurchaseResult(onPurchaseResult);
            try
            {
                return Client.Call<AndroidJavaObject>("launchBillingFlow", activity, flowParams);
            }
            catch
            {
                StopExpectingPurchaseResult();
                throw;
            }
        }

        public void Dispose()
        {
            if (Client == null) return;

            try
            {
                Client.Call("endConnection");
            }
            finally
            {
                Client.Dispose();
                Client = null;
            }
        }

        // ----- listener proxies shared by every client -----
        // Unity IAP's own equivalents are `internal` to that package's assembly and
        // not visible from app code, so these re-implement the same interfaces.
        // Each posts its whole body to the main thread, then uses and disposes
        // what Java handed over.

        // onPurchasesUpdated receives a List<Purchase>; this app launches one
        // product at a time, so the first entry is what's forwarded. Every
        // outcome is forwarded, not just Ok; the purchase is null unless the
        // code is Ok.
        class PurchasesUpdatedListenerProxy : AndroidJavaProxy
        {
            readonly Action<GoogleBillingResponseCode, AndroidJavaObject> m_OnResult;
            readonly Action<Action> m_Post;

            internal PurchasesUpdatedListenerProxy(Action<GoogleBillingResponseCode, AndroidJavaObject> onResult, Action<Action> post)
                : base(k_PurchasesUpdatedListenerInterfaceName)
            {
                m_OnResult = onResult;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onPurchasesUpdated(AndroidJavaObject billingResult, AndroidJavaObject purchases)
            {
                m_Post(() =>
                {
                    LogIfNotOk("onPurchasesUpdated", billingResult);
                    var responseCode = ResponseCodeOf(billingResult);
                    billingResult.Dispose();

                    AndroidJavaObject purchase = null;
                    if (responseCode == GoogleBillingResponseCode.Ok && purchases != null && purchases.Call<int>("size") > 0)
                    {
                        purchase = purchases.Call<AndroidJavaObject>("get", 0);
                    }
                    purchases?.Dispose();

                    m_OnResult(responseCode, purchase);
                });
            }
        }

        class BillingClientStateListenerProxy : AndroidJavaProxy
        {
            readonly Action m_OnConnected;
            readonly Action m_OnDisconnected;
            readonly Action<Action> m_Post;

            internal BillingClientStateListenerProxy(Action onConnected, Action onDisconnected, Action<Action> post)
                : base(k_BillingClientStateListenerInterfaceName)
            {
                m_OnConnected = onConnected;
                m_OnDisconnected = onDisconnected;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onBillingSetupFinished(AndroidJavaObject billingResult)
            {
                m_Post(() =>
                {
                    LogIfNotOk("startConnection", billingResult);
                    var responseCode = ResponseCodeOf(billingResult);
                    billingResult.Dispose();
                    if (responseCode == GoogleBillingResponseCode.Ok) m_OnConnected();
                    else m_OnDisconnected();
                });
            }

            [UnityEngine.Scripting.Preserve]
            public void onBillingServiceDisconnected()
            {
                m_Post(m_OnDisconnected);
            }
        }

        class BillingConfigResponseListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject, AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal BillingConfigResponseListenerProxy(Action<AndroidJavaObject, AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_BillingConfigResponseListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onBillingConfigResponse(AndroidJavaObject billingResult, AndroidJavaObject billingConfig)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult, billingConfig);
                    billingResult.Dispose();
                    billingConfig?.Dispose();
                });
            }
        }

        class ProductDetailsResponseListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject, AndroidJavaObject> m_OnResponse;
            readonly Action<Action> m_Post;

            internal ProductDetailsResponseListenerProxy(Action<AndroidJavaObject, AndroidJavaObject> onResponse, Action<Action> post)
                : base(k_ProductDetailsResponseListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onProductDetailsResponse(AndroidJavaObject billingResult, AndroidJavaObject productDetailsResult)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult, productDetailsResult);
                    billingResult.Dispose();
                    productDetailsResult?.Dispose();
                });
            }
        }

        class ConsumeResponseListenerProxy : AndroidJavaProxy
        {
            readonly Action<AndroidJavaObject, string> m_OnResponse;
            readonly Action<Action> m_Post;

            internal ConsumeResponseListenerProxy(Action<AndroidJavaObject, string> onResponse, Action<Action> post)
                : base(k_ConsumeResponseListenerInterfaceName)
            {
                m_OnResponse = onResponse;
                m_Post = post;
            }

            [UnityEngine.Scripting.Preserve]
            public void onConsumeResponse(AndroidJavaObject billingResult, string purchaseToken)
            {
                m_Post(() =>
                {
                    m_OnResponse(billingResult, purchaseToken);
                    billingResult.Dispose();
                });
            }
        }
    }
}
#endif
