package com.yunxiao.pcbutler;

import android.Manifest;
import android.app.AlertDialog;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.provider.Settings;
import android.text.Editable;
import android.text.TextWatcher;
import android.view.LayoutInflater;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.CompoundButton;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.Toast;
import androidx.activity.result.ActivityResultCallback;
import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.annotation.NonNull;
import androidx.appcompat.app.AppCompatActivity;
import androidx.core.app.ActivityCompat;
import androidx.core.content.ContextCompat;
import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public class ConnectActivity extends AppCompatActivity {
    public static final String EXTRA_STAY_HUB = "stay_hub";
    public static final String EXTRA_DISCONNECT_MSG = "disconnect_msg";
    public static final String EXTRA_INITIAL_TAB = "initial_tab";
    private static final int REQ_CAMERA = 101;
    private static final int REQ_STORAGE = 102;

    private final ExecutorService bg = Executors.newCachedThreadPool();

    // Navigation & Tab Containers
    private View tabPhoneHome, tabPhoneStorage, tabPhoneClean, tabPhoneApps, tabPcConnect;
    private Button navPhoneHome, navPhoneStorage, navPhoneClean, navPhoneApps, navPcConnect;
    private Button btnTopQuickPc;
    private String currentTab = "home";

    // Tab 1: Phone Home
    private RingView rvPhoneScore, rvPhoneRam, rvPhoneDisk, rvPhoneBat;
    private TextView tvDeviceModel, tvDeviceOs, tvPhoneRamSub, tvPhoneDiskSub, tvPhoneBatSub;
    private TextView tvBoostFeedback, tvEntryStorageSub, tvEntryAppsSub;
    private Button btnPhoneBoost;
    private LinearLayout cardOnlinePc;
    private TextView tvOnlinePcTitle, tvOnlinePcSub;
    private LanScanner.PingResult liveQuickPc;

    // Tab 2: Phone Storage
    private LinearLayout cardStoragePerm, llStorageCats, llStorageFiles;
    private TextView tvStorageSummary, tvStorageScanStat;
    private Button btnPhoneDelAllDup;
    private List<PhoneAnalyzer.DupGroup> dupCache = new ArrayList<>();

    // Tab 3: Phone Clean
    private RingView rvJunkTotal;
    private TextView tvJunkHeadline;
    private LinearLayout llJunkCats;
    private List<PhoneAnalyzer.JunkCategory> junkCache = new ArrayList<>();

    // Tab 4: Phone Apps
    private TextView tvAppsStat;
    private EditText etAppFilterSearch;
    private Button btnAppSort, btnFilterUser, btnFilterAll, btnFilterSys;
    private ListView lvPhoneApps;
    private final List<PhoneAnalyzer.AppEntry> allApps = new ArrayList<>();
    private final List<PhoneAnalyzer.AppEntry> shownApps = new ArrayList<>();
    private AppAdapter appAdapter;
    private String appScope = "user"; // user | all | sys
    private String appSort = "size";  // size | name | time

    // Tab 5: PC Connect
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
        bindViews();
        wireEvents();

        refreshPhoneHome();

        PcStore.PcProfile last = PcStore.getLast(this);
        if (last != null) {
            etIp.setText(last.ip);
            etPort.setText(String.valueOf(last.port));
            probeLastPcBanner(last);
        }
        renderPcList();

        String disconnectMsg = getIntent().getStringExtra(EXTRA_DISCONNECT_MSG);
        if (disconnectMsg != null && !disconnectMsg.isEmpty()) {
            tvHubBanner.setText(disconnectMsg);
        }

        String initTab = getIntent().getStringExtra(EXTRA_INITIAL_TAB);
        if (initTab != null && !initTab.isEmpty()) switchTab(initTab);
        else if (getIntent().getBooleanExtra(EXTRA_STAY_HUB, false)) switchTab("pc");
        else switchTab("home");
    }

    @Override
    protected void onResume() {
        super.onResume();
        if ("home".equals(currentTab)) refreshPhoneHome();
        else if ("storage".equals(currentTab)) updateStoragePermBanner();
        else if ("apps".equals(currentTab)) loadPhoneAppsAsync();
    }

    private void bindViews() {
        tabPhoneHome = findViewById(R.id.tabPhoneHome);
        tabPhoneStorage = findViewById(R.id.tabPhoneStorage);
        tabPhoneClean = findViewById(R.id.tabPhoneClean);
        tabPhoneApps = findViewById(R.id.tabPhoneApps);
        tabPcConnect = findViewById(R.id.tabPcConnect);

        navPhoneHome = findViewById(R.id.navPhoneHome);
        navPhoneStorage = findViewById(R.id.navPhoneStorage);
        navPhoneClean = findViewById(R.id.navPhoneClean);
        navPhoneApps = findViewById(R.id.navPhoneApps);
        navPcConnect = findViewById(R.id.navPcConnect);
        btnTopQuickPc = findViewById(R.id.btnTopQuickPc);

        rvPhoneScore = findViewById(R.id.rvPhoneScore);
        rvPhoneRam = findViewById(R.id.rvPhoneRam);
        rvPhoneDisk = findViewById(R.id.rvPhoneDisk);
        rvPhoneBat = findViewById(R.id.rvPhoneBat);
        tvDeviceModel = findViewById(R.id.tvDeviceModel);
        tvDeviceOs = findViewById(R.id.tvDeviceOs);
        tvPhoneRamSub = findViewById(R.id.tvPhoneRamSub);
        tvPhoneDiskSub = findViewById(R.id.tvPhoneDiskSub);
        tvPhoneBatSub = findViewById(R.id.tvPhoneBatSub);
        tvBoostFeedback = findViewById(R.id.tvBoostFeedback);
        tvEntryStorageSub = findViewById(R.id.tvEntryStorageSub);
        tvEntryAppsSub = findViewById(R.id.tvEntryAppsSub);
        btnPhoneBoost = findViewById(R.id.btnPhoneBoost);
        cardOnlinePc = findViewById(R.id.cardOnlinePc);
        tvOnlinePcTitle = findViewById(R.id.tvOnlinePcTitle);
        tvOnlinePcSub = findViewById(R.id.tvOnlinePcSub);

        cardStoragePerm = findViewById(R.id.cardStoragePerm);
        llStorageCats = findViewById(R.id.llStorageCats);
        llStorageFiles = findViewById(R.id.llStorageFiles);
        tvStorageSummary = findViewById(R.id.tvStorageSummary);
        tvStorageScanStat = findViewById(R.id.tvStorageScanStat);
        btnPhoneDelAllDup = findViewById(R.id.btnPhoneDelAllDup);

        rvJunkTotal = findViewById(R.id.rvJunkTotal);
        tvJunkHeadline = findViewById(R.id.tvJunkHeadline);
        llJunkCats = findViewById(R.id.llJunkCats);

        tvAppsStat = findViewById(R.id.tvAppsStat);
        etAppFilterSearch = findViewById(R.id.etAppFilterSearch);
        btnAppSort = findViewById(R.id.btnAppSort);
        btnFilterUser = findViewById(R.id.btnFilterUser);
        btnFilterAll = findViewById(R.id.btnFilterAll);
        btnFilterSys = findViewById(R.id.btnFilterSys);
        lvPhoneApps = findViewById(R.id.lvPhoneApps);
        appAdapter = new AppAdapter();
        lvPhoneApps.setAdapter(appAdapter);

        etIp = findViewById(R.id.etIp);
        etPort = findViewById(R.id.etPort);
        etPin = findViewById(R.id.etPin);
        tvHubBanner = findViewById(R.id.tvHubBanner);
        tvScanState = findViewById(R.id.tvScanState);
        llPcList = findViewById(R.id.llPcList);
    }

    private void wireEvents() {
        navPhoneHome.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("home"); } });
        navPhoneStorage.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("storage"); } });
        navPhoneClean.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("clean"); } });
        navPhoneApps.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("apps"); } });
        navPcConnect.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("pc"); } });
        btnTopQuickPc.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("pc"); } });

        findViewById(R.id.entryPhoneClean).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("clean"); } });
        findViewById(R.id.entryPhoneStorage).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("storage"); } });
        findViewById(R.id.entryPhoneApps).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { switchTab("apps"); } });

        cardOnlinePc.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                if (liveQuickPc != null) connectAndPair(liveQuickPc.ip, liveQuickPc.port, "");
                else switchTab("pc");
            }
        });

        btnPhoneBoost.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { runPhoneBoost(); } });
        findViewById(R.id.btnGrantStorage).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { requestStoragePermission(); } });
        findViewById(R.id.btnRefreshStorage).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { scanStorageAsync(); } });
        findViewById(R.id.btnSysStorage).setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                try { startActivity(new Intent(Settings.ACTION_INTERNAL_STORAGE_SETTINGS)); }
                catch (Exception e) { Toast.makeText(ConnectActivity.this, "请在系统设置中查看存储空间", Toast.LENGTH_SHORT).show(); }
            }
        });
        findViewById(R.id.btnScanPhoneLarge).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { scanLargePhoneFiles(); } });
        findViewById(R.id.btnScanPhoneDup).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { scanDupPhoneFiles(); } });
        btnPhoneDelAllDup.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { confirmDeleteAllPhoneDups(); } });

        findViewById(R.id.btnScanJunk).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { scanPhoneJunkAsync(); } });
        findViewById(R.id.btnCleanJunk).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { cleanSelectedJunkAsync(); } });

        findViewById(R.id.btnAppsRefresh).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { loadPhoneAppsAsync(); } });
        btnFilterUser.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { appScope = "user"; updateAppFilterBtns(); filterAndSortApps(); } });
        btnFilterAll.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { appScope = "all"; updateAppFilterBtns(); filterAndSortApps(); } });
        btnFilterSys.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { appScope = "sys"; updateAppFilterBtns(); filterAndSortApps(); } });
        btnAppSort.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                if ("size".equals(appSort)) { appSort = "name"; btnAppSort.setText("按名称"); }
                else if ("name".equals(appSort)) { appSort = "time"; btnAppSort.setText("按安装"); }
                else { appSort = "size"; btnAppSort.setText("按大小"); }
                filterAndSortApps();
            }
        });
        etAppFilterSearch.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) { }
            @Override public void onTextChanged(CharSequence s, int start, int before, int count) { filterAndSortApps(); }
            @Override public void afterTextChanged(Editable s) { }
        });

        findViewById(R.id.btnScanQr).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { startQrScanWithPerm(); } });
        findViewById(R.id.btnDiscoverLan).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { discoverLan(); } });
        findViewById(R.id.btnManualConnect).setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { connectFromInputs(); } });
    }

    private void switchTab(String key) {
        currentTab = key;
        tabPhoneHome.setVisibility("home".equals(key) ? View.VISIBLE : View.GONE);
        tabPhoneStorage.setVisibility("storage".equals(key) ? View.VISIBLE : View.GONE);
        tabPhoneClean.setVisibility("clean".equals(key) ? View.VISIBLE : View.GONE);
        tabPhoneApps.setVisibility("apps".equals(key) ? View.VISIBLE : View.GONE);
        tabPcConnect.setVisibility("pc".equals(key) ? View.VISIBLE : View.GONE);

        styleNavBtn(navPhoneHome, "home".equals(key));
        styleNavBtn(navPhoneStorage, "storage".equals(key));
        styleNavBtn(navPhoneClean, "clean".equals(key));
        styleNavBtn(navPhoneApps, "apps".equals(key));
        styleNavBtn(navPcConnect, "pc".equals(key));

        if ("home".equals(key)) refreshPhoneHome();
        else if ("storage".equals(key)) scanStorageAsync();
        else if ("clean".equals(key) && junkCache.isEmpty()) scanPhoneJunkAsync();
        else if ("apps".equals(key) && allApps.isEmpty()) loadPhoneAppsAsync();
        else if ("pc".equals(key)) refreshSavedStatuses();
    }

    private void styleNavBtn(Button b, boolean active) {
        b.setBackgroundResource(active ? R.drawable.bg_primary_btn : android.R.color.transparent);
        b.setTextColor(active ? Color.WHITE : getResources().getColor(R.color.yx_muted));
    }

    // ==================== TAB 1: PHONE OVERVIEW ====================
    private void refreshPhoneHome() {
        bg.submit(new Runnable() {
            @Override public void run() {
                final PhoneAnalyzer.PhoneStats st = PhoneAnalyzer.getPhoneStats(ConnectActivity.this);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        tvDeviceModel.setText(st.model);
                        tvDeviceOs.setText(st.osVersion + " · 本机软件 " + st.installedCount + " 款");
                        rvPhoneScore.setData(st.healthScore, String.valueOf(st.healthScore), st.healthScore >= 85 ? "极佳" : "待优化", true);
                        rvPhoneRam.setData(st.ramPct, st.ramPct + "%", "内存", false);
                        rvPhoneDisk.setData(st.storagePct, st.storagePct + "%", "存储", false);
                        rvPhoneBat.setData(st.batteryPct, st.batteryPct + "%", st.batteryCharging ? "充电中" : "电量", true);

                        long ramUsed = Math.max(0L, st.ramTotal - st.ramAvail);
                        tvPhoneRamSub.setText(PhoneAnalyzer.fmtBytes(ramUsed) + " / " + PhoneAnalyzer.fmtBytes(st.ramTotal));
                        tvPhoneDiskSub.setText("余 " + PhoneAnalyzer.fmtBytes(st.storageAvail));
                        tvPhoneBatSub.setText(String.format(Locale.US, "%.1f°C · 电量", st.batteryTempC));
                        tvEntryStorageSub.setText("已用 " + st.storagePct + "% · 剩余 " + PhoneAnalyzer.fmtBytes(st.storageAvail));
                        tvEntryAppsSub.setText("第三方软件 " + st.userAppsCount + " 款 · 全部 " + st.installedCount + " 款");
                    }
                });
            }
        });
    }

    private void runPhoneBoost() {
        btnPhoneBoost.setEnabled(false);
        btnPhoneBoost.setText("正在释放内存…");
        rvPhoneScore.setSpinning(true);
        rvPhoneRam.setSpinning(true);
        bg.submit(new Runnable() {
            @Override public void run() {
                final PhoneAnalyzer.BoostResult br = PhoneAnalyzer.optimizePhoneMemory(ConnectActivity.this);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        rvPhoneScore.setSpinning(false);
                        rvPhoneRam.setSpinning(false);
                        btnPhoneBoost.setEnabled(true);
                        btnPhoneBoost.setText("一键加速手机内存");
                        String msg = "已释放 " + PhoneAnalyzer.fmtBytes(br.freedBytes) + " · 休眠 " + br.killedBgCount + " 个后台应用";
                        tvBoostFeedback.setText(msg);
                        Toast.makeText(ConnectActivity.this, msg, Toast.LENGTH_SHORT).show();
                        refreshPhoneHome();
                    }
                });
            }
        });
    }

    private void probeLastPcBanner(final PcStore.PcProfile last) {
        bg.submit(new Runnable() {
            @Override public void run() {
                final LanScanner.PingResult pr = LanScanner.ping(last.ip, last.port, 850);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        if (pr.ok) {
                            liveQuickPc = pr;
                            cardOnlinePc.setVisibility(View.VISIBLE);
                            tvOnlinePcTitle.setText("电脑已在线：" + pr.hostname + " (" + pr.ip + ")");
                            tvOnlinePcSub.setText("配对服务已开启 · 点击立即进入远程控制");
                        } else {
                            cardOnlinePc.setVisibility(View.GONE);
                        }
                    }
                });
            }
        });
    }

    // ==================== TAB 2: PHONE STORAGE ====================
    private void updateStoragePermBanner() {
        boolean granted = PhoneAnalyzer.hasFullStorageAccess(this);
        cardStoragePerm.setVisibility(granted ? View.GONE : View.VISIBLE);
    }

    private void requestStoragePermission() {
        if (Build.VERSION.SDK_INT >= 30) {
            try {
                Intent it = new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION);
                it.setData(Uri.parse("package:" + getPackageName()));
                startActivity(it);
                return;
            } catch (Exception ignored) { }
            try {
                startActivity(new Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION));
                return;
            } catch (Exception ignored) { }
        }
        ActivityCompat.requestPermissions(this,
                new String[]{ Manifest.permission.READ_EXTERNAL_STORAGE, Manifest.permission.WRITE_EXTERNAL_STORAGE },
                REQ_STORAGE);
    }

    private void scanStorageAsync() {
        updateStoragePermBanner();
        tvStorageSummary.setText("正在扫描分类存储占用…");
        bg.submit(new Runnable() {
            @Override public void run() {
                final PhoneAnalyzer.StorageReport rep = PhoneAnalyzer.scanStorageBreakdown(ConnectActivity.this);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        int usedPct = rep.totalBytes > 0 ? (int) Math.round(rep.usedBytes * 100.0 / rep.totalBytes) : 0;
                        tvStorageSummary.setText(String.format(Locale.US,
                                "总容量 %s · 已用 %s (%d%%) · 剩余 %s",
                                PhoneAnalyzer.fmtBytes(rep.totalBytes),
                                PhoneAnalyzer.fmtBytes(rep.usedBytes),
                                usedPct,
                                PhoneAnalyzer.fmtBytes(rep.availBytes)));
                        llStorageCats.removeAllViews();
                        for (PhoneAnalyzer.StorageCategory c : rep.categories) {
                            LinearLayout row = new LinearLayout(ConnectActivity.this);
                            row.setOrientation(LinearLayout.VERTICAL);
                            row.setPadding(0, 8, 0, 8);

                            LinearLayout top = new LinearLayout(ConnectActivity.this);
                            top.setOrientation(LinearLayout.HORIZONTAL);
                            TextView nm = new TextView(ConnectActivity.this);
                            nm.setText(c.name + (c.count > 0 ? (" (" + c.count + " 项)") : ""));
                            nm.setTextColor(getResources().getColor(R.color.yx_text_strong));
                            nm.setTextSize(13f);
                            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f);
                            top.addView(nm, lp);

                            TextView sz = new TextView(ConnectActivity.this);
                            sz.setText(PhoneAnalyzer.fmtBytes(c.bytes));
                            sz.setTextColor(c.color);
                            sz.setTextSize(13f);
                            top.addView(sz);
                            row.addView(top);

                            ProgressBar pb = new ProgressBar(ConnectActivity.this, null, android.R.attr.progressBarStyleHorizontal);
                            pb.setMax(1000);
                            int ratio = rep.usedBytes > 0 ? (int) Math.min(1000, Math.max(8, c.bytes * 1000L / rep.usedBytes)) : 0;
                            pb.setProgress(ratio);
                            LinearLayout.LayoutParams pbl = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 14);
                            pbl.topMargin = 4;
                            row.addView(pb, pbl);
                            llStorageCats.addView(row);
                        }
                    }
                });
            }
        });
    }

    private void scanLargePhoneFiles() {
        btnPhoneDelAllDup.setVisibility(View.GONE);
        tvStorageScanStat.setText("正在扫描手机 ≥10MB 大文件…");
        llStorageFiles.removeAllViews();
        bg.submit(new Runnable() {
            @Override public void run() {
                final List<PhoneAnalyzer.FileEntry> list = PhoneAnalyzer.scanLargeFiles(ConnectActivity.this, 10L * 1048576L);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        if (list.isEmpty()) {
                            tvStorageScanStat.setText(PhoneAnalyzer.hasFullStorageAccess(ConnectActivity.this)
                                    ? "未发现 ≥10MB 的大文件"
                                    : "未发现或未授权存储访问，请点击上方「去授权」后重新扫描");
                            return;
                        }
                        tvStorageScanStat.setText("共定位到 " + list.size() + " 个大文件（按体积降序）");
                        for (final PhoneAnalyzer.FileEntry fe : list) {
                            addFileDeleteRow(fe.name, fe.path, fe.sizeBytes, new Runnable() {
                                @Override public void run() { scanLargePhoneFiles(); }
                            });
                        }
                    }
                });
            }
        });
    }

    private void scanDupPhoneFiles() {
        btnPhoneDelAllDup.setVisibility(View.GONE);
        dupCache.clear();
        llStorageFiles.removeAllViews();
        if (!PhoneAnalyzer.hasFullStorageAccess(this)) {
            tvStorageScanStat.setText("查找重复文件需要先点击上方「去授权」授予文件访问权限");
            requestStoragePermission();
            return;
        }
        tvStorageScanStat.setText("正在进行 SHA-256 精确查重…");
        bg.submit(new Runnable() {
            @Override public void run() {
                final List<PhoneAnalyzer.DupGroup> groups = PhoneAnalyzer.scanDuplicates(ConnectActivity.this, 1048576L);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        dupCache = groups;
                        if (groups.isEmpty()) {
                            tvStorageScanStat.setText("手机存储中未发现重复大文件");
                            return;
                        }
                        int copies = 0;
                        long wasted = 0L;
                        for (PhoneAnalyzer.DupGroup g : groups) {
                            int c = Math.max(0, g.paths.size() - 1);
                            copies += c;
                            wasted += c * g.fileSize;
                        }
                        tvStorageScanStat.setText("发现 " + groups.size() + " 组重复文件 · " + copies + " 份副本可省 " + PhoneAnalyzer.fmtBytes(wasted));
                        btnPhoneDelAllDup.setVisibility(View.VISIBLE);
                        btnPhoneDelAllDup.setText("一键删除全部副本 (" + copies + " 份 · 省 " + PhoneAnalyzer.fmtBytes(wasted) + ")");
                        int limit = Math.min(groups.size(), 30);
                        for (int i = 0; i < limit; i++) {
                            PhoneAnalyzer.DupGroup g = groups.get(i);
                            for (int j = 1; j < g.paths.size(); j++) {
                                String p = g.paths.get(j);
                                addFileDeleteRow("[副本] " + new File(p).getName(), p, g.fileSize, new Runnable() {
                                    @Override public void run() { scanDupPhoneFiles(); }
                                });
                            }
                        }
                    }
                });
            }
        });
    }

    private void confirmDeleteAllPhoneDups() {
        final List<String> toDel = new ArrayList<>();
        long wasted = 0L;
        for (PhoneAnalyzer.DupGroup g : dupCache) {
            for (int i = 1; i < g.paths.size(); i++) {
                toDel.add(g.paths.get(i));
                wasted += g.fileSize;
            }
        }
        if (toDel.isEmpty()) return;
        new AlertDialog.Builder(this)
                .setTitle("一键删除全部副本")
                .setMessage("每组将保留 1 份原件，彻底删除其余 " + toDel.size() + " 份副本（预计释放 " + PhoneAnalyzer.fmtBytes(wasted) + "）？")
                .setPositiveButton("确定删除", new DialogInterface.OnClickListener() {
                    @Override public void onClick(DialogInterface dialog, int which) {
                        bg.submit(new Runnable() {
                            @Override public void run() {
                                final long[] res = PhoneAnalyzer.deletePaths(ConnectActivity.this, toDel);
                                runOnUiThread(new Runnable() {
                                    @Override public void run() {
                                        Toast.makeText(ConnectActivity.this,
                                                "已删除 " + res[0] + " 份副本，释放 " + PhoneAnalyzer.fmtBytes(res[1]),
                                                Toast.LENGTH_LONG).show();
                                        scanDupPhoneFiles();
                                        scanStorageAsync();
                                    }
                                });
                            }
                        });
                    }
                })
                .setNegativeButton("取消", null)
                .show();
    }

    private void addFileDeleteRow(String title, final String path, long sizeBytes, final Runnable onDeleted) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setBackgroundResource(R.drawable.bg_input);
        row.setPadding(18, 14, 18, 14);
        LinearLayout.LayoutParams rlp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        rlp.topMargin = 10;

        LinearLayout info = new LinearLayout(this);
        info.setOrientation(LinearLayout.VERTICAL);
        TextView t = new TextView(this);
        t.setText(title + " · " + PhoneAnalyzer.fmtBytes(sizeBytes));
        t.setTextColor(getResources().getColor(R.color.yx_text_strong));
        t.setTextSize(13f);
        TextView p = new TextView(this);
        p.setText(path);
        p.setTextColor(getResources().getColor(R.color.yx_muted));
        p.setTextSize(11f);
        info.addView(t);
        info.addView(p);
        row.addView(info, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        Button del = new Button(this);
        del.setText("删除");
        del.setTextSize(12f);
        del.setTextColor(getResources().getColor(R.color.yx_bad));
        del.setBackgroundResource(R.drawable.bg_secondary_btn);
        del.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                new AlertDialog.Builder(ConnectActivity.this)
                        .setTitle("确认删除文件")
                        .setMessage("永久删除以下文件？\n" + path)
                        .setPositiveButton("删除", new DialogInterface.OnClickListener() {
                            @Override public void onClick(DialogInterface d, int w) {
                                bg.submit(new Runnable() {
                                    @Override public void run() {
                                        final long[] r = PhoneAnalyzer.deletePaths(ConnectActivity.this, Collections.singletonList(path));
                                        runOnUiThread(new Runnable() {
                                            @Override public void run() {
                                                Toast.makeText(ConnectActivity.this, "已释放 " + PhoneAnalyzer.fmtBytes(r[1]), Toast.LENGTH_SHORT).show();
                                                if (onDeleted != null) onDeleted.run();
                                            }
                                        });
                                    }
                                });
                            }
                        })
                        .setNegativeButton("取消", null)
                        .show();
            }
        });
        LinearLayout.LayoutParams blp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, 92);
        blp.leftMargin = 10;
        row.addView(del, blp);
        llStorageFiles.addView(row, rlp);
    }

    // ==================== TAB 3: PHONE JUNK CLEAN ====================
    private void scanPhoneJunkAsync() {
        rvJunkTotal.setSpinning(true);
        tvJunkHeadline.setText("正在扫描手机缓存与残留…");
        bg.submit(new Runnable() {
            @Override public void run() {
                final List<PhoneAnalyzer.JunkCategory> cats = PhoneAnalyzer.scanJunk(ConnectActivity.this);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        rvJunkTotal.setSpinning(false);
                        junkCache = cats;
                        renderJunkCategories();
                    }
                });
            }
        });
    }

    private void renderJunkCategories() {
        llJunkCats.removeAllViews();
        long totalBytes = 0L;
        int totalItems = 0;
        LayoutInflater inf = LayoutInflater.from(this);
        for (final PhoneAnalyzer.JunkCategory c : junkCache) {
            totalBytes += c.bytes;
            totalItems += c.paths.size();
            View v = inf.inflate(R.layout.item_junk_cat, llJunkCats, false);
            CheckBox cb = v.findViewById(R.id.cbJunk);
            TextView tvTitle = v.findViewById(R.id.tvJunkTitle);
            TextView tvDesc = v.findViewById(R.id.tvJunkDesc);
            TextView tvSize = v.findViewById(R.id.tvJunkSize);
            cb.setChecked(c.checked);
            cb.setOnCheckedChangeListener(new CompoundButton.OnCheckedChangeListener() {
                @Override public void onCheckedChanged(CompoundButton buttonView, boolean isChecked) { c.checked = isChecked; }
            });
            tvTitle.setText(c.name + " (" + c.paths.size() + " 项)");
            tvDesc.setText(c.desc);
            tvSize.setText(PhoneAnalyzer.fmtBytes(c.bytes));
            llJunkCats.addView(v);
        }
        rvJunkTotal.setData(totalBytes > 0 ? 72f : 15f, PhoneAnalyzer.fmtBytes(totalBytes), totalItems + " 项", false);
        tvJunkHeadline.setText(totalItems > 0 ? ("共发现 " + totalItems + " 项可清理残留") : "手机很干净，暂无需清理项");
    }

    private void cleanSelectedJunkAsync() {
        final List<String> targets = new ArrayList<>();
        for (PhoneAnalyzer.JunkCategory c : junkCache) {
            if (c.checked) targets.addAll(c.paths);
        }
        if (targets.isEmpty()) {
            Toast.makeText(this, "当前没有选中的可清理项", Toast.LENGTH_SHORT).show();
            return;
        }
        rvJunkTotal.setSpinning(true);
        tvJunkHeadline.setText("正在安全清理…");
        bg.submit(new Runnable() {
            @Override public void run() {
                final long[] r = PhoneAnalyzer.deletePaths(ConnectActivity.this, targets);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        rvJunkTotal.setSpinning(false);
                        String msg = "清理完成：移除 " + r[0] + " 项，释放 " + PhoneAnalyzer.fmtBytes(r[1]);
                        Toast.makeText(ConnectActivity.this, msg, Toast.LENGTH_LONG).show();
                        scanPhoneJunkAsync();
                        refreshPhoneHome();
                    }
                });
            }
        });
    }

    // ==================== TAB 4: PHONE APPS ====================
    private void updateAppFilterBtns() {
        styleFilterChip(btnFilterUser, "user".equals(appScope));
        styleFilterChip(btnFilterAll, "all".equals(appScope));
        styleFilterChip(btnFilterSys, "sys".equals(appScope));
    }

    private void styleFilterChip(Button b, boolean active) {
        b.setBackgroundResource(active ? R.drawable.bg_primary_btn : R.drawable.bg_secondary_btn);
        b.setTextColor(active ? Color.WHITE : getResources().getColor(R.color.yx_teal));
    }

    private void loadPhoneAppsAsync() {
        tvAppsStat.setText("正在读取手机已安装应用…");
        bg.submit(new Runnable() {
            @Override public void run() {
                final List<PhoneAnalyzer.AppEntry> loaded = PhoneAnalyzer.loadInstalledApps(ConnectActivity.this);
                runOnUiThread(new Runnable() {
                    @Override public void run() {
                        allApps.clear();
                        allApps.addAll(loaded);
                        filterAndSortApps();
                    }
                });
            }
        });
    }

    private void filterAndSortApps() {
        String kw = etAppFilterSearch.getText().toString().trim().toLowerCase(Locale.US);
        List<PhoneAnalyzer.AppEntry> filtered = new ArrayList<>();
        int userCnt = 0;
        for (PhoneAnalyzer.AppEntry a : allApps) {
            if (!a.isSystem) userCnt++;
            if ("user".equals(appScope) && a.isSystem) continue;
            if ("sys".equals(appScope) && !a.isSystem) continue;
            if (!kw.isEmpty()) {
                boolean hit = (a.appName != null && a.appName.toLowerCase(Locale.US).contains(kw))
                        || (a.packageName != null && a.packageName.toLowerCase(Locale.US).contains(kw));
                if (!hit) continue;
            }
            filtered.add(a);
        }
        Collections.sort(filtered, new Comparator<PhoneAnalyzer.AppEntry>() {
            @Override public int compare(PhoneAnalyzer.AppEntry a, PhoneAnalyzer.AppEntry b) {
                if ("name".equals(appSort)) return String.valueOf(a.appName).compareToIgnoreCase(String.valueOf(b.appName));
                if ("time".equals(appSort)) return Long.compare(b.installTime, a.installTime);
                return Long.compare(b.apkBytes, a.apkBytes);
            }
        });
        shownApps.clear();
        shownApps.addAll(filtered);
        appAdapter.notifyDataSetChanged();
        tvAppsStat.setText("当前显示 " + shownApps.size() + " 款 · 第三方 " + userCnt + " 款 · 总计 " + allApps.size() + " 款");
    }

    private class AppAdapter extends BaseAdapter {
        @Override public int getCount() { return shownApps.size(); }
        @Override public Object getItem(int position) { return shownApps.get(position); }
        @Override public long getItemId(int position) { return position; }

        @Override
        public View getView(int position, View convertView, ViewGroup parent) {
            ViewHolder vh;
            if (convertView == null) {
                convertView = LayoutInflater.from(ConnectActivity.this).inflate(R.layout.item_phone_app, parent, false);
                vh = new ViewHolder();
                vh.ivIcon = convertView.findViewById(R.id.ivAppIcon);
                vh.tvName = convertView.findViewById(R.id.tvAppName);
                vh.tvMeta = convertView.findViewById(R.id.tvAppMeta);
                vh.btnInfo = convertView.findViewById(R.id.btnAppInfo);
                vh.btnUninstall = convertView.findViewById(R.id.btnAppUninstall);
                convertView.setTag(vh);
            } else {
                vh = (ViewHolder) convertView.getTag();
            }

            final PhoneAnalyzer.AppEntry app = shownApps.get(position);
            if (app.icon != null) vh.ivIcon.setImageDrawable(app.icon);
            else vh.ivIcon.setImageResource(R.drawable.brand_logo);
            vh.tvName.setText(app.appName);
            vh.tvMeta.setText("v" + (app.versionName.isEmpty() ? "--" : app.versionName)
                    + " · " + PhoneAnalyzer.fmtBytes(app.apkBytes)
                    + (app.isSystem ? " · 系统" : " · 第三方"));

            vh.btnInfo.setOnClickListener(new View.OnClickListener() {
                @Override public void onClick(View v) {
                    Intent it = new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS);
                    it.setData(Uri.parse("package:" + app.packageName));
                    startActivity(it);
                }
            });

            if (app.isSelf || app.isSystem) {
                vh.btnUninstall.setText("打开");
                vh.btnUninstall.setTextColor(getResources().getColor(R.color.yx_teal));
                vh.btnUninstall.setOnClickListener(new View.OnClickListener() {
                    @Override public void onClick(View v) {
                        Intent launch = getPackageManager().getLaunchIntentForPackage(app.packageName);
                        if (launch != null) startActivity(launch);
                        else Toast.makeText(ConnectActivity.this, "系统后台组件不可直接启动", Toast.LENGTH_SHORT).show();
                    }
                });
            } else {
                vh.btnUninstall.setText("卸载");
                vh.btnUninstall.setTextColor(getResources().getColor(R.color.yx_bad));
                vh.btnUninstall.setOnClickListener(new View.OnClickListener() {
                    @Override public void onClick(View v) {
                        Intent un = new Intent(Intent.ACTION_DELETE);
                        un.setData(Uri.parse("package:" + app.packageName));
                        startActivity(un);
                    }
                });
            }
            return convertView;
        }
    }

    private static class ViewHolder {
        ImageView ivIcon;
        TextView tvName, tvMeta;
        Button btnInfo, btnUninstall;
    }

    // ==================== TAB 5: PC COMPANION CONNECT ====================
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
        } else if (requestCode == REQ_STORAGE) {
            scanStorageAsync();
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
                        for (LanScanner.PingResult r : found) discovered.put(r.ip + ":" + r.port, r);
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
                            @Override public void run() { openConsole(ip, port, pr.hostname, pair.token, ""); }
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
                    @Override public void run() { openConsole(ip, port, pr.hostname, finalTok, ""); }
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

            btnConn.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { connectAndPair(p.ip, p.port, ""); } });
            btnRm.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { PcStore.remove(ConnectActivity.this, p.ip, p.port); renderPcList(); } });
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
