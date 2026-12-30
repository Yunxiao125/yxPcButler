package com.yunxiao.pcbutler;

import org.json.JSONObject;
import java.io.BufferedReader;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.Socket;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Enumeration;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;

public class LanScanner {

    public static class PingResult {
        public boolean ok;
        public String ip;
        public int port;
        public String hostname = "";
        public String version = "";
    }

    public static class PairResult {
        public boolean ok;
        public String token = "";
        public String hostname = "";
        public String error = "";
    }

    public static PingResult ping(String ip, int port, int timeoutMs) {
        PingResult res = new PingResult();
        res.ip = ip;
        res.port = port;
        HttpURLConnection conn = null;
        try {
            try (Socket probe = new Socket()) {
                probe.connect(new InetSocketAddress(ip, port), timeoutMs);
            }
            URL url = new URL("http://" + ip + ":" + port + "/api/ping");
            conn = (HttpURLConnection) url.openConnection();
            conn.setConnectTimeout(timeoutMs);
            conn.setReadTimeout(timeoutMs);
            conn.setRequestMethod("GET");
            if (conn.getResponseCode() == 200) {
                String body = readStream(conn.getInputStream());
                JSONObject o = new JSONObject(body);
                if (o.optBoolean("ok", false) && "yxPcButler".equals(o.optString("app", ""))) {
                    res.ok = true;
                    res.hostname = o.optString("hostname", ip);
                    res.version = o.optString("version", "");
                }
            }
        } catch (Exception ignored) {
        } finally {
            if (conn != null) conn.disconnect();
        }
        return res;
    }

    public static PairResult pairWithPin(String ip, int port, String pin, String deviceName) {
        PairResult res = new PairResult();
        HttpURLConnection conn = null;
        try {
            URL url = new URL("http://" + ip + ":" + port + "/api/auth/pair");
            conn = (HttpURLConnection) url.openConnection();
            conn.setConnectTimeout(3000);
            conn.setReadTimeout(4000);
            conn.setRequestMethod("POST");
            conn.setDoOutput(true);
            conn.setRequestProperty("Content-Type", "application/json; charset=utf-8");

            JSONObject req = new JSONObject();
            req.put("pin", pin);
            req.put("deviceName", deviceName);
            byte[] data = req.toString().getBytes(StandardCharsets.UTF_8);
            try (OutputStream os = conn.getOutputStream()) {
                os.write(data);
            }

            int code = conn.getResponseCode();
            InputStream stream = code >= 400 ? conn.getErrorStream() : conn.getInputStream();
            String body = stream != null ? readStream(stream) : "{}";
            JSONObject o = new JSONObject(body);
            res.ok = (code == 200 && o.optBoolean("ok", false));
            res.token = o.optString("token", "");
            res.hostname = o.optString("hostname", ip);
            res.error = o.optString("error", "");
        } catch (Exception e) {
            res.ok = false;
            res.error = "无法连接电脑端，请确认已开启扫码配对服务开关";
        } finally {
            if (conn != null) conn.disconnect();
        }
        return res;
    }

    public static List<PingResult> scanSubnet(int port) {
        String localIp = getBestLocalIpv4();
        List<PingResult> found = Collections.synchronizedList(new ArrayList<PingResult>());
        if (localIp == null || localIp.isEmpty()) return new ArrayList<>();

        int lastDot = localIp.lastIndexOf('.');
        if (lastDot <= 0) return new ArrayList<>();
        String prefix = localIp.substring(0, lastDot + 1);

        ExecutorService pool = Executors.newFixedThreadPool(36);
        for (int i = 1; i <= 254; i++) {
            final String candidate = prefix + i;
            if (candidate.equals(localIp)) continue;
            pool.submit(new Runnable() {
                @Override
                public void run() {
                    PingResult r = ping(candidate, port, 420);
                    if (r.ok) found.add(r);
                }
            });
        }
        pool.shutdown();
        try {
            pool.awaitTermination(4500, TimeUnit.MILLISECONDS);
        } catch (InterruptedException ignored) { }
        pool.shutdownNow();
        return new ArrayList<>(found);
    }

    public static String getBestLocalIpv4() {
        try {
            String fallback = null;
            Enumeration<NetworkInterface> nics = NetworkInterface.getNetworkInterfaces();
            while (nics != null && nics.hasMoreElements()) {
                NetworkInterface nic = nics.nextElement();
                if (!nic.isUp() || nic.isLoopback()) continue;
                Enumeration<InetAddress> addrs = nic.getInetAddresses();
                while (addrs.hasMoreElements()) {
                    InetAddress a = addrs.nextElement();
                    if (a instanceof Inet4Address && !a.isLoopbackAddress() && a.isSiteLocalAddress()) {
                        String ip = a.getHostAddress();
                        String name = nic.getName().toLowerCase();
                        if (name.contains("wlan")) return ip;
                        if (fallback == null) fallback = ip;
                    }
                }
            }
            return fallback;
        } catch (Exception e) {
            return null;
        }
    }

    private static String readStream(InputStream is) {
        if (is == null) return "";
        StringBuilder sb = new StringBuilder();
        try (BufferedReader br = new BufferedReader(new InputStreamReader(is, StandardCharsets.UTF_8))) {
            String line;
            while ((line = br.readLine()) != null) sb.append(line);
        } catch (Exception ignored) { }
        return sb.toString();
    }
}
