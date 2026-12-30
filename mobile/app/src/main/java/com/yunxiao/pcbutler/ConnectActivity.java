package com.yunxiao.pcbutler;

import android.Manifest;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.LayoutInflater;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;
import androidx.activity.result.ActivityResultCallback;
import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.annotation.NonNull;
import androidx.appcompat.app.AppCompatActivity;
import androidx.core.app.ActivityCompat;
import androidx.core.content.ContextCompat;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public class ConnectActivity extends AppCompatActivity {
    public static final String EXTRA_STAY_HUB = "stay_hub";
    public static final String EXTRA_DISCONNECT_MSG = "disconnect_msg";
    private static final int REQ_CAMERA = 101;

    private final ExecutorService bg = Executors.newCachedThreadPool();
    private EditText etIp, etPort, etPin;
    private TextView tvHubBanner, tvScanState;
    private LinearLayout llPcList;
    private final Map<String, LanScanner.PingResult> discovered = new HashMap<>();

    private final ActivityResultLauncher<Intent> qrLauncher = registerForActivityResult(
            new ActivityResultContracts.StartActivityForResult(),
            new ActivityResultCallback<androidx.activity.result.ActivityResult>() {
                @Override
                public void onActivityResult(androidx.activity.result.ActivityResult res) {
                    if (res.getResultCode() == RESULT_OK && res.getData() != null) {
                        String url = res.getData().getStringExtra(QrScanActivity.EXTRA_QR_URL);
                        if (url != null) handleScannedUrl(url);
                    }
                }
            });

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_connect);

        etIp = findViewById(R.id.etIp);
        etPort = findViewById(R.id.etPort);
        etPin = findViewById(R.id.etPin);
        tvHubBanner = findViewById(R.id.tvHubBanner);
        tvScanState = findViewById(R.id.tvScanState);
        llPcList = findViewById(R.id.llPcList);

        Button btnScanQr = findViewById(R.id.btnScanQr);
        Button btnDiscoverLan = findViewById(R.id.btnDiscoverLan);
        Button btnManualConnect = findViewById(R.id.btnManualConnect);

        btnScanQr.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { startQrScanWithPerm(); }
        });
        btnDiscoverLan.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { discoverLan(); }
        });
        btnManualConnect.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { connectFromInputs(); }
        });

        String disconnectMsg = getIntent().getStringExtra(EXTRA_DISCONNECT_MSG);
        if (disconnectMsg != null && !disconnectMsg.isEmpty()) {
            tvHubBanner.setText(disconnectMsg);
        }

        PcStore.PcProfile last = PcStore.getLast(this);
        if (last != null) {
            etIp.setText(last.ip);
            etPort.setText(String.valueOf(last.port));
        }

        renderPcList();
        refreshSavedStatuses();

        boolean stayHub = getIntent().getBooleanExtra(EXTRA_STAY_HUB, false);
        if (!stayHub && last != null && !last.token.isEmpty()) {
            tryAutoConnectLast(last);
        }
    }

    private void tryAutoConnectLast(final PcStore.PcProfile last) {
        tvHubBanner.setText("正在尝试自动重连 " + last.hostname + " (" + last.ip + ")…");
        bg.submit(new Runnable() {
            @Override
            public void run() {
                final LanScanner.PingResult pr = LanScanner.ping(last.ip, last.port, 900);
                runOnUiThread(new Runnable() {
                    @Override
                    public void run() {
                        if (pr.ok) {
                            PcStore.upsert(ConnectActivity.this, last.ip, last.port, pr.hostname, last.token);
                            openConsole(last.ip, last.port, pr.hostname, last.token, "");
                        } else {
                            tvHubBanner.setText("上次连接的电脑当前离线，或已在电脑端关闭「扫码配对服务」开关");
                        }
                    }
                });
            }
        });
    }

    private void startQrScanWithPerm() {
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) {
            qrLauncher.launch(new Intent(this, QrScanActivity.class));
        } else {
            ActivityCompat.requestPermissions(this, new String[]{Manifest.permission.CAMERA}, REQ_CAMERA);
        }
    }

    @Override
    public void onRequestPermissionsResult(int requestCode, @NonNull String[] permissions, @NonNull int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == REQ_CAMERA) {
            if (grantResults.length > 0 && grantResults[0] == PackageManager.PERMISSION_GRANTED) {
                qrLauncher.launch(new Intent(this, QrScanActivity.class));
            } else {
                Toast.makeText(this, "需要相机权限以扫描电脑端配对二维码", Toast.LENGTH_LONG).show();
            }
        }
    }

    private void handleScannedUrl(String rawUrl) {
        try {
            Uri uri = Uri.parse(rawUrl);
            String host = uri.getHost();
            int port = uri.getPort() > 0 ? uri.getPort() : 19527;
            String pin = uri.getQueryParameter("pin");
            if (host == null || host.isEmpty()) {
                Toast.makeText(this, "无效的配对二维码链接", Toast.LENGTH_SHORT).show();
                return;
            }
            etIp.setText(host);
            etPort.setText(String.valueOf(port));
            if (pin != null) etPin.setText(pin);
            connectAndPair(host, port, pin == null ? "" : pin);
        } catch (Exception e) {
            Toast.makeText(this, "解析二维码失败", Toast.LENGTH_SHORT).show();
        }
    }

    private void discoverLan() {
        int port = parsePort();
        tvScanState.setText("正在扫描局域网…");
        final int scanPort = port;
        bg.submit(new Runnable() {
            @Override
            public void run() {
                final List<LanScanner.PingResult> found = LanScanner.scanSubnet(scanPort);
                runOnUiThread(new Runnable() {
                    @Override
                    public void run() {
                        discovered.clear();
                        for (LanScanner.PingResult r : found) {
                            discovered.put(r.ip + ":" + r.port, r);
                        }
                        tvScanState.setText(found.isEmpty() ? "未发现开启配对服务的电脑" : ("发现 " + found.size() + " 台在线电脑"));
                        renderPcList();
                    }
                });
            }
        });
    }

    private void refreshSavedStatuses() {
        final List<PcStore.PcProfile> saved = PcStore.loadAll(this);
        if (saved.isEmpty()) return;
        bg.submit(new Runnable() {
            @Override
            public void run() {
                for (PcStore.PcProfile p : saved) {
                    LanScanner.PingResult pr = LanScanner.ping(p.ip, p.port, 700);
                    if (pr.ok) discovered.put(p.key(), pr);
                    else discovered.remove(p.key());
                }
                runOnUiThread(new Runnable() {
                    @Override public void run() { renderPcList(); }
                });
            }
        });
    }

    private void connectFromInputs() {
        String ip = etIp.getText().toString().trim();
        int port = parsePort();
        String pin = etPin.getText().toString().trim();
        if (ip.isEmpty()) {
            Toast.makeText(this, "请输入电脑局域网 IP，或直接扫码配对", Toast.LENGTH_SHORT).show();
            return;
        }
        connectAndPair(ip, port, pin);
    }

    private void connectAndPair(final String ip, final int port, final String pin) {
        tvHubBanner.setText("正在连接 " + ip + ":" + port + " …");
        bg.submit(new Runnable() {
            @Override
            public void run() {
                final LanScanner.PingResult pr = LanScanner.ping(ip, port, 1600);
                if (!pr.ok) {
                    runOnUiThread(new Runnable() {
                        @Override public void run() {
                            String msg = "无法连接 " + ip + ":" + port + "，请确认电脑端「手机扫码配对服务」开关已开启";
                            tvHubBanner.setText(msg);
                            Toast.makeText(ConnectActivity.this, msg, Toast.LENGTH_LONG).show();
                        }
                    });
                    return;
                }

                PcStore.PcProfile existing = PcStore.find(ConnectActivity.this, ip, port);
                String savedToken = existing != null ? existing.token : "";

                if (!pin.isEmpty()) {
                    String devName = Build.MANUFACTURER + " " + Build.MODEL;
                    final LanScanner.PairResult pair = LanScanner.pairWithPin(ip, port, pin, devName);
                    if (pair.ok && !pair.token.isEmpty()) {
                        PcStore.upsert(ConnectActivity.this, ip, port, pr.hostname, pair.token);
                        runOnUiThread(new Runnable() {
                            @Override public void run() {
                                openConsole(ip, port, pr.hostname, pair.token, "");
                            }
                        });
                        return;
                    } else {
                        runOnUiThread(new Runnable() {
                            @Override public void run() {
                                String err = pair.error.isEmpty() ? "配对码校验失败" : pair.error;
                                tvHubBanner.setText(err);
                                Toast.makeText(ConnectActivity.this, err, Toast.LENGTH_LONG).show();
                            }
                        });
                        return;
                    }
                }

                PcStore.upsert(ConnectActivity.this, ip, port, pr.hostname, savedToken);
                final String finalTok = savedToken;
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        openConsole(ip, port, pr.hostname, finalTok, "");
                    }
                });
            }
        });
    }

    private void openConsole(String ip, int port, String hostname, String token, String pin) {
        Intent it = new Intent(this, ConsoleActivity.class);
        it.putExtra(ConsoleActivity.EXTRA_IP, ip);
        it.putExtra(ConsoleActivity.EXTRA_PORT, port);
        it.putExtra(ConsoleActivity.EXTRA_HOSTNAME, hostname);
        it.putExtra(ConsoleActivity.EXTRA_TOKEN, token);
        it.putExtra(ConsoleActivity.EXTRA_PIN, pin);
        startActivity(it);
        finish();
    }

    private void renderPcList() {
        llPcList.removeAllViews();
        List<PcStore.PcProfile> saved = PcStore.loadAll(this);
        List<String> shownKeys = new ArrayList<>();
        LayoutInflater inf = LayoutInflater.from(this);

        for (final PcStore.PcProfile p : saved) {
            shownKeys.add(p.key());
            LanScanner.PingResult pr = discovered.get(p.key());
            boolean online = (pr != null && pr.ok);
            View card = inf.inflate(R.layout.item_pc_card, llPcList, false);
            TextView tvName = card.findViewById(R.id.tvPcName);
            TextView tvMeta = card.findViewById(R.id.tvPcMeta);
            Button btnConn = card.findViewById(R.id.btnPcConnect);
            Button btnRm = card.findViewById(R.id.btnPcRemove);

            tvName.setText((p.hostname.isEmpty() ? p.ip : p.hostname) + (online ? " · 在线" : " · 离线/关服务"));
            tvMeta.setText(p.ip + ":" + p.port + (p.token.isEmpty() ? " · 需输入PIN" : " · 已授权免密"));
            tvName.setTextColor(getResources().getColor(online ? R.color.yx_good : R.color.yx_text_strong));

            btnConn.setOnClickListener(new View.OnClickListener() {
                @Override public void onClick(View v) { connectAndPair(p.ip, p.port, ""); }
            });
            btnRm.setOnClickListener(new View.OnClickListener() {
                @Override public void onClick(View v) {
                    PcStore.remove(ConnectActivity.this, p.ip, p.port);
                    renderPcList();
                }
            });
            llPcList.addView(card);
        }

        for (final LanScanner.PingResult pr : discovered.values()) {
            String key = pr.ip + ":" + pr.port;
            if (shownKeys.contains(key)) continue;
            View card = inf.inflate(R.layout.item_pc_card, llPcList, false);
            TextView tvName = card.findViewById(R.id.tvPcName);
            TextView tvMeta = card.findViewById(R.id.tvPcMeta);
            Button btnConn = card.findViewById(R.id.btnPcConnect);
            Button btnRm = card.findViewById(R.id.btnPcRemove);

            tvName.setText(pr.hostname + " · 在线发现");
            tvName.setTextColor(getResources().getColor(R.color.yx_good));
            tvMeta.setText(pr.ip + ":" + pr.port + " · 云霄电脑管家 v" + pr.version);
            btnRm.setVisibility(View.GONE);
            btnConn.setOnClickListener(new View.OnClickListener() {
                @Override public void onClick(View v) {
                    etIp.setText(pr.ip);
                    etPort.setText(String.valueOf(pr.port));
                    connectAndPair(pr.ip, pr.port, etPin.getText().toString().trim());
                }
            });
            llPcList.addView(card);
        }

        if (llPcList.getChildCount() == 0) {
            TextView empty = new TextView(this);
            empty.setText("暂无已配对或在线电脑。\n可点击上方「扫码配对电脑」或「搜索局域网」。");
            empty.setTextColor(getResources().getColor(R.color.yx_muted));
            empty.setTextSize(12.5f);
            llPcList.addView(empty);
        }
    }

    private int parsePort() {
        try {
            int p = Integer.parseInt(etPort.getText().toString().trim());
            return (p >= 1024 && p <= 65535) ? p : 19527;
        } catch (Exception e) {
            return 19527;
        }
    }
}
