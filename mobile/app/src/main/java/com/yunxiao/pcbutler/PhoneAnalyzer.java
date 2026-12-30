package com.yunxiao.pcbutler;

import android.Manifest;
import android.app.ActivityManager;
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
import android.os.StatFs;
import android.provider.MediaStore;
import androidx.core.content.ContextCompat;
import java.io.File;
import java.io.FileInputStream;
import java.security.MessageDigest;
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
        public List<StorageCategory> categories = new ArrayList<>();
    }

    public static class FileEntry {
        public String name;
        public String path;
        public long sizeBytes;
        public long modifiedMs;
    }

    public static class DupGroup {
        public long fileSize;
        public List<String> paths = new ArrayList<>();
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
                    || ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_MEDIA_VIDEO) == PackageManager.PERMISSION_GRANTED;
        }
        return ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED;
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

    public static StorageReport scanStorageBreakdown(Context ctx) {
        StorageReport rep = new StorageReport();
        rep.fullAccessGranted = hasFullStorageAccess(ctx);
        StatFs sf = new StatFs(Environment.getDataDirectory().getPath());
        rep.totalBytes = sf.getTotalBytes();
        rep.availBytes = sf.getAvailableBytes();
        rep.usedBytes = Math.max(0L, rep.totalBytes - rep.availBytes);

        long imgB = 0, vidB = 0, audB = 0, docB = 0, apkB = 0;
        int imgC = 0, vidC = 0, audC = 0, docC = 0, apkC = 0;

        if (rep.fullAccessGranted) {
            File root = Environment.getExternalStorageDirectory();
            List<File> stack = new ArrayList<>();
            if (root != null && root.exists()) stack.add(root);
            int guard = 0;
            while (!stack.isEmpty() && guard < 45000) {
                File cur = stack.remove(stack.size() - 1);
                File[] children = cur.listFiles();
                if (children == null) continue;
                for (File f : children) {
                    guard++;
                    if (f.isDirectory()) {
                        String n = f.getName();
                        if (!n.equals(".") && !n.equals("..")) stack.add(f);
                    } else {
                        long sz = f.length();
                        String ext = extOf(f.getName());
                        if (isImg(ext)) { imgB += sz; imgC++; }
                        else if (isVid(ext)) { vidB += sz; vidC++; }
                        else if (isAud(ext)) { audB += sz; audC++; }
                        else if ("apk".equals(ext) || "apks".equals(ext) || "xapk".equals(ext)) { apkB += sz; apkC++; }
                        else if (isDoc(ext)) { docB += sz; docC++; }
                    }
                }
            }
        } else {
            long[] imgR = queryMediaSum(ctx, MediaStore.Images.Media.EXTERNAL_CONTENT_URI);
            imgB = imgR[0]; imgC = (int) imgR[1];
            long[] vidR = queryMediaSum(ctx, MediaStore.Video.Media.EXTERNAL_CONTENT_URI);
            vidB = vidR[0]; vidC = (int) vidR[1];
            long[] audR = queryMediaSum(ctx, MediaStore.Audio.Media.EXTERNAL_CONTENT_URI);
            audB = audR[0]; audC = (int) audR[1];
        }

        long known = imgB + vidB + audB + docB + apkB;
        long other = Math.max(0L, rep.usedBytes - known);
        rep.categories.add(new StorageCategory("img", "图片与相册", imgB, imgC, 0xFF008FA0));
        rep.categories.add(new StorageCategory("vid", "视频与录屏", vidB, vidC, 0xFF0078D4));
        rep.categories.add(new StorageCategory("aud", "音频与录音", audB, audC, 0xFF0E9F74));
        rep.categories.add(new StorageCategory("doc", "文档与压缩包", docB, docC, 0xFFD98A18));
        rep.categories.add(new StorageCategory("apk", "APK 安装包", apkB, apkC, 0xFFDC4C4C));
        rep.categories.add(new StorageCategory("sys", "应用数据与系统", other, 0, 0xFF5A7680));
        return rep;
    }

    private static long[] queryMediaSum(Context ctx, Uri uri) {
        long sum = 0L;
        int cnt = 0;
        Cursor c = null;
        try {
            c = ctx.getContentResolver().query(uri, new String[]{ MediaStore.MediaColumns.SIZE }, null, null, null);
            if (c != null) {
                int idx = c.getColumnIndex(MediaStore.MediaColumns.SIZE);
                while (c.moveToNext()) {
                    if (idx >= 0) sum += Math.max(0L, c.getLong(idx));
                    cnt++;
                }
            }
        } catch (Exception ignored) {
        } finally {
            if (c != null) c.close();
        }
        return new long[]{ sum, cnt };
    }

    public static List<JunkCategory> scanJunk(Context ctx) {
        JunkCategory catCache = new JunkCategory("cache", "应用自身与 WebView 缓存", "安全清理临时渲染缓存与过期图片缓存", true);
        JunkCategory catApk = new JunkCategory("apk", "冗余 APK 安装包", "下载目录与存储中的安装残留包 (.apk)", true);
        JunkCategory catTemp = new JunkCategory("temp", "临时日志与缩略图缓存", ".tmp / .log / .bak 与相册旧缩略图", true);
        JunkCategory catEmpty = new JunkCategory("empty", "空文件夹与 0 字节残余", "清理占目录项的无用空目录和空文件", true);

        collectCachePaths(ctx.getCacheDir(), catCache);
        if (ctx.getExternalCacheDir() != null) collectCachePaths(ctx.getExternalCacheDir(), catCache);

        if (hasFullStorageAccess(ctx)) {
            File root = Environment.getExternalStorageDirectory();
            if (root != null && root.exists()) {
                scanExternalJunkRecursive(root, catApk, catTemp, catEmpty, 0);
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

    private static void scanExternalJunkRecursive(File dir, JunkCategory catApk, JunkCategory catTemp, JunkCategory catEmpty, int depth) {
        if (depth > 8) return;
        File[] children = dir.listFiles();
        if (children == null) return;
        if (children.length == 0 && depth >= 1) {
            String p = dir.getAbsolutePath();
            if (!p.endsWith("/DCIM") && !p.endsWith("/Download") && !p.endsWith("/Pictures")) {
                catEmpty.paths.add(p);
            }
            return;
        }
        for (File f : children) {
            if (catApk.paths.size() + catTemp.paths.size() + catEmpty.paths.size() > 6000) return;
            String name = f.getName();
            String low = name.toLowerCase(Locale.US);
            if (f.isDirectory()) {
                if (low.equals(".thumbnails") || low.equals("temp") || low.equals("tmp")) {
                    addDirFilesToJunk(f, catTemp, 0);
                } else if (!low.equals("android") || depth == 0) {
                    scanExternalJunkRecursive(f, catApk, catTemp, catEmpty, depth + 1);
                }
            } else {
                long sz = f.length();
                if (sz == 0) {
                    catEmpty.paths.add(f.getAbsolutePath());
                } else if (low.endsWith(".apk") || low.endsWith(".apks") || low.endsWith(".xapk")) {
                    catApk.bytes += sz;
                    catApk.paths.add(f.getAbsolutePath());
                } else if (low.endsWith(".tmp") || low.endsWith(".log") || low.endsWith(".bak") || low.endsWith(".chk") || low.startsWith("~")) {
                    catTemp.bytes += sz;
                    catTemp.paths.add(f.getAbsolutePath());
                }
            }
        }
    }

    private static void addDirFilesToJunk(File dir, JunkCategory cat, int d) {
        if (d > 4) return;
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

    public static List<FileEntry> scanLargeFiles(Context ctx, long minBytes) {
        List<FileEntry> out = new ArrayList<>();
        if (hasFullStorageAccess(ctx)) {
            File root = Environment.getExternalStorageDirectory();
            List<File> stack = new ArrayList<>();
            if (root != null && root.exists()) stack.add(root);
            int visited = 0;
            while (!stack.isEmpty() && visited < 45000) {
                File cur = stack.remove(stack.size() - 1);
                File[] children = cur.listFiles();
                if (children == null) continue;
                for (File f : children) {
                    visited++;
                    if (f.isDirectory()) stack.add(f);
                    else if (f.length() >= minBytes) {
                        FileEntry fe = new FileEntry();
                        fe.name = f.getName();
                        fe.path = f.getAbsolutePath();
                        fe.sizeBytes = f.length();
                        fe.modifiedMs = f.lastModified();
                        out.add(fe);
                    }
                }
            }
        } else if (hasMediaReadAccess(ctx)) {
            scanMediaLarge(ctx, MediaStore.Video.Media.EXTERNAL_CONTENT_URI, minBytes, out);
            scanMediaLarge(ctx, MediaStore.Images.Media.EXTERNAL_CONTENT_URI, minBytes, out);
        }
        Collections.sort(out, new Comparator<FileEntry>() {
            @Override public int compare(FileEntry a, FileEntry b) { return Long.compare(b.sizeBytes, a.sizeBytes); }
        });
        return out.size() > 80 ? out.subList(0, 80) : out;
    }

    private static void scanMediaLarge(Context ctx, Uri uri, long minBytes, List<FileEntry> out) {
        Cursor c = null;
        try {
            c = ctx.getContentResolver().query(uri,
                    new String[]{ MediaStore.MediaColumns.DISPLAY_NAME, MediaStore.MediaColumns.DATA, MediaStore.MediaColumns.SIZE, MediaStore.MediaColumns.DATE_MODIFIED },
                    MediaStore.MediaColumns.SIZE + ">=?", new String[]{ String.valueOf(minBytes) }, null);
            if (c != null) {
                while (c.moveToNext()) {
                    String path = c.getString(1);
                    if (path == null) continue;
                    FileEntry fe = new FileEntry();
                    fe.name = c.getString(0);
                    fe.path = path;
                    fe.sizeBytes = c.getLong(2);
                    fe.modifiedMs = c.getLong(3) * 1000L;
                    out.add(fe);
                }
            }
        } catch (Exception ignored) {
        } finally {
            if (c != null) c.close();
        }
    }

    public static List<DupGroup> scanDuplicates(Context ctx, long minBytes) {
        List<DupGroup> result = new ArrayList<>();
        if (!hasFullStorageAccess(ctx)) return result;

        Map<Long, List<File>> bySize = new HashMap<>();
        File root = Environment.getExternalStorageDirectory();
        List<File> stack = new ArrayList<>();
        if (root != null && root.exists()) stack.add(root);
        int visited = 0;
        while (!stack.isEmpty() && visited < 40000) {
            File cur = stack.remove(stack.size() - 1);
            File[] children = cur.listFiles();
            if (children == null) continue;
            for (File f : children) {
                visited++;
                if (f.isDirectory()) {
                    if (!"Android".equals(f.getName())) stack.add(f);
                } else {
                    long sz = f.length();
                    if (sz >= minBytes) {
                        List<File> bucket = bySize.get(sz);
                        if (bucket == null) { bucket = new ArrayList<>(); bySize.put(sz, bucket); }
                        bucket.add(f);
                    }
                }
            }
        }

        for (Map.Entry<Long, List<File>> entry : bySize.entrySet()) {
            List<File> cand = entry.getValue();
            if (cand.size() < 2) continue;
            Map<String, List<String>> byHash = new HashMap<>();
            for (File f : cand) {
                String h = sha256File(f);
                if (h == null) continue;
                List<String> g = byHash.get(h);
                if (g == null) { g = new ArrayList<>(); byHash.put(h, g); }
                g.add(f.getAbsolutePath());
            }
            for (List<String> paths : byHash.values()) {
                if (paths.size() >= 2) {
                    DupGroup dg = new DupGroup();
                    dg.fileSize = entry.getKey();
                    dg.paths.addAll(paths);
                    result.add(dg);
                }
            }
        }
        Collections.sort(result, new Comparator<DupGroup>() {
            @Override public int compare(DupGroup a, DupGroup b) {
                long wa = a.fileSize * (a.paths.size() - 1);
                long wb = b.fileSize * (b.paths.size() - 1);
                return Long.compare(wb, wa);
            }
        });
        return result;
    }

    public static List<AppEntry> loadInstalledApps(Context ctx) {
        PackageManager pm = ctx.getPackageManager();
        String self = ctx.getPackageName();
        List<ApplicationInfo> raw = pm.getInstalledApplications(0);
        List<AppEntry> list = new ArrayList<>(raw.size());
        Set<String> seen = new HashSet<>();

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
            try { e.icon = pm.getApplicationIcon(ai); } catch (Exception ignored) { }
            list.add(e);
        }
        Collections.sort(list, new Comparator<AppEntry>() {
            @Override public int compare(AppEntry a, AppEntry b) { return Long.compare(b.apkBytes, a.apkBytes); }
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

    private static String extOf(String name) {
        int dot = name.lastIndexOf('.');
        return dot >= 0 ? name.substring(dot + 1).toLowerCase(Locale.US) : "";
    }
    private static boolean isImg(String e) { return e.equals("jpg") || e.equals("jpeg") || e.equals("png") || e.equals("webp") || e.equals("gif") || e.equals("heic"); }
    private static boolean isVid(String e) { return e.equals("mp4") || e.equals("mkv") || e.equals("mov") || e.equals("avi") || e.equals("webm"); }
    private static boolean isAud(String e) { return e.equals("mp3") || e.equals("flac") || e.equals("wav") || e.equals("aac") || e.equals("m4a") || e.equals("ogg"); }
    private static boolean isDoc(String e) { return e.equals("pdf") || e.equals("doc") || e.equals("docx") || e.equals("xls") || e.equals("xlsx") || e.equals("ppt") || e.equals("pptx") || e.equals("zip") || e.equals("rar") || e.equals("7z") || e.equals("txt"); }
}
