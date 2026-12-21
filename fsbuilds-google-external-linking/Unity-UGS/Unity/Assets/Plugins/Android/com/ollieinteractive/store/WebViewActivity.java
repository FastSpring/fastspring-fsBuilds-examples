package com.ollieinteractive.store;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.Gravity;
import android.webkit.WebResourceRequest;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.webkit.WebSettings;
import android.window.OnBackInvokedCallback;
import android.window.OnBackInvokedDispatcher;
import android.widget.FrameLayout;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.widget.ImageButton;
import android.graphics.Bitmap;
import android.net.http.SslError;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.SslErrorHandler;
import android.webkit.WebResourceError;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;
import androidx.webkit.WebSettingsCompat;
import androidx.webkit.WebViewFeature;
import android.util.Log;

import java.net.URISyntaxException;

public class WebViewActivity extends Activity {
    public static final String EXTRA_URL = "extra_url";

    private WebView webView;
    private OnBackInvokedCallback backCallback;
    private ProgressBar loadingBar;
    private TextView hostLabel;
    private View errorView;
    private String failedUrl;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        String url = getIntent().getStringExtra(EXTRA_URL);

        // This Activity is not exported (see AndroidManifest.xml) and is
        // only ever launched in-process with a URL built from StoreConfig,
        // but validate anyway rather than trust the extra blindly — a WebView
        // here runs with JavaScript and the Payment Request API enabled, so
        // only ever load https, never a local/JS/content scheme.
        Uri parsedUrl = url != null ? Uri.parse(url) : null;
        if (parsedUrl == null || !"https".equalsIgnoreCase(parsedUrl.getScheme())) {
            Log.e("WebViewActivity", "Refusing to load a non-https URL.");
            finish();
            return;
        }

        FrameLayout layout = new FrameLayout(this);

        webView = new WebView(this);
        WebSettings webSettings = webView.getSettings();

