package com.yunxiao.pcbutler;

import android.app.DownloadManager;
import android.content.ClipData;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ActivityInfo;
import android.net.Uri;
import android.os.Bundle;
import android.os.Environment;
import android.view.View;
import android.view.WindowManager;
import android.webkit.DownloadListener;
import android.webkit.JavascriptInterface;
import android.webkit.URLUtil;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;
import androidx.activity.result.ActivityResultCallback;
import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.appcompat.app.AppCompatActivity;

public class ConsoleActivity extends AppCompatActivity {
    public static final String EXTRA_IP = "ip";
    public static final String EXTRA_PORT = "port";
    public static final String EXTRA_HOSTNAME = "hostname";
    public static final String EXTRA_TOKEN = "token";
    public static final String EXTRA_PIN = "pin";

    private WebView webView;
    private LinearLayout layoutOffline;
    private TextView tvOfflineReason;
    private ValueCallback<Uri[]> filePathCallback;

    private String pcIp = "";
    private int pcPort = 19527;
    private String pcHostname = "";
    private String savedToken = "";
    private String initialPin = "";

    private final ActivityResultLauncher<Intent> filePickerLauncher = registerForActivityResult(
            new ActivityResultContracts.StartActivityForResult(),
            new ActivityResultCallback<androidx.activity.result.ActivityResult>() {
                @Override
                public void onActivityResult(androidx.activity.result.ActivityResult result) {
                    if (filePathCallback == null) return;
                    Uri[] results = null;
                    if (result.getResultCode() == RESULT_OK && result.getData() != null) {
                        Intent data = result.getData();
                        if (data.getClipData() != null) {
                            ClipData cd = data.getClipData();
                            results = new Uri[cd.getItemCount()];
                            for (int i = 0; i < cd.getItemCount(); i++) {
                                results[i] = cd.getItemAt(i).getUri();
                            }
                        } else if (data.getData() != null) {
                            results = new Uri[]{ data.getData() };
                        }
                    }
                    filePathCallback.onReceiveValue(results);
                    filePathCallback = null;
                }
            });

    public class YxNativeBridge {
        @JavascriptInterface
        public void openHub() {
            runOnUiThread(new Runnable() {
                @Override public void run() { goToHub(""); }
            });
        }

        @JavascriptInterface
        public void saveToken(final String token, final String hostname) {
            if (token != null && !token.isEmpty()) {
                savedToken = token;
                if (hostname != null && !hostname.isEmpty()) pcHostname = hostname;
                PcStore.upsert(ConsoleActivity.this, pcIp, pcPort, pcHostname, token);
            }
        }

        @JavascriptInterface
        public String getSavedToken() {
            return savedToken != null ? savedToken : "";
        }

        @JavascriptInterface
        public String getAppVersion() {
            return "1.2.7";
        }

        @JavascriptInterface
        public String getTheme() {
            return ThemeHelper.getThemeKey(ConsoleActivity.this);
        }

