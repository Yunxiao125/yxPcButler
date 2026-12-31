using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace YxPcButler
{
    public class DriveInfoDto
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public long UsedBytes { get; set; }
        public double UsedPercent { get; set; }

        public DriveInfoDto()
        {
            Name = "";
            Label = "";
        }
    }

    public class TelemetrySnapshot
    {
        public long Timestamp { get; set; }
        public string HostName { get; set; }
        public string CpuName { get; set; }
        public int CpuCores { get; set; }
        public double CpuPercent { get; set; }
        public string GpuName { get; set; }
        public double GpuPercent { get; set; }
        public bool GpuAvailable { get; set; }
        public ulong RamTotalBytes { get; set; }
        public ulong RamUsedBytes { get; set; }
        public double RamPercent { get; set; }
        public double NetDownBytesPerSec { get; set; }
        public double NetUpBytesPerSec { get; set; }
        public double DiskReadBytesPerSec { get; set; }
        public double DiskWriteBytesPerSec { get; set; }
        public ulong UptimeSeconds { get; set; }
        public int BatteryPercent { get; set; }
        public bool HasBattery { get; set; }
        public bool IsCharging { get; set; }
        public double BatteryHealthPercent { get; set; }
        public int BatteryDesignMWh { get; set; }
        public int BatteryFullMWh { get; set; }
        public int BatteryCycleCount { get; set; }
        public string BatteryManufacturer { get; set; }
        public string BatteryChemistry { get; set; }
        public int BatteryVoltageMv { get; set; }
        public int BatteryRateMw { get; set; }
        public int MasterVolume { get; set; }
        public bool IsMuted { get; set; }
        public long SelfMemBytes { get; set; }
        public long TempJunkBytes { get; set; }
        public int RunningAppCount { get; set; }
        public int ProcessCount { get; set; }
        public int EnabledStartupCount { get; set; }
        public int TotalStartupCount { get; set; }
        public int InstalledAppCount { get; set; }
        public int PopupBlockedCount { get; set; }
        public List<DriveInfoDto> Drives { get; set; }
        public double[] CpuHistory { get; set; }
        public double[] RamHistory { get; set; }
        public double[] GpuHistory { get; set; }
        public double[] NetDownHistoryKB { get; set; }
        public double[] NetUpHistoryKB { get; set; }

        public TelemetrySnapshot()
        {
            HostName = Environment.MachineName;
            CpuName = "";
            GpuName = "";
            BatteryManufacturer = "";
            BatteryChemistry = "";
            Drives = new List<DriveInfoDto>();
            CpuHistory = new double[0];
            RamHistory = new double[0];
            GpuHistory = new double[0];
            NetDownHistoryKB = new double[0];
            NetUpHistoryKB = new double[0];
        }
    }

    public class HealthIssueDto
    {
        public string Category { get; set; }
        public string Severity { get; set; } // good | warn | bad
        public string Title { get; set; }
        public string Detail { get; set; }

        public HealthIssueDto()
        {
            Category = "";
            Severity = "good";
            Title = "";
            Detail = "";
        }
    }

    public class HealthReportDto
    {
        public int Score { get; set; }
        public string Grade { get; set; }
        public long CheckedAt { get; set; }
        public double RamPercent { get; set; }
        public long ReclaimableJunkBytes { get; set; }
        public int StartupCount { get; set; }
        public int ProcessCount { get; set; }
        public List<HealthIssueDto> Issues { get; set; }
        public List<string> HighMemProcesses { get; set; }

        public HealthReportDto()
        {
            Grade = "优秀";
            Issues = new List<HealthIssueDto>();
            HighMemProcesses = new List<string>();
        }
    }

    public class TelemetryEngine : IDisposable
    {
        private const int HistoryLen = 60;
        private readonly object _lock = new object();
        private readonly double[] _cpuHist = new double[HistoryLen];
        private readonly double[] _ramHist = new double[HistoryLen];
        private readonly double[] _gpuHist = new double[HistoryLen];
        private readonly double[] _netDownHist = new double[HistoryLen];
        private readonly double[] _netUpHist = new double[HistoryLen];
        private int _histCount = 0;

        private readonly string _cpuName;
        private readonly int _cpuCores;
        private readonly string _gpuName;
        private volatile bool _disposed;
        private double _cachedGpuPct;
        private bool _gpuAvailable;
        private static readonly object _pidGpuLock = new object();
        private static Dictionary<int, double> _latestPidGpu = new Dictionary<int, double>();
        private System.Threading.Timer _timer;

        public static double GetPidGpuPercent(int pid)
        {
            lock (_pidGpuLock)
            {
                double v;
                return _latestPidGpu.TryGetValue(pid, out v) ? v : 0.0;
            }
        }
        private bool _hasPrevCpu;
        private ulong _prevIdle, _prevKernel, _prevUser;
        private bool _hasPrevNet;
        private long _prevRx, _prevTx;
        private long _prevNetTick;
        private PerformanceCounter _diskReadCounter;
        private PerformanceCounter _diskWriteCounter;
        private bool _diskCounterAttempted;
        private int _driveRefreshTick;
        private int _metaRefreshTick;
        private long _cachedTempBytes;
        private int _cachedEnabledStartups;
        private int _cachedTotalStartups;
        private int _cachedRunningApps;
        private int _cachedProcCount;
        private int _cachedInstalledApps;
        private bool _metaRefreshing;
        private bool _batteryRefreshing;
        private bool _batteryXmlQueried;
        private int _batDesignMWh;
        private int _batFullMWh;
        private int _batCycles;
        private string _batMfg = "";
        private string _batChem = "";
        private int _batVoltageMv;
        private int _batRateMw;
        private double _batHealthPct;
        private AppConfig _cfg;
        private ProtectionManager _protection;
        private DateTime _lastSmartBoostAt = DateTime.MinValue;
        private List<DriveInfoDto> _cachedDrives = new List<DriveInfoDto>();
        private TelemetrySnapshot _latest;

        public event Action<TelemetrySnapshot> Updated;
        public event Action<long, long> SmartBoostTriggered;

        public void AttachServices(AppConfig cfg, ProtectionManager protection)
        {
            _cfg = cfg;
            _protection = protection;
        }

        public TelemetryEngine()
        {
            _cpuCores = Environment.ProcessorCount;
            _cpuName = ReadCpuName();
            _gpuName = ReadGpuName();
            _cachedDrives = ReadDrives();
            _latest = new TelemetrySnapshot
            {
                CpuName = _cpuName,
                CpuCores = _cpuCores,
                GpuName = _gpuName,
                Drives = _cachedDrives,
            };
            SampleCpu();
            SampleNet();
            _latest = CollectSnapshot();
        }

        public void Start()
        {
            if (_timer != null) return;
            _disposed = false;
            _timer = new System.Threading.Timer(OnTick, null, 1000, 1000);
            Task.Factory.StartNew(InitDiskCountersSafe);
            Task.Factory.StartNew(GpuSampleLoop, TaskCreationOptions.LongRunning);
            TriggerMetaRefresh();
        }

        public void TriggerMetaRefresh()
        {
            if (_metaRefreshing) return;
            _metaRefreshing = true;
            Task.Factory.StartNew(() =>
            {
                try
                {
                    SystemButler tmpButler = new SystemButler();
                    long tempBytes = tmpButler.QuickEstimateJunkBytes();
                    List<StartupItemDto> st = tmpButler.GetStartupItems();
                    int stEn = 0;
                    for (int i = 0; i < st.Count; i++) if (st[i].Enabled) stEn++;
                    List<ProcessItemDto> procs = tmpButler.GetProcessesLightCounts();
                    int apps = 0;
                    for (int i = 0; i < procs.Count; i++) if (procs[i].Category == "应用") apps++;
                    List<InstalledAppDto> installed = tmpButler.GetInstalledApps();

                    _cachedTempBytes = tempBytes;
                    _cachedTotalStartups = st.Count;
                    _cachedEnabledStartups = stEn;
                    _cachedProcCount = procs.Count;
                    _cachedRunningApps = apps;
                    _cachedInstalledApps = installed.Count;
                }
                catch { }
                finally
                {
                    _metaRefreshing = false;
                    Win32.TrimSelfMemory();
                }
            });
            TriggerBatteryHealthRefresh(false);
        }

        public void TriggerBatteryHealthRefresh(bool forceXmlReport)
        {
            if (_batteryRefreshing) return;
            _batteryRefreshing = true;
            Task.Factory.StartNew(() =>
            {
                try
                {
                    Win32.BatteryHwInfo hw;
                    int design = 0, full = 0, cyc = _batCycles;
                    string chem = _batChem, mfg = _batMfg;
                    int volt = 0, rate = 0;

                    if (Win32.ReadHardwareBatteryInfo(out hw) && hw.Found)
                    {
                        design = hw.DesignCapacityMWh;
                        full = hw.FullChargedCapacityMWh;
                        if (hw.CycleCount > 0) cyc = hw.CycleCount;
                        if (!string.IsNullOrEmpty(hw.Chemistry)) chem = hw.Chemistry;
                        volt = hw.VoltageMv;
                        rate = hw.RateMw;
                    }

                    bool hasSysBat = (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0;
                    if (hasSysBat && (forceXmlReport || (!_batteryXmlQueried && (cyc <= 0 || design <= 0 || string.IsNullOrEmpty(mfg)))))
                    {
                        _batteryXmlQueried = true;
                        string xmlTmp = Path.Combine(Path.GetTempPath(), "yx_bat_" + Process.GetCurrentProcess().Id + ".xml");
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", "/batteryreport /xml /output \"" + xmlTmp + "\"")
                            {
                                CreateNoWindow = true,
                                UseShellExecute = false,
                            };
                            using (Process p = Process.Start(psi))
                            {
                                if (p != null) p.WaitForExit(4500);
                            }
                            if (File.Exists(xmlTmp))
                            {
                                System.Xml.XmlDocument doc = new System.Xml.XmlDocument();
                                doc.Load(xmlTmp);
                                System.Xml.XmlNodeList bats = doc.GetElementsByTagName("Battery");
                                int xmlDesign = 0, xmlFull = 0, xmlCyc = 0;
                                string xmlMfg = "", xmlChem = "";
                                for (int i = 0; i < bats.Count; i++)
                                {
                                    System.Xml.XmlNode bn = bats[i];
                                    int dc = ReadXmlInt(bn, "DesignCapacity");
                                    int fc = ReadXmlInt(bn, "FullChargeCapacity");
                                    int cc = ReadXmlInt(bn, "CycleCount");
                                    if (dc > 0) xmlDesign += dc;
                                    if (fc > 0) xmlFull += fc;
                                    if (cc > xmlCyc) xmlCyc = cc;
                                    if (string.IsNullOrEmpty(xmlMfg)) xmlMfg = ReadXmlStr(bn, "Manufacturer");
                                    if (string.IsNullOrEmpty(xmlChem)) xmlChem = ReadXmlStr(bn, "Chemistry");
                                }
                                if (design <= 0 && xmlDesign > 0) design = xmlDesign;
                                if (full <= 0 && xmlFull > 0) full = xmlFull;
                                if (xmlCyc > 0) cyc = xmlCyc;
                                if (!string.IsNullOrEmpty(xmlMfg)) mfg = xmlMfg;
                                if (!string.IsNullOrEmpty(xmlChem)) chem = xmlChem;
                            }
                        }
                        catch { }
                        finally { try { if (File.Exists(xmlTmp)) File.Delete(xmlTmp); } catch { } }
                    }

                    double health = (design > 0 && full > 0) ? Math.Round(Math.Min(100.0, (full * 100.0) / design), 1) : 0.0;
                    _batDesignMWh = design;
                    _batFullMWh = full;
                    _batCycles = cyc;
                    _batMfg = mfg ?? "";
                    _batChem = chem ?? "";
                    _batVoltageMv = volt;
                    _batRateMw = rate;
                    _batHealthPct = health;
                }
                catch { }
                finally { _batteryRefreshing = false; }
            });
        }

        private static int ReadXmlInt(System.Xml.XmlNode parent, string tagName)
        {
            if (parent == null) return 0;
            for (int i = 0; i < parent.ChildNodes.Count; i++)
            {
                System.Xml.XmlNode ch = parent.ChildNodes[i];
                if (string.Equals(ch.LocalName, tagName, StringComparison.OrdinalIgnoreCase))
                {
                    int val;
                    if (int.TryParse((ch.InnerText ?? "").Trim(), out val)) return val;
                }
            }
            return 0;
        }

        private static string ReadXmlStr(System.Xml.XmlNode parent, string tagName)
        {
            if (parent == null) return "";
            for (int i = 0; i < parent.ChildNodes.Count; i++)
            {
                System.Xml.XmlNode ch = parent.ChildNodes[i];
                if (string.Equals(ch.LocalName, tagName, StringComparison.OrdinalIgnoreCase))
                    return (ch.InnerText ?? "").Trim();
            }
            return "";
        }

        public static bool GenerateAndOpenBatteryReportHtml(out string message)
        {
            message = "";
            try
            {
                Directory.CreateDirectory(ConfigStore.DirPath);
                string outHtml = Path.Combine(ConfigStore.DirPath, "battery-report.html");
                ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", "/batteryreport /output \"" + outHtml + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(5000);
                }
                if (File.Exists(outHtml))
                {
                    Process.Start(new ProcessStartInfo(outHtml) { UseShellExecute = true });
                    message = "已生成并打开 Windows 电池健康报告。";
                    return true;
                }
                message = "未检测到系统电池（桌面电源或受策略限制）。";
                return false;
            }
            catch (Exception ex)
            {
                message = "生成电池报告失败: " + ex.Message;
                return false;
            }
        }

        public TelemetrySnapshot Latest
        {
            get
            {
                lock (_lock) { return _latest; }
            }
        }

        private void InitDiskCountersSafe()
        {
            if (_diskCounterAttempted) return;
            _diskCounterAttempted = true;
            try
            {
                PerformanceCounter r = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total", true);
                PerformanceCounter w = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total", true);
                r.NextValue();
                w.NextValue();
                lock (_lock)
                {
                    _diskReadCounter = r;
                    _diskWriteCounter = w;
                }
            }
            catch { }
        }

        private static string ReadCpuName()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\Description\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("ProcessorNameString");
                        if (val != null) return val.ToString().Trim();
                    }
                }
            }
            catch { }
            return "Windows x64 CPU";
        }

        private static string ReadGpuName()
        {
            try
            {
                string baseKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(baseKey))
                {
                    if (root == null) return "GPU";
                    string[] subs = root.GetSubKeyNames();
                    Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                    string fallback = "";
                    for (int i = 0; i < subs.Length; i++)
                    {
                        if (subs[i].Length != 4) continue;
                        try
                        {
                            using (RegistryKey sk = root.OpenSubKey(subs[i]))
                            {
                                if (sk == null) continue;
                                string desc = Convert.ToString(sk.GetValue("DriverDesc") ?? "").Trim();
                                if (string.IsNullOrEmpty(desc)) continue;
                                if (string.IsNullOrEmpty(fallback)) fallback = desc;
                                string dl = desc.ToLowerInvariant();
                                if (dl.Contains("virtual") || dl.Contains("idd") || dl.Contains("oray") ||
                                    dl.Contains("gameviewer") || dl.Contains("indirect") || dl.Contains("basic display"))
                                    continue;
                                return desc;
                            }
                        }
                        catch { }
                    }
                    if (!string.IsNullOrEmpty(fallback)) return fallback;
                }
            }
            catch { }
            return "GPU";
        }

        private void GpuSampleLoop()
        {
            PerformanceCounterCategory cat = null;
            Dictionary<string, CounterSample> prev = new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase);
            try
            {
                cat = new PerformanceCounterCategory("GPU Engine");
                if (!PerformanceCounterCategory.CounterExists("Utilization Percentage", "GPU Engine")) return;
            }
            catch { return; }

            bool firstSample = true;
            while (!_disposed)
            {
                try
                {
                    InstanceDataCollectionCollection data = cat.ReadCategory();
                    InstanceDataCollection col = data["Utilization Percentage"];
                    if (col != null)
                    {
                        Dictionary<string, CounterSample> cur = new Dictionary<string, CounterSample>(col.Count, StringComparer.OrdinalIgnoreCase);
                        Dictionary<string, double> byEng = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                        Dictionary<int, Dictionary<string, double>> byPidEng = new Dictionary<int, Dictionary<string, double>>();
                        foreach (string instName in col.Keys)
                        {
                            InstanceData item = col[instName];
                            if (item == null) continue;
                            CounterSample s = item.Sample;
                            cur[instName] = s;
                            CounterSample ps;
                            if (prev.TryGetValue(instName, out ps))
                            {
                                float val = 0f;
                                try { val = CounterSample.Calculate(ps, s); } catch { val = 0f; }
                                if (val > 0.01f)
                                {
                                    int idx = instName.LastIndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
                                    string et = idx >= 0 ? instName.Substring(idx + 8) : "other";
                                    double sum;
                                    byEng.TryGetValue(et, out sum);
                                    byEng[et] = sum + val;

                                    if (instName.StartsWith("pid_", StringComparison.OrdinalIgnoreCase))
                                    {
                                        int u2 = instName.IndexOf('_', 4);
                                        if (u2 > 4)
                                        {
                                            int pidVal;
                                            if (int.TryParse(instName.Substring(4, u2 - 4), out pidVal))
                                            {
                                                Dictionary<string, double> pMap;
                                                if (!byPidEng.TryGetValue(pidVal, out pMap))
                                                {
                                                    pMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                                                    byPidEng[pidVal] = pMap;
                                                }
                                                double pSum;
                                                pMap.TryGetValue(et, out pSum);
                                                pMap[et] = pSum + val;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        if (prev.Count > 0)
                        {
                            double maxEng = 0;
                            foreach (KeyValuePair<string, double> kv in byEng)
                                if (kv.Value > maxEng) maxEng = kv.Value;
                            double clamped = Math.Round(Math.Max(0, Math.Min(100, maxEng)), 1);

                            Dictionary<int, double> pidSnap = new Dictionary<int, double>(byPidEng.Count);
                            foreach (KeyValuePair<int, Dictionary<string, double>> pkv in byPidEng)
                            {
                                double pm = 0;
                                foreach (KeyValuePair<string, double> ekv in pkv.Value)
                                    if (ekv.Value > pm) pm = ekv.Value;
                                pidSnap[pkv.Key] = Math.Round(Math.Max(0, Math.Min(100, pm)), 1);
                            }

                            lock (_lock)
                            {
                                _cachedGpuPct = clamped;
                                _gpuAvailable = true;
                            }
                            lock (_pidGpuLock)
                            {
                                _latestPidGpu = pidSnap;
                            }
                            firstSample = false;
                        }
                        prev = cur;
                    }
                }
                catch { }
                int ticks = firstSample ? 4 : 18;
                for (int i = 0; i < ticks && !_disposed; i++) Thread.Sleep(100);
            }
        }

        private void OnTick(object state)
        {
            try
            {
                TelemetrySnapshot snap = CollectSnapshot();
                lock (_lock) { _latest = snap; }
                Action<TelemetrySnapshot> handler = Updated;
                if (handler != null) handler(snap);

                // Automatic Smart Boost (5-minute cooldown)
                if (_cfg != null && _cfg.SmartBoostEnabled && (DateTime.UtcNow - _lastSmartBoostAt).TotalMinutes >= 5.0)
                {
                    bool highRam = snap.RamPercent >= _cfg.SmartBoostRamThreshold;
                    bool highTemp = snap.TempJunkBytes >= 1024L * 1024L * 1024L;
                    if (highRam || highTemp)
                    {
                        _lastSmartBoostAt = DateTime.UtcNow;
                        Task.Factory.StartNew(() =>
                        {
                            try
                            {
                                long freedJunk = 0;
                                if (highTemp)
                                {
                                    SystemButler sb = new SystemButler();
                                    JunkCleanResultDto cr = sb.CleanJunkAsync(new string[] { "temp" }).Result;
                                    freedJunk = cr.FreedBytes;
                                }
                                long freedRam = Win32.OptimizeSystemMemory();
                                TriggerMetaRefresh();
                                Action<long, long> sh = SmartBoostTriggered;
                                if (sh != null) sh(freedRam, freedJunk);
                            }
                            catch { }
                        });
                    }
                }
            }
            catch { }
        }

        private double SampleCpu()
        {
            Win32.FILETIME idleFt, kernelFt, userFt;
            if (!Win32.GetSystemTimes(out idleFt, out kernelFt, out userFt)) return 0;
            ulong idle = idleFt.ToUInt64();
            ulong kernel = kernelFt.ToUInt64();
            ulong user = userFt.ToUInt64();

            if (!_hasPrevCpu)
            {
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasPrevCpu = true;
                return 0;
            }

            ulong dIdle = idle - _prevIdle;
            ulong dKernel = kernel - _prevKernel;
            ulong dUser = user - _prevUser;
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;

            ulong total = dKernel + dUser;
            if (total == 0) return 0;
            double busy = total > dIdle ? (double)(total - dIdle) : 0;
            double pct = (busy * 100.0) / total;
            return Math.Max(0, Math.Min(100, Math.Round(pct, 1)));
        }

        private void SampleNet(out double downBps, out double upBps)
        {
            downBps = 0;
            upBps = 0;
            long rx = 0;
            long tx = 0;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try
                    {
                        IPv4InterfaceStatistics st = nic.GetIPv4Statistics();
                        rx += st.BytesReceived;
                        tx += st.BytesSent;
                    }
                    catch { }
                }
            }
            catch { }

            long nowTick = Environment.TickCount;
            if (!_hasPrevNet)
            {
                _prevRx = rx;
                _prevTx = tx;
                _prevNetTick = nowTick;
                _hasPrevNet = true;
                return;
            }

            int elapsedMs = unchecked((int)(nowTick - _prevNetTick));
            double sec = elapsedMs / 1000.0;
            if (sec > 0.2)
            {
                long drx = rx - _prevRx;
                long dtx = tx - _prevTx;
                if (drx >= 0) downBps = drx / sec;
                if (dtx >= 0) upBps = dtx / sec;
            }
            _prevRx = rx;
            _prevTx = tx;
            _prevNetTick = nowTick;
        }

        private void SampleNet()
        {
            double d, u;
            SampleNet(out d, out u);
        }

        private List<DriveInfoDto> ReadDrives()
        {
            List<DriveInfoDto> list = new List<DriveInfoDto>();
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo d = drives[i];
                    try
                    {
                        if (!d.IsReady) continue;
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        long total = d.TotalSize;
                        long free = d.AvailableFreeSpace;
                        long used = total - free;
                        double pct = total > 0 ? Math.Round((used * 100.0) / total, 1) : 0;
                        string lbl = "";
                        try { lbl = d.VolumeLabel ?? ""; } catch { }
                        list.Add(new DriveInfoDto
                        {
                            Name = d.Name,
                            Label = lbl,
                            TotalBytes = total,
                            FreeBytes = free,
                            UsedBytes = used,
                            UsedPercent = pct,
                        });
                    }
                    catch { }
                }
            }
            catch { }
            return list;
        }

        private TelemetrySnapshot CollectSnapshot()
        {
            double cpu = SampleCpu();
            Win32.MEMORYSTATUSEX mem = Win32.GetMemoryStatus();
            ulong ramTotal = mem.ullTotalPhys;
            ulong ramUsed = ramTotal > mem.ullAvailPhys ? (ramTotal - mem.ullAvailPhys) : 0;
            double ramPct = ramTotal > 0 ? Math.Round((ramUsed * 100.0) / ramTotal, 1) : mem.dwMemoryLoad;

            double netDown, netUp;
            SampleNet(out netDown, out netUp);

            double diskR = 0, diskW = 0;
            PerformanceCounter rc, wc;
            lock (_lock)
            {
                rc = _diskReadCounter;
                wc = _diskWriteCounter;
            }
            if (rc != null && wc != null)
            {
                try { diskR = Math.Max(0, rc.NextValue()); } catch { }
                try { diskW = Math.Max(0, wc.NextValue()); } catch { }
            }

            _driveRefreshTick++;
            if (_driveRefreshTick >= 10)
            {
                _driveRefreshTick = 0;
                _cachedDrives = ReadDrives();
            }
            _metaRefreshTick++;
            if (_metaRefreshTick >= 25)
            {
                _metaRefreshTick = 0;
                TriggerMetaRefresh();
            }

            int vol;
            bool muted;
            Win32.GetMasterVolume(out vol, out muted);

            bool hasBat = false, charging = false;
            int batPct = 100;
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                if ((ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryLifePercent <= 1.0f && ps.BatteryLifePercent >= 0f)
                {
                    hasBat = true;
                    batPct = (int)Math.Round(ps.BatteryLifePercent * 100f);
                    charging = ps.PowerLineStatus == PowerLineStatus.Online;
                }
            }
            catch { }

            long selfMem = 0;
            try
            {
                using (Process self = Process.GetCurrentProcess())
                {
                    selfMem = self.WorkingSet64;
                }
            }
            catch { }

            double gpuPct;
            bool gpuAvail;
            lock (_lock)
            {
                gpuPct = _cachedGpuPct;
                gpuAvail = _gpuAvailable;
            }

            double[] cHist, rHist, gHist, ndHist, nuHist;
            lock (_lock)
            {
                if (_histCount < HistoryLen)
                {
                    _cpuHist[_histCount] = cpu;
                    _ramHist[_histCount] = ramPct;
                    _gpuHist[_histCount] = gpuPct;
                    _netDownHist[_histCount] = Math.Round(netDown / 1024.0, 1);
                    _netUpHist[_histCount] = Math.Round(netUp / 1024.0, 1);
                    _histCount++;
                }
                else
                {
                    Array.Copy(_cpuHist, 1, _cpuHist, 0, HistoryLen - 1);
                    Array.Copy(_ramHist, 1, _ramHist, 0, HistoryLen - 1);
                    Array.Copy(_gpuHist, 1, _gpuHist, 0, HistoryLen - 1);
                    Array.Copy(_netDownHist, 1, _netDownHist, 0, HistoryLen - 1);
                    Array.Copy(_netUpHist, 1, _netUpHist, 0, HistoryLen - 1);
                    _cpuHist[HistoryLen - 1] = cpu;
                    _ramHist[HistoryLen - 1] = ramPct;
                    _gpuHist[HistoryLen - 1] = gpuPct;
                    _netDownHist[HistoryLen - 1] = Math.Round(netDown / 1024.0, 1);
                    _netUpHist[HistoryLen - 1] = Math.Round(netUp / 1024.0, 1);
                }

                cHist = new double[_histCount];
                rHist = new double[_histCount];
                gHist = new double[_histCount];
                ndHist = new double[_histCount];
                nuHist = new double[_histCount];
                Array.Copy(_cpuHist, cHist, _histCount);
                Array.Copy(_ramHist, rHist, _histCount);
                Array.Copy(_gpuHist, gHist, _histCount);
                Array.Copy(_netDownHist, ndHist, _histCount);
                Array.Copy(_netUpHist, nuHist, _histCount);
            }

            long unixNow = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            return new TelemetrySnapshot
            {
                Timestamp = unixNow,
                HostName = Environment.MachineName,
                CpuName = _cpuName,
                CpuCores = _cpuCores,
                CpuPercent = cpu,
                GpuName = _gpuName,
                GpuPercent = gpuPct,
                GpuAvailable = gpuAvail,
                RamTotalBytes = ramTotal,
                RamUsedBytes = ramUsed,
                RamPercent = ramPct,
                NetDownBytesPerSec = Math.Round(netDown, 1),
                NetUpBytesPerSec = Math.Round(netUp, 1),
                DiskReadBytesPerSec = Math.Round(diskR, 1),
                DiskWriteBytesPerSec = Math.Round(diskW, 1),
                UptimeSeconds = Win32.GetTickCount64() / 1000UL,
                HasBattery = hasBat,
                BatteryPercent = batPct,
                IsCharging = charging,
                BatteryHealthPercent = _batHealthPct,
                BatteryDesignMWh = _batDesignMWh,
                BatteryFullMWh = _batFullMWh,
                BatteryCycleCount = _batCycles,
                BatteryManufacturer = _batMfg,
                BatteryChemistry = _batChem,
                BatteryVoltageMv = _batVoltageMv,
                BatteryRateMw = _batRateMw,
                MasterVolume = vol,
                IsMuted = muted,
                SelfMemBytes = selfMem,
                TempJunkBytes = _cachedTempBytes,
                RunningAppCount = _cachedRunningApps,
                ProcessCount = _cachedProcCount,
                EnabledStartupCount = _cachedEnabledStartups,
                TotalStartupCount = _cachedTotalStartups,
                InstalledAppCount = _cachedInstalledApps,
                PopupBlockedCount = _protection != null ? _protection.BlockedCount : 0,
                Drives = _cachedDrives,
                CpuHistory = cHist,
                RamHistory = rHist,
                GpuHistory = gHist,
                NetDownHistoryKB = ndHist,
                NetUpHistoryKB = nuHist,
            };
        }

        public Task<HealthReportDto> RunHealthCheckAsync(SystemButler butler)
        {
            return Task.Factory.StartNew<HealthReportDto>(() =>
            {
                HealthReportDto rep = new HealthReportDto();
                rep.CheckedAt = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                int score = 100;

                TelemetrySnapshot snap = Latest;
                rep.RamPercent = snap.RamPercent;

                // 1. Memory load
                if (snap.RamPercent > 85)
                {
                    score -= 18;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "memory",
                        Severity = "bad",
                        Title = "内存负载过高",
                        Detail = string.Format("当前内存占用 {0:F1}%，建议立即释放内存。", snap.RamPercent),
                    });
                }
                else if (snap.RamPercent > 70)
                {
                    score -= 8;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "memory",
                        Severity = "warn",
                        Title = "内存占用偏高",
                        Detail = string.Format("当前内存占用 {0:F1}%，可通过一键加速回收空闲工作集。", snap.RamPercent),
                    });
                }
                else
                {
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "memory",
                        Severity = "good",
                        Title = "内存状态健康",
                        Detail = string.Format("当前内存占用 {0:F1}%，运行充裕流畅。", snap.RamPercent),
                    });
                }

                // 2. Quick Junk check (temp + recycle bin)
                long junkBytes = butler.QuickEstimateJunkBytes();
                rep.ReclaimableJunkBytes = junkBytes;
                if (junkBytes > 2L * 1024 * 1024 * 1024)
                {
                    score -= 20;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "junk",
                        Severity = "bad",
                        Title = "垃圾文件过多",
                        Detail = "检测到约 " + FormatUtil.Bytes(junkBytes) + " 可安全清理的临时文件与回收站内容。",
                    });
                }
                else if (junkBytes > 500L * 1024 * 1024)
                {
                    score -= 12;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "junk",
                        Severity = "warn",
                        Title = "存在可清理垃圾",
                        Detail = "检测到约 " + FormatUtil.Bytes(junkBytes) + " 冗余文件，建议定期清理。",
                    });
                }
                else if (junkBytes > 100L * 1024 * 1024)
                {
                    score -= 5;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "junk",
                        Severity = "warn",
                        Title = "少量临时缓存",
                        Detail = "检测到约 " + FormatUtil.Bytes(junkBytes) + " 临时文件与回收站内容。",
                    });
                }
                else
                {
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "junk",
                        Severity = "good",
                        Title = "系统空间整洁",
                        Detail = "临时文件与回收站占用较少 (" + FormatUtil.Bytes(junkBytes) + ")。",
                    });
                }

                // 3. Disk free space
                bool diskBad = false, diskWarn = false;
                string diskDetail = "所有磁盘剩余空间充足。";
                List<DriveInfoDto> drives = ReadDrives();
                for (int i = 0; i < drives.Count; i++)
                {
                    DriveInfoDto d = drives[i];
                    if (d.TotalBytes <= 0) continue;
                    double freePct = (d.FreeBytes * 100.0) / d.TotalBytes;
                    if (freePct < 10.0)
                    {
                        diskBad = true;
                        diskDetail = d.Name + " 剩余空间不足 10% (" + FormatUtil.Bytes(d.FreeBytes) + ")，请清理大文件。";
                        break;
                    }
                    if (freePct < 20.0)
                    {
                        diskWarn = true;
                        diskDetail = d.Name + " 剩余空间不足 20% (" + FormatUtil.Bytes(d.FreeBytes) + ")。";
                    }
                }
                if (diskBad)
                {
                    score -= 15;
                    rep.Issues.Add(new HealthIssueDto { Category = "disk", Severity = "bad", Title = "磁盘空间告急", Detail = diskDetail });
                }
                else if (diskWarn)
                {
                    score -= 6;
                    rep.Issues.Add(new HealthIssueDto { Category = "disk", Severity = "warn", Title = "磁盘空间偏紧", Detail = diskDetail });
                }
                else
                {
                    rep.Issues.Add(new HealthIssueDto { Category = "disk", Severity = "good", Title = "磁盘空间健康", Detail = diskDetail });
                }

                // 4. Startup burden
                List<StartupItemDto> startups = butler.GetStartupItems();
                int enabledStartups = 0;
                for (int i = 0; i < startups.Count; i++)
                    if (startups[i].Enabled) enabledStartups++;
                rep.StartupCount = enabledStartups;
                if (enabledStartups > 12)
                {
                    score -= 12;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "startup",
                        Severity = "warn",
                        Title = "开机自启项过多",
                        Detail = string.Format("当前启用 {0} 个开机自启项，可能拖慢启动速度。", enabledStartups),
                    });
                }
                else if (enabledStartups > 7)
                {
                    score -= 5;
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "startup",
                        Severity = "warn",
                        Title = "开机自启项适中偏多",
                        Detail = string.Format("当前启用 {0} 个开机自启项，可按需关闭非必要项目。", enabledStartups),
                    });
                }
                else
                {
                    rep.Issues.Add(new HealthIssueDto
                    {
                        Category = "startup",
                        Severity = "good",
                        Title = "开机启动精简",
                        Detail = string.Format("当前仅启用 {0} 个开机自启项。", enabledStartups),
                    });
                }

                // 5. Battery health
                if (snap.HasBattery && snap.BatteryHealthPercent > 0)
                {
                    string bDetail = string.Format("健康度 {0:F1}%（满充 {1} / 设计 {2} mWh{3}）",
                        snap.BatteryHealthPercent,
                        snap.BatteryFullMWh,
                        snap.BatteryDesignMWh,
                        snap.BatteryCycleCount > 0 ? (" · 循环 " + snap.BatteryCycleCount + " 次") : "");
                    if (snap.BatteryHealthPercent < 75.0)
                    {
                        score -= 8;
                        rep.Issues.Add(new HealthIssueDto { Category = "battery", Severity = "warn", Title = "电池容量明显老化", Detail = bDetail });
                    }
                    else
                    {
                        rep.Issues.Add(new HealthIssueDto { Category = "battery", Severity = "good", Title = "电池健康状态良好", Detail = bDetail });
                    }
                }

                // Top processes summary
                List<ProcessItemDto> procs = butler.GetProcesses();
                rep.ProcessCount = procs.Count;
                for (int i = 0; i < Math.Min(3, procs.Count); i++)
                {
                    rep.HighMemProcesses.Add(string.Format("{0} ({1:F0} MB)", procs[i].Name, procs[i].MemMB));
                }

                rep.Score = Math.Max(0, Math.Min(100, score));
                rep.Grade = rep.Score >= 90 ? "极佳" : (rep.Score >= 75 ? "良好" : (rep.Score >= 55 ? "亚健康" : "急需优化"));
                return rep;
            });
        }

        public void Dispose()
        {
            _disposed = true;
            if (_timer != null)
            {
                _timer.Dispose();
                _timer = null;
            }
            lock (_lock)
            {
                if (_diskReadCounter != null) { _diskReadCounter.Dispose(); _diskReadCounter = null; }
                if (_diskWriteCounter != null) { _diskWriteCounter.Dispose(); _diskWriteCounter = null; }
            }
        }
    }
}
