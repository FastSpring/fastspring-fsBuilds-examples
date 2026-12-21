#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Purchasing.Models;

namespace Managers
{
    /// <summary>
    /// What happened when asking a Google program (External Content Links,
    /// Billing Choice, alternative billing only) to clear this purchase. The distinction between
    /// NotEligible and Failed is deliberate: "this player isn't in the program" is a
    /// normal outcome that routes them to Google Play Billing, while a transient
    /// failure must not be mistaken for it.
    /// </summary>
    internal enum ProgramOutcome { Ok, NotEligible, UserCanceled, Failed }

    internal readonly struct ProgramResult
    {
        internal readonly ProgramOutcome Outcome;
        internal readonly string Token;

        internal ProgramResult(ProgramOutcome outcome, string token = null)
        {
            Outcome = outcome;
            Token = token;
        }
    }

    internal static class ProgramCheck
    {
        /// <summary>
        /// Maps the response code of an eligibility check onto an outcome.
        /// BILLING_UNAVAILABLE is Google's own "this country or enrollment isn't eligible"
        /// answer (see the response handling sections of its in-app guides), and
        /// FEATURE_NOT_SUPPORTED means this device's Play Store can't do the program at
        /// all: both mean "not in the program", so the purchase belongs with Google Play
        /// Billing. Anything else (network, service, internal errors) is a failure to find
        /// out, which must not be treated as "not eligible".
        /// </summary>
        internal static ProgramOutcome FromAvailability(GoogleBillingResponseCode code)
        {
            switch (code)
            {
                case GoogleBillingResponseCode.Ok:
                    return ProgramOutcome.Ok;
                case GoogleBillingResponseCode.BillingUnavailable:
                case GoogleBillingResponseCode.FeatureNotSupported:
                    return ProgramOutcome.NotEligible;
                case GoogleBillingResponseCode.UserCanceled:
                    return ProgramOutcome.UserCanceled;
                default:
                    return ProgramOutcome.Failed;
            }
        }
    }
}
#endif
