package com.yunxiao.pcbutler;

import android.Manifest;
import android.app.ActivityManager;
import android.app.AppOpsManager;
import android.app.usage.StorageStats;
import android.app.usage.StorageStatsManager;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.graphics.drawable.Drawable;
import android.media.MediaScannerConnection;
import android.net.Uri;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Environment;
import android.os.Process;
import android.os.StatFs;
import android.os.UserHandle;
import android.os.storage.StorageManager;
import android.provider.DocumentsContract;
import android.provider.MediaStore;
import androidx.core.content.ContextCompat;
import androidx.core.content.FileProvider;
import java.io.File;
import java.io.FileInputStream;
import java.io.RandomAccessFile;
import java.security.MessageDigest;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;

public class PhoneAnalyzer {

    public static class PhoneStats {
        public long ramTotal;
        public long ramAvail;
        public int ramPct;
        public long storageTotal;
        public long storageAvail;
        public int storagePct;
        public int batteryPct;
        public boolean batteryCharging;
        public float batteryTempC;
        public int installedCount;
        public int userAppsCount;
        public int healthScore;
        public String model = "";
        public String osVersion = "";
    }

    public static class BoostResult {
        public long freedBytes;
        public int killedBgCount;
        public int afterRamPct;
    }

    public static class StorageCategory {
        public String id;
        public String name;
        public long bytes;
        public int count;
        public int color;

        public StorageCategory(String id, String name, long bytes, int count, int color) {
            this.id = id;
            this.name = name;
            this.bytes = bytes;
            this.count = count;
            this.color = color;
        }
    }

    public static class StorageReport {
        public long totalBytes;
        public long usedBytes;
        public long availBytes;
        public boolean fullAccessGranted;
        public int scannedFiles;
        public List<StorageCategory> categories = new ArrayList<>();
    }

    public static class FileEntry {
        public String name;
        public String path;
        public long sizeBytes;
        public long modifiedMs;
        public String category = "other";
    }

    public static class LargeScanResult {
        public int scannedFiles;
        public boolean fullAccess;
        public List<FileEntry> files = new ArrayList<>();
    }

    public static class DupGroup {
        public long fileSize;
        public List<String> paths = new ArrayList<>();
    }

    public static class DupScanResult {
        public int scannedFiles;
        public boolean fullAccess;
        public List<DupGroup> groups = new ArrayList<>();
    }

    public static class JunkCategory {
        public String id;
        public String name;
        public String desc;
        public boolean checked;
        public long bytes;
        public List<String> paths = new ArrayList<>();

        public JunkCategory(String id, String name, String desc, boolean checked) {
            this.id = id;
            this.name = name;
            this.desc = desc;
            this.checked = checked;
        }
    }

    public static class AppEntry {
        public String packageName;
        public String appName;
        public String versionName;
        public long apkBytes;
        public long totalBytes;
        public long installTime;
        public boolean isSystem;
        public boolean isSelf;
        public Drawable icon;
    }

    public static boolean hasFullStorageAccess(Context ctx) {
        if (Build.VERSION.SDK_INT >= 30) {
            return Environment.isExternalStorageManager();
        }
        return ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED;
    }

