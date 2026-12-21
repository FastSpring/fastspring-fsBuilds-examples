using UnityEngine;

namespace Providers
{
    public class WebController : IShopProvider
    {
        public void OpenStore(string url)
        {
            Debug.Log("[WebController] Opening the checkout.");
            Application.OpenURL(url);
        }
    }
}
