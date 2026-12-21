using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using Managers;
using Utils;
#endif

namespace Debugging
{
    /// <summary>
    /// Manual test surface for the Billing Choice purchase flow (BillingChoiceFlow) —
    /// a deliberately separate on-screen panel that runs it directly with a test product.
    ///
    /// Hidden until revealed: tap the top-left corner of the screen 5 times
    /// within 3 seconds. No build flag is needed (an earlier version required a
    /// Development Build or the BILLING_CHOICE_DEBUG define, and a build made
    /// without either silently had no button). Because nothing uploaded to the
    /// stores for these demos is ever public, an always-compiled but hidden
    /// panel is fine, and it keeps demos clean until someone reveals it.
    ///
    /// The panel also mirrors the billing log lines (see k_LogPrefixes) on screen, so a
    /// Play-installed build can be tested without adb — Google's debug message
    /// for a failure shows up right in the panel.
    ///
    /// The class itself compiles everywhere (so it can be attached in the Unity
    /// Editor and its Test Product Id field shows up in the Inspector); the
    /// behavior is Android-device only.
    ///
    /// Setup: attach this component to a GameObject in MainScene (it reads
    /// StoreConfig.Current, which ShoppingManager sets in that scene) — no
    /// Canvas/UI setup needed, OnGUI draws directly. Sign in with a license
    /// tester account whose Play country is an eligible one (see Play Billing
    /// Lab) before tapping the button, or the flow will report
    /// BILLING_UNAVAILABLE and stop there.
    ///
    /// The flow is verified and in the real shop (ShoppingManager.BuySingle), so
    /// this panel is only for re-testing it in isolation.
    /// </summary>
    public class BillingChoiceDebugTrigger : MonoBehaviour
    {
        [Tooltip("One of the real Play Console product IDs, e.g. coinpack_100, uncommoneggs_10, rareeggs_10, legendaryeggs_10.")]
        public string testProductId = "coinpack_100";

#if UNITY_ANDROID && !UNITY_EDITOR
        const int k_TapsToReveal = 5;
        const float k_TapWindowSeconds = 3f;
        const int k_MaxLogLines = 14;

        bool m_Revealed;
        int m_TapCount;
        float m_FirstTapTime;
        bool m_Running;
        string m_Status = "Tap the button to test Billing Choice";

        readonly List<string> m_LogLines = new();
        readonly object m_LogLock = new();
        GUIStyle m_LabelStyle;
        GUIStyle m_ButtonStyle;
        GUIStyle m_LogStyle;

        void OnEnable() => Application.logMessageReceived += OnLogMessage;
        void OnDisable() => Application.logMessageReceived -= OnLogMessage;

        static readonly string[] k_LogPrefixes =
        {
            "[GoogleBillingManager]", "[BillingChoiceFlow]", "[BillingChoiceClient]", "[BillingChoiceDebugTrigger]",
            "[NativePlayFlow]", "[UserChoiceFlow]", "[ContentLinksFlow]", "[AlternativeBillingOnlyFlow]", "[PlayBillingClient]", "[AlternativeBillingClient]",
            "[PlayPurchase]", "[PurchaseFlow]", "[Billing]", "[Checkout]", "[StoreRegion]"
        };

        static bool IsBillingLogLine(string condition)
        {
            foreach (var prefix in k_LogPrefixes)
            {
                if (condition.StartsWith(prefix, System.StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // Can be called from any thread, hence the lock.
        void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (!IsBillingLogLine(condition)) return;

            lock (m_LogLock)
            {
                m_LogLines.Add(condition.Length > 300 ? condition.Substring(0, 300) : condition);
                if (m_LogLines.Count > k_MaxLogLines) m_LogLines.RemoveAt(0);
            }
        }

        void Update()
        {
            if (m_Revealed || !Input.GetMouseButtonDown(0)) return;

            // Touches are reported as mouse input by the old Input Manager this
            // project uses (activeInputHandler: 0). Origin is bottom-left.
            var p = Input.mousePosition;
            var inCorner = p.x < Screen.width * 0.2f && p.y > Screen.height * 0.85f;
            if (!inCorner)
            {
                m_TapCount = 0;
                return;
            }

            if (m_TapCount == 0 || Time.unscaledTime - m_FirstTapTime > k_TapWindowSeconds)
            {
                m_TapCount = 0;
                m_FirstTapTime = Time.unscaledTime;
            }

            m_TapCount++;
            if (m_TapCount >= k_TapsToReveal)
            {
                m_Revealed = true;
                Debug.Log("[BillingChoiceDebugTrigger] Debug panel revealed.");
            }
        }

        void EnsureStyles()
        {
            if (m_LabelStyle != null) return;

            // Sized from the screen width so it's readable on a high-density
            // phone (default IMGUI text is tiny there).
            m_LabelStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.width / 34f), wordWrap = true };
            m_ButtonStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(Screen.width / 30f) };
            m_LogStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.width / 42f), wordWrap = true };
        }

        void OnGUI()
        {
            if (!m_Revealed) return;
            EnsureStyles();

            var width = Screen.width - 40f;
            var logHeight = Screen.height * 0.45f;
            GUI.Box(new Rect(20, 100, width, 180 + logHeight), "");

            GUI.Label(new Rect(30, 105, width - 20, 70), $"v{Application.version} — {m_Status}", m_LabelStyle);

            GUI.enabled = !m_Running;
            if (GUI.Button(new Rect(30, 180, width - 20, 90), $"Test Billing Choice ({testProductId})", m_ButtonStyle))
            {
                _ = RunTestAsync();
            }
            GUI.enabled = true;

            string text;
            lock (m_LogLock) text = string.Join("\n", m_LogLines);
            GUI.Label(new Rect(30, 285, width - 20, logHeight), text, m_LogStyle);
        }

        async System.Threading.Tasks.Task RunTestAsync()
        {
            m_Running = true;
            m_Status = "Starting...";

            try
            {
                if (AuthManager.Instance == null || !AuthManager.Instance.IsSignedIn)
                {
                    m_Status = "Not signed in — sign in first, then tap again.";
                    return;
                }

                if (StoreConfig.Current == null)
                {
                    m_Status = "StoreConfig.Current is null — make sure ShoppingManager has run its Awake() first.";
                    return;
                }

                m_Status = "Running — watch for Google's choice screen.";
                Debug.Log("[BillingChoiceDebugTrigger] Starting the Billing Choice flow.");

                // The test product is a Play product ID, used for the FastSpring side too.
                var outcome = await GoogleBillingManager.Instance.BillingChoice.PurchaseAsync(
                    new PurchaseRequest(testProductId, testProductId),
                    new Checkout(StoreConfig.Current));

                m_Status = $"Finished ({outcome}) — see the log lines below.";
            }
            catch (System.Exception e)
            {
                m_Status = $"Threw: {e.Message}";
                Debug.LogError($"[BillingChoiceDebugTrigger] {e}");
            }
            finally
            {
                m_Running = false;
            }
        }
#endif
    }
}