        // The checkout page needs JavaScript. It never needs local files or
        // content providers, and it is https only, so none of those are allowed.
        webSettings.setJavaScriptEnabled(true);
        webSettings.setAllowFileAccess(false);
        webSettings.setAllowContentAccess(false);
        webSettings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);

        // Enable Payment Request API for Google Pay
        if (WebViewFeature.isFeatureSupported(WebViewFeature.PAYMENT_REQUEST)) {
            WebSettingsCompat.setPaymentRequestEnabled(webSettings, true);
            Log.d("WebViewActivity", "Payment Request API enabled for Google Pay.");
        } else {
            Log.d("WebViewActivity", "Payment Request API not supported by this WebView.");
        }

        webView.setOverScrollMode(WebView.OVER_SCROLL_NEVER);
        webView.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                String scheme = uri.getScheme();

                if (scheme != null && scheme.equalsIgnoreCase("fastspring")) {
                    Intent intent = new Intent(Intent.ACTION_VIEW, uri);
                    // Package-targeted, so another app that registers the
                    // fastspring:// scheme can't receive the return (and the
                    // transaction token in it).
                    intent.setPackage(getPackageName());
                    intent.setFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP);
                    try {
                        startActivity(intent);
                    } catch (ActivityNotFoundException e) {
                        Log.e("WebViewActivity", "The app can't handle its own return link.", e);
                    }
                    finish();
                    return true;
                }

                // The checkout page itself stays on https. https pages (the store, a bank's
                // 3-D Secure page, PayPal) load here, because FastSpring's payment methods
                // send the player to hosts that can't be listed in advance. Frames inside
                // the page (the embedded checkout) are not covered by this callback.
                if (request.isForMainFrame() && scheme != null
                        && !scheme.equalsIgnoreCase("https") && !scheme.equalsIgnoreCase("about")) {
                    // Local and script schemes are never part of a checkout.
                    if (scheme.equalsIgnoreCase("file") || scheme.equalsIgnoreCase("content")
                            || scheme.equalsIgnoreCase("javascript") || scheme.equalsIgnoreCase("data")) {
                        Log.w("WebViewActivity", "Blocked a navigation to a local or script scheme: " + scheme);
                        return true;
                    }
                    // Anything else is a payment method handing the player to another app
                    // (a wallet) or a plain http page: the system opens it, not this window.
                    openOutsideCheckout(uri);
                    return true;
                }

                return false; // allow normal navigation
            }

            @Override
            public void onPageStarted(WebView view, String url, Bitmap favicon) {
                if (loadingBar != null) loadingBar.setVisibility(View.VISIBLE);
                showHost(url);
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                if (loadingBar != null) loadingBar.setVisibility(View.GONE);
            }

            // The built-in error page would show the full address, which carries the
            // encrypted payload and key, so a failed page load gets this screen instead.
            @Override
            public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
                if (request.isForMainFrame()) showError(request.getUrl().toString());
            }

            @Override
            public void onReceivedSslError(WebView view, SslErrorHandler handler, SslError error) {
                handler.cancel(); // never continue past a certificate problem on a payment page
                showError(error.getUrl());
            }
        });

        webView.loadUrl(url);

        // Close button overlay
        // 1 - Create background circle
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(Color.parseColor("#5B2EFF"));
        bg.setShape(GradientDrawable.OVAL);
        bg.setStroke(3, Color.WHITE);
        
        // 2 - Create the button
        ImageButton closeButton = new ImageButton(this);
        closeButton.setImageResource(android.R.drawable.ic_menu_close_clear_cancel);
        closeButton.setColorFilter(Color.WHITE);
        closeButton.setBackground(bg);
        closeButton.setScaleType(ImageButton.ScaleType.CENTER);
        
        // Reduce padding
        int padding = (int) (8 * getResources().getDisplayMetrics().density);
        closeButton.setPadding(padding, padding, padding, padding);
        
        // 3 - 40dp circle
        int sizeInDp = 40;
        int sizeInPx = (int) (sizeInDp * getResources().getDisplayMetrics().density);
        FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(sizeInPx, sizeInPx);
        lp.gravity = Gravity.TOP | Gravity.END;
        lp.topMargin = (int) (8 * getResources().getDisplayMetrics().density);
        lp.rightMargin = (int) (8 * getResources().getDisplayMetrics().density);
        
        // Close action
        closeButton.setOnClickListener(v -> finish());
        
        // Loading bar, the site the player is on, and the screen shown when a page can't load
        float density = getResources().getDisplayMetrics().density;

        errorView = buildErrorView(density);
        errorView.setVisibility(View.GONE);

        loadingBar = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        loadingBar.setIndeterminate(true);
        loadingBar.setVisibility(View.GONE);
        FrameLayout.LayoutParams barLp = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, (int) (4 * density));
        barLp.gravity = Gravity.TOP;

        // A WebView has no address bar, so say where the player is.
        hostLabel = new TextView(this);
        hostLabel.setTextColor(Color.WHITE);
        hostLabel.setTextSize(12);
        hostLabel.setBackgroundColor(Color.parseColor("#99000000"));
        int hostPad = (int) (6 * density);
        hostLabel.setPadding(hostPad, hostPad / 2, hostPad, hostPad / 2);
        showHost(url);
        FrameLayout.LayoutParams hostLp = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        hostLp.gravity = Gravity.TOP | Gravity.START;
        hostLp.topMargin = (int) (8 * density);
        hostLp.leftMargin = (int) (8 * density);

        // Add views
        layout.addView(webView);
        layout.addView(errorView);
        layout.addView(loadingBar, barLp);
        layout.addView(hostLabel, hostLp);
        layout.addView(closeButton, lp);
        
        setContentView(layout);

        // From Android 13 the system back gesture goes to a registered callback, and an
        // app targeting Android 16 (API 36) no longer gets onBackPressed at all, so Back
        // would close the checkout instead of going back a page.
        if (Build.VERSION.SDK_INT >= 33) {
            backCallback = this::goBackOrClose;
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                    OnBackInvokedDispatcher.PRIORITY_DEFAULT, backCallback);
        }
    }

    private void showHost(String url) {
        if (hostLabel == null || url == null) return;
        String host = Uri.parse(url).getHost();
        if (host != null) hostLabel.setText(host);
    }

    private void showError(String url) {
        failedUrl = url;
        if (loadingBar != null) loadingBar.setVisibility(View.GONE);
        if (webView != null) webView.setVisibility(View.INVISIBLE);
        if (errorView != null) errorView.setVisibility(View.VISIBLE);
    }

    private void retryLoad() {
        if (failedUrl == null || !failedUrl.toLowerCase().startsWith("https://")) {
            finish();
            return;
        }
        errorView.setVisibility(View.GONE);
        webView.setVisibility(View.VISIBLE);
        webView.loadUrl(failedUrl);
    }

    private View buildErrorView(float density) {
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setGravity(Gravity.CENTER);
        box.setBackgroundColor(Color.WHITE);
        int pad = (int) (24 * density);
        box.setPadding(pad, pad, pad, pad);

        TextView message = new TextView(this);
        message.setText("Couldn't reach the checkout.\nCheck your connection and try again.");
        message.setTextColor(Color.parseColor("#222222"));
        message.setTextSize(18);
        message.setGravity(Gravity.CENTER);

        Button retry = new Button(this);
        retry.setText("Try again");
        retry.setOnClickListener(v -> retryLoad());

        Button close = new Button(this);
        close.setText("Close");
        close.setOnClickListener(v -> finish());

        box.addView(message);
        box.addView(retry);
        box.addView(close);
        return box;
    }

    private void openOutsideCheckout(Uri uri) {
        try {
            Intent intent;
            if ("intent".equalsIgnoreCase(uri.getScheme())) {
                intent = Intent.parseUri(uri.toString(), Intent.URI_INTENT_SCHEME);
                // The page may not choose which component runs, or carry flags with it.
                intent.setComponent(null);
                intent.setSelector(null);
                intent.setFlags(0);
            } else {
                intent = new Intent(Intent.ACTION_VIEW, uri);
            }
            intent.addCategory(Intent.CATEGORY_BROWSABLE);
            startActivity(intent);
        } catch (ActivityNotFoundException | URISyntaxException e) {
            // The wallet app isn't installed (or the link is malformed): stay on the page.
            Log.w("WebViewActivity", "Nothing can open this link: " + uri.getScheme());
        }
    }

    // Used below API 33, and by apps that have not opted in to the back callback.
    @Override
    public void onBackPressed() {
        goBackOrClose();
    }

    private void goBackOrClose() {
        if (webView != null && webView.canGoBack()) {
            webView.goBack();
        } else {
            finish();
        }
    }

    @Override
    protected void onDestroy() {
        if (backCallback != null) {
            getOnBackInvokedDispatcher().unregisterOnBackInvokedCallback(backCallback);
            backCallback = null;
        }
        if (webView != null) {
            webView.destroy();
            webView = null;
        }
        super.onDestroy();
    }

    @Override
    public void finish() {
        super.finish();
        overridePendingTransition(0, android.R.anim.fade_out);
    }
}