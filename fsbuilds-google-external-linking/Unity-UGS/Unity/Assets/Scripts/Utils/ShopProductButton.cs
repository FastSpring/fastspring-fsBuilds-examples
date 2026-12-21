using System.Collections;
using Managers;
using UnityEngine;
using UnityEngine.UI;

namespace Utils
{
    [RequireComponent(typeof(RectTransform))]
    public class ShopProductButton : MonoBehaviour
    {
        /// <summary>What this button does when tapped. See PurchaseSurfaceVisibility for which ones show where.</summary>
        public enum BuyMode
        {
            /// <summary>The one Buy button for every country with a Google program except the US: what it opens depends on the country.</summary>
            Single,
            /// <summary>"Buy on the web" (US): the External Content Links flow.</summary>
            Web,
            /// <summary>The native Google Play Buy button.</summary>
            Native
        }

        [SerializeField] private string productId;
        [SerializeField] private BuyMode buyMode = BuyMode.Single;
        [SerializeField] private float clickCooldown = 1.0f;

        private Button _button;
        private bool _clickBlocked;

        private void Awake()
        {
            _button = GetComponentInChildren<Button>();
            if (_button == null)
            {
                Debug.LogError("[ShopProductButton] No Button component found in children.");
                enabled = false;
                return;
            }

            _button.onClick.RemoveAllListeners();
            _button.onClick.AddListener(OnClick);
        }

        // A coroutine dies when its object is deactivated, and the shop groups
        // are hidden and shown as the Play country resolves. If that happens
        // inside the cooldown, the button would stay blocked and grayed out.
        private void OnDisable()
        {
            _clickBlocked = false;
            if (_button != null) _button.interactable = true;
        }

        private void OnClick()
        {
            if (_clickBlocked) return;

            if (string.IsNullOrEmpty(productId))
            {
                Debug.LogWarning("[ShopProductButton] Product ID is not set.");
                return;
            }

            // Disable button immediately to give visual feedback while store loads
            _button.interactable = false;

            switch (buyMode)
            {
                case BuyMode.Web:
                    ShoppingManager.Instance.OpenStore(productId);
                    break;
                case BuyMode.Native:
                    ShoppingManager.Instance.BuyNative(productId);
                    break;
                default:
                    ShoppingManager.Instance.BuySingle(productId);
                    break;
            }

            StartCoroutine(ClickCooldownRoutine());
        }

        private IEnumerator ClickCooldownRoutine()
        {
            _clickBlocked = true;
            yield return new WaitForSeconds(clickCooldown);
            _clickBlocked = false;
            _button.interactable = true;
        }
    }
}
