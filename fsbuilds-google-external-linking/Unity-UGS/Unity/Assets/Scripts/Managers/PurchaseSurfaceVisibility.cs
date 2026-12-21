using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Managers
{
    /// <summary>
    /// Shows each group of shop objects only when the player's Google Play
    /// country calls for it (see StoreRegion), and hides everything until
    /// Google has answered. Put this on an object that stays active (a screen
    /// root, say) and fill in the groups:
    ///   US (External Content Links)            "Buy on the web" + native Buy
    ///   UK, Australia, Japan (Billing Choice)  one Buy (opens Google's choice prompt)
    ///   user choice billing countries          one Buy (opens Google's choice screen)
    ///   alternative billing only countries     one Buy (FastSpring checkout inside the app)
    ///   anywhere else                          native Buy only
    /// Anything that mentions buying through FastSpring (a banner, a label, a
    /// panel) belongs in the same group as the button it refers to, not left
    /// visible on its own.
    /// </summary>
    public class PurchaseSurfaceVisibility : MonoBehaviour
    {
        [Tooltip("\"Buy on the web\" buttons and anything that refers to buying on the web. Shown in the US only.")]
        [SerializeField] private GameObject[] webBuyObjects;

        [Tooltip("The native Google Play Buy buttons. Shown in the US and everywhere no program applies.")]
        [SerializeField] private GameObject[] nativeBuyObjects;

        [Tooltip("The single Buy button, for every country that has a Google program except the US. What it opens depends on the country.")]
        [SerializeField] private GameObject[] singleBuyObjects;

        [Tooltip("Artwork for the single Buy button where it opens a choice (UK, Australia, Japan, Ireland): a plain \"Buy Now\". Leave empty to keep the button's own artwork. In the US the button keeps its own \"Buy Direct\" artwork.")]
        [SerializeField] private Sprite buyNowSprite;

        private Image m_SingleImage;
        private Sprite m_DirectSprite;

        // The button that is always there (the single one) goes on top and the
        // native one below it, so where the native button is hidden the empty
        // space is at the bottom. Swaps the two positions if the single button
        // is currently lower, so it doesn't matter which way the prefab has them.
        private void Awake()
        {
            var single = First(singleBuyObjects);
            if (single == null) return;

            m_SingleImage = single.GetComponent<Image>();
            if (m_SingleImage != null) m_DirectSprite = m_SingleImage.sprite;

            var native = First(nativeBuyObjects);
            if (native == null) return;

            var singleRect = single.transform as RectTransform;
            var nativeRect = native.transform as RectTransform;
            if (singleRect == null || nativeRect == null || singleRect.parent != nativeRect.parent) return;
            if (singleRect.anchoredPosition.y >= nativeRect.anchoredPosition.y) return;

            var singlePosition = singleRect.anchoredPosition;
            singleRect.anchoredPosition = nativeRect.anchoredPosition;
            nativeRect.anchoredPosition = singlePosition;
        }

        private static GameObject First(GameObject[] objects)
        {
            if (objects == null) return null;

            foreach (var go in objects)
            {
                if (go != null) return go;
            }

            return null;
        }

        private void OnEnable()
        {
            StoreRegion.Changed += Apply;
            Apply(StoreRegion.Surface);
        }

        private void OnDisable()
        {
            StoreRegion.Changed -= Apply;
        }

        // An object listed in more than one group (the same button serving the
        // US web flow and the single-Buy regions, say) is shown if ANY of its
        // groups applies, so the order the groups are processed in can't hide it.
        private void Apply(PurchaseSurface surface)
        {
            var resolved = StoreRegion.HasResolved;

            var showWeb = resolved && surface == PurchaseSurface.ContentLinksAndNative;
            var showNative = resolved && (surface == PurchaseSurface.ContentLinksAndNative || surface == PurchaseSurface.NativeOnly);
            var showSingle = resolved && (surface == PurchaseSurface.BillingChoice || surface == PurchaseSurface.UserChoiceBilling || surface == PurchaseSurface.AlternativeBillingOnly);

            if (m_SingleImage != null && resolved)
            {
                m_SingleImage.sprite = showSingle && buyNowSprite != null ? buyNowSprite : m_DirectSprite;
            }

            var shown = new HashSet<GameObject>();
            if (showWeb) AddAll(shown, webBuyObjects);
            if (showNative) AddAll(shown, nativeBuyObjects);
            if (showSingle) AddAll(shown, singleBuyObjects);

            SetAll(webBuyObjects, shown);
            SetAll(nativeBuyObjects, shown);
            SetAll(singleBuyObjects, shown);
        }

        private static void AddAll(HashSet<GameObject> set, GameObject[] objects)
        {
            if (objects == null) return;

            foreach (var go in objects)
            {
                if (go != null) set.Add(go);
            }
        }

        private static void SetAll(GameObject[] objects, HashSet<GameObject> shown)
        {
            if (objects == null) return;

            foreach (var go in objects)
            {
                if (go != null) go.SetActive(shown.Contains(go));
            }
        }
    }
}
