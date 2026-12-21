# Unity client

> **Note:** This README was written by AI and may contain errors. Check it against the code and the linked documentation before relying on it.

> fsBuilds is intended as a reference example, not an actively maintained SDK or library. This build and the accompanying documentation reflect the FastSpring and Google Play APIs as of the publish date and may not account for later changes to either platform. Check the linked documentation for current behavior before building on it.

This Unity project is part of the EggBlast Arena example build. See the [main README](../../README.md#programs) for the Google programs it demonstrates, and the guide for the program you want to use. It opens a FastSpring web-based store with a secure backend payload, and it supports:

- Opening a web-based store to buy in-game currency.
- Handling FastSpring return deep links, for example `fastspring://shop-return`.
- Polling Unity Gaming Services (UGS) Economy to confirm the balance update after a purchase.
- Showing a thank-you popup with the purchased coin amount.

## Requirements

- Unity 6 (the project is built with 6000.0.59f2)
- Unity Authentication and Economy
- .NET Standard 2.1 compatibility

## Configuration

### StoreConfig

In the Unity project, open the **`StoreConfig`** ScriptableObject and replace each field with your own value. The checked-in defaults point at `http://localhost:8080`, where the example backend runs locally.

| Field | Description |
|---|---|
| `backendBaseUrl` | URL of your backend. Every script reads the backend address from here, for example `http://localhost:8080` |
| `storeBaseUrl` | URL of the local or deployed checkout page, for example `http://localhost:8080` |
| `returnUrl` | Deep link back into the Unity app, for example `fastspring://shop-return` |
| `purchaseCreatorEndpoint` | URL of the backend endpoint that builds the FastSpring secure payload |

### Products

Each product you sell needs a FastSpring product whose path matches the `product` the client sends to the backend. The backend also uses that value, in capitals, to pick the UGS Economy virtual purchase to grant.

### Economy

This build uses Unity Gaming Services Economy. Make sure your project:

- Has Unity Authentication and Economy set up in the Unity dashboard.
- Uses a currency with the ID `COINS`, or change the ID in `EconomyManager`.

## Deep link handling

Unity listens for deep links such as this one. For background, see Unity's [deep linking documentation](https://docs.unity3d.com/6000.1/Documentation/Manual/deep-linking.html).

```
fastspring://shop-return?amount=150
```

The deep link handler:

- Parses the `amount` query parameter.
- Signs the player in again if they are not signed in.
- Shows a thank-you popup.
- Starts polling Economy for the new balance.

To test a deep link in the Unity Editor, press the **D** key in play mode.

### Polling Economy after a purchase

When a player finishes paying, the checkout returns to the game by deep link. At that point the client does not know whether the backend has credited the purchase in UGS Economy yet. The webhook from FastSpring to your backend to UGS can take a few seconds, and UGS does not push updates to clients.

`EconomyManager.PollUntilBalanceChangesAsync` polls until the coin balance changes, so the player sees the new balance without restarting the app or refreshing by hand.

```csharp
EconomyManager.Instance.ShowThanksYouPopup(delta);
```

## Opening a secure FastSpring purchase

The Unity client does not build the FastSpring session itself. It asks your backend to:

1. Verify the player with the access token the client sends.
2. Encrypt the purchase data into a FastSpring secure payload.
3. Return the payload and key, so the client can build the store URL.

This keeps the product data tamper-proof and ties the purchase to the signed-in player.

### Step 1: Send the request

When the player taps to buy an item, the client sends a POST request to your backend with these headers:

```csharp
request.SetRequestHeader("Content-Type", "application/json");
request.SetRequestHeader("Authorization", unityAccessToken);
```

The body carries the product, plus the transaction token for the Google program that applies, if there is one:

```json
{
  "product": "coinpack-500"
}
```

The token fields are `googleExternalTransactionToken` (external content links), `googleBillingChoiceTransactionToken` (billing choice) and `googleAlternativeBillingTransactionToken` (user choice billing and alternative billing only). Each program's guide describes where its token comes from.

### Step 2: Open the returned URL

The backend answers with the values for the store URL:

```
https://<your-checkout-page>?
product=coinpack-500&
securePayload=<payload>&
secureKey=<key>&
returnUrl=fastspring://shop-return
```

## Opening the web store

The store opens through an `IShopProvider`, so each platform can use the browsing option that suits it.

| Implementation | Description |
|---|---|
| `WebViewProvider` (Android) | Opens the store in the app's own WebView activity. Every Google program's checkout in this build uses it. |
| `WebController` (Editor, fallback) | Opens the store with `Application.OpenURL`. |

The provider is chosen at runtime with conditional compilation:

```csharp
// Managers/Checkout.cs
public void Open(string url)
{
    IShopProvider shopProvider;
#if UNITY_EDITOR
    shopProvider = new WebController();
#elif UNITY_ANDROID
    shopProvider = new WebViewProvider();
#else
    shopProvider = new WebController();
#endif
    shopProvider.OpenStore(url);
}
```

### Android WebView

The checkout opens in `WebViewActivity`, a full-screen WebView with JavaScript and the Payment Request API enabled for Google Pay, and with file and content access turned off. `WebViewProvider.java` starts it. When the checkout finishes, its page navigates to `fastspring://shop-return?...`, which `WebViewActivity` turns into an intent for this app only.

`CustomUnityPlayerActivity` extends Unity's default activity and hands that deep link back to Unity:

```java
public class CustomUnityPlayerActivity extends UnityPlayerActivity {
    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);

        String url = intent.getDataString();
        if (url != null) {
            UnityPlayer.UnitySendMessage(
                "DeeplinkHandler",        // change: the name of your root GameObject
                "OnDeepLinkActivated",    // change: the public method on that GameObject
                url
            );
        }
    }
}
```

> **Warning:** `UnitySendMessage` sends a message from the Android layer to Unity. The first argument is the name of a root GameObject in your scene, not a C# class name and not a child object. The script on that GameObject must define a public method with the name in the second argument.

### Dependencies

Add the WebView library to `mainTemplate.gradle`:

```gradle
dependencies {
    implementation 'androidx.webkit:webkit:1.14.0'
}
```

In `AndroidManifest.xml`, name the custom activity and add the deep link intent filter:

```xml
<activity android:name="com.yourcompany.yourgame.CustomUnityPlayerActivity">   <!-- change: your package and activity -->
    <intent-filter>
        <action android:name="android.intent.action.VIEW" />
        <category android:name="android.intent.category.DEFAULT" />
        <category android:name="android.intent.category.BROWSABLE" />
        <data android:scheme="fastspring" android:host="shop-return" />
    </intent-filter>
</activity>
```

### Adding another implementation

1. Create a class that implements `IShopProvider`.
2. Implement `OpenStore(string url)`.
3. Add the matching conditional compilation directive in `Checkout.Open`.
4. If the implementation uses native plugins, place them in the matching `Assets/Plugins/` directory.
