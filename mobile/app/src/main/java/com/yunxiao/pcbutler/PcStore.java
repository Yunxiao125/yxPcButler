package com.yunxiao.pcbutler;

import android.content.Context;
import android.content.SharedPreferences;
import org.json.JSONArray;
import org.json.JSONObject;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.List;

public class PcStore {
    private static final String PREF_NAME = "yx_pc_butler_prefs";
    private static final String KEY_LIST = "saved_pcs";
    private static final String KEY_LAST_KEY = "last_pc_key";

    public static class PcProfile {
        public String ip = "";
        public int port = 19527;
        public String hostname = "";
        public String token = "";
        public long lastConnectedAt = 0L;

        public String key() {
            return ip + ":" + port;
        }
    }

    public static List<PcProfile> loadAll(Context ctx) {
        SharedPreferences sp = ctx.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE);
        String raw = sp.getString(KEY_LIST, "[]");
        List<PcProfile> list = new ArrayList<>();
        try {
            JSONArray arr = new JSONArray(raw);
            for (int i = 0; i < arr.length(); i++) {
                JSONObject o = arr.optJSONObject(i);
                if (o == null) continue;
                PcProfile p = new PcProfile();
                p.ip = o.optString("ip", "");
                p.port = o.optInt("port", 19527);
                p.hostname = o.optString("hostname", p.ip);
                p.token = o.optString("token", "");
                p.lastConnectedAt = o.optLong("lastConnectedAt", 0L);
                if (!p.ip.isEmpty()) list.add(p);
            }
        } catch (Exception ignored) { }
        Collections.sort(list, new Comparator<PcProfile>() {
            @Override
            public int compare(PcProfile a, PcProfile b) {
                return Long.compare(b.lastConnectedAt, a.lastConnectedAt);
            }
        });
        return list;
    }

    private static void saveAll(Context ctx, List<PcProfile> list) {
        JSONArray arr = new JSONArray();
        for (PcProfile p : list) {
            try {
                JSONObject o = new JSONObject();
                o.put("ip", p.ip);
                o.put("port", p.port);
                o.put("hostname", p.hostname);
                o.put("token", p.token);
                o.put("lastConnectedAt", p.lastConnectedAt);
                arr.put(o);
            } catch (Exception ignored) { }
        }
        ctx.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE)
           .edit()
           .putString(KEY_LIST, arr.toString())
           .apply();
    }

    public static PcProfile getLast(Context ctx) {
        SharedPreferences sp = ctx.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE);
        String lk = sp.getString(KEY_LAST_KEY, "");
        List<PcProfile> list = loadAll(ctx);
        for (PcProfile p : list) {
            if (p.key().equals(lk)) return p;
        }
        return list.isEmpty() ? null : list.get(0);
    }

    public static PcProfile find(Context ctx, String ip, int port) {
        String key = ip + ":" + port;
        for (PcProfile p : loadAll(ctx)) {
            if (p.key().equals(key)) return p;
        }
        return null;
    }

    public static void upsert(Context ctx, String ip, int port, String hostname, String token) {
        List<PcProfile> list = loadAll(ctx);
        PcProfile target = null;
        for (PcProfile p : list) {
            if (p.ip.equals(ip) && p.port == port) {
                target = p;
                break;
            }
        }
        if (target == null) {
            target = new PcProfile();
            target.ip = ip;
            target.port = port;
            list.add(target);
        }
        if (hostname != null && !hostname.isEmpty()) target.hostname = hostname;
        else if (target.hostname == null || target.hostname.isEmpty()) target.hostname = ip;
        if (token != null && !token.isEmpty()) target.token = token;
        target.lastConnectedAt = System.currentTimeMillis();
        saveAll(ctx, list);
        ctx.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE)
           .edit()
           .putString(KEY_LAST_KEY, target.key())
           .apply();
    }

    public static void remove(Context ctx, String ip, int port) {
        List<PcProfile> list = loadAll(ctx);
        List<PcProfile> kept = new ArrayList<>();
        for (PcProfile p : list) {
            if (!(p.ip.equals(ip) && p.port == port)) kept.add(p);
        }
        saveAll(ctx, kept);
    }
}
