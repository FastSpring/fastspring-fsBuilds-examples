function isAppReturnUrl(value) {
    try {
        return new URL(value).protocol === "fastspring:";
    } catch (e) {
        return false;
    }
}

window.addEventListener("DOMContentLoaded", () => {
    const urlParams = new URLSearchParams(window.location.search);

    const product = urlParams.get("product");
    const securePayload = urlParams.get("securePayload");
    const secureKey = urlParams.get("secureKey");
    // Where the "return" button sends the player. Only the app's own scheme is
    // allowed: this value comes from the query string, and a link built with
    // returnUrl=javascript:... would otherwise run script on the checkout page.
    const requestedReturnUrl = urlParams.get("returnUrl");
    const returnUrl = isAppReturnUrl(requestedReturnUrl) ? requestedReturnUrl : null;

    if (!product || !securePayload || !secureKey) {
        document.getElementById("fsc-embedded-checkout-container").innerHTML = `
            <p>Missing product or token in URL parameters.</p>
        `;
        return;
    }

    const validProducts = {
        "coinpack-150": {
            title: "MEGA 100",
            subtitle: "Coin Pack + 50 Bonus Coins",
            image: "img/coin-webshop.png",
            type: "one-time",
            amount: 150, // coins granted; carried back to the app on the return URL
            thankYouMessage: "Thank you for buying the",
            productName: "MEGA 100 Coin Pack with<br>50 Bonus Coins!",
            completionMessage: "You have been charged"
        },
        "coinpack-200": {
            title: "200 COINS",
            subtitle: "Coin Pack",
            image: "img/coin-webshop.png",
            type: "one-time",
            amount: 200, // must match what the COINPACK-200 virtual purchase grants in Unity Economy
            thankYouMessage: "Thank you for buying the",
            productName: "200 Coin Pack!",
            completionMessage: "You have been charged"
        },
        "coinpack-500": {
            title: "500 COINS",
            subtitle: "Coin Pack",
            image: "img/coin-webshop.png",
            type: "one-time",
            amount: 500, // must match what the COINPACK-500 virtual purchase grants in Unity Economy
            thankYouMessage: "Thank you for buying the",
            productName: "500 Coin Pack!",
            completionMessage: "You have been charged"
        },
        "bronze-monthly": {
            title: "Photo App Premium",
            subtitle: "Monthly Subscription",
            image: "img/subscription-webshop.png",
            type: "subscription",
            thankYouMessage: "Thank you for subscribing to",
            productName: "Photo App Premium!",
            completionMessage: "Your subscription of"
        }
    };

    const productData = (Object.prototype.hasOwnProperty.call(validProducts, product) ? validProducts[product] : undefined);
    const header = document.getElementById("checkout-header");
    if (productData && header) {
        header.innerHTML = `
            <img src="${productData.image}" alt="${productData.title}" />
            <h1>${productData.title}</h1>
            <p>${productData.subtitle}</p>
        `;
    }

    const decodedPayload = decodeURIComponent(securePayload);
    const decodedKey = decodeURIComponent(secureKey);

    // Step 1: Construct secure payload
    fastspring.builder.secure(decodedPayload, decodedKey);

    // Add error handler. The error object is for the console, not the player, and an
    // alert() would never show in the app's WebView, so say it in the page.
    window.onFSError = function(error) {
        console.error("[WebCheckout] FastSpring Error:", error);
        const container = document.getElementById("fsc-embedded-checkout-container");
        if (!container) return;
        container.innerHTML = `
          <div class="thankyou-overlay">
            <div class="thankyou-card">
              <h2>Something went wrong</h2>
              <p>The checkout ran into a problem. Please go back and try again.</p>
              <button class="return-btn" onclick="redirectBack(true)">Return Back</button>
            </div>
          </div>
        `;
    };

    // Step 2: Handle post-checkout popup closure
    window.onFSPopupClosed = function(orderReference) {
        const container = document.getElementById("fsc-embedded-checkout-container");
        const header = document.getElementById("checkout-header");
        if (header) header.style.display = "none";

        if (orderReference && orderReference.reference) {
            // Purchase completed successfully
            container.innerHTML = `
              <div class="thankyou-overlay">
                <div class="thankyou-card">
                  <p class="thankyou-message">Purchase Successful!</p>
                  <p>Returning to game...</p>
                  <button class="return-btn" onclick="redirectBack()">OK</button>
                </div>
              </div>
            `;

            // Auto-return after 3 seconds if OK not tapped
            setTimeout(() => {
                redirectBack();
            }, 3000);

        } else {
            // Purchase cancelled
            container.innerHTML = `
                <div class="thankyou-overlay">
                    <div class="thankyou-card">
                        <h2>Purchase Cancelled</h2>
                        <p>No order was completed.</p>
                        <button class="return-btn" onclick="redirectBack(true)">Return Back</button>
                    </div>
                </div>
            `;
        }
    };

    // Step 3: Handle return
    window.redirectBack = function (cancelled) {
        if (returnUrl && cancelled === true) {
            // Nothing was bought, so no amount: the game must not show a thank-you.
            window.location.href = `${returnUrl}?status=cancelled`;
            return;
        }
        if (returnUrl) {
            const productInfo = (Object.prototype.hasOwnProperty.call(validProducts, product) ? validProducts[product] : undefined);
            const isSubscription = productInfo?.type === "subscription";

            const params = new URLSearchParams();
            if (!isSubscription && productInfo?.amount) {
                params.set("amount", String(productInfo.amount));
            }
            const query = params.toString();
            window.location.href = query ? `${returnUrl}?${query}` : returnUrl;
        }
    };
});
