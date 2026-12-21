using System;
using Managers;
using UnityEngine;

namespace Utils
{
    public class DeepLinkHandler : MonoBehaviour
    {
        private bool m_IsHandlingDeeplink = false;

        // Application.absoluteURL keeps the last link for the whole session, and the
        // main scene reloads after every round, so only the first Awake may replay it.
        private static bool s_StartupUrlChecked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_StartupUrlChecked = false;

        private void Awake()
        {
            Application.deepLinkActivated += OnDeepLinkActivated;

            var firstAwake = !s_StartupUrlChecked;
            s_StartupUrlChecked = true;
            if (firstAwake && !string.IsNullOrEmpty(Application.absoluteURL))
            {
                OnDeepLinkActivated(Application.absoluteURL);
            }
        }

        // The scene is reloaded, which destroys this object, but the static event
        // would keep calling it, and every reload would add one more handler.
        private void OnDestroy()
        {
            Application.deepLinkActivated -= OnDeepLinkActivated;
        }

        public void OnDeepLinkActivated(string url)
        {
            Debug.Log("[DeepLinkHandler] DeepLink activated.");
            CheckDeeplink(url);
        }

        private void Update()
        {
#if UNITY_EDITOR
            if (Input.GetKeyUp(KeyCode.D))
            {
                Debug.Log("[DeepLinkHandler] Testing deep link with 'fastspring://shop-return' URL");
                CheckDeeplink("fastspring://shop-return?amount=100");
            }
#endif
        }

        private async void CheckDeeplink(string url)
        {
            if (m_IsHandlingDeeplink)
            {
                Debug.LogWarning("[DeepLinkHandler] Already handling a deeplink, skipping.");
                return;
            }

            m_IsHandlingDeeplink = true;

            try
            {
                // Exactly fastspring://shop-return: a prefix test would also accept
                // fastspring://shop-returnX, and any app or web page can open this scheme.
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                    || uri.Scheme != "fastspring"
                    || uri.Host != "shop-return")
                {
                    return;
                }

                Debug.Log("[DeepLinkHandler] Handling FastSpring return URL");

                var queryParams = System.Web.HttpUtility.ParseQueryString(uri.Query);
                if (queryParams["status"] == "cancelled")
                {
                    // The player left the checkout without buying: back to the game, no thank-you.
                    Debug.Log("[DeepLinkHandler] Checkout cancelled, nothing was bought.");
                    return;
                }

                // On a cold launch via this deep link, Awake() calls into
                // this method synchronously before Unity's Script Execution
                // Order guarantees AuthManager (or EconomyManager) has run
                // its own Awake yet — there's no Script Execution Order
                // asset configured for this project, so *.Instance can
                // still be null here. Without this wait, that used to throw
                // an NRE (caught below, but silently — the whole purchase
                // confirmation and balance refresh for that launch were lost
                // with only a log line).
                if (!await WaitUntilReadyAsync(() => AuthManager.Instance != null && EconomyManager.Instance != null))
                {
                    Debug.LogError("[DeepLinkHandler] AuthManager/EconomyManager never initialized in time — aborting deep link handling.");
                    return;
                }

                if (!AuthManager.Instance.IsSignedIn)
                {
                    Debug.Log("[DeepLinkHandler] Player not signed in, showing login UI");
                    await AuthManager.Instance.SignInAsync();
                }

                var amountStr = queryParams["amount"];

                if (int.TryParse(amountStr, out var amount))
                {
                    Debug.Log($"[DeepLinkHandler] Received purchased amount: {amount}");
                    EconomyManager.Instance.ShowThanksYouPopup(amount);

                    var balanceChanged = await EconomyManager.Instance.PollUntilBalanceChangesAsync(timeoutMs: 60000);
                    if (!balanceChanged)
                    {
                        Debug.LogWarning("[DeepLinkHandler] Balance never changed within the timeout — the purchase may not have been granted yet.");
                    }
                }
                else
                {
                    Debug.LogWarning("[DeepLinkHandler] Invalid or missing 'amount' parameter.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[DeepLinkHandler] Error handling deeplink: {e.Message}");
            }
            finally
            {
                m_IsHandlingDeeplink = false;
            }
        }

        private static async System.Threading.Tasks.Task<bool> WaitUntilReadyAsync(Func<bool> ready, int timeoutMs = 5000)
        {
            const int pollMs = 50;
            var elapsedMs = 0;
            while (!ready())
            {
                if (elapsedMs >= timeoutMs) return false;
                await System.Threading.Tasks.Task.Delay(pollMs);
                elapsedMs += pollMs;
            }
            return true;
        }
    }
}
