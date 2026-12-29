using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace YxPcButler
{
    public class DefenderScanResultDto
    {
        public bool Ok { get; set; }
        public bool ThreatsFound { get; set; }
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
            "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "ApplicationFrameHost"
        };

        public int BlockedCount { get { return _blockedCount; } }
        public bool IsDefenderScanning { get { return _isScanningDefender; } }
        public event Action<PopupLogDto> PopupBlocked;

        public ProtectionManager(AppConfig cfg)
        {
            _cfg = cfg;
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
            string pf = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
            if (File.Exists(pf)) return pf;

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
            return "";
        }

        public Task<DefenderScanResultDto> RunDefenderScanAsync(bool fullScan, CancellationToken ct)
        {
            return Task.Factory.StartNew<DefenderScanResultDto>(() =>
            {
                DefenderScanResultDto res = new DefenderScanResultDto();
                string exe = FindMpCmdRun();
                if (string.IsNullOrEmpty(exe))
                {
                    res.Ok = false;
                    res.Summary = "未检测到 Windows Defender 命令行组件 (MpCmdRun.exe)，可点击打开安全中心。";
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
                            res.Summary = "检测到潜在威胁！请立即打开 Windows 安全中心处理。";
                        }
                        else
                        {
                            res.Ok = false;
                            res.Summary = "查杀返回代码 " + p.ExitCode + "，可尝试打开 Windows 安全中心手动扫描。";
                        }
                    }
                }
                catch (Exception ex)
                {
                    res.Ok = false;
                    res.Summary = "查杀启动失败: " + ex.Message;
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
        public static bool RunBuiltinTool(string toolId, out string message)
        {
            string id = (toolId ?? "").Trim().ToLowerInvariant();
            message = "";
            try
            {
                switch (id)
                {
                    case "screenshot":
                        Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
                        message = "已呼出系统截图工具。";
                        return true;
                    case "calc":
                        Process.Start(new ProcessStartInfo("calc.exe") { UseShellExecute = true });
                        message = "已打开计算器。";
                        return true;
                    case "notepad":
                        Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
                        message = "已打开记事本。";
                        return true;
                    case "paint":
                        Process.Start(new ProcessStartInfo("mspaint.exe") { UseShellExecute = true });
                        message = "已打开画图工具。";
                        return true;
                    case "record":
                        Win32.PressKeyCombo(Win32.VK_LWIN, Win32.VK_G);
                        message = "已发送 Win+G 呼出屏幕录屏面板。";
                        return true;
                    case "magnifier":
                        Process.Start(new ProcessStartInfo("magnify.exe") { UseShellExecute = true });
                        message = "已打开放大镜。";
                        return true;
                    case "resmon":
                        Process.Start(new ProcessStartInfo("resmon.exe") { UseShellExecute = true });
                        message = "已打开资源监视器。";
                        return true;
                    case "devmgmt":
                        Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true });
                        message = "已打开设备管理器。";
                        return true;
                    case "storage_sense":
                        Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true });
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
    /// Microsoft PC Manager style compact floating desktop boost pill widget.
    /// </summary>
    public class FloatingWidgetWindow : Window
    {
        private readonly MainWindow _mainWin;
        private readonly RingGaugeControl _ramRing = new RingGaugeControl(28, 3.5, 8.5);
        private readonly TextBlock _labelText = new TextBlock();
        private readonly DispatcherTimer _resetLabelTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        private Point _dragStart;
        private bool _wasDragged;

        public event Action HideRequested;

        public FloatingWidgetWindow(MainWindow mainWin)
        {
            _mainWin = mainWin;
            Width = 128;
            Height = 40;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;

            Rect wa = SystemParameters.WorkArea;
            Left = Math.Max(wa.Left + 8, wa.Right - Width - 18);
            Top = Math.Max(wa.Top + 8, wa.Bottom - Height - 64);

            Border pill = new Border
            {
                CornerRadius = new CornerRadius(20),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0, 143, 160)),
                Padding = new Thickness(6, 4, 8, 4),
                Cursor = Cursors.Hand,
                ToolTip = "点击加速内存 · 双击打开主面板 · 可拖动",
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(_ramRing);

            _labelText.Text = "加速";
            _labelText.FontSize = 12;
            _labelText.FontWeight = FontWeights.Bold;
            _labelText.Foreground = new SolidColorBrush(Color.FromRgb(8, 27, 34));
            _labelText.Margin = new Thickness(6, 0, 6, 0);
            _labelText.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(_labelText);

            Border shotBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromRgb(227, 244, 246)),
                ToolTip = "快捷截图",
            };
            TextBlock shotTxt = new TextBlock
            {
                Text = "✂",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0, 143, 160)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            shotBtn.Child = shotTxt;
            shotBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                string dummy;
                ToolboxManager.RunBuiltinTool("screenshot", out dummy);
            };
            row.Children.Add(shotBtn);

            pill.Child = row;
            Content = pill;

            ContextMenu cm = new ContextMenu();
            MenuItem mOpen = new MenuItem { Header = "打开主面板" };
            mOpen.Click += (s, e) => _mainWin.ShowPanel();
            MenuItem mBoost = new MenuItem { Header = "一键加速内存" };
            mBoost.Click += (s, e) => TriggerBoost();
            MenuItem mShot = new MenuItem { Header = "系统截图" };
            mShot.Click += (s, e) => { string d; ToolboxManager.RunBuiltinTool("screenshot", out d); };
            MenuItem mHide = new MenuItem { Header = "隐藏悬浮球" };
            mHide.Click += (s, e) => { Action h = HideRequested; if (h != null) h(); };
            cm.Items.Add(mOpen);
            cm.Items.Add(mBoost);
            cm.Items.Add(mShot);
            cm.Items.Add(new Separator());
            cm.Items.Add(mHide);
            pill.ContextMenu = cm;

            pill.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                {
                    _mainWin.ShowPanel();
                    return;
                }
                _dragStart = e.GetPosition(this);
                _wasDragged = false;
                try { DragMove(); } catch { }
                Point endPt = Mouse.GetPosition(this);
                if (Math.Abs(endPt.X - _dragStart.X) > 3 || Math.Abs(endPt.Y - _dragStart.Y) > 3)
                    _wasDragged = true;
            };
            pill.MouseLeftButtonUp += (s, e) =>
            {
                if (!_wasDragged) TriggerBoost();
            };

            _resetLabelTimer.Tick += (s, e) =>
            {
                _resetLabelTimer.Stop();
                _labelText.Text = "加速";
            };
        }

        public void ApplyPalette(ThemeManager.Palette pal)
        {
            if (pal == null) return;
            Border pill = Content as Border;
            if (pill != null)
            {
                pill.Background = new SolidColorBrush(Color.FromArgb(245, pal.Surface.R, pal.Surface.G, pal.Surface.B));
                pill.BorderBrush = new SolidColorBrush(pal.BorderStrong);
                _labelText.Foreground = new SolidColorBrush(pal.TextStrong);
            }
        }

        public void UpdateMetrics(double ramPercent)
        {
            if (!IsVisible) return;
            _ramRing.SetValue(ramPercent, string.Format("{0:F0}", ramPercent), "", false);
        }

        private void TriggerBoost()
        {
            _labelText.Text = "优化中";
            Task.Factory.StartNew(() => Win32.OptimizeSystemMemory()).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        _labelText.Text = "已释" + (t.Result / 1048576.0).ToString("F0") + "M";
                        _resetLabelTimer.Stop();
                        _resetLabelTimer.Start();
                    }
                }));
            });
        }
    }
}