        @JavascriptInterface
        public void setTheme(final String themeKey) {
            ThemeHelper.setThemeKey(ConsoleActivity.this, themeKey);
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    ThemeHelper.applyStatusBar(ConsoleActivity.this, ThemeHelper.getPalette(ConsoleActivity.this));
                }
            });
        }

        @JavascriptInterface
        public void setLandscape(final boolean landscape) {
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    if (landscape) {
                        setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE);
                        getWindow().addFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN);
                        getWindow().getDecorView().setSystemUiVisibility(
                                View.SYSTEM_UI_FLAG_FULLSCREEN
                                | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                                | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY);
                    } else {
                        setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_PORTRAIT);
                        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN);
                        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_VISIBLE);
                    }
                }
            });
        }
    }

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_console);

        pcIp = getIntent().getStringExtra(EXTRA_IP);
        pcPort = getIntent().getIntExtra(EXTRA_PORT, 19527);
        pcHostname = getIntent().getStringExtra(EXTRA_HOSTNAME);
        savedToken = getIntent().getStringExtra(EXTRA_TOKEN);
        initialPin = getIntent().getStringExtra(EXTRA_PIN);
        if (pcIp == null || pcIp.isEmpty()) {
            goToHub("");
            return;
        }

        webView = findViewById(R.id.webView);
        layoutOffline = findViewById(R.id.layoutOffline);
        tvOfflineReason = findViewById(R.id.tvOfflineReason);
        Button btnRetry = findViewById(R.id.btnRetryConn);
        Button btnBackHub = findViewById(R.id.btnBackHub);

        btnRetry.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                layoutOffline.setVisibility(View.GONE);
                loadTarget();
            }
        });
        btnBackHub.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                goToHub("");
            }
        });

        setupWebView();
        ThemeHelper.applyStatusBar(this, ThemeHelper.getPalette(this));
        loadTarget();
    }

    private void setupWebView() {
        WebSettings ws = webView.getSettings();
        ws.setJavaScriptEnabled(true);
        ws.setDomStorageEnabled(true);
        ws.setAllowFileAccess(true);
        ws.setMixedContentMode(WebSettings.MIXED_CONTENT_ALWAYS_ALLOW);
        ws.setCacheMode(WebSettings.LOAD_DEFAULT);

        webView.addJavascriptInterface(new YxNativeBridge(), "yxNative");

        webView.setWebViewClient(new WebViewClient() {
            @Override
            public void onPageFinished(WebView view, String url) {
                super.onPageFinished(view, url);
                if (layoutOffline.getVisibility() == View.VISIBLE) {
                    layoutOffline.setVisibility(View.GONE);
                }
            }

            @Override
            public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
                super.onReceivedError(view, request, error);
                if (request != null && request.isForMainFrame()) {
                    showOfflineError();
                }
            }
        });

        webView.setWebChromeClient(new WebChromeClient() {
            @Override
            public boolean onShowFileChooser(WebView view, ValueCallback<Uri[]> callback, FileChooserParams params) {
                if (filePathCallback != null) filePathCallback.onReceiveValue(null);
                filePathCallback = callback;
                try {
                    Intent pick = new Intent(Intent.ACTION_GET_CONTENT);
                    pick.addCategory(Intent.CATEGORY_OPENABLE);
                    pick.setType("*/*");
                    pick.putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
                    filePickerLauncher.launch(Intent.createChooser(pick, "选择文件快传到电脑"));
                } catch (Exception e) {
                    filePathCallback = null;
                    return false;
                }
                return true;
            }
        });

        webView.setDownloadListener(new DownloadListener() {
            @Override
            public void onDownloadStart(String url, String userAgent, String contentDisposition, String mimetype, long contentLength) {
                try {
                    String fileName = URLUtil.guessFileName(url, contentDisposition, mimetype);
                    DownloadManager.Request req = new DownloadManager.Request(Uri.parse(url));
                    req.setTitle(fileName);
                    req.setDescription("云霄电脑管家文件快传");
                    req.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);
                    req.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, fileName);
                    DownloadManager dm = (DownloadManager) getSystemService(Context.DOWNLOAD_SERVICE);
                    if (dm != null) {
                        dm.enqueue(req);
                        Toast.makeText(ConsoleActivity.this, "正在下载 " + fileName + " 到手机“下载”目录", Toast.LENGTH_SHORT).show();
                    }
                } catch (Exception e) {
                    Toast.makeText(ConsoleActivity.this, "下载失败: " + e.getMessage(), Toast.LENGTH_SHORT).show();
                }
            }
        });
    }

    private void loadTarget() {
        String base = "http://" + pcIp + ":" + pcPort + "/";
        if (initialPin != null && initialPin.length() == 6) {
            base += "?pin=" + Uri.encode(initialPin);
            initialPin = "";
        }
        webView.loadUrl(base);
    }

    private void showOfflineError() {
        tvOfflineReason.setText("无法连接 " + pcIp + ":" + pcPort + "\n电脑端可能已关闭「手机扫码配对服务」开关，或网络已切换。");
        layoutOffline.setVisibility(View.VISIBLE);
    }

    private void goToHub(String msg) {
        setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_PORTRAIT);
        Intent it = new Intent(this, ConnectActivity.class);
        it.putExtra(ConnectActivity.EXTRA_STAY_HUB, true);
        if (msg != null && !msg.isEmpty()) it.putExtra(ConnectActivity.EXTRA_DISCONNECT_MSG, msg);
        startActivity(it);
        finish();
    }

    @Override
    public void onBackPressed() {
        if (webView != null && webView.canGoBack()) {
            webView.goBack();
        } else {
            goToHub("");
        }
    }

    @Override
    protected void onDestroy() {
        if (webView != null) {
            webView.destroy();
            webView = null;
        }
        super.onDestroy();
    }
}
