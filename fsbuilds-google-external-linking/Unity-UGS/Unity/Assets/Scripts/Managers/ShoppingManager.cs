using System;
using System.Collections.Generic;
using UnityEngine;
using Utils;

namespace Managers
{
    /// <summary>
    /// What the shop's Buy buttons do. A tap picks a purchase flow (see
    /// GoogleBillingManager) from the player's Google Play country, runs it, and
    /// shows the thank-you popup if the player paid through Google Play. Every
    /// other path ends in the FastSpring checkout, whose return (DeeplinkHandler)
    /// shows the same popup.
    /// </summary>
    public class ShoppingManager : Singleton<ShoppingManager>
    {
        private const int k_BalancePollTimeoutMs = 15000;

        [SerializeField] private StoreConfig storeConfig;

        [Tooltip("Only used where there is no Google Play (the Editor, iOS): the store country to pretend to be in, so every shop layout can be tried.")]
        [SerializeField] private string testStoreCountry = "US";

        private const string k_FailedMessage = "Couldn't start the purchase. Please try again.";
        private const string k_PendingMessage = "Your payment is pending. Your coins arrive when it completes.";

        private Checkout m_Checkout;
        private PurchaseStatus m_Status;

        // A purchase can legitimately take a while (the player sits on Google's
        // screen), but no call may hold the shop shut for good: past this, a tap
        // starts a new purchase even if the last one never reported back.
        private const float k_MaxPurchaseSeconds = 180f;

        // Set while a purchase is in progress, so a second tap can't start another
        // Google dialog on top of the first.
        private bool m_PurchaseInFlight;
        private float m_PurchaseStartedAt;
        // Which purchase owns m_PurchaseInFlight, so one the watchdog gave up on
        // can't clear the guard of the purchase that replaced it.
        private int m_PurchaseId;

        protected override void Awake()
        {
            base.Awake();
            storeConfig?.MakeCurrent();
            m_Checkout = new Checkout(storeConfig);
        }

        // Reads the player's Google Play country on load and again whenever the
        // app returns to the foreground (Google says the country can change),
        // which StoreRegion turns into what the shop shows. This is only about
        // what to draw: each purchase still checks with Google when it starts.
        private void Start()
        {
            StoreRegion.TestCountry = testStoreCountry;
            _ = StoreRegion.RefreshAsync();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus) _ = StoreRegion.RefreshAsync();
        }

        /// <summary>
        /// The one Buy button: what it does depends on the player's Google Play
        /// country (see StoreRegion), and each country has exactly one program. Billing
        /// Choice (UK, Australia, Japan) and user choice billing (Ireland) show Google's own choice
        /// screen. The US, and the rest of the EEA
        /// (alternative billing only), go straight to the FastSpring checkout after
        /// Google's information screen. Everywhere else it is the native Google Play purchase.
        /// </summary>
        public void BuySingle(string productId)
        {
            var billing = GoogleBillingManager.Instance;
            switch (StoreRegion.Surface)
            {
                case PurchaseSurface.BillingChoice:
                    Buy(productId, billing.BillingChoice);
                    break;
                case PurchaseSurface.UserChoiceBilling:
                    Buy(productId, billing.UserChoice);
                    break;
                case PurchaseSurface.AlternativeBillingOnly:
                    Buy(productId, billing.AlternativeBillingOnly);
                    break;
                case PurchaseSurface.ContentLinksAndNative:
                    Buy(productId, billing.ContentLinks);
                    break;
                default:
                    Buy(productId, billing.Native);
                    break;
            }
        }

        /// <summary>
        /// The native Google Play Buy button, and where a player no Google program
        /// covers ends up. Pays through Google Play Billing, then the backend
        /// (/validateGooglePurchase) verifies the purchase with Google and grants
        /// exactly what the matching FastSpring product grants.
        ///
        /// Not offered where alternative billing only is the program: it means no
        /// Google Play Billing there.
        /// </summary>
        public void BuyNative(string productId)
        {
            if (StoreRegion.Surface == PurchaseSurface.AlternativeBillingOnly)
            {
                Debug.LogWarning($"[ShoppingManager] \"{productId}\": Google Play Billing isn't offered where alternative billing only is the program.");
                return;
            }

            Buy(productId, GoogleBillingManager.Instance.Native);
        }

        /// <summary>"Buy on the web" (US): the External Content Links flow, with a live check against Google first.</summary>
        public void OpenStore(string productId)
        {
            Buy(productId, GoogleBillingManager.Instance.ContentLinks);
        }

        private async void Buy(string productId, PurchaseFlow flow)
        {
            if (m_PurchaseInFlight)
            {
                if (Time.realtimeSinceStartup - m_PurchaseStartedAt < k_MaxPurchaseSeconds) return;
                Debug.LogWarning("[ShoppingManager] The previous purchase never reported back; starting a new one.");
            }
            m_PurchaseInFlight = true;
            m_PurchaseStartedAt = Time.realtimeSinceStartup;
            var purchaseId = ++m_PurchaseId;

            if (m_Status == null) m_Status = PurchaseStatus.Create();
            m_Status.ShowWorking();

            try
            {
                var economy = EconomyManager.Instance;
                var balanceBefore = economy != null ? economy.GetBalance() : 0;

                var outcome = await flow.PurchaseAsync(new PurchaseRequest(productId, PlayProductIdFor(productId)), m_Checkout);

                // The wait is over whichever way it ended; what follows is a message or the coins.
                if (purchaseId == m_PurchaseId) m_Status.HideWorking();

                if (outcome == PurchaseOutcome.Failed) m_Status.ShowMessage(k_FailedMessage);
                if (outcome == PurchaseOutcome.PaymentPending) m_Status.ShowMessage(k_PendingMessage);
                if (outcome != PurchaseOutcome.PlayPurchaseGranted || economy == null) return;

                // The backend has already granted by the time the purchase returns;
                // this just refreshes the balance and shows the same thank-you popup
                // the web checkout's return does.
                await economy.PollUntilBalanceChangesAsync(timeoutMs: k_BalancePollTimeoutMs);
                var delta = economy.GetBalance() - balanceBefore;
                if (delta > 0) economy.ShowThanksYouPopup(delta);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ShoppingManager] Purchase of \"{productId}\" failed: {ex.Message}");
                m_Status.ShowMessage(k_FailedMessage);
            }
            finally
            {
                if (purchaseId == m_PurchaseId)
                {
                    m_PurchaseInFlight = false;
                    m_Status.HideWorking();
                }
            }
        }

        // The Play product that mirrors a FastSpring product. Listed explicitly
        // where the Play ID couldn't simply be the FastSpring SKU with the hyphen
        // swapped for an underscore: a Play product ID can't be reused once it
        // has been created, so after coinpack_150 was deleted the replacement
        // had to become coinpack_1_150. Anything not listed falls back to the
        // underscore form (coinpack-200 -> coinpack_200).
        private static readonly Dictionary<string, string> k_PlayProductIds = new()
        {
            { "coinpack-150", "coinpack_1_150" }
        };

        private static string PlayProductIdFor(string productId) =>
            k_PlayProductIds.TryGetValue(productId, out var playId) ? playId : productId.Replace('-', '_');
    }
}
