using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers
{
    /// <summary>
    /// What a Buy tap tells the player outside Google's and FastSpring's own screens:
    /// a "Working..." cover while the app waits on Google or the backend (the wait
    /// before the FastSpring checkout can be a minute on a bad connection), and one
    /// short line when a purchase can't start or Google is still processing the
    /// payment. Built in code, so the scene needs no wiring.
    /// </summary>
    internal sealed class PurchaseStatus : MonoBehaviour
    {
        const float k_MessageSeconds = 4f;
        const int k_SortingOrder = 1000;

        GameObject m_Cover;
        GameObject m_Message;
        TextMeshProUGUI m_MessageText;
        Coroutine m_MessageRoutine;

        internal static PurchaseStatus Create()
        {
            var host = new GameObject("PurchaseStatus");
            DontDestroyOnLoad(host);
            return host.AddComponent<PurchaseStatus>();
        }

        void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = k_SortingOrder;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            gameObject.AddComponent<GraphicRaycaster>();

            // A dim cover that also swallows taps, so nothing behind it is pressed while waiting.
            m_Cover = NewPanel("Working", new Color(0f, 0f, 0f, 0.55f), blocksTaps: true, out var coverText);
            Stretch(m_Cover.GetComponent<RectTransform>());
            coverText.text = "Working...";
            m_Cover.SetActive(false);

            // A line near the bottom that lets taps through.
            m_Message = NewPanel("Message", new Color(0f, 0f, 0f, 0.85f), blocksTaps: false, out m_MessageText);
            var rect = m_Message.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 180f);
            rect.sizeDelta = new Vector2(920f, 150f);
            m_Message.SetActive(false);
        }

        internal void ShowWorking() => m_Cover.SetActive(true);

        internal void HideWorking() => m_Cover.SetActive(false);

        internal void ShowMessage(string text)
        {
            m_MessageText.text = text;
            m_Message.SetActive(true);
            if (m_MessageRoutine != null) StopCoroutine(m_MessageRoutine);
            m_MessageRoutine = StartCoroutine(HideMessageAfterDelay());
        }

        IEnumerator HideMessageAfterDelay()
        {
            yield return new WaitForSecondsRealtime(k_MessageSeconds);
            m_Message.SetActive(false);
            m_MessageRoutine = null;
        }

        GameObject NewPanel(string panelName, Color color, bool blocksTaps, out TextMeshProUGUI text)
        {
            var panel = new GameObject(panelName, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            var image = panel.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = blocksTaps;

            var label = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(panel.transform, false);
            Stretch(label.GetComponent<RectTransform>());
            text = label.GetComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 48f;
            text.color = Color.white;
            text.raycastTarget = false;
            return panel;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
