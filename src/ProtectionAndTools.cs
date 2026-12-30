using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace YxPcButler
{
    public class AvProtectionStatusDto
    {
        public bool DefenderRunning { get; set; }
        public bool TakeoverByThirdParty { get; set; }
        public bool MpCmdRunFound { get; set; }
        public bool PolicyBlocked { get; set; }
        public string ActiveAvName { get; set; }
        public string ActiveAvExe { get; set; }
        public string BadgeText { get; set; }
        public string Headline { get; set; }
        public string Guidance { get; set; }

        public AvProtectionStatusDto()
        {
            ActiveAvName = "";
            ActiveAvExe = "";
            BadgeText = "检测中";
            Headline = "正在检测安全引擎状态…";
            Guidance = "";
        }
    }

    public class DefenderScanResultDto
    {
        public bool Ok { get; set; }
        public bool ThreatsFound { get; set; }
        public bool BlockedOrStopped { get; set; }
        public bool PolicyBlocked { get; set; }
        public string Summary { get; set; }
        public string OutputSnippet { get; set; }

        public DefenderScanResultDto()
        {
            Summary = "";
            OutputSnippet = "";
        }
    }

    public class PopupLogDto
    {
        public string Time { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string MatchedRule { get; set; }

        public PopupLogDto()
        {
            Time = "";
            ProcessName = "";
            WindowTitle = "";
            MatchedRule = "";
        }
    }

    public class ProtectionManager : IDisposable
    {
        private readonly AppConfig _cfg;
        private readonly object _logLock = new object();
        private readonly List<PopupLogDto> _logs = new List<PopupLogDto>();
        private System.Threading.Timer _popupTimer;
        private int _blockedCount;
        private bool _isScanningDefender;
        private bool _policyBlockedLastScan;
        private AvProtectionStatusDto _cachedAvStatus = new AvProtectionStatusDto();

        private static readonly string[] BuiltinPopupProcSignatures = new string[]
        {
            "wpsnotify", "wpscenter", "mininews", "sgtool", "360news",
            "flashhelperservice", "baidunews", "sogounews", "knews", "2345mini",
            "popwindow", "adpopup", "qqexternal", "winrarnews"
        };

        private static readonly HashSet<string> SafeSkipProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "explorer", "dwm", "csrss", "wininit", "winlogon",
            "services", "lsass", "svchost", "taskmgr", "yxPcButler", "SearchHost",
            "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "ApplicationFrameHost",
            "SnippingTool", "ScreenClippingHost"
        };

        public int BlockedCount { get { return _blockedCount; } }
        public bool IsDefenderScanning { get { return _isScanningDefender; } }
        public event Action<PopupLogDto> PopupBlocked;

        public ProtectionManager(AppConfig cfg)
        {
            _cfg = cfg;
            Task.Factory.StartNew(() => { try { QueryAvProtectionStatus(); } catch { } });
        }

        public void StartPopupMonitor()
        {
            if (_popupTimer != null) return;
            _popupTimer = new System.Threading.Timer(OnPopupTick, null, 3500, 3000);
        }

        public void StopPopupMonitor()
        {
            if (_popupTimer != null)
            {
                _popupTimer.Dispose();
                _popupTimer = null;
            }
        }

        private void OnPopupTick(object state)
        {
            if (!_cfg.PopupBlockEnabled) return;
            try { ScanAndBlockPopupsOnce(); } catch { }
        }

        public int ScanAndBlockPopupsOnce()
        {
            int closedNow = 0;
            int selfPid = Process.GetCurrentProcess().Id;
            List<string> customRules;
            lock (_cfg)
            {
                customRules = _cfg.PopupRules != null ? new List<string>(_cfg.PopupRules) : new List<string>();
            }

            List<Win32.VisibleWindowInfo> wins = Win32.EnumVisibleWindows();
            Dictionary<int, string> pidNames = new Dictionary<int, string>();

            for (int i = 0; i < wins.Count; i++)
            {
                Win32.VisibleWindowInfo w = wins[i];
                if (w.Pid <= 4 || w.Pid == selfPid) continue;
                string pName;
                if (!pidNames.TryGetValue(w.Pid, out pName))
                {
                    pName = "";
                    try
                    {
                        using (Process p = Process.GetProcessById(w.Pid)) { pName = p.ProcessName ?? ""; }
                    }
                    catch { }
                    pidNames[w.Pid] = pName;
                }
                if (string.IsNullOrEmpty(pName) || SafeSkipProcesses.Contains(pName)) continue;

                string matched = MatchPopupRule(pName, w.Title, customRules);
                if (matched == null) continue;

                try
                {
                    Win32.PostMessage(w.Hwnd, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    closedNow++;
                    Interlocked.Increment(ref _blockedCount);
                    PopupLogDto log = new PopupLogDto
                    {
                        Time = DateTime.Now.ToString("HH:mm:ss"),
                        ProcessName = pName,
                        WindowTitle = string.IsNullOrEmpty(w.Title) ? "(无标题广告窗)" : w.Title,
                        MatchedRule = matched,
                    };
                    lock (_logLock)
                    {
                        _logs.Insert(0, log);
                        if (_logs.Count > 50) _logs.RemoveRange(50, _logs.Count - 50);
                    }
                    Action<PopupLogDto> h = PopupBlocked;
                    if (h != null) h(log);
                }
                catch { }
            }
            return closedNow;
        }

        private static string MatchPopupRule(string procName, string title, List<string> customRules)
        {
            string pl = (procName ?? "").ToLowerInvariant();
            string tl = (title ?? "").ToLowerInvariant();

            for (int i = 0; i < BuiltinPopupProcSignatures.Length; i++)
            {
                string sig = BuiltinPopupProcSignatures[i];
                if (pl.Contains(sig)) return "内置规则:" + sig;
            }
            if (tl.Contains("热点资讯") || tl.Contains("今日精选") || tl.Contains("迷你新闻") || tl.Contains("弹窗广告"))
            {
                return "内置标题规则";
            }

            for (int i = 0; i < customRules.Count; i++)
            {
                string rule = (customRules[i] ?? "").Trim();
                if (rule.Length < 2) continue;
                string rl = rule.ToLowerInvariant();
                if (pl.Contains(rl) || tl.Contains(rl))
                    return "自定义:" + rule;
            }
            return null;
        }

        public List<PopupLogDto> GetPopupLogs()
        {
            lock (_logLock) { return new List<PopupLogDto>(_logs); }
        }

        public static string FindMpCmdRun()
        {
            // Prefer updated Platform folder binary over legacy ProgramFiles stub
            try
            {
                string platRoot = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform");
                if (Directory.Exists(platRoot))
                {
                    string[] dirs = Directory.GetDirectories(platRoot);
                    Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                    for (int i = dirs.Length - 1; i >= 0; i--)
                    {
                        string cand = System.IO.Path.Combine(dirs[i], "MpCmdRun.exe");
                        if (File.Exists(cand)) return cand;
                    }
                }
            }
            catch { }

            string pf = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
            if (File.Exists(pf)) return pf;
            return "";
        }

        public AvProtectionStatusDto QueryAvProtectionStatus()
        {
            AvProtectionStatusDto st = new AvProtectionStatusDto();
            st.MpCmdRunFound = !string.IsNullOrEmpty(FindMpCmdRun());
            st.PolicyBlocked = _policyBlockedLastScan;

            try
            {
                using (ServiceController sc = new ServiceController("WinDefend"))
                {
                    st.DefenderRunning = (sc.Status == ServiceControllerStatus.Running);
                }
            }
            catch { st.DefenderRunning = false; }

            string thirdName = "";
            string thirdExe = "";
            try
            {
                EnumerationOptions opts = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), ReturnImmediately = true };
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"\\.\root\SecurityCenter2", "SELECT displayName, productState, pathToSignedProductExe FROM AntivirusProduct", opts))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        string name = Convert.ToString(obj["displayName"] ?? "").Trim();
                        string exe = Convert.ToString(obj["pathToSignedProductExe"] ?? "").Trim();
                        uint state = 0;
                        try { state = Convert.ToUInt32(obj["productState"]); } catch { }
                        bool enabled = (state & 0x1000u) != 0u;
                        if (string.IsNullOrEmpty(name)) continue;
                        if (name.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (enabled || string.IsNullOrEmpty(thirdName))
                        {
                            thirdName = name;
                            if (!string.IsNullOrEmpty(exe) && !exe.EndsWith("://", StringComparison.Ordinal))
                                thirdExe = exe;
                            if (enabled) break;
                        }
                    }
                }
            }
            catch { }

            st.ActiveAvName = !string.IsNullOrEmpty(thirdName) ? thirdName : "Windows Defender";
            st.ActiveAvExe = thirdExe;
            st.TakeoverByThirdParty = (!st.DefenderRunning && !string.IsNullOrEmpty(thirdName));

            if (_policyBlockedLastScan)
            {
                st.BadgeText = "策略受限";
                st.Headline = st.TakeoverByThirdParty
                    ? string.Format("主防：{0} · CLI 引擎受 Device Guard 限制", st.ActiveAvName)
                    : "MpCmdRun.exe 已被系统策略 (Device Guard) 阻止";
                st.Guidance = "当前系统策略禁止调用命令行 MpCmdRun.exe；请点击下方「威胁防护页」在安全中心查看防护或开启定期扫描"
                    + (st.TakeoverByThirdParty ? string.Format("，或直接使用「{0}」查杀。", st.ActiveAvName) : "。");
            }
            else if (st.TakeoverByThirdParty)
            {
                st.BadgeText = "第三方接管";
                st.Headline = string.Format("主防：{0}（已启用） · WinDefend 已停用", st.ActiveAvName);
                st.Guidance = string.Format("检测到「{0}」已接管系统杀毒，Windows Defender 服务已暂停；可点击「威胁防护页」开启定期扫描，或直接启动主防查杀。", st.ActiveAvName);
            }
            else if (!st.DefenderRunning)
            {
                st.BadgeText = "服务未运行";
                st.Headline = "Windows Defender 服务 (WinDefend) 当前未运行";
                st.Guidance = "实时防护可能已关闭或由安全策略接管，请点击下方「威胁防护页」或「Windows 安全中心」恢复实时防护。";
            }
            else
            {
                st.BadgeText = "引擎就绪";
                st.Headline = "Windows Defender 实时防护运行中";
                st.Guidance = "可直接使用下方快速/全盘查杀，或一键打开 Windows 安全中心管理隔离区。";
            }

            _cachedAvStatus = st;
            return st;
        }

        public AvProtectionStatusDto GetCachedAvStatus()
        {
            return _cachedAvStatus;
        }

        public Task<DefenderScanResultDto> RunDefenderScanAsync(bool fullScan, CancellationToken ct)
        {
            return Task.Factory.StartNew<DefenderScanResultDto>(() =>
            {
                DefenderScanResultDto res = new DefenderScanResultDto();
                AvProtectionStatusDto av = QueryAvProtectionStatus();

                if (!av.DefenderRunning)
                {
                    res.Ok = false;
                    res.BlockedOrStopped = true;
                    res.Summary = av.TakeoverByThirdParty
                        ? string.Format("WinDefend 已停用（由「{0}」接管主防）。请点下方「威胁防护页」开启定期扫描，或使用「{0}」查杀。", av.ActiveAvName)
                        : "Windows Defender 服务 (WinDefend) 当前未运行，请点击下方「威胁防护页」或「Windows 安全中心」检查启用状态。";
                    return res;
                }

                string exe = FindMpCmdRun();
                if (string.IsNullOrEmpty(exe))
                {
                    res.Ok = false;
                    res.BlockedOrStopped = true;
                    res.Summary = "未检测到 Windows Defender 命令行组件 (MpCmdRun.exe)，请点击下方「威胁防护页」手动扫描。";
                    return res;
                }

                _isScanningDefender = true;
                try
                {
                    string args = fullScan ? "-Scan -ScanType 2" : "-Scan -ScanType 1";
                    ProcessStartInfo psi = new ProcessStartInfo(exe, args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    using (Process p = Process.Start(psi))
                    {
                        StringBuilder outBuf = new StringBuilder();
                        p.OutputDataReceived += (s, e) => { if (e.Data != null && outBuf.Length < 4000) outBuf.AppendLine(e.Data); };
                        p.ErrorDataReceived += (s, e) => { if (e.Data != null && outBuf.Length < 4000) outBuf.AppendLine(e.Data); };
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();

                        while (!p.WaitForExit(300))
                        {
                            if (ct.IsCancellationRequested)
                            {
                                try { p.Kill(); } catch { }
                                res.Ok = false;
                                res.Summary = "已取消病毒查杀。";
                                return res;
                            }
                        }

                        string text = outBuf.ToString();
                        res.OutputSnippet = text.Length > 500 ? text.Substring(text.Length - 500) : text;
                        if (p.ExitCode == 0)
                        {
                            res.Ok = true;
                            res.ThreatsFound = false;
                            res.Summary = (fullScan ? "全盘查杀" : "快速查杀") + "完成：未发现病毒威胁，系统安全。";
                        }
                        else if (p.ExitCode == 2)
                        {
                            res.Ok = true;
                            res.ThreatsFound = true;
                            res.Summary = "检测到潜在威胁！请立即打开「威胁防护页」处理隔离项。";
                        }
                        else
                        {
                            res.Ok = false;
                            res.Summary = "查杀返回代码 " + p.ExitCode + "，可点击下方「威胁防护页」在安全中心手动扫描。";
                        }
                    }
                }
                catch (Win32Exception wex)
                {
                    string msgLower = (wex.Message ?? "").ToLowerInvariant();
                    bool isPolicy = (wex.NativeErrorCode == 4551) || msgLower.Contains("device guard") || msgLower.Contains("阻止") || msgLower.Contains("blocked");
                    res.Ok = false;
                    res.BlockedOrStopped = true;
                    res.PolicyBlocked = isPolicy;
                    if (isPolicy)
                    {
                        _policyBlockedLastScan = true;
                        res.Summary = "系统安全策略 (Device Guard) 已阻止 MpCmdRun.exe 启动；请点击下方「威胁防护页」在安全中心开启定期扫描或查看当前主防。";
                    }
                    else
                    {
                        res.Summary = "查杀启动失败 (" + wex.NativeErrorCode + "): " + wex.Message + " · 可点下方「威胁防护页」手动处理。";
                    }
                }
                catch (Exception ex)
                {
                    res.Ok = false;
                    res.BlockedOrStopped = true;
                    res.Summary = "查杀启动失败: " + ex.Message + " · 可点击下方「威胁防护页」处理。";
                }
                finally { _isScanningDefender = false; }
                return res;
            });
        }

        public static bool OpenSystemUri(string uri, out string message)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                message = "已打开系统面板。";
                return true;
            }
            catch (Exception ex)
            {
                message = "打开失败: " + ex.Message;
                return false;
            }
        }

        public static bool RestartTaskbarExplorer(out string message)
        {
            try
            {
                Process[] exps = Process.GetProcessesByName("explorer");
                for (int i = 0; i < exps.Length; i++)
                {
                    try { exps[i].Kill(); } catch { }
                    finally { exps[i].Dispose(); }
                }
                Thread.Sleep(450);
                Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
                message = "已安全重启桌面资源管理器并修复任务栏。";
                return true;
            }
            catch (Exception ex)
            {
                message = "任务栏修复失败: " + ex.Message;
                return false;
            }
        }

        public void Dispose()
        {
            StopPopupMonitor();
        }
    }

    public static class ToolboxManager
    {
        private static bool TryLaunch(string fileName, string args)
        {
            try
            {
                ProcessStartInfo psi = string.IsNullOrEmpty(args)
                    ? new ProcessStartInfo(fileName) { UseShellExecute = true }
                    : new ProcessStartInfo(fileName, args) { UseShellExecute = true };
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        public static int CleanupHungSnippingTools()
        {
            int killed = 0;
            try
            {
                Process[] procs = Process.GetProcessesByName("SnippingTool");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (string.IsNullOrEmpty(procs[i].MainWindowTitle))
                        {
                            procs[i].Kill();
                            killed++;
                        }
                    }
                    catch { }
                    finally { try { procs[i].Dispose(); } catch { } }
                }
            }
            catch { }
            return killed;
        }

        private static bool HasAppxPackagePrefix(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return false;
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages", false))
                {
                    if (k == null) return false;
                    string[] names = k.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (names[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool RunBuiltinTool(string toolId, out string message)
        {
            string id = (toolId ?? "").Trim().ToLowerInvariant();
            message = "";
            try
            {
                switch (id)
                {
                    case "screenshot":
                        CleanupHungSnippingTools();
                        if (TryLaunch("ms-screenclip:", ""))
                        {
                            message = "已呼出系统截图工具（如 Win+Shift+S 异常可点「修复截图」）。";
                            return true;
                        }
                        message = "系统截图协议未响应，请使用内置区域截图。";
                        return false;
                    case "fix_snip":
                        int n = CleanupHungSnippingTools();
                        if (HasAppxPackagePrefix("Microsoft.ScreenSketch_"))
                            TryLaunch("explorer.exe", @"shell:AppsFolder\Microsoft.ScreenSketch_8wekyb3d8bbwe!App");
                        message = n > 0
                            ? string.Format("已清理 {0} 个卡死的截图进程，Win+Shift+S 已恢复！", n)
                            : "已重新检查截图组件（未发现卡死进程）。";
                        return true;
                    case "calc":
                        if (TryLaunch(System.IO.Path.Combine(Environment.SystemDirectory, "calc.exe"), "") || TryLaunch("calc.exe", ""))
                        {
                            message = "已打开计算器。";
                            return true;
                        }
                        message = "打开计算器失败。";
                        return false;
                    case "notepad":
                        {
                            string sysNp = System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe");
                            string aliasNp = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\notepad.exe");
                            if ((File.Exists(sysNp) && TryLaunch(sysNp, "")) ||
                                (HasAppxPackagePrefix("Microsoft.WindowsNotepad_") && TryLaunch("explorer.exe", @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App")) ||
                                (File.Exists(aliasNp) && TryLaunch(aliasNp, "")) ||
                                TryLaunch("notepad.exe", ""))
                            {
                                message = "已打开记事本。";
                                return true;
                            }
                            message = "打开记事本失败：系统未找到可用入口。";
                            return false;
                        }
                    case "paint":
                        {
                            string aliasPaint = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\mspaint.exe");
                            string sysPaint = System.IO.Path.Combine(Environment.SystemDirectory, "mspaint.exe");
                            if ((File.Exists(sysPaint) && TryLaunch(sysPaint, "")) ||
                                (HasAppxPackagePrefix("Microsoft.Paint_") && TryLaunch("explorer.exe", @"shell:AppsFolder\Microsoft.Paint_8wekyb3d8bbwe!App")) ||
                                (File.Exists(aliasPaint) && TryLaunch(aliasPaint, "")) ||
                                TryLaunch("mspaint.exe", ""))
                            {
                                message = "已打开画图工具。";
                                return true;
                            }
                            message = "打开画图失败：未检测到 Windows 画图应用。";
                            return false;
                        }
                    case "record":
                        return ScreenRecorder.ToggleRecording(out message);
                    case "magnifier":
                        if (TryLaunch(System.IO.Path.Combine(Environment.SystemDirectory, "Magnify.exe"), "") || TryLaunch("magnify.exe", ""))
                        {
                            message = "已打开放大镜。";
                            return true;
                        }
                        message = "打开放大镜失败。";
                        return false;
                    case "resmon":
                        if (TryLaunch(System.IO.Path.Combine(Environment.SystemDirectory, "resmon.exe"), "") || TryLaunch("resmon.exe", ""))
                        {
                            message = "已打开资源监视器。";
                            return true;
                        }
                        message = "打开资源监视器失败。";
                        return false;
                    case "devmgmt":
                        if (TryLaunch("mmc.exe", System.IO.Path.Combine(Environment.SystemDirectory, "devmgmt.msc")) || TryLaunch("devmgmt.msc", ""))
                        {
                            message = "已打开设备管理器。";
                            return true;
                        }
                        message = "打开设备管理器失败。";
                        return false;
                    case "storage_sense":
                        TryLaunch("ms-settings:storagesense", "");
                        message = "已打开 Windows 存储感知设置。";
                        return true;
                    case "dns_flush":
                        ProcessStartInfo psi = new ProcessStartInfo("ipconfig.exe", "/flushdns")
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            RedirectStandardOutput = true,
                        };
                        using (Process p = Process.Start(psi))
                        {
                            string output = p.StandardOutput.ReadToEnd();
                            p.WaitForExit(5000);
                            message = p.ExitCode == 0 ? "DNS 解析缓存已成功刷新！" : ("DNS 刷新返回: " + p.ExitCode);
                            return p.ExitCode == 0;
                        }
                    default:
                        message = "未知工具: " + id;
                        return false;
                }
            }
            catch (Exception ex)
            {
                message = "启动失败: " + ex.Message;
                return false;
            }
        }

        public static bool CaptureRegionScreenshot(Window owner, out string savedPath, out string message)
        {
            savedPath = "";
            message = "";
            try
            {
                RegionSelectOverlayWindow overlay = new RegionSelectOverlayWindow("拖动框选截图区域 · 松开复制到剪贴板并保存 · Esc/右键取消");
                bool? ok = overlay.ShowDialog();
                if (ok != true) { message = "已取消截图。"; return false; }
                System.Drawing.Rectangle rect = overlay.SelectedPixelRect;
                if (rect.Width < 4 || rect.Height < 4) { message = "选区过小，已取消。"; return false; }

                using (Bitmap bmp = new Bitmap(rect.Width, rect.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);
                    }
                    // Copy to clipboard via WPF BitmapSource
                    IntPtr hBmp = bmp.GetHbitmap();
                    try
                    {
                        System.Windows.Media.Imaging.BitmapSource bs = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                            hBmp, IntPtr.Zero, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                        bs.Freeze();
                        Clipboard.SetImage(bs);
                    }
                    finally { Win32.DeleteObject(hBmp); }

                    string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "yxPcButler");
                    Directory.CreateDirectory(dir);
                    savedPath = System.IO.Path.Combine(dir, "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                    bmp.Save(savedPath, ImageFormat.Png);
                }
                message = string.Format("已截图 ({0}×{1})，已复制剪贴板并保存至图片目录！", rect.Width, rect.Height);
                return true;
            }
            catch (Exception ex)
            {
                message = "截图失败: " + ex.Message;
                return false;
            }
        }

        public static bool OpenCustomShortcut(string target, out string message)
        {
            string t = (target ?? "").Trim();
            if (string.IsNullOrEmpty(t))
            {
                message = "快捷方式目标为空。";
                return false;
            }
            try
            {
                Process.Start(new ProcessStartInfo(t) { UseShellExecute = true });
                message = "已打开: " + t;
                return true;
            }
            catch (Exception ex)
            {
                message = "打开失败: " + ex.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// Full-screen translucent drag-to-select overlay reused by Region Screenshot & Region Screen Recorder.
    /// Returns physical-pixel bounds DPI-aware.
    /// </summary>
    public class RegionSelectOverlayWindow : Window
    {
        private readonly System.Windows.Shapes.Path _maskPath = new System.Windows.Shapes.Path();
        private readonly Border _selBorder = new Border();
        private readonly Border _sizeBadge = new Border();
        private readonly TextBlock _sizeText = new TextBlock();
        private readonly Canvas _canvas = new Canvas();
        private bool _dragging;
        private System.Windows.Point _startPt;
        private Rect _curRect;

        public System.Drawing.Rectangle SelectedPixelRect { get; private set; }

        public RegionSelectOverlayWindow(string hintText)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.Cross;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;

            _maskPath.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(108, 0, 12, 18));
            UpdateMask(Rect.Empty);
            _canvas.Children.Add(_maskPath);

            _selBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 180, 166));
            _selBorder.BorderThickness = new Thickness(2);
            _selBorder.Visibility = Visibility.Collapsed;
            _canvas.Children.Add(_selBorder);

            _sizeBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 8, 27, 34));
            _sizeBadge.CornerRadius = new CornerRadius(5);
            _sizeBadge.Padding = new Thickness(6, 2, 6, 2);
            _sizeBadge.Visibility = Visibility.Collapsed;
            _sizeText.Foreground = System.Windows.Media.Brushes.White;
            _sizeText.FontSize = 11.5;
            _sizeText.FontWeight = FontWeights.Bold;
            _sizeBadge.Child = _sizeText;
            _canvas.Children.Add(_sizeBadge);

            Border hint = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(228, 8, 27, 34)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 180, 166)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 6, 14, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            TextBlock ht = new TextBlock
            {
                Text = hintText ?? "拖动框选区域 · Esc/右键取消",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
            };
            hint.Child = ht;
            Canvas.SetTop(hint, 22);
            Loaded += (s, e) =>
            {
                hint.UpdateLayout();
                Canvas.SetLeft(hint, Math.Max(12, (Width - hint.ActualWidth) / 2.0));
                Activate();
                Focus();
            };
            _canvas.Children.Add(hint);

            Content = _canvas;

            KeyDown += (s, e) => { if (e.Key == Key.Escape) { DialogResult = false; Close(); } };
            MouseRightButtonUp += (s, e) => { DialogResult = false; Close(); };
            MouseLeftButtonDown += (s, e) =>
            {
                _dragging = true;
                _startPt = e.GetPosition(_canvas);
                _curRect = new Rect(_startPt, _startPt);
                CaptureMouse();
            };
            MouseMove += (s, e) =>
            {
                if (!_dragging) return;
                System.Windows.Point pt = e.GetPosition(_canvas);
                double x = Math.Min(_startPt.X, pt.X);
                double y = Math.Min(_startPt.Y, pt.Y);
                double w = Math.Abs(pt.X - _startPt.X);
                double h = Math.Abs(pt.Y - _startPt.Y);
                _curRect = new Rect(x, y, w, h);
                UpdateMask(_curRect);
                Canvas.SetLeft(_selBorder, x);
                Canvas.SetTop(_selBorder, y);
                _selBorder.Width = w;
                _selBorder.Height = h;
                _selBorder.Visibility = Visibility.Visible;

                System.Drawing.Rectangle px = ToPixelRect(_curRect);
                _sizeText.Text = string.Format("{0} × {1}", px.Width, px.Height);
                _sizeBadge.Visibility = Visibility.Visible;
                Canvas.SetLeft(_sizeBadge, x);
                Canvas.SetTop(_sizeBadge, y > 28 ? y - 24 : y + h + 4);
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!_dragging) return;
                _dragging = false;
                ReleaseMouseCapture();
                SelectedPixelRect = ToPixelRect(_curRect);
                DialogResult = (SelectedPixelRect.Width >= 8 && SelectedPixelRect.Height >= 8);
                Close();
            };
        }

        private void UpdateMask(Rect hole)
        {
            RectangleGeometry full = new RectangleGeometry(new Rect(0, 0, Width, Height));
            if (hole.IsEmpty || hole.Width < 1 || hole.Height < 1)
            {
                _maskPath.Data = full;
            }
            else
            {
                _maskPath.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(hole));
            }
        }

        private System.Drawing.Rectangle ToPixelRect(Rect dipRect)
        {
            double sx = 1.0, sy = 1.0;
            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    sx = src.CompositionTarget.TransformToDevice.M11;
                    sy = src.CompositionTarget.TransformToDevice.M22;
                }
            }
            catch { }
            int x = Math.Max(0, (int)Math.Round(dipRect.X * sx));
            int y = Math.Max(0, (int)Math.Round(dipRect.Y * sy));
            int w = Math.Max(0, (int)Math.Round(dipRect.Width * sx));
            int h = Math.Max(0, (int)Math.Round(dipRect.Height * sy));
            System.Drawing.Rectangle scr = Forms.Screen.PrimaryScreen.Bounds;
            int rx = scr.Left + x;
            int ry = scr.Top + y;
            if (rx + w > scr.Right) w = scr.Right - rx;
            if (ry + h > scr.Bottom) h = scr.Bottom - ry;
            return new System.Drawing.Rectangle(rx, ry, Math.Max(0, w), Math.Max(0, h));
        }
    }

    public class ScreenRecordOptions
    {
        public System.Drawing.Rectangle Region { get; set; }
        public int Fps { get; set; }
        public long Quality { get; set; }
        public int MaxWidth { get; set; } // 0 = original

        public ScreenRecordOptions()
        {
            Region = System.Drawing.Rectangle.Empty;
            Fps = 10;
            Quality = 76L;
            MaxWidth = 1280;
        }
    }

    /// <summary>
    /// Built-in zero-dependency FULL-SCREEN / REGION desktop recorder (RIFF/AVI Motion-JPEG).
    /// Supports configurable FPS, JPEG quality, resolution scaling, and custom region bounds.
    /// </summary>
    public static class ScreenRecorder
    {
        private static readonly object Sync = new object();
        private static volatile bool _recording;
        private static volatile bool _stopRequested;
        private static Thread _worker;
        private static DateTime _startedAt;
        private static string _currentPath = "";
        private static long _frameCount;
        private static ScreenRecordOptions _lastOptions = new ScreenRecordOptions();

        public static bool IsRecording { get { return _recording; } }
        public static string CurrentPath { get { return _currentPath; } }
        public static ScreenRecordOptions Options { get { return _lastOptions; } set { if (value != null) _lastOptions = value; } }
        public static event Action OptionsChanged;
        public static void NotifyOptionsChanged()
        {
            Action h = OptionsChanged;
            if (h != null) h();
        }
        public static int ElapsedSeconds { get { return _recording ? Math.Max(0, (int)(DateTime.UtcNow - _startedAt).TotalSeconds) : 0; } }

        public static event Action<bool, string> StateChanged;

        public static bool ToggleRecording(out string message)
        {
            if (_recording)
            {
                string saved;
                return StopRecording(out message, out saved);
            }
            return StartRecording(_lastOptions, out message);
        }

        public static bool StartRecording(out string message)
        {
            return StartRecording(_lastOptions, out message);
        }

        public static bool StartRecording(ScreenRecordOptions opt, out string message)
        {
            if (opt == null) opt = new ScreenRecordOptions();
            _lastOptions = opt;
            lock (Sync)
            {
                if (_recording)
                {
                    message = "正在录制中…";
                    return true;
                }
                try
                {
                    string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "yxPcButler");
                    Directory.CreateDirectory(dir);
                    bool isRegion = (opt.Region.Width >= 16 && opt.Region.Height >= 16);
                    string prefix = isRegion ? "区域录屏_" : "录屏_";
                    string file = System.IO.Path.Combine(dir, prefix + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".avi");
                    _currentPath = file;
                    _stopRequested = false;
                    _recording = true;
                    _frameCount = 0;
                    _startedAt = DateTime.UtcNow;

                    ScreenRecordOptions copy = new ScreenRecordOptions
                    {
                        Region = opt.Region,
                        Fps = Math.Max(2, Math.Min(30, opt.Fps > 0 ? opt.Fps : 10)),
                        Quality = Math.Max(40L, Math.Min(95L, opt.Quality > 0 ? opt.Quality : 76L)),
                        MaxWidth = opt.MaxWidth,
                    };
                    _worker = new Thread(() => RecordLoop(file, copy))
                    {
                        IsBackground = true,
                        Name = "yxScreenRecorder",
                    };
                    _worker.Start();
                    message = isRegion
                        ? string.Format("已开始区域录制 ({0}×{1}, {2}fps, 画质{3})，点击「停止」保存。", opt.Region.Width, opt.Region.Height, copy.Fps, copy.Quality)
                        : string.Format("已开始全屏录制 ({0}fps, 画质{1})，再次点击「停止」保存。", copy.Fps, copy.Quality);
                }
                catch (Exception ex)
                {
                    _recording = false;
                    message = "启动录屏失败: " + ex.Message;
                    return false;
                }
            }
            Action<bool, string> h = StateChanged;
            if (h != null) h(true, _currentPath);
            return true;
        }

        public static bool StopRecording(out string message, out string savedPath)
        {
            Thread w = null;
            savedPath = "";
            lock (Sync)
            {
                if (!_recording)
                {
                    message = "当前未在录屏。";
                    return false;
                }
                _stopRequested = true;
                w = _worker;
                savedPath = _currentPath;
            }
            if (w != null && w.IsAlive) w.Join(3500);
            lock (Sync)
            {
                _recording = false;
                _worker = null;
            }
            message = string.Format("录屏已保存（{0} 帧）：{1}", _frameCount, System.IO.Path.GetFileName(savedPath));
            Action<bool, string> h = StateChanged;
            if (h != null) h(false, savedPath);
            return true;
        }

        private static ImageCodecInfo GetJpegEncoder()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) return codecs[i];
            return null;
        }

        private static void RecordLoop(string outputPath, ScreenRecordOptions opt)
        {
            int fps = opt.Fps;
            int frameMs = 1000 / fps;
            System.Drawing.Rectangle bounds = (opt.Region.Width >= 16 && opt.Region.Height >= 16)
                ? opt.Region
                : Forms.Screen.PrimaryScreen.Bounds;
            if (bounds.Width < 16 || bounds.Height < 16) { _recording = false; return; }
            int dstW = bounds.Width;
            int dstH = bounds.Height;
            if (opt.MaxWidth > 0 && dstW > opt.MaxWidth)
            {
                double s = (double)opt.MaxWidth / dstW;
                dstW = opt.MaxWidth;
                dstH = (int)Math.Round(bounds.Height * s);
            }
            dstW = Math.Max(2, (dstW / 2) * 2);
            dstH = Math.Max(2, (dstH / 2) * 2);

            ImageCodecInfo jpegCodec = GetJpegEncoder();
            EncoderParameters ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, opt.Quality);

            List<uint> idxOffsets = new List<uint>(1024);
            List<uint> idxSizes = new List<uint>(1024);

            try
            {
                using (FileStream fs = new FileStream(outputPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read))
                using (BinaryWriter bw = new BinaryWriter(fs))
                using (Bitmap raw = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using (Graphics gRaw = Graphics.FromImage(raw))
                using (Bitmap scaled = new Bitmap(dstW, dstH, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using (Graphics gScaled = Graphics.FromImage(scaled))
                using (MemoryStream ms = new MemoryStream(256 * 1024))
                {
                    gScaled.InterpolationMode = InterpolationMode.Bilinear;

                    // RIFF AVI header placeholder
                    bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                    bw.Write((uint)0); // [4] total file size - 8
                    bw.Write(Encoding.ASCII.GetBytes("AVI "));

                    // LIST hdrl
                    bw.Write(Encoding.ASCII.GetBytes("LIST"));
                    long hdrlSizePos = fs.Position;
                    bw.Write((uint)0);
                    long hdrlStart = fs.Position;
                    bw.Write(Encoding.ASCII.GetBytes("hdrl"));

                    // avih (56 bytes)
                    bw.Write(Encoding.ASCII.GetBytes("avih"));
                    bw.Write((uint)56);
                    bw.Write((uint)(1000000 / fps)); // dwMicroSecPerFrame
                    bw.Write((uint)(dstW * dstH * 3)); // dwMaxBytesPerSec
                    bw.Write((uint)0); // dwPaddingGranularity
                    bw.Write((uint)0x10); // AVIF_HASINDEX
                    long totalFramesPos = fs.Position;
                    bw.Write((uint)0); // dwTotalFrames
                    bw.Write((uint)0); // dwInitialFrames
                    bw.Write((uint)1); // dwStreams
                    bw.Write((uint)1048576); // dwSuggestedBufferSize
                    bw.Write((uint)dstW);
                    bw.Write((uint)dstH);
                    bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);

                    // LIST strl
                    bw.Write(Encoding.ASCII.GetBytes("LIST"));
                    long strlSizePos = fs.Position;
                    bw.Write((uint)0);
                    long strlStart = fs.Position;
                    bw.Write(Encoding.ASCII.GetBytes("strl"));

                    // strh (56 bytes)
                    bw.Write(Encoding.ASCII.GetBytes("strh"));
                    bw.Write((uint)56);
                    bw.Write(Encoding.ASCII.GetBytes("vids"));
                    bw.Write(Encoding.ASCII.GetBytes("MJPG"));
                    bw.Write((uint)0); // flags
                    bw.Write((ushort)0); // priority
                    bw.Write((ushort)0); // language
                    bw.Write((uint)0); // initialFrames
                    bw.Write((uint)1); // scale
                    bw.Write((uint)fps); // rate
                    bw.Write((uint)0); // start
                    long strhLenPos = fs.Position;
                    bw.Write((uint)0); // length
                    bw.Write((uint)1048576); // suggestedBufferSize
                    bw.Write((uint)0xFFFFFFFF); // quality
                    bw.Write((uint)0); // sampleSize
                    bw.Write((short)0); bw.Write((short)0); bw.Write((short)dstW); bw.Write((short)dstH);

                    // strf BITMAPINFOHEADER (40 bytes)
                    bw.Write(Encoding.ASCII.GetBytes("strf"));
                    bw.Write((uint)40);
                    bw.Write((uint)40);
                    bw.Write(dstW);
                    bw.Write(dstH);
                    bw.Write((ushort)1);
                    bw.Write((ushort)24);
                    bw.Write(Encoding.ASCII.GetBytes("MJPG"));
                    bw.Write((uint)(dstW * dstH * 3));
                    bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

                    long strlEnd = fs.Position;
                    fs.Position = strlSizePos; bw.Write((uint)(strlEnd - strlStart));
                    fs.Position = strlEnd;
                    fs.Position = hdrlSizePos; bw.Write((uint)(strlEnd - hdrlStart));
                    fs.Position = strlEnd;

                    // LIST movi
                    bw.Write(Encoding.ASCII.GetBytes("LIST"));
                    long moviSizePos = fs.Position;
                    bw.Write((uint)0);
                    long moviStart = fs.Position;
                    bw.Write(Encoding.ASCII.GetBytes("movi"));

                    Stopwatch sw = new Stopwatch();
                    while (!_stopRequested)
                    {
                        sw.Restart();
                        try
                        {
                            gRaw.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                            gScaled.DrawImage(raw, 0, 0, dstW, dstH);
                            ms.SetLength(0);
                            if (jpegCodec != null) scaled.Save(ms, jpegCodec, ep);
                            else scaled.Save(ms, ImageFormat.Jpeg);
                            byte[] frame = ms.ToArray();

                            uint relOffset = (uint)(fs.Position - moviStart);
                            bw.Write(Encoding.ASCII.GetBytes("00dc"));
                            bw.Write((uint)frame.Length);
                            bw.Write(frame);
                            if ((frame.Length & 1) == 1) bw.Write((byte)0);

                            idxOffsets.Add(relOffset);
                            idxSizes.Add((uint)frame.Length);
                            _frameCount = idxOffsets.Count;
                        }
                        catch { }

                        int sleepMs = frameMs - (int)sw.ElapsedMilliseconds;
                        if (sleepMs > 0 && !_stopRequested) Thread.Sleep(sleepMs);
                    }

                    long moviEnd = fs.Position;
                    fs.Position = moviSizePos; bw.Write((uint)(moviEnd - moviStart));
                    fs.Position = moviEnd;

                    // idx1 chunk
                    bw.Write(Encoding.ASCII.GetBytes("idx1"));
                    bw.Write((uint)(idxOffsets.Count * 16));
                    byte[] dcTag = Encoding.ASCII.GetBytes("00dc");
                    for (int i = 0; i < idxOffsets.Count; i++)
                    {
                        bw.Write(dcTag);
                        bw.Write((uint)0x10); // AVIIF_KEYFRAME
                        bw.Write(idxOffsets[i]);
                        bw.Write(idxSizes[i]);
                    }

                    long fileEnd = fs.Position;
                    fs.Position = 4; bw.Write((uint)(fileEnd - 8));
                    fs.Position = totalFramesPos; bw.Write((uint)idxOffsets.Count);
                    fs.Position = strhLenPos; bw.Write((uint)idxOffsets.Count);
                }
            }
            catch (Exception ex)
            {
                ConfigStore.LogError("ScreenRecorder", ex);
            }
            finally
            {
                ep.Dispose();
                _recording = false;
            }
        }
    }

    /// <summary>
    /// Microsoft PC Manager style compact floating desktop boost pill widget with:
    /// - Clickable ring/boost zone
    /// - Dedicated blank double-click/drag zone (no accidental boost on double-click)
    /// - Hover/click expand triangle with region recorder, parameter toggles, and folded screenshot
    /// - Auto-tuck into a peeking RAM orb on screen edge when idle
    /// </summary>
    public class FloatingWidgetWindow : Window
    {
        private const double ExpandedWidth = 178.0;
        private const double DockedWidth = 56.0;
        private readonly MainWindow _mainWin;
        private readonly RingGaugeControl _ramRing = new RingGaugeControl(28, 3.6, 8.6);
        private readonly Border _pill = new Border();
        private readonly ScaleTransform _pillScale = new ScaleTransform(1.0, 1.0);
        private readonly DropShadowEffect _pillGlow = new DropShadowEffect();
        private readonly Border _boostZone = new Border();
        private readonly Border _gripZone = new Border();
        private readonly Border _gripDivider = new Border();
        private readonly Border _expandBtn = new Border();
        private readonly TextBlock _expandTxt = new TextBlock();
        private readonly TextBlock _labelText = new TextBlock();
        private readonly DispatcherTimer _resetLabelTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        private readonly DispatcherTimer _recTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
        private readonly DispatcherTimer _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        private ThemeManager.Palette _pal;
        private System.Windows.Point _dragStart;
        private bool _mouseDown;
        private bool _mouseStartedOnGrip;
        private bool _wasDragged;
        private bool _isDocked;
        private bool _dockRight = true;
        private bool _isBoosting;
        private bool _isPreviewMode;
        private DateTime _lastActivityUtc = DateTime.UtcNow;
        private DateTime _drawerLeaveUtc = DateTime.MinValue;
        private DateTime _drawerAutoOpenedUtc = DateTime.MinValue;

        // Expandable quick recorder drawer window
        private Window _drawerWin;
        private Border _drawerCard;
        private TextBlock _drawerTitleTxt;
        private Border _drawerCloseBtn;
        private Border _drawerRegionBtn;
        private TextBlock _drawerRegionTxt;
        private Border _drawerFullBtn;
        private TextBlock _drawerFullTxt;
        private Border _drawerFpsBtn;
        private TextBlock _drawerFpsTxt;
        private Border _drawerQualBtn;
        private TextBlock _drawerQualTxt;
        private Border _drawerScaleBtn;
        private TextBlock _drawerScaleTxt;
        private Border _drawerPanelBtn;
        private TextBlock _drawerPanelTxt;
        private Border _drawerShotBtn;
        private TextBlock _drawerShotTxt;
        private TextBlock _drawerHintTxt;
        private bool _drawerOpen;

        public event Action HideRequested;

        public FloatingWidgetWindow(MainWindow mainWin)
        {
            _mainWin = mainWin;
            Width = ExpandedWidth;
            Height = 56;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;

            Rect wa = SystemParameters.WorkArea;
            Left = Math.Max(wa.Left + 6, wa.Right - Width - 6);
            Top = Math.Max(wa.Top + 6, wa.Bottom - Height - 60);

            _pillGlow.BlurRadius = 10;
            _pillGlow.ShadowDepth = 1;
            _pillGlow.Opacity = 0.28;
            _pillGlow.Color = System.Windows.Media.Color.FromRgb(0, 143, 160);

            _pill.CornerRadius = new CornerRadius(20);
            _pill.BorderThickness = new Thickness(1.2);
            _pill.Margin = new Thickness(8);
            _pill.Padding = new Thickness(6, 4, 6, 4);
            _pill.Height = 40;
            _pill.HorizontalAlignment = HorizontalAlignment.Center;
            _pill.VerticalAlignment = VerticalAlignment.Center;
            _pill.Effect = _pillGlow;
            _pill.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            _pill.RenderTransform = _pillScale;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            // Zone 1: Ring + "加速" (click triggers boost, drag >= 4px moves pill)
            _boostZone.Background = System.Windows.Media.Brushes.Transparent;
            _boostZone.Cursor = Cursors.Hand;
            _boostZone.HorizontalAlignment = HorizontalAlignment.Center;
            _boostZone.Padding = new Thickness(0, 0, 4, 0);
            _boostZone.ToolTip = "点击一键加速内存（带转圈光晕特效）";
            StackPanel boostStack = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            boostStack.Children.Add(_ramRing);
            _labelText.Text = "加速";
            _labelText.FontSize = 12;
            _labelText.FontWeight = FontWeights.Bold;
            _labelText.Margin = new Thickness(6, 0, 2, 0);
            _labelText.VerticalAlignment = VerticalAlignment.Center;
            boostStack.Children.Add(_labelText);
            _boostZone.Child = boostStack;
            row.Children.Add(_boostZone);

            // Zone 2: Dedicated blank space for double-click (open main panel) & clean dragging
            _gripDivider.Width = 1;
            _gripDivider.Height = 16;
            _gripDivider.Margin = new Thickness(2, 0, 0, 0);
            _gripDivider.VerticalAlignment = VerticalAlignment.Center;
            _gripDivider.Opacity = 0.45;
            row.Children.Add(_gripDivider);

            _gripZone.Width = 28;
            _gripZone.Height = 28;
            _gripZone.Background = System.Windows.Media.Brushes.Transparent;
            _gripZone.Cursor = Cursors.SizeAll;
            _gripZone.ToolTip = "空白区：双击打开主面板 · 按住拖动";
            row.Children.Add(_gripZone);

            // Zone 3: Small expand triangle (hover auto-opens region recording, parameter & screenshot drawer)
            _expandBtn.Width = 22;
            _expandBtn.Height = 24;
            _expandBtn.CornerRadius = new CornerRadius(11);
            _expandBtn.BorderThickness = new Thickness(1);
            _expandBtn.Cursor = Cursors.Hand;
            _expandBtn.ToolTip = "指向自动展开：划区录屏、参数调节与框选截图";
            _expandTxt.Text = "▲";
            _expandTxt.FontSize = 9.5;
            _expandTxt.HorizontalAlignment = HorizontalAlignment.Center;
            _expandTxt.VerticalAlignment = VerticalAlignment.Center;
            _expandBtn.Child = _expandTxt;
            _expandBtn.MouseEnter += (s, e) =>
            {
                TouchActivity();
                _drawerLeaveUtc = DateTime.MinValue;
                if (!_drawerOpen)
                {
                    _drawerAutoOpenedUtc = DateTime.UtcNow;
                    SetDrawerOpen(true);
                }
            };
            _expandBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; TouchActivity(); };
            _expandBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                TouchActivity();
                if (_drawerOpen && (DateTime.UtcNow - _drawerAutoOpenedUtc).TotalMilliseconds <= 450) return;
                ToggleDrawer();
            };
            row.Children.Add(_expandBtn);

            _pill.Child = row;
            Content = _pill;

            BuildDrawerWindow();

            // Default palette applied immediately so RingGaugeControl brushes always resolve!
            ApplyTheme("holywhite", "brush", "");

            ContextMenu cm = new ContextMenu();
            MenuItem mOpen = new MenuItem { Header = "打开主面板" };
            mOpen.Click += (s, e) => { ExpandFromEdge(); _mainWin.ShowPanel(); };
            MenuItem mBoost = new MenuItem { Header = "一键加速内存" };
            mBoost.Click += (s, e) => TriggerBoost();
            MenuItem mShot = new MenuItem { Header = "内置区域截图" };
            mShot.Click += (s, e) => TriggerScreenshotWithFx();
            MenuItem mFixSnip = new MenuItem { Header = "修复 Win+Shift+S" };
            mFixSnip.Click += (s, e) => { string d; ToolboxManager.RunBuiltinTool("fix_snip", out d); };
            MenuItem mRec = new MenuItem { Header = "全屏录屏 / 停止" };
            mRec.Click += (s, e) => { ExpandFromEdge(); string d; ScreenRecorder.ToggleRecording(out d); };
            MenuItem mRecRegion = new MenuItem { Header = "划定区域录屏" };
            mRecRegion.Click += (s, e) => { SetDrawerOpen(false); ExpandFromEdge(); _mainWin.StartRegionRecordFromWidget(); };
            MenuItem mHide = new MenuItem { Header = "隐藏悬浮球" };
            mHide.Click += (s, e) => { SetDrawerOpen(false); Action h = HideRequested; if (h != null) h(); };
            cm.Items.Add(mOpen);
            cm.Items.Add(mBoost);
            cm.Items.Add(mShot);
            cm.Items.Add(mFixSnip);
            cm.Items.Add(mRec);
            cm.Items.Add(mRecRegion);
            cm.Items.Add(new Separator());
            cm.Items.Add(mHide);
            _pill.ContextMenu = cm;

            _pill.MouseEnter += (s, e) =>
            {
                TouchActivity();
                if (_isDocked) ExpandFromEdge();
                AnimateGlow(15, 0.45, 180);
            };
            _pill.MouseLeave += (s, e) => { if (!ScreenRecorder.IsRecording) AnimateGlow(10, 0.28, 220); };

            _gripZone.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                TouchActivity();
                if (e.ClickCount == 2)
                {
                    _mouseDown = false;
                    SetDrawerOpen(false);
                    _mainWin.ShowPanel();
                    return;
                }
                _dragStart = PointToScreen(e.GetPosition(this));
                _mouseDown = true;
                _mouseStartedOnGrip = true;
                _wasDragged = false;
                _gripZone.CaptureMouse();
            };
            _gripZone.MouseMove += (s, e) =>
            {
                if (!_mouseDown || e.LeftButton != MouseButtonState.Pressed) return;
                System.Windows.Point cur = PointToScreen(e.GetPosition(this));
                if (Math.Abs(cur.X - _dragStart.X) > 4 || Math.Abs(cur.Y - _dragStart.Y) > 4)
                {
                    _wasDragged = true;
                    _mouseDown = false;
                    TouchActivity();
                    if (_gripZone.IsMouseCaptured) _gripZone.ReleaseMouseCapture();
                    try { DragMove(); PositionDrawer(); TouchActivity(); } catch { }
                }
            };
            _gripZone.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                _mouseDown = false;
                if (_gripZone.IsMouseCaptured) _gripZone.ReleaseMouseCapture();
                if (_wasDragged) UpdateDockSideFromPosition();
                _wasDragged = false;
                _mouseStartedOnGrip = false;
                TouchActivity();
            };

            _pill.MouseLeftButtonDown += (s, e) =>
            {
                TouchActivity();
                if (_isDocked) ExpandFromEdge();
                if (e.ClickCount == 2)
                {
                    _mouseDown = false;
                    SetDrawerOpen(false);
                    _mainWin.ShowPanel();
                    return;
                }
                _dragStart = PointToScreen(e.GetPosition(this));
                _mouseDown = true;
                _mouseStartedOnGrip = false;
                _wasDragged = false;
                _pill.CaptureMouse();
            };
            _pill.MouseMove += (s, e) =>
            {
                if (!_mouseDown || e.LeftButton != MouseButtonState.Pressed) return;
                System.Windows.Point cur = PointToScreen(e.GetPosition(this));
                if (Math.Abs(cur.X - _dragStart.X) > 4 || Math.Abs(cur.Y - _dragStart.Y) > 4)
                {
                    _wasDragged = true;
                    _mouseDown = false;
                    TouchActivity();
                    if (_pill.IsMouseCaptured) _pill.ReleaseMouseCapture();
                    try { DragMove(); PositionDrawer(); TouchActivity(); } catch { }
                }
            };
            _pill.MouseLeftButtonUp += (s, e) =>
            {
                bool onGrip = _mouseStartedOnGrip;
                _mouseDown = false;
                _mouseStartedOnGrip = false;
                if (_pill.IsMouseCaptured) _pill.ReleaseMouseCapture();
                TouchActivity();
                if (_wasDragged) { _wasDragged = false; UpdateDockSideFromPosition(); return; }
                if (onGrip) return;
                if (ScreenRecorder.IsRecording)
                {
                    string d;
                    ScreenRecorder.ToggleRecording(out d);
                }
                else
                {
                    TriggerBoost();
                }
            };

            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) SetDrawerOpen(false);
                else TouchActivity();
            };
            Closed += (s, e) => { _hoverTimer.Stop(); try { if (_drawerWin != null) _drawerWin.Close(); } catch { } };
            ScreenRecorder.OptionsChanged += () => Dispatcher.BeginInvoke(new Action(SyncDrawerParamTexts));

            _hoverTimer.Tick += OnHoverMonitorTick;
            _hoverTimer.Start();

            _resetLabelTimer.Tick += (s, e) =>
            {
                _resetLabelTimer.Stop();
                if (!ScreenRecorder.IsRecording)
                {
                    _labelText.Text = "加速";
                    if (_pal != null) _labelText.Foreground = new SolidColorBrush(_pal.TextStrong);
                    if (_pal != null) _pill.BorderBrush = new SolidColorBrush(_pal.BorderStrong);
                    AnimateGlow(10, 0.28, 260);
                }
            };

            _recTimer.Tick += (s, e) =>
            {
                if (ScreenRecorder.IsRecording)
                {
                    int sec = ScreenRecorder.ElapsedSeconds;
                    string tm = string.Format("● {0:D2}:{1:D2}", sec / 60, sec % 60);
                    _labelText.Text = tm;
                    _labelText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 48, 48));
                    _pill.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 48, 48));
                    if (_drawerFullTxt != null) _drawerFullTxt.Text = "停止 " + string.Format("{0:D2}:{1:D2}", sec / 60, sec % 60);
                }
                else
                {
                    _recTimer.Stop();
                }
            };

            ScreenRecorder.StateChanged += (isRec, info) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (isRec)
                    {
                        TouchActivity();
                        ExpandFromEdge();
                        _labelText.Text = "● 00:00";
                        _labelText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 48, 48));
                        _pill.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 48, 48));
                        _pillGlow.Color = System.Windows.Media.Color.FromRgb(220, 48, 48);
                        if (_drawerFullTxt != null) _drawerFullTxt.Text = "停止 00:00";
                        if (_drawerHintTxt != null) _drawerHintTxt.Text = "● 正在录制 · 点击停止即可保存至视频\\yxPcButler";
                        AnimateGlow(16, 0.65, 220);
                        _recTimer.Start();
                    }
                    else
                    {
                        _recTimer.Stop();
                        if (_pal != null)
                        {
                            _pillGlow.Color = _pal.Accent;
                            _pill.BorderBrush = new SolidColorBrush(_pal.Good);
                        }
                        _labelText.Text = "已录屏";
                        _labelText.Foreground = _pal != null ? new SolidColorBrush(_pal.Good) : System.Windows.Media.Brushes.SeaGreen;
                        if (_drawerFullTxt != null) _drawerFullTxt.Text = "全屏录制";
                        if (_drawerHintTxt != null && !string.IsNullOrEmpty(info))
                            _drawerHintTxt.Text = "已保存：" + System.IO.Path.GetFileName(info);
                        _resetLabelTimer.Stop();
                        _resetLabelTimer.Start();
                    }
                }));
            };
        }

        private void BuildDrawerWindow()
        {
            _drawerWin = new Window
            {
                Width = 248,
                SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };

            _drawerCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1.2),
                Margin = new Thickness(6),
                Padding = new Thickness(10, 9, 10, 9),
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.25, Color = Colors.Black },
            };

            StackPanel root = new StackPanel();

            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            _drawerCloseBtn = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand };
            TextBlock closeTxt = new TextBlock { Text = "✕", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _drawerCloseBtn.Child = closeTxt;
            _drawerCloseBtn.MouseLeftButtonUp += (s, e) => SetDrawerOpen(false);
            DockPanel.SetDock(_drawerCloseBtn, Dock.Right); hdr.Children.Add(_drawerCloseBtn);

            _drawerTitleTxt = new TextBlock { Text = "划区录屏 · 截图与参数", FontSize = 12, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            hdr.Children.Add(_drawerTitleTxt);
            root.Children.Add(hdr);

            // Row 1: Region Record (primary) + Fullscreen Record / Stop
            UniformGrid recRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 6) };
            _drawerRegionBtn = MakeDrawerChip("▣ 划定区域录屏", true, out _drawerRegionTxt, () =>
            {
                SetDrawerOpen(false);
                _mainWin.StartRegionRecordFromWidget();
            });
            _drawerRegionBtn.Margin = new Thickness(0, 0, 3, 0);
            _drawerFullBtn = MakeDrawerChip("● 全屏录制", false, out _drawerFullTxt, () =>
            {
                string msg;
                ScreenRecorder.ToggleRecording(out msg);
            });
            _drawerFullBtn.Margin = new Thickness(3, 0, 0, 0);
            recRow.Children.Add(_drawerRegionBtn);
            recRow.Children.Add(_drawerFullBtn);
            root.Children.Add(recRow);

            // Row 2: 3 cyclable recorder parameters (FPS / Quality / Resolution)
            UniformGrid paramRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 6) };
            _drawerFpsBtn = MakeDrawerChip("10 fps", false, out _drawerFpsTxt, CycleFps);
            _drawerFpsBtn.Margin = new Thickness(0, 0, 2, 0); _drawerFpsBtn.ToolTip = "点击切换录制帧率 (5/10/15/24 fps)";
            _drawerQualBtn = MakeDrawerChip("标准 76", false, out _drawerQualTxt, CycleQuality);
            _drawerQualBtn.Margin = new Thickness(2, 0, 2, 0); _drawerQualBtn.ToolTip = "点击切换录制画质 (60/76/90)";
            _drawerScaleBtn = MakeDrawerChip("1280p", false, out _drawerScaleTxt, CycleScale);
            _drawerScaleBtn.Margin = new Thickness(2, 0, 0, 0); _drawerScaleBtn.ToolTip = "点击切换输出分辨率 (1280p/1600p/原始)";
            paramRow.Children.Add(_drawerFpsBtn);
            paramRow.Children.Add(_drawerQualBtn);
            paramRow.Children.Add(_drawerScaleBtn);
            root.Children.Add(paramRow);

            // Row 3: Quick screenshot + Open main panel
            UniformGrid toolRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 5) };
            _drawerShotBtn = MakeDrawerChip("✂ 框选截图", false, out _drawerShotTxt, () =>
            {
                SetDrawerOpen(false);
                TriggerScreenshotWithFx();
            });
            _drawerShotBtn.Margin = new Thickness(0, 0, 3, 0);
            _drawerPanelBtn = MakeDrawerChip("打开主面板", false, out _drawerPanelTxt, () =>
            {
                SetDrawerOpen(false);
                _mainWin.ShowPanel();
            });
            _drawerPanelBtn.Margin = new Thickness(3, 0, 0, 0);
            toolRow.Children.Add(_drawerShotBtn);
            toolRow.Children.Add(_drawerPanelBtn);
            root.Children.Add(toolRow);

            _drawerHintTxt = new TextBlock { Text = "保存至 视频\\yxPcButler\\ · 点击参数可循环切换", FontSize = 9.8, TextTrimming = TextTrimming.CharacterEllipsis };
            root.Children.Add(_drawerHintTxt);

            _drawerCard.Child = root;
            _drawerWin.Content = _drawerCard;
            SyncDrawerParamTexts();
        }

        private static Border MakeDrawerChip(string text, bool isPrimary, out TextBlock txtOut, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(isPrimary ? 0 : 1),
                Padding = new Thickness(6, 5, 6, 5),
                Cursor = Cursors.Hand,
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 10.8,
                FontWeight = isPrimary ? FontWeights.Bold : FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            b.Child = tb;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onClick != null) onClick(); };
            txtOut = tb;
            return b;
        }

        private void CycleFps()
        {
            int[] arr = new int[] { 5, 10, 15, 24 };
            int idx = Array.IndexOf(arr, ScreenRecorder.Options.Fps);
            ScreenRecorder.Options.Fps = arr[(idx + 1) % arr.Length];
            ScreenRecorder.NotifyOptionsChanged();
            SyncDrawerParamTexts();
        }

        private void CycleQuality()
        {
            long[] arr = new long[] { 60L, 76L, 90L };
            int idx = Array.IndexOf(arr, ScreenRecorder.Options.Quality);
            ScreenRecorder.Options.Quality = arr[(idx + 1) % arr.Length];
            ScreenRecorder.NotifyOptionsChanged();
            SyncDrawerParamTexts();
        }

        private void CycleScale()
        {
            int[] arr = new int[] { 1280, 1600, 0 };
            int idx = Array.IndexOf(arr, ScreenRecorder.Options.MaxWidth);
            ScreenRecorder.Options.MaxWidth = arr[(idx + 1) % arr.Length];
            ScreenRecorder.NotifyOptionsChanged();
            SyncDrawerParamTexts();
        }

        private void SyncDrawerParamTexts()
        {
            ScreenRecordOptions opt = ScreenRecorder.Options;
            if (_drawerFpsTxt != null) _drawerFpsTxt.Text = opt.Fps + " fps";
            if (_drawerQualTxt != null)
                _drawerQualTxt.Text = opt.Quality <= 62 ? "省流 60" : (opt.Quality >= 88 ? "高清 90" : "标准 76");
            if (_drawerScaleTxt != null)
                _drawerScaleTxt.Text = opt.MaxWidth == 0 ? "原始画幅" : (opt.MaxWidth + "p");
        }

        public void SetPreviewMode(bool preview)
        {
            _isPreviewMode = preview;
            if (preview) _hoverTimer.Stop();
            else _hoverTimer.Start();
        }

        private void TouchActivity()
        {
            _lastActivityUtc = DateTime.UtcNow;
        }

        private void UpdateDockSideFromPosition()
        {
            try
            {
                Rect wa = SystemParameters.WorkArea;
                double cx = Left + ActualWidth / 2.0;
                _dockRight = cx >= (wa.Left + wa.Width / 2.0);
            }
            catch { }
        }

        public void DockToEdge()
        {
            if (_isDocked) return;
            SetDrawerOpen(false);
            UpdateDockSideFromPosition();
            _isDocked = true;

            _labelText.Visibility = Visibility.Collapsed;
            _gripDivider.Visibility = Visibility.Collapsed;
            _gripZone.Visibility = Visibility.Collapsed;
            _expandBtn.Visibility = Visibility.Collapsed;

            _boostZone.Padding = new Thickness(0);
            _pill.Padding = new Thickness(0);
            _pill.Width = 40;
            Width = DockedWidth;

            Rect wa = SystemParameters.WorkArea;
            double top = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - Height - 4, Top));
            Top = top;
            Left = _dockRight ? (wa.Right - 46) : (wa.Left - 10);
            _pill.ToolTip = "云霄加速球 · 移入自动展开（双击开主面板 / 单击加速）";
            AnimateGlow(8, 0.24, 240);
        }

        public void ExpandFromEdge()
        {
            TouchActivity();
            if (!_isDocked) return;
            _isDocked = false;

            _labelText.Visibility = Visibility.Visible;
            _gripDivider.Visibility = Visibility.Visible;
            _gripZone.Visibility = Visibility.Visible;
            _expandBtn.Visibility = Visibility.Visible;

            _boostZone.Padding = new Thickness(0, 0, 4, 0);
            _pill.Padding = new Thickness(6, 4, 6, 4);
            _pill.Width = double.NaN;
            Width = ExpandedWidth;

            Rect wa = SystemParameters.WorkArea;
            double top = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - Height - 4, Top));
            Top = top;
            Left = _dockRight ? (wa.Right - ExpandedWidth - 6) : (wa.Left + 6);
            _pill.ToolTip = null;
            BouncePill();
            AnimateGlow(14, 0.40, 180);
        }

        private static bool IsScreenPointInsideElement(System.Drawing.Point screenPt, FrameworkElement el, double pad)
        {
            if (el == null || !el.IsVisible) return false;
            try
            {
                if (PresentationSource.FromVisual(el) == null) return false;
                System.Windows.Point local = el.PointFromScreen(new System.Windows.Point(screenPt.X, screenPt.Y));
                return local.X >= -pad && local.X <= el.ActualWidth + pad &&
                       local.Y >= -pad && local.Y <= el.ActualHeight + pad;
            }
            catch { return false; }
        }

        private void OnHoverMonitorTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isPreviewMode) return;
            System.Drawing.Point mp = System.Windows.Forms.Control.MousePosition;
            bool overPill = IsScreenPointInsideElement(mp, _pill, 4);
            bool overExpand = !_isDocked && IsScreenPointInsideElement(mp, _expandBtn, 10);
            bool overDrawer = _drawerOpen && IsScreenPointInsideElement(mp, _drawerCard, 10);
            bool ctxOpen = _pill.ContextMenu != null && _pill.ContextMenu.IsOpen;

            if (overPill || overExpand || overDrawer || _mouseDown || _isBoosting || ScreenRecorder.IsRecording || ctxOpen)
            {
                TouchActivity();
                if (_isDocked && (overPill || overDrawer || _drawerOpen || _isBoosting || ScreenRecorder.IsRecording))
                {
                    ExpandFromEdge();
                }
            }

            if (_drawerOpen)
            {
                if (overExpand || overDrawer || ctxOpen)
                {
                    _drawerLeaveUtc = DateTime.MinValue;
                }
                else
                {
                    if (_drawerLeaveUtc == DateTime.MinValue) _drawerLeaveUtc = DateTime.UtcNow;
                    else if ((DateTime.UtcNow - _drawerLeaveUtc).TotalMilliseconds >= 420)
                    {
                        SetDrawerOpen(false);
                    }
                }
            }
            else if (!_isDocked && !_mouseDown && !_isBoosting && !ScreenRecorder.IsRecording && !ctxOpen)
            {
                if ((DateTime.UtcNow - _lastActivityUtc).TotalSeconds >= 2.8)
                {
                    DockToEdge();
                }
            }
        }

        public void ToggleDrawer()
        {
            SetDrawerOpen(!_drawerOpen);
        }

        public void SetDrawerOpen(bool open)
        {
            _drawerOpen = open;
            _drawerLeaveUtc = DateTime.MinValue;
            if (_expandTxt != null) _expandTxt.Text = open ? "▼" : "▲";
            if (_drawerWin == null) return;
            if (open)
            {
                ExpandFromEdge();
                SyncDrawerParamTexts();
                _drawerWin.Show();
                PositionDrawer();
            }
            else
            {
                _drawerWin.Hide();
            }
        }

        private void PositionDrawer()
        {
            if (!_drawerOpen || _drawerWin == null) return;
            try
            {
                _drawerWin.UpdateLayout();
                Rect wa = SystemParameters.WorkArea;
                double dw = _drawerWin.ActualWidth > 40 ? _drawerWin.ActualWidth : 248;
                double dh = _drawerWin.ActualHeight > 40 ? _drawerWin.ActualHeight : 155;
                double left = Left + Width - dw;
                if (left < wa.Left + 6) left = wa.Left + 6;
                if (left + dw > wa.Right - 6) left = wa.Right - dw - 6;
                double top = Top - dh + 10;
                if (top < wa.Top + 6) top = Top + Height - 10;
                _drawerWin.Left = left;
                _drawerWin.Top = top;
            }
            catch { }
        }

        public void ApplyTheme(string themeId, string fontKey, string customColor)
        {
            // Keep compact floating pill gauge high-contrast against its pill surface regardless of page custom text colors
            ThemeManager.Apply(Resources, themeId, fontKey, "");
            ApplyPalette(ThemeManager.GetPalette(themeId));
        }

        public void ApplyPalette(ThemeManager.Palette pal)
        {
            if (pal == null) return;
            _pal = pal;
            _pill.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(245, pal.Surface.R, pal.Surface.G, pal.Surface.B));
            if (!ScreenRecorder.IsRecording)
            {
                _pill.BorderBrush = new SolidColorBrush(pal.BorderStrong);
                _pillGlow.Color = pal.Accent;
                _labelText.Foreground = new SolidColorBrush(pal.TextStrong);
            }
            _gripDivider.Background = new SolidColorBrush(pal.BorderStrong);
            _expandBtn.Background = new SolidColorBrush(pal.Surface2);
            _expandBtn.BorderBrush = new SolidColorBrush(pal.Border);
            _expandTxt.Foreground = new SolidColorBrush(pal.Accent);

            if (_drawerCard != null)
            {
                _drawerCard.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(250, pal.Surface.R, pal.Surface.G, pal.Surface.B));
                _drawerCard.BorderBrush = new SolidColorBrush(pal.BorderStrong);
                _drawerTitleTxt.Foreground = new SolidColorBrush(pal.TextStrong);
                _drawerHintTxt.Foreground = new SolidColorBrush(pal.Muted);

                System.Windows.Media.LinearGradientBrush priBg = new System.Windows.Media.LinearGradientBrush(pal.PrimaryGradA, pal.PrimaryGradB, 0);
                priBg.Freeze();
                _drawerRegionBtn.Background = priBg;
                _drawerRegionTxt.Foreground = new SolidColorBrush(pal.PrimaryFg);

                Border[] secBtns = new Border[] { _drawerFullBtn, _drawerFpsBtn, _drawerQualBtn, _drawerScaleBtn, _drawerPanelBtn, _drawerCloseBtn };
                TextBlock[] secTxts = new TextBlock[] { _drawerFullTxt, _drawerFpsTxt, _drawerQualTxt, _drawerScaleTxt, _drawerPanelTxt };
                for (int i = 0; i < secBtns.Length; i++)
                {
                    if (secBtns[i] == null) continue;
                    secBtns[i].Background = new SolidColorBrush(pal.Surface2);
                    secBtns[i].BorderBrush = new SolidColorBrush(pal.Border);
                }
                for (int i = 0; i < secTxts.Length; i++)
                {
                    if (secTxts[i] != null) secTxts[i].Foreground = new SolidColorBrush(pal.TextStrong);
                }
                if (_drawerShotBtn != null)
                {
                    _drawerShotBtn.Background = new SolidColorBrush(pal.AccentSoft);
                    _drawerShotBtn.BorderBrush = new SolidColorBrush(pal.BorderStrong);
                    if (_drawerShotTxt != null) _drawerShotTxt.Foreground = new SolidColorBrush(pal.Accent);
                }
                TextBlock closeTb = _drawerCloseBtn.Child as TextBlock;
                if (closeTb != null) closeTb.Foreground = new SolidColorBrush(pal.Muted);
            }
        }

        private static void AnimateScale(ScaleTransform st, double target, int ms)
        {
            Duration d = new Duration(TimeSpan.FromMilliseconds(ms));
            DoubleAnimation ax = new DoubleAnimation(target, d) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            DoubleAnimation ay = new DoubleAnimation(target, d) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void BouncePill()
        {
            DoubleAnimationUsingKeyFrames kf = new DoubleAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromMilliseconds(360)) };
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromPercent(0.35)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(0.97, KeyTime.FromPercent(0.70)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.0)));
            _pillScale.BeginAnimation(ScaleTransform.ScaleXProperty, kf);
            _pillScale.BeginAnimation(ScaleTransform.ScaleYProperty, kf);
        }

        private void AnimateGlow(double blur, double opacity, int ms)
        {
            Duration d = new Duration(TimeSpan.FromMilliseconds(ms));
            _pillGlow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(blur, d));
            _pillGlow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(opacity, d));
        }

        public void UpdateMetrics(double ramPercent)
        {
            if (!IsVisible) return;
            _ramRing.SetValue(ramPercent, string.Format("{0:F0}", ramPercent), "", false);
        }

        public void SetSpinning(bool spinning)
        {
            _ramRing.SetSpinning(spinning);
            if (spinning)
            {
                BouncePill();
                AnimateGlow(18, 0.80, 200);
                if (!ScreenRecorder.IsRecording) _labelText.Text = "加速中";
            }
            else
            {
                AnimateGlow(10, 0.28, 300);
                if (!ScreenRecorder.IsRecording && _labelText.Text == "加速中") _labelText.Text = "加速";
            }
        }

        private void TriggerScreenshotWithFx()
        {
            TouchActivity();
            ExpandFromEdge();
            BouncePill();
            if (_pal != null) _pill.BorderBrush = new SolidColorBrush(_pal.Accent);
            AnimateGlow(20, 0.88, 150);
            if (!ScreenRecorder.IsRecording) _labelText.Text = "截图中";

            DispatcherTimer launch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            launch.Tick += (s, e) =>
            {
                launch.Stop();
                Opacity = 0.0;
                string savedPath, msg;
                bool ok = ToolboxManager.CaptureRegionScreenshot(this, out savedPath, out msg);
                Opacity = 1.0;
                TouchActivity();
                BouncePill();
                if (!ScreenRecorder.IsRecording)
                {
                    _labelText.Text = ok ? "已截图" : "已取消";
                    if (_pal != null) _labelText.Foreground = new SolidColorBrush(ok ? _pal.Good : _pal.Muted);
                    _resetLabelTimer.Stop();
                    _resetLabelTimer.Start();
                }
            };
            launch.Start();
        }

        private void TriggerBoost()
        {
            TouchActivity();
            ExpandFromEdge();
            _isBoosting = true;
            _resetLabelTimer.Stop();
            _labelText.Text = "加速中";
            if (_pal != null) _labelText.Foreground = new SolidColorBrush(_pal.Accent);
            _ramRing.SetSpinning(true);
            BouncePill();
            AnimateGlow(20, 0.85, 220);

            DateTime start = DateTime.UtcNow;
            Task.Factory.StartNew(() =>
            {
                long freed = Win32.OptimizeSystemMemory();
                double ms = (DateTime.UtcNow - start).TotalMilliseconds;
                if (ms < 1200) Thread.Sleep((int)(1200 - ms));
                return freed;
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _isBoosting = false;
                    TouchActivity();
                    _ramRing.SetSpinning(false);
                    BouncePill();
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        _labelText.Text = "已释" + (t.Result / 1048576.0).ToString("F0") + "M";
                        if (_pal != null)
                        {
                            _labelText.Foreground = new SolidColorBrush(_pal.Good);
                            _pill.BorderBrush = new SolidColorBrush(_pal.Good);
                            _pillGlow.Color = _pal.Good;
                        }
                        AnimateGlow(16, 0.65, 200);
                        _resetLabelTimer.Stop();
                        _resetLabelTimer.Start();
                    }
                    else
                    {
                        _labelText.Text = "加速";
                    }
                }));
            });
        }
    }
}
