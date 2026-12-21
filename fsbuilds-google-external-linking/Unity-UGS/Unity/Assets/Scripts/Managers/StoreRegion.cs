using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Managers
{
    /// <summary>What the shop shows, decided by the player's Google Play country.</summary>
    public enum PurchaseSurface
    {
        /// <summary>Everywhere else: the native Google Play Buy button only.</summary>
        NativeOnly,

        /// <summary>US (External Content Links): a "Buy on the web" button and a native Buy button.</summary>
        ContentLinksAndNative,

        /// <summary>UK, Australia, Japan (Billing Choice): one Buy button that opens Google's choice prompt.</summary>
        BillingChoice,

        /// <summary>Ireland (user choice billing): one Buy button that opens Google's choice screen, Google Play beside the FastSpring checkout in the app.</summary>
        UserChoiceBilling,

        /// <summary>The rest of the EEA (alternative billing without user choice): one Buy button that opens the FastSpring checkout inside the app, with no Google Play option.</summary>
        AlternativeBillingOnly
    }

    /// <summary>
    /// The player's Google Play country and the shop surface that goes with it.
    /// The country is asked of Google Play directly (BillingConfig.getCountryCode),
    /// not inferred from device locale and not read from any billing program, so
    /// deciding what to draw needs no program enrollment and shows no dialog.
    ///
    /// Which program each country uses is the developer's decision, made per country in
    /// Play Console and mirrored in the lists below. Google allows only one program per app
    /// per country ("you may only select one program at a time per country", Play Console
    /// Help, "Enrolling in the user choice billing pilot", answer 12570971), so a country
    /// belongs in at most one list, and each list has to match the app's enrollment. This
    /// reference build assigns them so that every program is shown once:
    ///   US                                  -> External Content Links
    ///   UK, Australia, Japan                -> Billing Choice
    ///   Ireland                             -> user choice billing (Google Play beside FastSpring)
    ///   the other 29 EEA countries          -> alternative billing without user choice
    ///   anything else                       -> native only (Brazil and South Africa too: Google's
    ///     user choice billing page limits them to non-gaming apps, and a Brazil test of this game
    ///     showed no choice screen; South Korea and India too, which are each their own Google
    ///     program that this build does not cover)
    /// Move a country between the lists to change its program; nothing else in the app needs to
    /// change. US territories are not listed: Google's page says "the US and its territories"
    /// without naming them, so only "US" matches here.
    ///
    /// Android starts out unresolved and every shop group stays hidden until
    /// Google answers, so nothing flashes on screen for a player it doesn't apply
    /// to. If Google can't be reached the surface stays native only.
    ///
    /// This only decides what to draw. Each purchase still checks with Google
    /// when it starts (the program APIs the flow calls anyway), because Google
    /// notes the country "can change and should not be cached".
    /// </summary>
    public static class StoreRegion
    {
        // ---- WHICH PROGRAM EACH COUNTRY USES: edit these lists to match your Play Console ----

        static readonly HashSet<string> k_ContentLinks = new() { "US" };

        static readonly HashSet<string> k_BillingChoice = new() { "GB", "AU", "JP" };

        static readonly HashSet<string> k_UserChoiceBilling = new() { "IE" };

        // The EEA (30 countries, the list on Google's EEA FAQ) except Ireland, which is on user
        // choice billing above.
        static readonly HashSet<string> k_AlternativeBillingOnly = new()
        {
            "AT", "BE", "BG", "HR", "CY", "CZ", "DK", "EE", "FI", "FR",
            "DE", "GR", "HU", "IS", "IT", "LV", "LI", "LT", "LU",
            "MT", "NL", "NO", "PL", "PT", "RO", "SK", "SI", "ES", "SE"
        };

        public static PurchaseSurface Surface { get; private set; } = PurchaseSurface.NativeOnly;
        public static bool HasResolved { get; private set; }

        /// <summary>Raised on the main thread whenever the surface changes (and on the first answer).</summary>
        public static event Action<PurchaseSurface> Changed;

        // Used on platforms with no Google Play (the Editor, iOS) so every
        // surface can still be exercised. Ignored on Android devices.
        public static string TestCountry { get; set; } = "US";

        static bool s_Refreshing;
        static bool s_Checked;

        // Statics survive Editor play sessions when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Surface = PurchaseSurface.NativeOnly;
            HasResolved = false;
            s_Refreshing = false;
            s_Checked = false;
            Changed = null;
        }

        public static PurchaseSurface SurfaceFor(string country)
        {
            if (string.IsNullOrEmpty(country)) return PurchaseSurface.NativeOnly;

            country = country.ToUpperInvariant();
            if (k_ContentLinks.Contains(country)) return PurchaseSurface.ContentLinksAndNative;
            if (k_BillingChoice.Contains(country)) return PurchaseSurface.BillingChoice;
            if (k_UserChoiceBilling.Contains(country)) return PurchaseSurface.UserChoiceBilling;
            if (k_AlternativeBillingOnly.Contains(country)) return PurchaseSurface.AlternativeBillingOnly;
            return PurchaseSurface.NativeOnly;
        }

        // Google allows one program per country, so a country listed twice is a mistake in
        // the lists above (the first match would win and the Console would disagree).
        static void WarnIfACountryHasTwoPrograms()
        {
            var seen = new HashSet<string>();
            foreach (var list in new[] { k_ContentLinks, k_BillingChoice, k_UserChoiceBilling, k_AlternativeBillingOnly })
            {
                foreach (var country in list)
                {
                    if (!seen.Add(country))
                    {
                        Debug.LogError($"[StoreRegion] {country} is listed under more than one program. Google allows one program per country.");
                    }
                }
            }
        }

        public static async Task RefreshAsync()
        {
            if (s_Refreshing) return;
            s_Refreshing = true;
            if (!s_Checked)
            {
                s_Checked = true;
                WarnIfACountryHasTwoPrograms();
            }

            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                var country = await LookupCountryAsync();

                // A failed lookup on return to the app must not throw away a
                // country Google already gave us, or the shop flips to native
                // only for no reason. Before the first answer it still falls
                // back to native only so something shows.
                if (country != null || !HasResolved) Set(country);

                // A lookup can fail because Google Play is slow to connect (seen
                // with a country override in Play Billing Lab, where the connection
                // took longer than the timeout). The shop has already settled on
                // native only above so something shows; keep trying in the
                // background and switch layouts when the country comes back.
                for (var retry = 0; country == null && retry < 3; retry++)
                {
                    await Task.Delay(5000);
                    country = await LookupCountryAsync();
                    if (country != null) Set(country);
                }
#else
                await Task.CompletedTask;
                Set(TestCountry);
#endif
            }
            finally
            {
                s_Refreshing = false;
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static async Task<string> LookupCountryAsync()
        {
            try
            {
                return await GoogleBillingManager.Instance.GetPlayCountryAsync();
            }
            catch (Exception e)
            {
                // Failing to find out leaves the player on native only: the safe
                // side is not showing a way to buy outside Google Play.
                Debug.LogError($"[StoreRegion] Country lookup failed: {e.Message}");
                return null;
            }
        }
#endif

        static void Set(string country)
        {
            var surface = SurfaceFor(country);
            var changed = !HasResolved || surface != Surface;
            Surface = surface;
            HasResolved = true;
            Debug.Log($"[StoreRegion] Play country: {(string.IsNullOrEmpty(country) ? "unknown" : country)} -> {surface}");
            if (changed) Changed?.Invoke(surface);
        }
    }
}
