#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;

namespace Providers
{
    /// <summary>
    /// Opens the checkout in the app's own WebView activity (WebViewActivity). Every Google
    /// program's checkout needs this: the payment has to stay inside the app.
    /// </summary>
    public class WebViewProvider : IShopProvider
    {
        public void OpenStore(string url)
        {
            Debug.Log("[WebViewProvider] Opening the checkout.");
            using var webViewProvider = new AndroidJavaClass("com.ollieinteractive.store.WebViewProvider");
            webViewProvider.CallStatic("openUrl", url);
        }
    }
}
#endif