    public static boolean hasMediaReadAccess(Context ctx) {
        if (hasFullStorageAccess(ctx)) return true;
        if (Build.VERSION.SDK_INT >= 33) {
            return ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_MEDIA_IMAGES) == PackageManager.PERMISSION_GRANTED
                    || ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_MEDIA_VIDEO) == PackageManager.PERMISSION_GRANTED
                    || ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_MEDIA_AUDIO) == PackageManager.PERMISSION_GRANTED;
        }
        return ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED;
    }

    public static boolean hasUsageStatsAccess(Context ctx) {
        if (Build.VERSION.SDK_INT < 26) return false;
        try {
            AppOpsManager appOps = (AppOpsManager) ctx.getSystemService(Context.APP_OPS_SERVICE);
            int mode = appOps.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), ctx.getPackageName());
            return mode == AppOpsManager.MODE_ALLOWED;
        } catch (Exception e) {
            return false;
        }
    }

    public static PhoneStats getPhoneStats(Context ctx) {
        PhoneStats s = new PhoneStats();
        s.model = Build.MANUFACTURER + " " + Build.MODEL;
        s.osVersion = "Android " + Build.VERSION.RELEASE;

        try {
            ActivityManager am = (ActivityManager) ctx.getSystemService(Context.ACTIVITY_SERVICE);
            ActivityManager.MemoryInfo mi = new ActivityManager.MemoryInfo();
            am.getMemoryInfo(mi);
            s.ramTotal = mi.totalMem;
            s.ramAvail = mi.availMem;
            long used = Math.max(0L, mi.totalMem - mi.availMem);
            s.ramPct = mi.totalMem > 0 ? (int) Math.round(used * 100.0 / mi.totalMem) : 0;
        } catch (Exception ignored) { }

        try {
            StatFs sf = new StatFs(Environment.getDataDirectory().getPath());
            s.storageTotal = sf.getTotalBytes();
            s.storageAvail = sf.getAvailableBytes();
            long used = Math.max(0L, s.storageTotal - s.storageAvail);
            s.storagePct = s.storageTotal > 0 ? (int) Math.round(used * 100.0 / s.storageTotal) : 0;
        } catch (Exception ignored) { }

        try {
            Intent bat = ctx.registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
            if (bat != null) {
                int lv = bat.getIntExtra(BatteryManager.EXTRA_LEVEL, -1);
                int sc = bat.getIntExtra(BatteryManager.EXTRA_SCALE, 100);
                s.batteryPct = sc > 0 ? Math.max(0, lv * 100 / sc) : 0;
                int status = bat.getIntExtra(BatteryManager.EXTRA_STATUS, -1);
                s.batteryCharging = (status == BatteryManager.BATTERY_STATUS_CHARGING || status == BatteryManager.BATTERY_STATUS_FULL);
                int temp = bat.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0);
                s.batteryTempC = temp / 10.0f;
            }
        } catch (Exception ignored) { }

        try {
            PackageManager pm = ctx.getPackageManager();
            List<ApplicationInfo> apps = pm.getInstalledApplications(0);
            s.installedCount = apps.size();
            int u = 0;
            for (ApplicationInfo ai : apps) {
                if ((ai.flags & ApplicationInfo.FLAG_SYSTEM) == 0) u++;
            }
            s.userAppsCount = u;
        } catch (Exception ignored) { }

        int penalty = 0;
        if (s.ramPct > 85) penalty += 18;
        else if (s.ramPct > 72) penalty += 8;
        if (s.storagePct > 90) penalty += 22;
        else if (s.storagePct > 78) penalty += 10;
        if (s.batteryTempC > 41f) penalty += 10;
        s.healthScore = Math.max(45, 100 - penalty);
        return s;
    }

    public static BoostResult optimizePhoneMemory(Context ctx) {
        BoostResult res = new BoostResult();
        ActivityManager am = (ActivityManager) ctx.getSystemService(Context.ACTIVITY_SERVICE);
        ActivityManager.MemoryInfo before = new ActivityManager.MemoryInfo();
        am.getMemoryInfo(before);

        long cacheFreed = 0L;
        cacheFreed += deleteDirContents(ctx.getCacheDir());
        File extCache = ctx.getExternalCacheDir();
        if (extCache != null) cacheFreed += deleteDirContents(extCache);

        int killed = 0;
        try {
            String selfPkg = ctx.getPackageName();
            PackageManager pm = ctx.getPackageManager();
            List<ApplicationInfo> apps = pm.getInstalledApplications(0);
            for (ApplicationInfo ai : apps) {
                if (ai.packageName.equals(selfPkg)) continue;
                if ((ai.flags & ApplicationInfo.FLAG_SYSTEM) != 0) continue;
                try {
                    am.killBackgroundProcesses(ai.packageName);
                    killed++;
                } catch (Exception ignored) { }
            }
        } catch (Exception ignored) { }

        try { System.gc(); } catch (Exception ignored) { }
        try { Thread.sleep(450); } catch (InterruptedException ignored) { }

        ActivityManager.MemoryInfo after = new ActivityManager.MemoryInfo();
        am.getMemoryInfo(after);
        long ramDelta = Math.max(0L, after.availMem - before.availMem);
        res.freedBytes = ramDelta + cacheFreed;
        res.killedBgCount = killed;
        res.afterRamPct = after.totalMem > 0
                ? (int) Math.round((after.totalMem - after.availMem) * 100.0 / after.totalMem)
                : 0;
        return res;
    }

    // BFS traversal prioritizing user folders BEFORE Android/data/obb so large caches never starve user files
    private interface FileVisitor {
        void onFile(File f);
    }

    private static int walkSdcardPrioritized(FileVisitor visitor, int maxFiles) {
        File root = Environment.getExternalStorageDirectory();
        if (root == null || !root.exists()) return 0;

        ArrayDeque<File> primaryQ = new ArrayDeque<>();
        ArrayDeque<File> deferredQ = new ArrayDeque<>();
        Set<String> seen = new HashSet<>();
        int count = 0;

        File[] top = root.listFiles();
        if (top != null) {
            for (File f : top) {
                if (f.isDirectory()) {
                    String low = f.getName().toLowerCase(Locale.US);
                    if (low.equals("android") || low.startsWith(".")) deferredQ.add(f);
                    else primaryQ.add(f);
                } else {
                    if (seen.add(f.getAbsolutePath())) {
                        count++;
                        visitor.onFile(f);
                    }
                }
            }
        }

        count += drainQueue(primaryQ, seen, visitor, maxFiles - count, true);
        if (count < maxFiles) {
            count += drainQueue(deferredQ, seen, visitor, maxFiles - count, false);
        }
        return count;
    }

    private static int drainQueue(ArrayDeque<File> q, Set<String> seen, FileVisitor visitor, int budget, boolean skipHidden) {
        int scanned = 0;
        while (!q.isEmpty() && scanned < budget) {
            File cur = q.poll();
            if (cur == null) continue;
            File[] children = cur.listFiles();
            if (children == null) continue;
            for (File f : children) {
                if (scanned >= budget) break;
                if (f.isDirectory()) {
                    String name = f.getName();
                    if (name.equals(".") || name.equals("..")) continue;
                    if (skipHidden && name.startsWith(".")) continue;
                    q.add(f);
                } else {
                    String abs = f.getAbsolutePath();
                    if (seen.add(abs)) {
                        scanned++;
                        visitor.onFile(f);
                    }
                }
            }
        }
        return scanned;
    }

    public static StorageReport scanStorageBreakdown(Context ctx) {
        final StorageReport rep = new StorageReport();
        rep.fullAccessGranted = hasFullStorageAccess(ctx);
        StatFs sf = new StatFs(Environment.getDataDirectory().getPath());
        rep.totalBytes = sf.getTotalBytes();
        rep.availBytes = sf.getAvailableBytes();
        rep.usedBytes = Math.max(0L, rep.totalBytes - rep.availBytes);

        final long[] stats = new long[10]; // 0:imgB 1:imgC 2:vidB 3:vidC 4:audB 5:audC 6:docB 7:docC 8:apkB 9:apkC

        if (rep.fullAccessGranted) {
            rep.scannedFiles = walkSdcardPrioritized(new FileVisitor() {
                @Override public void onFile(File f) {
                    long sz = f.length();
                    String ext = extOf(f.getName());
                    if (isImg(ext)) { stats[0] += sz; stats[1]++; }
                    else if (isVid(ext)) { stats[2] += sz; stats[3]++; }
                    else if (isAud(ext)) { stats[4] += sz; stats[5]++; }
                    else if ("apk".equals(ext) || "apks".equals(ext) || "xapk".equals(ext)) { stats[8] += sz; stats[9]++; }
                    else if (isDoc(ext)) { stats[6] += sz; stats[7]++; }
                }
            }, 220000);
        } else {
            final Set<String> seenPaths = new HashSet<>();
            scanMediaFilesUri(ctx, MediaStore.Files.getContentUri("external"), seenPaths, stats, null, 0L);
            if (stats[0] == 0 && stats[2] == 0 && stats[4] == 0) {
                scanMediaFilesUri(ctx, MediaStore.Images.Media.EXTERNAL_CONTENT_URI, seenPaths, stats, null, 0L);
                scanMediaFilesUri(ctx, MediaStore.Video.Media.EXTERNAL_CONTENT_URI, seenPaths, stats, null, 0L);
                scanMediaFilesUri(ctx, MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, seenPaths, stats, null, 0L);
            }
            rep.scannedFiles = seenPaths.size();
        }

        long known = stats[0] + stats[2] + stats[4] + stats[6] + stats[8];
        long other = Math.max(0L, rep.usedBytes - known);
        rep.categories.add(new StorageCategory("img", "图片与相册", stats[0], (int) stats[1], 0xFF008FA0));
        rep.categories.add(new StorageCategory("vid", "视频与录屏", stats[2], (int) stats[3], 0xFF0078D4));
        rep.categories.add(new StorageCategory("aud", "音频与录音", stats[4], (int) stats[5], 0xFF0E9F74));
        rep.categories.add(new StorageCategory("doc", "文档与压缩包", stats[6], (int) stats[7], 0xFFD98A18));
        rep.categories.add(new StorageCategory("apk", "APK 安装包", stats[8], (int) stats[9], 0xFFDC4C4C));
        rep.categories.add(new StorageCategory("sys", "应用数据与系统", other, 0, 0xFF5A7680));
        return rep;
    }

    private static void scanMediaFilesUri(Context ctx, Uri uri, Set<String> seen, long[] stats, List<FileEntry> outEntries, long minBytes) {
        Cursor c = null;
        try {
            String[] cols = new String[]{
                    MediaStore.MediaColumns.DISPLAY_NAME,
                    MediaStore.MediaColumns.DATA,
                    MediaStore.MediaColumns.SIZE,
                    MediaStore.MediaColumns.DATE_MODIFIED
            };
            String sel = minBytes > 0 ? (MediaStore.MediaColumns.SIZE + ">=?") : null;
            String[] args = minBytes > 0 ? new String[]{ String.valueOf(minBytes) } : null;
            c = ctx.getContentResolver().query(uri, cols, sel, args, null);
            if (c != null) {
                while (c.moveToNext()) {
                    String name = c.getString(0);
                    String path = c.getString(1);
                    long sz = Math.max(0L, c.getLong(2));
                    long mod = Math.max(0L, c.getLong(3)) * 1000L;
                    String key = path != null ? path : (name + "|" + sz);
                    if (!seen.add(key)) continue;

                    if (stats != null) {
                        String ext = extOf(name != null ? name : (path != null ? path : ""));
                        if (isImg(ext)) { stats[0] += sz; stats[1]++; }
                        else if (isVid(ext)) { stats[2] += sz; stats[3]++; }
                        else if (isAud(ext)) { stats[4] += sz; stats[5]++; }
                        else if ("apk".equals(ext) || "apks".equals(ext) || "xapk".equals(ext)) { stats[8] += sz; stats[9]++; }
                        else if (isDoc(ext)) { stats[6] += sz; stats[7]++; }
                    }
                    if (outEntries != null && path != null && sz >= minBytes) {
                        File f = new File(path);
                        if (f.exists()) {
                            FileEntry fe = new FileEntry();
                            fe.name = name != null ? name : f.getName();
                            fe.path = path;
                            fe.sizeBytes = sz;
                            fe.modifiedMs = mod;
                            fe.category = classifyFileCategory(fe.name);
                            outEntries.add(fe);
                        }
                    }
                }
            }
        } catch (Exception ignored) {
        } finally {
            if (c != null) c.close();
        }
    }

    public static List<JunkCategory> scanJunk(Context ctx) {
        final JunkCategory catCache = new JunkCategory("cache", "应用自身与渲染缓存", "安全清理临时 WebView 与应用缓存", true);
        final JunkCategory catApk = new JunkCategory("apk", "冗余 APK 安装包", "下载目录、微信/QQ等保留的 .apk/.xapk", true);
        final JunkCategory catTemp = new JunkCategory("temp", "临时日志、缓存与缩略图", ".tmp / .log / .bak / xlog 与 .thumbnails", true);
        final JunkCategory catEmpty = new JunkCategory("empty", "空文件夹与 0 字节残余", "清理无用空目录及损坏的 0 字节文件", true);

        collectCachePaths(ctx.getCacheDir(), catCache);
        if (ctx.getExternalCacheDir() != null) collectCachePaths(ctx.getExternalCacheDir(), catCache);

        if (hasFullStorageAccess(ctx)) {
            File root = Environment.getExternalStorageDirectory();
            if (root != null && root.exists()) {
                ArrayDeque<File> q = new ArrayDeque<>();
                q.add(root);
                int visited = 0;
                while (!q.isEmpty() && visited < 180000) {
                    File cur = q.poll();
                    if (cur == null) continue;
                    File[] children = cur.listFiles();
                    if (children == null) continue;
                    if (children.length == 0 && !cur.equals(root)) {
                        String p = cur.getAbsolutePath();
                        String lowP = p.toLowerCase(Locale.US);
                        if (!lowP.endsWith("/dcim") && !lowP.endsWith("/download") && !lowP.endsWith("/pictures") && !lowP.endsWith("/movies") && !lowP.endsWith("/music")) {
                            catEmpty.paths.add(p);
                        }
                        continue;
                    }
                    for (File f : children) {
                        visited++;
                        String name = f.getName();
                        String low = name.toLowerCase(Locale.US);
                        if (f.isDirectory()) {
                            if (low.equals("android")) continue;
                            if (low.equals(".thumbnails") || low.equals("thumbnails") || low.equals("xlog") || low.equals("logs") || low.equals("temp") || low.equals("tmp")) {
                                addDirFilesToJunk(f, catTemp, 0);
                            } else {
                                q.add(f);
                            }
                        } else {
                            long sz = f.length();
                            if (sz == 0) {
                                catEmpty.paths.add(f.getAbsolutePath());
                            } else if (low.endsWith(".apk") || low.endsWith(".apks") || low.endsWith(".xapk")) {
                                catApk.bytes += sz;
                                catApk.paths.add(f.getAbsolutePath());
                            } else if (low.endsWith(".tmp") || low.endsWith(".log") || low.endsWith(".bak") || low.endsWith(".chk") || low.endsWith(".crdownload") || low.startsWith("~")) {
                                catTemp.bytes += sz;
                                catTemp.paths.add(f.getAbsolutePath());
                            }
                        }
                    }
                }
            }
        }
        return Arrays.asList(catCache, catApk, catTemp, catEmpty);
    }

    private static void collectCachePaths(File dir, JunkCategory cat) {
        if (dir == null || !dir.exists()) return;
        File[] list = dir.listFiles();
        if (list == null) return;
        for (File f : list) {
            if (f.isDirectory()) collectCachePaths(f, cat);
            else {
                cat.bytes += f.length();
                cat.paths.add(f.getAbsolutePath());
            }
        }
    }

    private static void addDirFilesToJunk(File dir, JunkCategory cat, int d) {
        if (d > 5) return;
        File[] list = dir.listFiles();
        if (list == null) return;
        for (File f : list) {
            if (f.isDirectory()) addDirFilesToJunk(f, cat, d + 1);
            else {
                cat.bytes += f.length();
                cat.paths.add(f.getAbsolutePath());
            }
        }
    }

    public static long[] deletePaths(Context ctx, List<String> paths) {
        long freed = 0L;
        int deleted = 0;
        List<String> mediaPaths = new ArrayList<>();
        for (String p : paths) {
            try {
                File f = new File(p);
                if (!f.exists()) continue;
                if (f.isDirectory()) {
                    File[] c = f.listFiles();
                    if (c == null || c.length == 0) {
                        if (f.delete()) deleted++;
                    }
                } else {
                    long sz = f.length();
                    if (f.delete()) {
                        freed += sz;
                        deleted++;
                        mediaPaths.add(p);
                    }
                }
            } catch (Exception ignored) { }
        }
        if (!mediaPaths.isEmpty()) {
            try {
                MediaScannerConnection.scanFile(ctx, mediaPaths.toArray(new String[0]), null, null);
            } catch (Exception ignored) { }
        }
        return new long[]{ deleted, freed };
    }

    public static LargeScanResult scanLargeFiles(Context ctx, final long minBytes) {
        final LargeScanResult res = new LargeScanResult();
        res.fullAccess = hasFullStorageAccess(ctx);
        final Set<String> seenPaths = new HashSet<>();

        if (res.fullAccess) {
            res.scannedFiles = walkSdcardPrioritized(new FileVisitor() {
                @Override public void onFile(File f) {
                    long sz = f.length();
                    if (sz >= minBytes) {
                        String p = f.getAbsolutePath();
                        if (seenPaths.add(p)) {
                            FileEntry fe = new FileEntry();
                            fe.name = f.getName();
                            fe.path = p;
                            fe.sizeBytes = sz;
                            fe.modifiedMs = f.lastModified();
                            fe.category = classifyFileCategory(fe.name);
                            res.files.add(fe);
                        }
                    }
                }
            }, 220000);
        } else {
            List<FileEntry> tmp = new ArrayList<>();
            scanMediaFilesUri(ctx, MediaStore.Files.getContentUri("external"), seenPaths, null, tmp, minBytes);
            scanMediaFilesUri(ctx, MediaStore.Video.Media.EXTERNAL_CONTENT_URI, seenPaths, null, tmp, minBytes);
            scanMediaFilesUri(ctx, MediaStore.Images.Media.EXTERNAL_CONTENT_URI, seenPaths, null, tmp, minBytes);
            if (Build.VERSION.SDK_INT >= 29) {
                scanMediaFilesUri(ctx, MediaStore.Downloads.EXTERNAL_CONTENT_URI, seenPaths, null, tmp, minBytes);
            }
            res.files.addAll(tmp);
            res.scannedFiles = seenPaths.size();
        }

        Collections.sort(res.files, new Comparator<FileEntry>() {
            @Override public int compare(FileEntry a, FileEntry b) { return Long.compare(b.sizeBytes, a.sizeBytes); }
        });
        if (res.files.size() > 400) {
            res.files = new ArrayList<>(res.files.subList(0, 400));
        }
        return res;
    }

    public static DupScanResult scanDuplicates(Context ctx, final long minBytes) {
        final DupScanResult res = new DupScanResult();
        res.fullAccess = hasFullStorageAccess(ctx);
        final Map<Long, List<File>> bySize = new HashMap<>();

        if (res.fullAccess) {
            res.scannedFiles = walkSdcardPrioritized(new FileVisitor() {
                @Override public void onFile(File f) {
                    long sz = f.length();
                    if (sz >= minBytes) {
                        List<File> bucket = bySize.get(sz);
                        if (bucket == null) { bucket = new ArrayList<>(); bySize.put(sz, bucket); }
                        bucket.add(f);
                    }
                }
            }, 220000);
        } else {
            Set<String> seenPaths = new HashSet<>();
            List<FileEntry> allEntries = new ArrayList<>();
            scanMediaFilesUri(ctx, MediaStore.Files.getContentUri("external"), seenPaths, null, allEntries, minBytes);
            scanMediaFilesUri(ctx, MediaStore.Images.Media.EXTERNAL_CONTENT_URI, seenPaths, null, allEntries, minBytes);
            scanMediaFilesUri(ctx, MediaStore.Video.Media.EXTERNAL_CONTENT_URI, seenPaths, null, allEntries, minBytes);
            scanMediaFilesUri(ctx, MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, seenPaths, null, allEntries, minBytes);
            res.scannedFiles = seenPaths.size();
            for (FileEntry fe : allEntries) {
                File f = new File(fe.path);
                if (!f.exists() || !f.canRead()) continue;
                List<File> bucket = bySize.get(fe.sizeBytes);
                if (bucket == null) { bucket = new ArrayList<>(); bySize.put(fe.sizeBytes, bucket); }
                bucket.add(f);
            }
        }

        for (Map.Entry<Long, List<File>> entry : bySize.entrySet()) {
            List<File> cand = entry.getValue();
            if (cand.size() < 2) continue;

            // Fast partial fingerprint before full SHA-256
            Map<String, List<File>> byQuick = new HashMap<>();
            for (File f : cand) {
                String q = quickFingerprint(f);
                if (q == null) continue;
                List<File> b = byQuick.get(q);
                if (b == null) { b = new ArrayList<>(); byQuick.put(q, b); }
                b.add(f);
            }

            for (List<File> qc : byQuick.values()) {
                if (qc.size() < 2) continue;
                Map<String, List<String>> byFull = new HashMap<>();
                for (File f : qc) {
                    String h = sha256File(f);
                    if (h == null) continue;
                    List<String> g = byFull.get(h);
                    if (g == null) { g = new ArrayList<>(); byFull.put(h, g); }
                    g.add(f.getAbsolutePath());
                }
                for (List<String> paths : byFull.values()) {
                    if (paths.size() >= 2) {
                        DupGroup dg = new DupGroup();
                        dg.fileSize = entry.getKey();
                        dg.paths.addAll(paths);
                        res.groups.add(dg);
                    }
                }
            }
        }

        Collections.sort(res.groups, new Comparator<DupGroup>() {
            @Override public int compare(DupGroup a, DupGroup b) {
                long wa = a.fileSize * (a.paths.size() - 1);
                long wb = b.fileSize * (b.paths.size() - 1);
                return Long.compare(wb, wa);
            }
        });
        return res;
    }

    public static String openFileDirectory(Context ctx, String filePath) {
        if (filePath == null || filePath.isEmpty()) return "路径无效";
        File target = new File(filePath);
        File dir = target.isDirectory() ? target : target.getParentFile();
        if (dir == null || !dir.exists()) return "目录不存在: " + filePath;

        try {
            ClipboardManager cm = (ClipboardManager) ctx.getSystemService(Context.CLIPBOARD_SERVICE);
            if (cm != null) cm.setPrimaryClip(ClipData.newPlainText("folder", dir.getAbsolutePath()));
        } catch (Exception ignored) { }

        // 1. Try standard DocumentsUI with externalstorage document URI (Android 8+)
        try {
            String extRoot = Environment.getExternalStorageDirectory().getAbsolutePath();
            String dirAbs = dir.getAbsolutePath();
            if (dirAbs.startsWith(extRoot)) {
                String rel = dirAbs.substring(extRoot.length()).replaceAll("^/+", "");
                Uri docUri = Uri.parse("content://com.android.externalstorage.documents/document/" + Uri.encode("primary:" + rel));
                Intent docIntent = new Intent(Intent.ACTION_VIEW);
                docIntent.setDataAndType(docUri, "vnd.android.document/directory");
                docIntent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                if (docIntent.resolveActivity(ctx.getPackageManager()) != null) {
                    ctx.startActivity(docIntent);
                    return "已打开文件夹：" + dir.getName();
                }
            }
        } catch (Exception ignored) { }

        // 2. Try FileProvider resource/folder intent supported by many Android file managers
        try {
            Uri dirUri = FileProvider.getUriForFile(ctx, ctx.getPackageName() + ".fileprovider", dir);
            Intent folderIntent = new Intent(Intent.ACTION_VIEW);
            folderIntent.setDataAndType(dirUri, "resource/folder");
            folderIntent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
            if (folderIntent.resolveActivity(ctx.getPackageManager()) != null) {
                ctx.startActivity(folderIntent);
                return "已打开目录：" + dir.getName();
            }
        } catch (Exception ignored) { }

        // 3. Try DocumentsContract INITIAL_URI with system file picker
        if (Build.VERSION.SDK_INT >= 26) {
            try {
                String extRoot = Environment.getExternalStorageDirectory().getAbsolutePath();
                String dirAbs = dir.getAbsolutePath();
                if (dirAbs.startsWith(extRoot)) {
                    String rel = dirAbs.substring(extRoot.length()).replaceAll("^/+", "");
                    Uri docUri = Uri.parse("content://com.android.externalstorage.documents/document/" + Uri.encode("primary:" + rel));
                    Intent browse = new Intent("android.provider.action.BROWSE");
                    browse.setData(docUri);
                    browse.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                    if (browse.resolveActivity(ctx.getPackageManager()) != null) {
                        ctx.startActivity(browse);
                        return "已打开目录：" + dir.getName();
                    }
                    Intent tree = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE);
                    tree.putExtra(DocumentsContract.EXTRA_INITIAL_URI, docUri);
                    tree.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                    if (tree.resolveActivity(ctx.getPackageManager()) != null) {
                        ctx.startActivity(tree);
                        return "已定位至目录：" + dir.getName();
                    }
                }
            } catch (Exception ignored) { }
        }

        // 4. Fallback: view file via FileProvider chooser
        try {
            Uri fileUri = FileProvider.getUriForFile(ctx, ctx.getPackageName() + ".fileprovider", target);
            Intent viewFile = new Intent(Intent.ACTION_VIEW);
            viewFile.setDataAndType(fileUri, "*/*");
            viewFile.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
            ctx.startActivity(Intent.createChooser(viewFile, "位置: " + dir.getAbsolutePath()));
            return "目录路径已复制：" + dir.getAbsolutePath();
        } catch (Exception e) {
            return "路径已复制到剪贴板：" + dir.getAbsolutePath();
        }
    }

    public static List<AppEntry> loadInstalledApps(Context ctx) {
        PackageManager pm = ctx.getPackageManager();
        String self = ctx.getPackageName();
        List<ApplicationInfo> raw = pm.getInstalledApplications(0);
        List<AppEntry> list = new ArrayList<>(raw.size());
        Set<String> seen = new HashSet<>();

        StorageStatsManager ssm = null;
        UserHandle userHandle = null;
        boolean canUsage = hasUsageStatsAccess(ctx);
        if (canUsage && Build.VERSION.SDK_INT >= 26) {
            ssm = (StorageStatsManager) ctx.getSystemService(Context.STORAGE_STATS_SERVICE);
            userHandle = Process.myUserHandle();
        }

        for (ApplicationInfo ai : raw) {
            if (!seen.add(ai.packageName)) continue;
            AppEntry e = new AppEntry();
            e.packageName = ai.packageName;
            e.isSelf = self.equals(ai.packageName);
            e.isSystem = (ai.flags & ApplicationInfo.FLAG_SYSTEM) != 0;
            try {
                CharSequence lbl = pm.getApplicationLabel(ai);
                e.appName = lbl != null ? lbl.toString() : ai.packageName;
            } catch (Exception ex) { e.appName = ai.packageName; }
            try {
                PackageInfo pi = pm.getPackageInfo(ai.packageName, 0);
                e.versionName = pi.versionName != null ? pi.versionName : "";
                e.installTime = pi.firstInstallTime;
            } catch (Exception ex) { e.versionName = ""; }
            long sz = 0L;
            if (ai.sourceDir != null) sz += new File(ai.sourceDir).length();
            if (Build.VERSION.SDK_INT >= 21 && ai.splitSourceDirs != null) {
                for (String sp : ai.splitSourceDirs) {
                    if (sp != null) sz += new File(sp).length();
                }
            }
            e.apkBytes = sz;
            e.totalBytes = sz;
            if (ssm != null && Build.VERSION.SDK_INT >= 26) {
                try {
                    StorageStats st = ssm.queryStatsForPackage(StorageManager.UUID_DEFAULT, ai.packageName, userHandle);
                    long tot = st.getAppBytes() + st.getDataBytes() + st.getCacheBytes();
                    if (tot > 0) e.totalBytes = tot;
                } catch (Exception ignored) { }
            }
            try { e.icon = pm.getApplicationIcon(ai); } catch (Exception ignored) { }
            list.add(e);
        }
        Collections.sort(list, new Comparator<AppEntry>() {
            @Override public int compare(AppEntry a, AppEntry b) { return Long.compare(b.totalBytes, a.totalBytes); }
        });
        return list;
    }

    public static String fmtBytes(long b) {
        if (b < 0) b = 0;
        if (b < 1024L) return b + " B";
        if (b < 1048576L) return String.format(Locale.US, "%.1f KB", b / 1024.0);
        if (b < 1073741824L) return String.format(Locale.US, "%.1f MB", b / 1048576.0);
        return String.format(Locale.US, "%.2f GB", b / 1073741824.0);
    }

    private static long deleteDirContents(File dir) {
        if (dir == null || !dir.exists()) return 0L;
        long freed = 0L;
        File[] list = dir.listFiles();
        if (list == null) return 0L;
        for (File f : list) {
            if (f.isDirectory()) {
                freed += deleteDirContents(f);
                try { f.delete(); } catch (Exception ignored) { }
            } else {
                long sz = f.length();
                try { if (f.delete()) freed += sz; } catch (Exception ignored) { }
            }
        }
        return freed;
    }

    private static String quickFingerprint(File f) {
        long len = f.length();
        try (RandomAccessFile raf = new RandomAccessFile(f, "r")) {
            MessageDigest md = MessageDigest.getInstance("SHA-256");
            byte[] buf = new byte[16384];
            int n = raf.read(buf);
            if (n > 0) md.update(buf, 0, n);
            if (len > 32768) {
                raf.seek(len / 2);
                n = raf.read(buf);
                if (n > 0) md.update(buf, 0, n);
                raf.seek(len - 16384);
                n = raf.read(buf);
                if (n > 0) md.update(buf, 0, n);
            }
            byte[] d = md.digest();
            StringBuilder sb = new StringBuilder(64);
            for (byte b : d) sb.append(String.format(Locale.US, "%02x", b));
            return sb.toString();
        } catch (Exception e) {
            return null;
        }
    }

    private static String sha256File(File f) {
        try (FileInputStream fis = new FileInputStream(f)) {
            MessageDigest md = MessageDigest.getInstance("SHA-256");
            byte[] buf = new byte[65536];
            int n;
            while ((n = fis.read(buf)) > 0) md.update(buf, 0, n);
            byte[] digest = md.digest();
            StringBuilder sb = new StringBuilder(64);
            for (byte b : digest) sb.append(String.format(Locale.US, "%02x", b));
            return sb.toString();
        } catch (Exception e) { return null; }
    }

    public static String classifyFileCategory(String fileName) {
        String ext = extOf(fileName != null ? fileName : "");
        if (isVid(ext)) return "video";
        if (isImg(ext)) return "image";
        if (isAud(ext)) return "audio";
        if ("apk".equals(ext) || "apks".equals(ext) || "xapk".equals(ext)) return "apk";
        if (isDoc(ext)) return "doc";
        return "other";
    }

    public static String categoryLabel(String cat) {
        if ("video".equals(cat)) return "视频";
        if ("image".equals(cat)) return "图片";
        if ("audio".equals(cat)) return "音频";
        if ("apk".equals(cat)) return "安装包";
        if ("doc".equals(cat)) return "文档压缩";
        return "其他";
    }

    private static String extOf(String name) {
        int dot = name.lastIndexOf('.');
        return dot >= 0 ? name.substring(dot + 1).toLowerCase(Locale.US) : "";
    }
    private static boolean isImg(String e) { return e.equals("jpg") || e.equals("jpeg") || e.equals("png") || e.equals("webp") || e.equals("gif") || e.equals("heic") || e.equals("dng"); }
    private static boolean isVid(String e) { return e.equals("mp4") || e.equals("mkv") || e.equals("mov") || e.equals("avi") || e.equals("webm") || e.equals("flv"); }
    private static boolean isAud(String e) { return e.equals("mp3") || e.equals("flac") || e.equals("wav") || e.equals("aac") || e.equals("m4a") || e.equals("ogg"); }
    private static boolean isDoc(String e) { return e.equals("pdf") || e.equals("doc") || e.equals("docx") || e.equals("xls") || e.equals("xlsx") || e.equals("ppt") || e.equals("pptx") || e.equals("zip") || e.equals("rar") || e.equals("7z") || e.equals("txt") || e.equals("tar") || e.equals("gz"); }
}
