#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Managers
{
    /// <summary>
    /// iOS: Apple's External Purchase Link flow. Until Apple grants the External Purchase
    /// entitlement, App Review requires real native IAP for digital currency, so a player
    /// who is not eligible buys through native Apple IAP. The check flips to the external
    /// path by itself the moment Apple grants the entitlement.
    ///
    /// For an eligible player the tokens are fetched, and each tap recorded, before the
    /// checkout is prepared. Every token has to be tagged onto the FastSpring order at
    /// encode time, because that tag is the only shared key between "the player tapped
    /// Buy" and "FastSpring says the order completed": the order.completed webhook uses it
    /// to match the sale to the tap that started Apple's 7-day window.
    /// </summary>
    internal sealed class AppleExternalPurchaseFlow : PurchaseFlow
    {
        internal override async Task<PurchaseOutcome> PurchaseAsync(PurchaseRequest request, ICheckout checkout)
        {
            var eligible = await AppleExternalPurchaseManager.Instance.IsEligibleAsync();
            if (!eligible)
            {
                Debug.Log("[AppleExternalPurchaseFlow] Not eligible for external purchase, routing through native Apple IAP instead.");
                AppleNativeIAPManager.Instance.PurchaseProduct(request.ProductId);
                return PurchaseOutcome.None;
            }

            string[] tokens = null;
            string[] tokenTypes = null;

            // EU storefronts return two tokens (Acquisition and Services), Japan one (LinkOut).
            var appleTokens = await AppleExternalPurchaseManager.Instance.GetExternalPurchaseTokens();
            if (appleTokens.Length > 0)
            {
                tokens = new string[appleTokens.Length];
                tokenTypes = new string[appleTokens.Length];

                // Shared by every token from this one attempt, so the reporting job can tell
                // that an Acquisition and a Services token are one purchase and not report
                // the sale twice.
                var purchaseAttemptId = Guid.NewGuid().ToString();

                for (var i = 0; i < appleTokens.Length; i++)
                {
                    tokens[i] = appleTokens[i].Token;
                    tokenTypes[i] = appleTokens[i].TokenType;

                    // Apple's commission window starts at this tap and Apple never sees it, so it
                    // is recorded now, and a failed call does not stop the purchase.
                    await checkout.RecordExternalPurchaseTapAsync(tokens[i], tokenTypes[i], request.ProductId, purchaseAttemptId);
                }
            }

            var url = await checkout.PrepareAppleUrlAsync(request.ProductId, tokens, tokenTypes);
            if (url == null) return PurchaseOutcome.Failed;

            checkout.Open(url);
            return PurchaseOutcome.ExternalCheckoutOpened;
        }
    }
}
#endif
