using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Managers
{
    /// <summary>How a Buy tap ended, as far as the shop is concerned.</summary>
    public enum PurchaseOutcome
    {
        /// <summary>Nothing was bought and nothing went wrong: the player backed out.</summary>
        None,

        /// <summary>The purchase couldn't be started or finished (Google or the backend couldn't be reached, a product is missing, ...). The shop tells the player.</summary>
        Failed,

        /// <summary>Google is still processing the payment (a pending purchase). The coins arrive once it completes.</summary>
        PaymentPending,

        /// <summary>The player paid through Google Play and the backend granted the purchase.</summary>
        PlayPurchaseGranted,

        /// <summary>The FastSpring checkout was opened in the app. The checkout's return and the FastSpring webhook finish the purchase.</summary>
        ExternalCheckoutOpened
    }

    /// <summary>The Google program that issued a steering token.</summary>
    public enum SteeringProgram
    {
        /// <summary>US: External Content Links.</summary>
        ExternalContentLink,

        /// <summary>Alternative billing, with user choice (Ireland here) or without it (the rest of the EEA here). Google's name for the family, and the name the backend reports it under.</summary>
        AlternativeBilling,

        /// <summary>UK, Australia, Japan: Billing Choice.</summary>
        BillingChoice
    }

    /// <summary>
    /// Google's external transaction token and the program that issued it. The token
    /// is Google's record that the player was steered from the app, and it is what
    /// lets the sale be reported to Google. It is tagged onto the FastSpring order
    /// (/encode), and the webhook does the reporting from there. It isn't an order
    /// or user id, and Google says to generate a fresh one for every purchase.
    /// </summary>
    public readonly struct SteeringToken
    {
        public readonly SteeringProgram Program;
        public readonly string Value;

        public SteeringToken(SteeringProgram program, string value)
        {
            Program = program;
            Value = value;
        }
    }

    /// <summary>What a purchase flow needs to know about the product being bought.</summary>
    public readonly struct PurchaseRequest
    {
        /// <summary>The FastSpring product (SKU): what /encode and the store page use.</summary>
        public readonly string ProductId;

        /// <summary>The matching Google Play product: what Play Billing sells.</summary>
        public readonly string PlayProductId;

        public PurchaseRequest(string productId, string playProductId)
        {
            ProductId = productId;
            PlayProductId = playProductId;
        }
    }

    /// <summary>
    /// The FastSpring side of every purchase path, the same whichever Google program
    /// steered the player: tag the order with Google's token, then open the checkout.
    /// A flow decides which Google screen to show and what token comes out of it.
    /// What happens after that is identical everywhere, and lives here.
    /// </summary>
    public interface ICheckout
    {
        /// <summary>
        /// A URL that identifies the store and product, for Google's information dialog,
        /// which is shown before the real URL (with its encrypted payload) exists.
        /// </summary>
        string PreviewUrl(string productId);

        /// <summary>
        /// Asks the backend (/encode) for the signed payload and returns the complete
        /// store URL, or null if that failed. A null token is a checkout with no
        /// Google program (the Editor, iOS).
        /// </summary>
        Task<string> PrepareUrlAsync(string productId, SteeringToken? token);

        /// <summary>Opens the store URL: in the app's own window on Android, which every Google program's checkout requires.</summary>
        void Open(string url);

        /// <summary>
        /// Tells the backend the player followed the link out, which starts the 24-hour
        /// window Google's fee covers: a later purchase by another route (an emailed store
        /// link) is reported under this click. Only Billing Choice needs it, because its
        /// checkout is prepared before the player has picked the link. Best effort: it
        /// never throws, and the order made in this checkout is reported from its own tag
        /// either way.
        /// </summary>
        Task RecordLinkFollowedAsync(SteeringToken token);

        /// <summary>
        /// iOS: like <see cref="PrepareUrlAsync"/>, but the order is tagged with Apple's
        /// External Purchase tokens (one on Japan's storefront, two on the EU's) so the
        /// webhook can match the sale back to the tap that started it.
        /// </summary>
        Task<string> PrepareAppleUrlAsync(string productId, string[] externalPurchaseTokens, string[] externalPurchaseTokenTypes);

        /// <summary>
        /// iOS: records the tap through Apple's disclosure notice on the backend, which
        /// starts Apple's 7-day commission window. Best effort: it never throws.
        /// </summary>
        Task RecordExternalPurchaseTapAsync(string token, string tokenType, string productId, string purchaseAttemptId);
    }

    internal static class CheckoutExtensions
    {
        /// <summary>
        /// Tags the order with the player's Google token and opens the FastSpring
        /// checkout in the app's own window, as every Google program requires. Returns
        /// false if the checkout couldn't be prepared.
        /// </summary>
        internal static async Task<bool> OpenInAppAsync(this ICheckout checkout, string productId, SteeringToken token)
        {
            var url = await checkout.PrepareUrlAsync(productId, token);
            if (url == null)
            {
                Debug.LogError($"[Checkout] Couldn't prepare the checkout for \"{productId}\".");
                return false;
            }

            Debug.Log("[Checkout] Opening the checkout.");
            checkout.Open(url);
            return true;
        }
    }

    /// <summary>
    /// One way of buying through Google: what a Buy tap does in some region. Every
    /// flow ends the same way. Either the FastSpring checkout opens (through
    /// <see cref="ICheckout"/>) or a Google Play purchase is verified and granted
    /// by the backend and consumed (through <c>PlayPurchase</c>), and the flow reports
    /// which as a <see cref="PurchaseOutcome"/>.
    /// </summary>
    internal abstract class PurchaseFlow : IDisposable
    {
        internal abstract Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout);

        /// <summary>Drains this flow's Java callbacks onto the main thread. Called every frame.</summary>
        internal virtual void PumpMainThreadCallbacks() { }

        public virtual void Dispose() { }

        /// <summary>
        /// Waits for a Google Play call that, like a connection, may never answer. A
        /// stuck call ends the attempt with a log line instead of freezing it.
        /// </summary>
        internal static async Task<(bool completed, T result)> WithTimeoutAsync<T>(Task<T> task, int timeoutMs)
        {
            if (await Task.WhenAny(task, Task.Delay(timeoutMs)) != task) return (false, default);
            return (true, await task);
        }
    }

    /// <summary>A flow that can't run here: another platform, or its client failed to initialize.</summary>
    internal sealed class UnavailableFlow : PurchaseFlow
    {
        readonly string m_Reason;

        internal UnavailableFlow(string reason)
        {
            m_Reason = reason;
        }

        internal override Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            Debug.LogWarning($"[PurchaseFlow] \"{request.ProductId}\": {m_Reason}");
            return Task.FromResult(PurchaseOutcome.Failed);
        }
    }

    /// <summary>
    /// The web checkout with no Google program, for platforms with no Google Play (the
    /// Editor and iOS), so the shop and the checkout can still be tried there. Never
    /// used on an Android device, where a purchase without a program is not allowed.
    /// </summary>
    internal sealed class DirectCheckoutFlow : PurchaseFlow
    {
        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            var url = await checkout.PrepareUrlAsync(request.ProductId, null);
            if (url == null) return PurchaseOutcome.Failed;

            checkout.Open(url);
            return PurchaseOutcome.ExternalCheckoutOpened;
        }
    }
}
