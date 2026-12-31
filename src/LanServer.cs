using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace YxPcButler
{
    public class LanIpOption
    {
        public string Label { get; set; }
        public string Ip { get; set; }
        public int Priority { get; set; }

        public LanIpOption()
        {
            Label = "";
            Ip = "";
        }

        public override string ToString()
        {
            return Label;
        }
    }

    public class LanServer : IDisposable
    {
        private class WsClient
        {
            public TcpClient Client;
            public NetworkStream Stream;
            public readonly object WriteLock = new object();
            public bool Closed;
        }

        private readonly AppConfig _cfg;
        private readonly TelemetryEngine _telemetry;
        private readonly SystemButler _butler;
        private readonly RemoteAndTransfer _remote;
        private readonly ProtectionManager _protection;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly object _wsLock = new object();
        private readonly List<WsClient> _wsClients = new List<WsClient>();
        private readonly object _rateLock = new object();
        private readonly Dictionary<string, List<long>> _pairFails = new Dictionary<string, List<long>>();
        private readonly Dictionary<string, byte[]> _staticCache = new Dictionary<string, byte[]>();

        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private int _activePort;
        private CancellationTokenSource _largeScanCts;
        private CancellationTokenSource _dupScanCts;
        private CancellationTokenSource _defScanCts;

        public int Port { get { return _activePort; } }
        public bool IsRunning { get; private set; }
        public int OnlineWsCount
        {
            get { lock (_wsLock) { return _wsClients.Count; } }
        }

        public event Action DevicesChanged;
        public event Action WsCountChanged;
        public event Action StateChanged;

        public LanServer(AppConfig cfg, TelemetryEngine telemetry, SystemButler butler, RemoteAndTransfer remote, ProtectionManager protection)
        {
            _cfg = cfg;
            _telemetry = telemetry;
            _butler = butler;
            _remote = remote;
            _protection = protection;
            _activePort = cfg.Port;

            _telemetry.Updated += OnTelemetryUpdated;
            _remote.FilesChanged += OnFilesChanged;
            _remote.ClipboardChanged += OnClipboardChanged;
        }

        public void Start()
        {
            if (IsRunning) return;
            _cts = new CancellationTokenSource();

            int startPort = (_cfg.Port >= 1024 && _cfg.Port <= 65520) ? _cfg.Port : 19527;
            Exception lastEx = null;
            for (int p = startPort; p <= startPort + 8; p++)
            {
                try
                {
                    TcpListener listener = new TcpListener(IPAddress.Any, p);
                    listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    listener.Start(64);
                    _listener = listener;
                    _activePort = p;
                    if (_cfg.Port != p)
                    {
                        _cfg.Port = p;
                        ConfigStore.Save(_cfg);
                    }
                    IsRunning = true;
                    break;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }

            if (!IsRunning)
            {
                if (lastEx != null) ConfigStore.LogError("LanServer.Start", lastEx);
                return;
            }

            CancellationToken token = _cts.Token;
            Task.Factory.StartNew(() => AcceptLoop(token), TaskCreationOptions.LongRunning);
            NotifyStateChanged();
        }

        public void Stop()
        {
            if (!IsRunning && _listener == null && _cts == null) return;
            IsRunning = false;
            CancellationTokenSource cts = _cts;
            _cts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
            TcpListener listener = _listener;
            _listener = null;
            if (listener != null)
            {
                try { listener.Stop(); } catch { }
            }
            lock (_wsLock)
            {
                for (int i = 0; i < _wsClients.Count; i++)
                {
                    _wsClients[i].Closed = true;
                    try { _wsClients[i].Client.Close(); } catch { }
                }
                _wsClients.Clear();
            }
            NotifyWsCount();
            NotifyStateChanged();
        }

        private void AcceptLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    client.NoDelay = true;
                    Task.Factory.StartNew(() => HandleClient(client));
                }
                catch
                {
                    if (ct.IsCancellationRequested) break;
                    Thread.Sleep(50);
                }
            }
        }

        public static List<LanIpOption> GetLanIps()
        {
            List<LanIpOption> list = new List<LanIpOption>();
            string[] badKeywords = new string[]
            {
                "wsl", "hyper-v", "vethernet", "vmware", "virtualbox", "clash",
                "mihomo", "sing-box", "wintun", "tap", "zerotier", "tailscale", "vpn", "loopback"
            };

            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string desc = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                    bool isVirtual = false;
                    for (int k = 0; k < badKeywords.Length; k++)
                    {
                        if (desc.Contains(badKeywords[k])) { isVirtual = true; break; }
                    }

                    IPInterfaceProperties props = nic.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(g.Address));
                    for (int j = 0; j < props.UnicastAddresses.Count; j++)
                    {
                        UnicastIPAddressInformation ua = props.UnicastAddresses[j];
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("127.") || ip.StartsWith("169.254.") || ip.StartsWith("198.18.")) continue;

                        int prio = 50;
                        string tag = "局域网";
                        if (ip == "192.168.137.1")
                        {
                            prio = 95;
                            tag = "移动热点";
                        }
                        else if (!isVirtual && nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                        {
                            prio = hasGateway ? 100 : 80;
                            tag = "Wi-Fi";
                        }
                        else if (!isVirtual && nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                        {
                            prio = hasGateway ? 90 : 70;
                            tag = "以太网";
                        }
                        else if (isVirtual)
                        {
                            prio = 10;
                            tag = "虚拟网卡";
                        }

                        list.Add(new LanIpOption
                        {
                            Ip = ip,
                            Priority = prio,
                            Label = string.Format("{0} ({1} · {2})", ip, tag, nic.Name),
                        });
                    }
                }
            }
            catch { }

            list.Sort((a, b) => b.Priority.CompareTo(a.Priority));
            if (list.Count == 0)
            {
                list.Add(new LanIpOption { Ip = "127.0.0.1", Label = "127.0.0.1 (仅本机回环)", Priority = 0 });
            }
            return list;
        }

        public string GetPreferredLanIp()
        {
            List<LanIpOption> ips = GetLanIps();
            if (!string.IsNullOrEmpty(_cfg.PreferredLanIp))
            {
                for (int i = 0; i < ips.Count; i++)
                {
                    if (ips[i].Ip == _cfg.PreferredLanIp) return ips[i].Ip;
                }
            }
            return ips[0].Ip;
        }

        public string GetPairingUrl()
        {
            return string.Format("http://{0}:{1}/?pin={2}", GetPreferredLanIp(), Port, _cfg.PinCode);
        }

        public static bool AddFirewallRuleElevated(int port, out string message)
        {
            message = "";
            try
            {
                string args = string.Format(
                    "/c netsh advfirewall firewall delete rule name=\"yxPcButler LAN\" >nul 2>&1 & netsh advfirewall firewall add rule name=\"yxPcButler LAN\" dir=in action=allow protocol=TCP localport={0} profile=private,public,domain",
                    port);
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", args)
                {
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                Process p = Process.Start(psi);
                if (p != null) p.WaitForExit(5000);
                message = string.Format("已请求管理员权限放行 TCP 端口 {0}（局域网防火墙）。", port);
                return true;
            }
            catch (Exception ex)
            {
                message = "防火墙放行取消或失败: " + ex.Message;
                return false;
            }
        }

        // ---------------- Embedded Static Resource Loader ----------------
        private byte[] LoadStatic(string resourceName, bool isGzipped)
        {
            lock (_staticCache)
            {
                byte[] cached;
                if (_staticCache.TryGetValue(resourceName, out cached)) return cached;
            }

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        if (isGzipped)
                        {
                            using (GZipStream gz = new GZipStream(s, CompressionMode.Decompress))
                            {
                                gz.CopyTo(ms);
                            }
                        }
                        else
                        {
                            s.CopyTo(ms);
                        }
                        byte[] bytes = ms.ToArray();
                        lock (_staticCache) { _staticCache[resourceName] = bytes; }
                        return bytes;
                    }
                }
            }
            catch { return null; }
        }

        // ---------------- Raw HTTP/1.1 Parser (No StreamReader over-read!) ----------------
        private void HandleClient(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 30000;
                NetworkStream stream = client.GetStream();

                // Read HTTP header bytes until \r\n\r\n (max 32 KB)
                byte[] headerBuf = new byte[4096];
                MemoryStream hdrMs = new MemoryStream();
                int headerEndIdx = -1;
                byte[] rawAll = null;

                while (hdrMs.Length < 32768)
                {
                    int n = stream.Read(headerBuf, 0, headerBuf.Length);
                    if (n <= 0) return;
                    hdrMs.Write(headerBuf, 0, n);
                    rawAll = hdrMs.ToArray();
                    headerEndIdx = FindHeaderEnd(rawAll);
                    if (headerEndIdx >= 0) break;
                }
                if (headerEndIdx < 0) return;

                string headerText = Encoding.ASCII.GetString(rawAll, 0, headerEndIdx);
                int bodyStart = headerEndIdx + 4;
                byte[] bodyPrefix = new byte[Math.Max(0, rawAll.Length - bodyStart)];
                if (bodyPrefix.Length > 0) Array.Copy(rawAll, bodyStart, bodyPrefix, 0, bodyPrefix.Length);

                string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) return;
                string[] reqParts = lines[0].Split(' ');
                if (reqParts.Length < 2) return;

                string method = reqParts[0].Trim().ToUpperInvariant();
                string rawTarget = reqParts[1].Trim();
                string path = rawTarget;
                string query = "";
                int qIdx = rawTarget.IndexOf('?');
                if (qIdx >= 0)
                {
                    path = rawTarget.Substring(0, qIdx);
                    query = rawTarget.Substring(qIdx + 1);
                }
                Dictionary<string, string> queryParams = ParseQuery(query);
                Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < lines.Length; i++)
                {
                    int col = lines[i].IndexOf(':');
                    if (col > 0)
                    {
                        headers[lines[i].Substring(0, col).Trim()] = lines[i].Substring(col + 1).Trim();
                    }
                }

                string remoteIp = "";
                try { remoteIp = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString(); } catch { }

                if (method == "OPTIONS")
                {
                    SendResponse(stream, "204 No Content", "text/plain", new byte[0], null);
                    return;
                }

                long contentLen = 0;
                string clStr;
                if (headers.TryGetValue("Content-Length", out clStr)) long.TryParse(clStr, out contentLen);

                // Eagerly drain small non-upload request bodies so endpoints that ignore the body
                // never trigger Windows TCP RST (WinError 10054) on socket close.
                if (contentLen > 0 && contentLen <= 65536 && bodyPrefix.Length < contentLen && path != "/api/transfer/upload")
                {
                    byte[] fullBuf = new byte[contentLen];
                    int filled = 0;
                    if (bodyPrefix.Length > 0)
                    {
                        Array.Copy(bodyPrefix, 0, fullBuf, 0, bodyPrefix.Length);
                        filled = bodyPrefix.Length;
                    }
                    while (filled < contentLen)
                    {
                        int n = stream.Read(fullBuf, filled, (int)contentLen - filled);
                        if (n <= 0) break;
                        filled += n;
                    }
                    if (filled < fullBuf.Length) Array.Resize(ref fullBuf, filled);
                    bodyPrefix = fullBuf;
                }

                // WebSocket Upgrade
                string upgradeVal;
                if (path == "/ws" && headers.TryGetValue("Upgrade", out upgradeVal) &&
                    upgradeVal.Equals("websocket", StringComparison.OrdinalIgnoreCase))
                {
                    string wsToken = ExtractToken(headers, queryParams);
                    if (!IsTokenValid(wsToken))
                    {
                        SendJson(stream, "401 Unauthorized", new Dictionary<string, object> { { "ok", false }, { "error", "未授权，请重新配对。" } });
                        return;
                    }
                    HandleWebSocket(client, stream, headers);
                    return;
                }

                // Public static assets
                if (method == "GET")
                {
                    if (path == "/" || path == "/index.html")
                    {
                        byte[] html = LoadStatic("pwa_index.html.gz", true);
                        SendResponse(stream, "200 OK", "text/html; charset=utf-8", html ?? Encoding.UTF8.GetBytes("PWA missing"), null);
                        return;
                    }
                    if (path == "/manifest.json")
                    {
                        byte[] b = LoadStatic("pwa_manifest.json.gz", true);
                        SendResponse(stream, "200 OK", "application/manifest+json; charset=utf-8", b ?? Encoding.UTF8.GetBytes("{}"), null);
                        return;
                    }
                    if (path == "/sw.js")
                    {
                        byte[] b = LoadStatic("pwa_sw.js.gz", true);
                        SendResponse(stream, "200 OK", "application/javascript; charset=utf-8", b ?? Encoding.UTF8.GetBytes(""), null);
                        return;
                    }
                    if (path == "/logo.png")
                    {
                        SendResponse(stream, "200 OK", "image/png", LoadStatic("logo.png", false) ?? new byte[0], "public, max-age=86400");
                        return;
                    }
                    if (path == "/icon-192.png")
                    {
                        SendResponse(stream, "200 OK", "image/png", LoadStatic("icon-192.png", false) ?? new byte[0], "public, max-age=86400");
                        return;
                    }
                    if (path == "/icon-512.png")
                    {
                        SendResponse(stream, "200 OK", "image/png", LoadStatic("icon-512.png", false) ?? new byte[0], "public, max-age=86400");
                        return;
                    }
                    if (path == "/fonts/hp-en.woff2")
                    {
                        SendResponse(stream, "200 OK", "font/woff2", LoadStatic("hp-en.woff2.gz", true) ?? new byte[0], "public, max-age=604800");
                        return;
                    }
                    if (path == "/fonts/hp-brush.woff2")
                    {
                        SendResponse(stream, "200 OK", "font/woff2", LoadStatic("hp-brush.woff2", false) ?? new byte[0], "public, max-age=604800");
                        return;
                    }
                    if (path == "/api/qr.png")
                    {
                        byte[] qr = QrEncoder.RenderPngBytes(GetPairingUrl(), 8, 4);
                        SendResponse(stream, "200 OK", "image/png", qr, "no-store");
                        return;
                    }
                    if (path == "/api/ping")
                    {
                        SendJson(stream, "200 OK", new Dictionary<string, object>
                        {
                            { "ok", true },
                            { "app", "yxPcButler" },
                            { "version", "1.2.14" },
                            { "hostname", Environment.MachineName },
                            { "port", Port },
                        });
                        return;
                    }
                }

                // Public PIN Pairing endpoint
                if (method == "POST" && path == "/api/auth/pair")
                {
                    if (IsPairRateLimited(remoteIp))
                    {
                        SendJson(stream, "429 Too Many Requests", new Dictionary<string, object> { { "ok", false }, { "error", "输错次数过多，请 60 秒后重试。" } });
                        return;
                    }
                    Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                    string pin = GetStr(body, "pin", "").Trim();
                    string devName = GetStr(body, "deviceName", "手机浏览器").Trim();
                    if (devName.Length > 40) devName = devName.Substring(0, 40);

                    if (!string.Equals(pin, _cfg.PinCode, StringComparison.Ordinal))
                    {
                        RecordPairFail(remoteIp);
                        SendJson(stream, "403 Forbidden", new Dictionary<string, object> { { "ok", false }, { "error", "配对码错误，请核对电脑端 6 位 PIN。" } });
                        return;
                    }

                    string tok = ConfigStore.GenerateToken();
                    PairedDevice dev = new PairedDevice
                    {
                        Token = tok,
                        DeviceName = string.IsNullOrEmpty(devName) ? "移动设备" : devName,
                        Ip = remoteIp,
                        PairedAt = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds,
                    };
                    lock (_cfg)
                    {
                        _cfg.PairedDevices.Add(dev);
                        if (_cfg.PairedDevices.Count > 20) _cfg.PairedDevices.RemoveAt(0);
                        ConfigStore.Save(_cfg);
                    }
                    Action dh = DevicesChanged;
                    if (dh != null) dh();

                    SendJson(stream, "200 OK", new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "token", tok },
                        { "hostname", Environment.MachineName },
                        { "version", "1.2.14" },
                    });
                    return;
                }

                // All remaining /api/* routes require valid Bearer token
                string token = ExtractToken(headers, queryParams);
                if (!IsTokenValid(token))
                {
                    SendJson(stream, "401 Unauthorized", new Dictionary<string, object> { { "ok", false }, { "error", "未授权，请重新扫码或输入配对码。" } });
                    return;
                }

                // Authenticated Streaming Upload
                if (method == "POST" && path == "/api/transfer/upload")
                {
                    string rawName = "upload_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bin";
                    string qn;
                    if (queryParams.TryGetValue("name", out qn) && !string.IsNullOrWhiteSpace(qn))
                        rawName = Uri.UnescapeDataString(qn);

                    client.ReceiveTimeout = 300000;
                    TransferFileDto dto = _remote.SaveUploadedStream(rawName, stream, bodyPrefix, contentLen);
                    SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "file", dto } });
                    return;
                }

                // Authenticated Streaming Download
                if (method == "GET" && path == "/api/transfer/download")
                {
                    string fid;
                    queryParams.TryGetValue("id", out fid);
                    TransferFileDto dto = _remote.ResolveFile(fid);
                    if (dto == null)
                    {
                        SendJson(stream, "404 Not Found", new Dictionary<string, object> { { "ok", false }, { "error", "文件不存在。" } });
                        return;
                    }
                    client.SendTimeout = 300000;
                    SendFileDownload(stream, dto);
                    return;
                }

                // Authenticated App Icon PNG endpoint for Mobile PWA
                if (method == "GET" && path == "/api/icon.png")
                {
                    string ikey;
                    queryParams.TryGetValue("key", out ikey);
                    byte[] iconPng = IconCache.GetPngBytes(ikey);
                    SendResponse(stream, "200 OK", "image/png", iconPng, "public, max-age=3600");
                    return;
                }

                // Authenticated Screen Snapshot JPEG
                if (method == "GET" && path == "/api/remote/screen.jpg")
                {
                    byte[] jpg = _remote.CaptureScreenJpeg(1280, 65L);
                    if (jpg == null || jpg.Length == 0)
                    {
                        SendJson(stream, "500 Internal Server Error", new Dictionary<string, object> { { "ok", false }, { "error", "无法截取屏幕画面。" } });
                        return;
                    }
                    SendResponse(stream, "200 OK", "image/jpeg", jpg, "no-store");
                    return;
                }

                // Dispatch JSON API routes
                DispatchApi(method, path, stream, bodyPrefix, contentLen);
            }
            catch { }
            finally
            {
                try { client.Client.Shutdown(SocketShutdown.Send); } catch { }
                try { client.Close(); } catch { }
            }
        }

        private void DispatchApi(string method, string path, NetworkStream stream, byte[] bodyPrefix, long contentLen)
        {
            if (method == "GET" && path == "/api/telemetry")
            {
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "data", _telemetry.Latest } });
                return;
            }
            if (method == "POST" && path == "/api/memory/optimize")
            {
                long freed = Win32.OptimizeSystemMemory();
                SendJson(stream, "200 OK", new Dictionary<string, object>
                {
                    { "ok", true },
                    { "freedBytes", freed },
                    { "freedText", FormatUtil.Bytes(freed) },
                });
                return;
            }
            if (method == "POST" && path == "/api/health/scan")
            {
                HealthReportDto rep = _telemetry.RunHealthCheckAsync(_butler).Result;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "report", rep } });
                return;
            }
            if (method == "POST" && path == "/api/health/optimize")
            {
                JunkCleanResultDto clean = _butler.CleanJunkAsync(new string[] { "temp" }).Result;
                long freedRam = Win32.OptimizeSystemMemory();
                _telemetry.TriggerMetaRefresh();
                HealthReportDto rep = _telemetry.RunHealthCheckAsync(_butler).Result;
                SendJson(stream, "200 OK", new Dictionary<string, object>
                {
                    { "ok", true },
                    { "freedRamBytes", freedRam },
                    { "cleanedJunkBytes", clean.FreedBytes },
                    { "report", rep },
                });
                return;
            }
            if (method == "GET" && path == "/api/processes")
            {
                List<ProcessItemDto> procs = _butler.GetProcesses();
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "processes", procs } });
                return;
            }
            if (method == "POST" && path == "/api/processes/kill")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                int pid = GetInt(body, "pid", -1);
                string msg;
                bool ok = _butler.KillProcess(pid, out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "GET" && path == "/api/startup")
            {
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "items", _butler.GetStartupItems() } });
                return;
            }
            if (method == "POST" && path == "/api/startup/toggle")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string id = GetStr(body, "id", "");
                bool en = GetBool(body, "enabled", false);
                string msg;
                bool ok = _butler.ToggleStartupItem(id, en, out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "GET" && path == "/api/apps")
            {
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "apps", _butler.GetInstalledApps() } });
                return;
            }
            if (method == "POST" && path == "/api/apps/uninstall")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string id = GetStr(body, "id", "");
                string msg;
                bool ok = _butler.LaunchUninstall(id, out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "POST" && path == "/api/duplicates/scan")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string root = GetStr(body, "root", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                int minMB = GetInt(body, "minMB", 1);
                if (minMB < 1) minMB = 1;
                if (_dupScanCts != null) { try { _dupScanCts.Cancel(); } catch { } }
                CancellationTokenSource cts = new CancellationTokenSource();
                _dupScanCts = cts;
                DuplicateScanResultDto res = _butler.ScanDuplicateFilesAsync(root, (long)minMB * 1024L * 1024L, cts.Token, null).Result;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "result", res } });
                return;
            }
            if (method == "POST" && path == "/api/duplicates/delete-copies")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                List<DuplicateGroupDto> groups = new List<DuplicateGroupDto>();
                if (body != null && body.ContainsKey("groups") && body["groups"] is object[])
                {
                    object[] arr = (object[])body["groups"];
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> gd = arr[i] as Dictionary<string, object>;
                        if (gd == null || !gd.ContainsKey("Paths")) continue;
                        object[] pa = gd["Paths"] as object[];
                        if (pa == null || pa.Length < 2) continue;
                        DuplicateGroupDto g = new DuplicateGroupDto();
                        for (int j = 0; j < pa.Length; j++) g.Paths.Add(Convert.ToString(pa[j]));
                        groups.Add(g);
                    }
                }
                DuplicateDeleteCopiesResultDto dr = SystemButler.TrashDuplicateCopies(groups);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "result", dr } });
                return;
            }
            if (method == "GET" && path == "/api/protection/status")
            {
                SendJson(stream, "200 OK", new Dictionary<string, object>
                {
                    { "ok", true },
                    { "smartBoostEnabled", _cfg.SmartBoostEnabled },
                    { "popupBlockEnabled", _cfg.PopupBlockEnabled },
                    { "blockedCount", _protection != null ? _protection.BlockedCount : 0 },
                    { "defenderScanning", _protection != null && _protection.IsDefenderScanning },
                    { "avStatus", _protection != null ? _protection.GetCachedAvStatus() : new AvProtectionStatusDto() },
                    { "popupRules", _cfg.PopupRules ?? new List<string>() },
                    { "logs", _protection != null ? _protection.GetPopupLogs() : new List<PopupLogDto>() },
                });
                return;
            }
            if (method == "POST" && path == "/api/protection/scan")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                bool full = GetBool(body, "full", false);
                if (_defScanCts != null) { try { _defScanCts.Cancel(); } catch { } }
                CancellationTokenSource cts = new CancellationTokenSource();
                _defScanCts = cts;
                DefenderScanResultDto res = _protection.RunDefenderScanAsync(full, cts.Token).Result;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", res.Ok }, { "result", res } });
                return;
            }
            if (method == "POST" && path == "/api/protection/popup/toggle")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                bool en = GetBool(body, "enabled", true);
                _cfg.PopupBlockEnabled = en;
                ConfigStore.Save(_cfg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "popupBlockEnabled", en } });
                return;
            }
            if (method == "POST" && path == "/api/protection/popup/rule")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string rule = GetStr(body, "rule", "").Trim();
                bool remove = GetBool(body, "remove", false);
                lock (_cfg)
                {
                    if (_cfg.PopupRules == null) _cfg.PopupRules = new List<string>();
                    if (remove) _cfg.PopupRules.RemoveAll(r => string.Equals(r, rule, StringComparison.OrdinalIgnoreCase));
                    else if (rule.Length >= 2 && !_cfg.PopupRules.Any(r => string.Equals(r, rule, StringComparison.OrdinalIgnoreCase))) _cfg.PopupRules.Add(rule);
                    ConfigStore.Save(_cfg);
                }
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "popupRules", _cfg.PopupRules } });
                return;
            }
            if (method == "POST" && path == "/api/protection/action")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string act = GetStr(body, "action", "").ToLowerInvariant();
                string msg = "";
                bool ok = false;
                if (act == "taskbar_fix") ok = ProtectionManager.RestartTaskbarExplorer(out msg);
                else if (act == "win_update") ok = ProtectionManager.OpenSystemUri("ms-settings:windowsupdate", out msg);
                else if (act == "defender_ui") ok = ProtectionManager.OpenSystemUri("windowsdefender://", out msg);
                else if (act == "defender_threat") ok = ProtectionManager.OpenSystemUri("windowsdefender://threat", out msg);
                else if (act == "default_apps") ok = ProtectionManager.OpenSystemUri("ms-settings:defaultapps", out msg);
                else if (act == "popup_scan")
                {
                    int closed = _protection != null ? _protection.ScanAndBlockPopupsOnce() : 0;
                    ok = true;
                    msg = string.Format("已完成弹窗扫描，本次关闭 {0} 个广告弹窗。", closed);
                }
                else if (act == "smart_boost_toggle")
                {
                    _cfg.SmartBoostEnabled = !_cfg.SmartBoostEnabled;
                    ConfigStore.Save(_cfg);
                    ok = true;
                    msg = _cfg.SmartBoostEnabled ? "已开启自动智能加速。" : "已关闭自动智能加速。";
                }
                else msg = "未知保护指令: " + act;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg }, { "smartBoostEnabled", _cfg.SmartBoostEnabled } });
                return;
            }
            if (method == "POST" && path == "/api/tools/run")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string tool = GetStr(body, "tool", "");
                string msg;
                bool ok = ToolboxManager.RunBuiltinTool(tool, out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "GET" && path == "/api/usb/disks")
            {
                double elapsedMs;
                List<UsbDiskDto> disks = UsbDiskManager.EnumerateAllUsbEntries(_cfg, out elapsedMs);
                bool ctxReg, ctxMatch;
                string ctxCmd;
                UsbDiskManager.GetContextMenuStatus(out ctxReg, out ctxMatch, out ctxCmd);
                SendJson(stream, "200 OK", new Dictionary<string, object>
                {
                    { "ok", true },
                    { "disks", disks },
                    { "elapsedMs", elapsedMs },
                    { "watchSystemEject", _cfg.UsbWatchSystemEject },
                    { "monitorRunning", UsbDiskManager.IsEjectMonitorRunning },
                    { "contextMenuRegistered", ctxReg },
                    { "contextMenuMatches", ctxMatch },
                });
                return;
            }
            if (method == "POST" && path == "/api/usb/eject")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                int diskNum = GetInt(body, "diskNumber", -1);
                bool hideLetters = GetBool(body, "hideLetters", true);
                UsbOpResultDto r = UsbDiskManager.EjectAndSpinDown(_cfg, diskNum, hideLetters);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", r.Ok }, { "result", r } });
                return;
            }
            if (method == "POST" && path == "/api/usb/restore")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                int diskNum = GetInt(body, "diskNumber", -1);
                string parentId = GetStr(body, "parentId", "");
                bool forceReset = GetBool(body, "forceReset", false);
                UsbOpResultDto r = UsbDiskManager.RestoreAndMount(_cfg, diskNum, parentId, forceReset);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", r.Ok }, { "result", r } });
                return;
            }
            if (method == "POST" && path == "/api/usb/watch")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                bool en = GetBool(body, "enabled", true);
                lock (_cfg) { _cfg.UsbWatchSystemEject = en; ConfigStore.Save(_cfg); }
                string msg;
                if (en) msg = UsbDiskManager.StartEjectMonitor(_cfg);
                else { UsbDiskManager.StopEjectMonitor(); msg = "已关闭系统托盘弹出联动停转监听"; }
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "watchSystemEject", en }, { "message", msg } });
                return;
            }
            if (method == "POST" && path == "/api/usb/context-menu")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                bool en = GetBool(body, "enabled", true);
                string msg;
                bool ok = en ? UsbDiskManager.InstallContextMenu(out msg) : UsbDiskManager.UninstallContextMenu(out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "POST" && path == "/api/junk/scan")
            {
                List<JunkCategoryDto> cats = _butler.ScanJunkAsync().Result;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "categories", cats } });
                return;
            }
            if (method == "POST" && path == "/api/junk/clean")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                List<string> cats = new List<string>();
                if (body != null && body.ContainsKey("categories") && body["categories"] is object[])
                {
                    object[] arr = (object[])body["categories"];
                    for (int i = 0; i < arr.Length; i++) cats.Add(Convert.ToString(arr[i]));
                }
                JunkCleanResultDto res = _butler.CleanJunkAsync(cats).Result;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "result", res } });
                return;
            }
            if (method == "POST" && path == "/api/largefiles/scan")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string root = GetStr(body, "root", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                int minMB = GetInt(body, "minMB", 100);
                if (minMB < 1) minMB = 1;
                if (_largeScanCts != null) { try { _largeScanCts.Cancel(); } catch { } }
                CancellationTokenSource cts = new CancellationTokenSource();
                _largeScanCts = cts;
                LargeFileScanResultDto res = _butler.ScanLargeFilesAsync(root, (long)minMB * 1024L * 1024L, cts.Token, null).Result;
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "result", res } });
                return;
            }
            if (method == "POST" && path == "/api/largefiles/trash")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string target = GetStr(body, "path", "");
                string msg;
                bool ok = SystemButler.TrashLargeFile(target, out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "POST" && path == "/api/remote/action")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string action = GetStr(body, "action", "");
                string msg;
                bool ok = _remote.ExecuteAction(action, body, out msg);
                double cx, cy;
                RemoteAndTransfer.GetNormalizedCursor(out cx, out cy);
                SendJson(stream, "200 OK", new Dictionary<string, object>
                {
                    { "ok", ok },
                    { "message", msg },
                    { "cx", Math.Round(cx, 4) },
                    { "cy", Math.Round(cy, 4) },
                });
                return;
            }
            if (method == "GET" && path == "/api/transfer/list")
            {
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "files", _remote.GetFiles() } });
                return;
            }
            if (method == "POST" && path == "/api/transfer/delete")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string id = GetStr(body, "id", "");
                string msg;
                bool ok = _remote.DeleteTransferFile(id, out msg);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", ok }, { "message", msg } });
                return;
            }
            if (method == "GET" && path == "/api/clipboard")
            {
                SendJson(stream, "200 OK", new Dictionary<string, object>
                {
                    { "ok", true },
                    { "text", _remote.GetPcClipboardText() },
                    { "history", _remote.GetClipboardHistory() },
                });
                return;
            }
            if (method == "POST" && path == "/api/clipboard")
            {
                Dictionary<string, object> body = ReadJsonBody(stream, bodyPrefix, contentLen);
                string text = GetStr(body, "text", "");
                bool openUrl = GetBool(body, "openUrl", false);
                ClipboardItemDto item = _remote.SetPcClipboardText(text, "Phone", openUrl);
                SendJson(stream, "200 OK", new Dictionary<string, object> { { "ok", true }, { "item", item } });
                return;
            }

            SendJson(stream, "404 Not Found", new Dictionary<string, object> { { "ok", false }, { "error", "API not found: " + path } });
        }

        // ---------------- RFC 6455 WebSocket Implementation ----------------
        private void HandleWebSocket(TcpClient client, NetworkStream stream, Dictionary<string, string> headers)
        {
            string key;
            if (!headers.TryGetValue("Sec-WebSocket-Key", out key) || string.IsNullOrEmpty(key)) return;
            string acceptRaw = key.Trim() + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
            string acceptHash;
            using (SHA1 sha = SHA1.Create())
            {
                acceptHash = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(acceptRaw)));
            }

            string resp =
                "HTTP/1.1 101 Switching Protocols\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                "Sec-WebSocket-Accept: " + acceptHash + "\r\n\r\n";
            byte[] respBytes = Encoding.ASCII.GetBytes(resp);
            stream.Write(respBytes, 0, respBytes.Length);
            stream.Flush();

            client.ReceiveTimeout = 0; // persistent socket
            WsClient ws = new WsClient { Client = client, Stream = stream };
            lock (_wsLock) { _wsClients.Add(ws); }
            NotifyWsCount();

            try
            {
                // Send immediate initial telemetry snapshot
                string initJson = _json.Serialize(new Dictionary<string, object> { { "type", "telemetry" }, { "data", _telemetry.Latest } });
                SendWsText(ws, initJson);

                while (!ws.Closed && _cts != null && !_cts.IsCancellationRequested)
                {
                    int b0 = stream.ReadByte();
                    if (b0 < 0) break;
                    int b1 = stream.ReadByte();
                    if (b1 < 0) break;

                    int opcode = b0 & 0x0F;
                    bool masked = (b1 & 0x80) != 0;
                    long len = b1 & 0x7F;
                    if (len == 126)
                    {
                        byte[] ext = ReadExact(stream, 2);
                        if (ext == null) break;
                        len = (ext[0] << 8) | ext[1];
                    }
                    else if (len == 127)
                    {
                        byte[] ext = ReadExact(stream, 8);
                        if (ext == null) break;
                        len = 0;
                        for (int i = 0; i < 8; i++) len = (len << 8) | ext[i];
                    }
                    if (len > 1024 * 1024) break; // safety cap

                    byte[] maskKey = null;
                    if (masked)
                    {
                        maskKey = ReadExact(stream, 4);
                        if (maskKey == null) break;
                    }
                    byte[] payload = ReadExact(stream, (int)len);
                    if (payload == null) break;
                    if (masked && maskKey != null)
                    {
                        for (int i = 0; i < payload.Length; i++) payload[i] ^= maskKey[i & 3];
                    }

                    if (opcode == 8) break; // Close frame
                    if (opcode == 9) // Ping -> Pong
                    {
                        SendWsFrame(ws, 0x0A, payload);
                        continue;
                    }
                    if (opcode == 1) // Text JSON command (fast low-latency touchpad/action path)
                    {
                        string msg = Encoding.UTF8.GetString(payload);
                        HandleWsCommand(ws, msg);
                    }
                }
            }
            catch { }
            finally
            {
                ws.Closed = true;
                lock (_wsLock) { _wsClients.Remove(ws); }
                NotifyWsCount();
            }
        }

        private void HandleWsCommand(WsClient ws, string rawJson)
        {
            try
            {
                Dictionary<string, object> dict = _json.DeserializeObject(rawJson) as Dictionary<string, object>;
                if (dict == null) return;
                string type = GetStr(dict, "type", "");
                if (type == "ping")
                {
                    SendWsText(ws, "{\"type\":\"pong\"}");
                    return;
                }
                if (type == "action")
                {
                    string action = GetStr(dict, "action", "");
                    string dummy;
                    _remote.ExecuteAction(action, dict, out dummy);
                    double cx, cy;
                    RemoteAndTransfer.GetNormalizedCursor(out cx, out cy);
                    SendWsText(ws, _json.Serialize(new Dictionary<string, object>
                    {
                        { "type", "cursor" },
                        { "cx", Math.Round(cx, 4) },
                        { "cy", Math.Round(cy, 4) },
                    }));
                }
            }
            catch { }
        }

        private void OnTelemetryUpdated(TelemetrySnapshot snap)
        {
            if (OnlineWsCount == 0) return;
            string payload = _json.Serialize(new Dictionary<string, object> { { "type", "telemetry" }, { "data", snap } });
            BroadcastWs(payload);
        }

        private void OnFilesChanged()
        {
            if (OnlineWsCount == 0) return;
            string payload = _json.Serialize(new Dictionary<string, object> { { "type", "files" }, { "files", _remote.GetFiles() } });
            BroadcastWs(payload);
        }

        private void OnClipboardChanged(ClipboardItemDto item)
        {
            if (OnlineWsCount == 0) return;
            string payload = _json.Serialize(new Dictionary<string, object> { { "type", "clipboard" }, { "item", item } });
            BroadcastWs(payload);
        }

        private void BroadcastWs(string text)
        {
            WsClient[] clients;
            lock (_wsLock)
            {
                if (_wsClients.Count == 0) return;
                clients = _wsClients.ToArray();
            }
            for (int i = 0; i < clients.Length; i++)
            {
                SendWsText(clients[i], text);
            }
        }

        private static void SendWsText(WsClient ws, string text)
        {
            SendWsFrame(ws, 0x01, Encoding.UTF8.GetBytes(text));
        }

        private static void SendWsFrame(WsClient ws, byte opcode, byte[] payload)
        {
            if (ws == null || ws.Closed) return;
            try
            {
                lock (ws.WriteLock)
                {
                    if (ws.Closed) return;
                    MemoryStream frame = new MemoryStream(payload.Length + 10);
                    frame.WriteByte((byte)(0x80 | opcode));
                    if (payload.Length < 126)
                    {
                        frame.WriteByte((byte)payload.Length);
                    }
                    else if (payload.Length <= 65535)
                    {
                        frame.WriteByte(126);
                        frame.WriteByte((byte)((payload.Length >> 8) & 0xFF));
                        frame.WriteByte((byte)(payload.Length & 0xFF));
                    }
                    else
                    {
                        frame.WriteByte(127);
                        long l = payload.Length;
                        for (int i = 7; i >= 0; i--) frame.WriteByte((byte)((l >> (i * 8)) & 0xFF));
                    }
                    frame.Write(payload, 0, payload.Length);
                    byte[] raw = frame.ToArray();
                    ws.Stream.Write(raw, 0, raw.Length);
                    ws.Stream.Flush();
                }
            }
            catch
            {
                ws.Closed = true;
            }
        }

        private void NotifyWsCount()
        {
            Action h = WsCountChanged;
            if (h != null) h();
        }

        private void NotifyStateChanged()
        {
            Action h = StateChanged;
            if (h != null) h();
        }

        // ---------------- Auth & Helpers ----------------
        private bool IsTokenValid(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            lock (_cfg)
            {
                for (int i = 0; i < _cfg.PairedDevices.Count; i++)
                {
                    if (string.Equals(_cfg.PairedDevices[i].Token, token, StringComparison.Ordinal)) return true;
                }
            }
            return false;
        }

        private static string ExtractToken(Dictionary<string, string> headers, Dictionary<string, string> query)
        {
            string auth;
            if (headers.TryGetValue("Authorization", out auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return auth.Substring("Bearer ".Length).Trim();
            }
            string qt;
            if (query.TryGetValue("token", out qt) && !string.IsNullOrEmpty(qt)) return qt.Trim();
            return "";
        }

        private bool IsPairRateLimited(string ip)
        {
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            lock (_rateLock)
            {
                List<long> hits;
                if (!_pairFails.TryGetValue(ip, out hits)) return false;
                hits.RemoveAll(t => (now - t) > 60);
                return hits.Count >= 5;
            }
        }

        private void RecordPairFail(string ip)
        {
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            lock (_rateLock)
            {
                List<long> hits;
                if (!_pairFails.TryGetValue(ip, out hits))
                {
                    hits = new List<long>();
                    _pairFails[ip] = hits;
                }
                hits.Add(now);
            }
        }

        private Dictionary<string, object> ReadJsonBody(NetworkStream stream, byte[] prefix, long contentLength)
        {
            if (contentLength <= 0) return new Dictionary<string, object>();
            if (contentLength > 2 * 1024 * 1024) contentLength = 2 * 1024 * 1024;
            byte[] buf = new byte[contentLength];
            int filled = 0;
            if (prefix != null && prefix.Length > 0)
            {
                int copy = (int)Math.Min(prefix.Length, contentLength);
                Array.Copy(prefix, 0, buf, 0, copy);
                filled = copy;
            }
            while (filled < contentLength)
            {
                int n = stream.Read(buf, filled, (int)contentLength - filled);
                if (n <= 0) break;
                filled += n;
            }
            string txt = Encoding.UTF8.GetString(buf, 0, filled);
            if (string.IsNullOrWhiteSpace(txt)) return new Dictionary<string, object>();
            try
            {
                Dictionary<string, object> obj = _json.DeserializeObject(txt) as Dictionary<string, object>;
                return obj ?? new Dictionary<string, object>();
            }
            catch { return new Dictionary<string, object>(); }
        }

        private void SendJson(NetworkStream stream, string status, object obj)
        {
            string body = _json.Serialize(obj);
            SendResponse(stream, status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(body), "no-store");
        }

        private static void SendResponse(NetworkStream stream, string status, string contentType, byte[] body, string cacheControl)
        {
            byte[] data = body ?? new byte[0];
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(status).Append("\r\n");
            sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(data.Length).Append("\r\n");
            sb.Append("Access-Control-Allow-Origin: *\r\n");
            sb.Append("Access-Control-Allow-Headers: Authorization, Content-Type\r\n");
            sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
            if (!string.IsNullOrEmpty(cacheControl))
                sb.Append("Cache-Control: ").Append(cacheControl).Append("\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(hdr, 0, hdr.Length);
            if (data.Length > 0) stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        private static void SendFileDownload(NetworkStream stream, TransferFileDto dto)
        {
            FileInfo fi = new FileInfo(dto.FullPath);
            string ascii = new string(dto.Name.Select(ch => ch < 128 && ch != '"' ? ch : '_').ToArray());
            string encoded = Uri.EscapeDataString(dto.Name);
            string hdr =
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: application/octet-stream\r\n" +
                "Content-Length: " + fi.Length + "\r\n" +
                "Content-Disposition: attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + encoded + "\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Cache-Control: no-store\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
            stream.Write(hdrBytes, 0, hdrBytes.Length);

            using (FileStream fs = File.OpenRead(dto.FullPath))
            {
                byte[] buf = new byte[65536];
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    stream.Write(buf, 0, n);
                }
            }
            stream.Flush();
        }

        private static int FindHeaderEnd(byte[] buf)
        {
            for (int i = 0; i <= buf.Length - 4; i++)
            {
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                    return i;
            }
            return -1;
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            byte[] buf = new byte[count];
            int got = 0;
            while (got < count)
            {
                int n = stream.Read(buf, got, count - got);
                if (n <= 0) return null;
                got += n;
            }
            return buf;
        }

        private static Dictionary<string, string> ParseQuery(string q)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(q)) return dict;
            string[] parts = q.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq > 0)
                {
                    string k = Uri.UnescapeDataString(parts[i].Substring(0, eq).Replace('+', ' '));
                    string v = Uri.UnescapeDataString(parts[i].Substring(eq + 1).Replace('+', ' '));
                    dict[k] = v;
                }
            }
            return dict;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            try { return Convert.ToInt32(d[key]); } catch { return defVal; }
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            try { return Convert.ToBoolean(d[key]); } catch { return defVal; }
        }

        private static string GetStr(Dictionary<string, object> d, string key, string defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            return Convert.ToString(d[key]) ?? defVal;
        }

        public void Dispose()
        {
            Stop();
            _telemetry.Updated -= OnTelemetryUpdated;
            _remote.FilesChanged -= OnFilesChanged;
            _remote.ClipboardChanged -= OnClipboardChanged;
        }
    }
}
