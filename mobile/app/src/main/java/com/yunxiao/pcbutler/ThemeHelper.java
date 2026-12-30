package com.yunxiao.pcbutler;

import android.app.Activity;
import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.view.View;
import android.view.Window;

public class ThemeHelper {
    private static final String PREF = "yx_pc_butler_prefs";
    private static final String KEY_THEME = "app_theme";

    public static final String[] KEYS = { "holywhite", "bombarda", "patronus", "obsidian" };

    public static class Palette {
        public String key;
        public String label;
        public boolean isLight;
        public int bg;
        public int bar;
        public int surf;
        public int surf2;
        public int border;
        public int borderStrong;
        public int textStrong;
        public int text;
        public int muted;
        public int accent;
        public int priA;
        public int priB;
        public int priFg;
        public int good;
        public int warn;
        public int bad;
    }

    public static String getThemeKey(Context ctx) {
        SharedPreferences sp = ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE);
        String k = sp.getString(KEY_THEME, "holywhite");
        for (String item : KEYS) {
            if (item.equals(k)) return k;
        }
        return "holywhite";
    }

    public static void setThemeKey(Context ctx, String key) {
        ctx.getSharedPreferences(PREF, Context.MODE_PRIVATE)
                .edit()
                .putString(KEY_THEME, key)
                .apply();
    }

    public static String cycleTheme(Context ctx) {
        String cur = getThemeKey(ctx);
        int idx = 0;
        for (int i = 0; i < KEYS.length; i++) {
            if (KEYS[i].equals(cur)) { idx = i; break; }
        }
        String next = KEYS[(idx + 1) % KEYS.length];
        setThemeKey(ctx, next);
        return next;
    }

    public static Palette getPalette(Context ctx) {
        return getPaletteByKey(getThemeKey(ctx));
    }

    public static Palette getPaletteByKey(String key) {
        Palette p = new Palette();
        if ("bombarda".equals(key)) {
            p.key = "bombarda"; p.label = "圣银"; p.isLight = false;
            p.bg = 0xFF101418; p.bar = 0xFF0C1014; p.surf = 0xFF161C22; p.surf2 = 0xFF1D242C;
            p.border = 0xFF33404C; p.borderStrong = 0xFFCBD7E3;
            p.textStrong = 0xFFF4F7FA; p.text = 0xFFE2E8EF; p.muted = 0xFF9AA8B6;
            p.accent = 0xFFCFDBE6; p.priA = 0xFF0078D4; p.priB = 0xFF00A896; p.priFg = 0xFFFFFFFF;
            p.good = 0xFF67D6A0; p.warn = 0xFFE8C56C; p.bad = 0xFFEB7373;
            return p;
        }
        if ("patronus".equals(key)) {
            p.key = "patronus"; p.label = "冰蓝"; p.isLight = false;
            p.bg = 0xFF050B12; p.bar = 0xFF07101A; p.surf = 0xFF09141F; p.surf2 = 0xFF0E1D2C;
            p.border = 0xFF1E3E5C; p.borderStrong = 0xFF60D0F2;
            p.textStrong = 0xFFECFBFF; p.text = 0xFFD4F0FB; p.muted = 0xFF84B8CF;
            p.accent = 0xFF60D0F2; p.priA = 0xFF0078D4; p.priB = 0xFF00B4A6; p.priFg = 0xFFFFFFFF;
            p.good = 0xFF5DE0B8; p.warn = 0xFFE8C872; p.bad = 0xFFF07878;
            return p;
        }
        if ("obsidian".equals(key)) {
            p.key = "obsidian"; p.label = "鎏金"; p.isLight = false;
            p.bg = 0xFF070B10; p.bar = 0xFF0A0E14; p.surf = 0xFF11151C; p.surf2 = 0xFF181D26;
            p.border = 0xFF4A4231; p.borderStrong = 0xFFE8D8A8;
            p.textStrong = 0xFFFAF4DC; p.text = 0xFFE8DFC6; p.muted = 0xFFB4AA8E;
            p.accent = 0xFFD6CAA2; p.priA = 0xFFB59A5A; p.priB = 0xFFE2CE94; p.priFg = 0xFF111419;
            p.good = 0xFF7ED9A4; p.warn = 0xFFEED07A; p.bad = 0xFFEB7B7B;
            return p;
        }
        // holywhite default
        p.key = "holywhite"; p.label = "圣白"; p.isLight = true;
        p.bg = 0xFFFFFFFF; p.bar = 0xFFEEF6FA; p.surf = 0xFFFFFFFF; p.surf2 = 0xFFEAF3F7;
        p.border = 0xFFDAE8EE; p.borderStrong = 0xFF008FA0;
        p.textStrong = 0xFF081B22; p.text = 0xFF1E363E; p.muted = 0xFF5A7680;
        p.accent = 0xFF008FA0; p.priA = 0xFF0078D4; p.priB = 0xFF00A896; p.priFg = 0xFFFFFFFF;
        p.good = 0xFF0E9F74; p.warn = 0xFFD98A18; p.bad = 0xFFDC4C4C;
        return p;
    }

    public static GradientDrawable cardBg(Context ctx, Palette p) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(p.surf);
        d.setCornerRadius(dp(ctx, 14));
        d.setStroke(dp(ctx, 1), p.border);
        return d;
    }

    public static GradientDrawable inputBg(Context ctx, Palette p) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(p.surf2);
        d.setCornerRadius(dp(ctx, 10));
        d.setStroke(dp(ctx, 1), p.border);
        return d;
    }

    public static GradientDrawable primaryBtnBg(Context ctx, Palette p) {
        GradientDrawable d = new GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT,
                new int[]{ p.priA, p.priB });
        d.setCornerRadius(dp(ctx, 11));
        return d;
    }

    public static GradientDrawable secondaryBtnBg(Context ctx, Palette p) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(p.surf2);
        d.setCornerRadius(dp(ctx, 11));
        d.setStroke(dp(ctx, 1), p.accent);
        return d;
    }

    public static GradientDrawable dangerBtnBg(Context ctx, Palette p) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(Color.argb(18, 220, 76, 76));
        d.setCornerRadius(dp(ctx, 11));
        d.setStroke(dp(ctx, 1), p.bad);
        return d;
    }

    public static void applyStatusBar(Activity act, Palette p) {
        try {
            Window w = act.getWindow();
            w.setStatusBarColor(p.bar);
            if (Build.VERSION.SDK_INT >= 23) {
                View decor = w.getDecorView();
                int flags = decor.getSystemUiVisibility();
                if (p.isLight) flags |= View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
                else flags &= ~View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
                decor.setSystemUiVisibility(flags);
            }
        } catch (Exception ignored) { }
    }

    public static int dp(Context ctx, float dp) {
        return Math.round(dp * ctx.getResources().getDisplayMetrics().density);
    }
}
