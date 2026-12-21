using System;
using System.Threading.Tasks;
using UnityEngine;
using Utils;

namespace Managers
{
    /// <summary>
    /// Owns the app's Google Play Billing: one <see cref="PurchaseFlow"/> for each way
    /// a Buy tap can go, and the lifecycle they share (creating the clients, draining
    /// their Java callbacks onto the main thread every frame, shutting them down).
    ///
    /// Which flow a player gets is decided by their Google Play country, in
    /// ShoppingManager (see StoreRegion for the table). The flows themselves live in
    /// Managers/Billing, and each one ends the same two ways: the FastSpring checkout
    /// opens in the app, or a Google Play purchase is verified, granted and consumed.
    /// Nothing is remembered about either. The FastSpring webhook reports sales and
    /// refunds to Google.
    ///
    /// A flow whose client fails to initialize only costs that one path: it is
    /// replaced by a flow that logs why and does nothing, and the others carry on.
    /// </summary>
    public class GoogleBillingManager : Singleton<GoogleBillingManager>
    {
        /// <summary>The native Google Play Buy: Google Play Billing with no program enabled.</summary>
        internal PurchaseFlow Native { get; private set; }

        /// <summary>User choice billing (Ireland here): Google Play beside FastSpring on Google's choice screen.</summary>
        internal PurchaseFlow UserChoice { get; private set; }

        /// <summary>Billing Choice (UK, Australia, Japan): Google's choice screen, Google Play beside FastSpring.</summary>
        internal PurchaseFlow BillingChoice { get; private set; }

        /// <summary>External Content Links (US): Google's information dialog, then the FastSpring checkout.</summary>
        internal PurchaseFlow ContentLinks { get; private set; }

        /// <summary>Alternative billing without user choice (the EEA except Ireland here): Google's information screen, then the FastSpring checkout, with no Google Play option.</summary>
        internal PurchaseFlow AlternativeBillingOnly { get; private set; }

        PurchaseFlow[] m_Flows = Array.Empty<PurchaseFlow>();

        protected override void Awake()
        {
            base.Awake();

            // A duplicate was just destroyed by the base class; it must not open
            // billing connections of its own.
            if (Instance != this) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            Native = CreateFlow("Google Play Billing", "the store country can't be read, so the shop stays on native only",
                () => new NativePlayFlow());
            UserChoice = CreateFlow("User choice billing", "the choice screen is unavailable this session",
                () => new UserChoiceFlow());
            // On Billing Library 8.3.0 this constructor threw on every launch (see
            // mainTemplate.gradle for why it needs 9.1+).
            BillingChoice = CreateFlow("Billing Choice", "Billing Choice is unavailable this session",
                () => new BillingChoiceFlow(Native));
            ContentLinks = CreateFlow("External Content Links", "the US web checkout is unavailable this session",
                () => new ContentLinksFlow(Native));
            AlternativeBillingOnly = CreateFlow("Alternative billing only", "that country's checkout is unavailable this session",
                () => new AlternativeBillingOnlyFlow(Native));
#else
            // No Google Play here (the Editor, iOS), so every Google program is off
            // and the web checkout opens directly, to let the shop be tried.
            const string reason = "Google Play Billing only runs on an Android device.";
            Native = new UnavailableFlow(reason);
            UserChoice = new UnavailableFlow(reason);
            BillingChoice = new UnavailableFlow(reason);
#if UNITY_IOS && !UNITY_EDITOR
            // iOS: Apple's External Purchase Link flow, or native IAP until Apple grants
            // the entitlement (see AppleExternalPurchaseFlow).
            ContentLinks = new AppleExternalPurchaseFlow();
#else
            ContentLinks = new DirectCheckoutFlow();
#endif
            AlternativeBillingOnly = new DirectCheckoutFlow();
#endif

            m_Flows = new[] { Native, UserChoice, BillingChoice, ContentLinks, AlternativeBillingOnly };
        }

        // Java calls the billing clients back on a binder thread, and they queue
        // those callbacks for the main thread rather than running them directly.
        // This is what drains the queues.
        void Update()
        {
            for (var i = 0; i < m_Flows.Length; i++)
            {
                m_Flows[i].PumpMainThreadCallbacks();
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();

            foreach (var flow in m_Flows)
            {
                // One flow failing to shut down must not leave the others connected.
                try
                {
                    flow.Dispose();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        /// <summary>
        /// The country Google Play considers this player to be in (ISO-3166-1 alpha2,
        /// e.g. "US", "GB"), or null if Google can't be reached. This is the store
        /// location that StoreRegion turns into what the shop shows. It asks Google
        /// Play directly and doesn't touch any billing program. Google notes the value
        /// "can change and should not be cached", so callers ask again rather than
        /// keep it.
        /// </summary>
        public Task<string> GetPlayCountryAsync()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Native is NativePlayFlow native) return native.GetPlayCountryAsync();
#endif
            return Task.FromResult<string>(null);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static PurchaseFlow CreateFlow(string name, string consequence, Func<PurchaseFlow> create)
        {
            try
            {
                return create();
            }
            catch (Exception e)
            {
                Debug.LogError($"[GoogleBillingManager] {name} failed to initialize — {consequence}. The other purchase paths are unaffected. {e}");
                return new UnavailableFlow($"{name} isn't available this session (see the startup error above).");
            }
        }
#endif
    }
}
