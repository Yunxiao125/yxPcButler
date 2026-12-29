using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace YxPcButler
{
    public class ProcessItemDto
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        public double MemMB { get; set; }
        public double CpuPercent { get; set; }
        public double GpuPercent { get; set; }
        public bool Protected { get; set; }
        public string IconKey { get; set; }

        public ProcessItemDto()
        {
            Name = "";
            Title = "";
            Category = "后台";
            IconKey = IconCache.DefaultKey;
        }
    }

    public class StartupItemDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Command { get; set; }
        public string Source { get; set; }
        public bool Enabled { get; set; }
        public bool ReadOnly { get; set; }
        public string IconKey { get; set; }

        public StartupItemDto()
        {
            Id = "";
            Name = "";
            Command = "";
            Source = "";
            IconKey = IconCache.DefaultKey;
        }
    }

    public class JunkCategoryDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public long FileCount { get; set; }
        public long TotalBytes { get; set; }
        public bool DefaultChecked { get; set; }

        public JunkCategoryDto()
        {
            Id = "";
            Name = "";
            Description = "";
        }
    }

    public class JunkCleanResultDto
    {
        public long DeletedFiles { get; set; }
        public long FreedBytes { get; set; }
        public long SkippedLockedFiles { get; set; }
    }

    public class LargeFileDto
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Directory { get; set; }
        public long SizeBytes { get; set; }
        public string LastModified { get; set; }

        public LargeFileDto()
        {
            Path = "";
            Name = "";
            Directory = "";
            LastModified = "";
        }
    }

    public class LargeFileScanResultDto
    {
        public string RootPath { get; set; }
        public long ScannedDirs { get; set; }
        public long ScannedFiles { get; set; }
        public bool Cancelled { get; set; }
        public List<LargeFileDto> Files { get; set; }

        public LargeFileScanResultDto()
        {
            RootPath = "";
            Files = new List<LargeFileDto>();
        }
    }

    public class InstalledAppDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string InstallDate { get; set; }
        public long SizeBytes { get; set; }
        public string InstallLocation { get; set; }
        public string Scope { get; set; }
        public string IconKey { get; set; }
        public bool IsSelf { get; set; }

        public InstalledAppDto()
        {
            Id = "";
            Name = "";
            Publisher = "";
            Version = "";
            InstallDate = "";
            InstallLocation = "";
            Scope = "";
            IconKey = IconCache.DefaultKey;
        }
    }

    public class DuplicateGroupDto
    {
        public string Hash { get; set; }
        public long FileSizeBytes { get; set; }
        public long WastedBytes { get; set; }
        public List<string> Paths { get; set; }

        public DuplicateGroupDto()
        {
            Hash = "";
            Paths = new List<string>();
        }
    }

    public class DuplicateScanResultDto
    {
        public string RootPath { get; set; }
        public long ScannedFiles { get; set; }
        public long TotalWastedBytes { get; set; }
        public bool Cancelled { get; set; }
        public List<DuplicateGroupDto> Groups { get; set; }

        public DuplicateScanResultDto()
        {
            RootPath = "";
            Groups = new List<DuplicateGroupDto>();
        }
    }

    public class SystemButler
    {
        private const string HkcuRunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string HkcuDisabledPath = @"Software\yxPcButler\DisabledStartup";
        private const string HklmRunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string HklmRunWowPath = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        private const string OwnRunName = "yxPcButler";

        private static readonly HashSet<string> ProtectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "Registry", "smss", "csrss", "wininit", "winlogon",
            "services", "lsass", "svchost", "dwm", "fontdrvhost", "sihost",
            "taskhostw", "explorer", "Memory Compression", "Secure System", "WUDFHost"
        };

        private readonly object _procLock = new object();
        private Dictionary<int, Tuple<TimeSpan, long>> _prevProcCpu = new Dictionary<int, Tuple<TimeSpan, long>>();
        private readonly object _uninstallLock = new object();
        private readonly Dictionary<string, string> _uninstallCmdCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _selfAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public List<ProcessItemDto> GetProcesses()
        {
            int selfPid = Process.GetCurrentProcess().Id;
            long nowTicks = DateTime.UtcNow.Ticks;
            int cores = Math.Max(1, Environment.ProcessorCount);

            Dictionary<int, string> winTitles = Win32.GetVisibleWindowTitlesByPid();
            Dictionary<int, Tuple<TimeSpan, long>> nextCpu = new Dictionary<int, Tuple<TimeSpan, long>>();
            List<ProcessItemDto> list = new List<ProcessItemDto>();
            Process[] procs = Process.GetProcesses();

            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    int pid = p.Id;
                    string name = p.ProcessName;
                    long ws = 0;
                    try { ws = p.WorkingSet64; } catch { }
                    string title = "";
                    winTitles.TryGetValue(pid, out title);
                    if (title == null) title = "";

                    bool isProtected = (pid <= 4) || (pid == selfPid) || ProtectedNames.Contains(name);
                    double cpuPct = 0;
                    if (!isProtected)
                    {
                        try
                        {
                            TimeSpan cpuTime = p.TotalProcessorTime;
                            lock (_procLock)
                            {
                                Tuple<TimeSpan, long> prev;
                                if (_prevProcCpu.TryGetValue(pid, out prev))
                                {
                                    double dtMs = (nowTicks - prev.Item2) / 10000.0;
                                    double dcMs = (cpuTime - prev.Item1).TotalMilliseconds;
                                    if (dtMs > 150 && dcMs >= 0)
                                    {
                                        cpuPct = Math.Min(100.0, Math.Round((dcMs * 100.0) / (dtMs * cores), 1));
                                    }
                                }
                            }
                            nextCpu[pid] = Tuple.Create(cpuTime, nowTicks);
                        }
                        catch { }
                    }
                    list.Add(new ProcessItemDto
                    {
                        Pid = pid,
                        Name = name,
                        Title = title,
                        Category = string.IsNullOrEmpty(title) ? "后台" : "应用",
                        MemMB = Math.Round(ws / (1024.0 * 1024.0), 1),
                        CpuPercent = cpuPct,
                        GpuPercent = TelemetryEngine.GetPidGpuPercent(pid),
                        Protected = isProtected,
                        IconKey = IconCache.DefaultKey,
                    });
                }
                catch { }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }

            lock (_procLock) { _prevProcCpu = nextCpu; }

            list.Sort((a, b) => b.MemMB.CompareTo(a.MemMB));
            // Extract real icons synchronously for foreground apps + top 45 processes by memory (<45ms)
            for (int i = 0; i < list.Count; i++)
            {
                if (i < 45 || list[i].Category == "应用")
                {
                    string exePath = Win32.GetProcessExecutablePath(list[i].Pid);
                    if (!string.IsNullOrEmpty(exePath))
                        list[i].IconKey = IconCache.RegisterOrGetIconKey(exePath);
                }
            }
            return list;
        }

        public List<ProcessItemDto> GetProcessesLightCounts()
        {
            Dictionary<int, string> winTitles = Win32.GetVisibleWindowTitlesByPid();
            List<ProcessItemDto> list = new List<ProcessItemDto>();
            Process[] procs = Process.GetProcesses();
            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    string title = "";
                    winTitles.TryGetValue(p.Id, out title);
                    list.Add(new ProcessItemDto
                    {
                        Pid = p.Id,
                        Category = string.IsNullOrEmpty(title) ? "后台" : "应用",
                    });
                }
                catch { }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }
            return list;
        }

        public bool KillProcess(int pid, out string message)
        {
            message = "";
            if (pid <= 4)
            {
                message = "系统核心进程受保护，禁止结束。";
                return false;
            }
            if (pid == Process.GetCurrentProcess().Id)
            {
                message = "无法结束管家自身进程。";
                return false;
            }
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    string name = p.ProcessName;
                    if (ProtectedNames.Contains(name))
                    {
                        message = string.Format("进程「{0}」为系统关键进程，已安全拦截。", name);
                        return false;
                    }
                    p.Kill();
                    p.WaitForExit(1500);
                    message = string.Format("已结束进程 {0} (PID {1})。", name, pid);
                    return true;
                }
            }
            catch (Exception ex)
            {
                message = "结束失败: " + ex.Message;
                return false;
            }
        }

        public bool GetOwnAutostart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(HkcuRunPath, false))
                {
                    if (key == null) return false;
                    return key.GetValue(OwnRunName) != null;
                }
            }
            catch { return false; }
        }

        public void SetOwnAutostart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(HkcuRunPath, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exe = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(OwnRunName, "\"" + exe + "\" --hidden");
                    }
                    else
                    {
                        if (key.GetValue(OwnRunName) != null) key.DeleteValue(OwnRunName, false);
                    }
                }
            }
            catch { }
        }

        public List<StartupItemDto> GetStartupItems()
        {
            List<StartupItemDto> list = new List<StartupItemDto>();

            // User Enabled
            ReadRegistryStartup(Registry.CurrentUser, HkcuRunPath, "hkcu:", "当前用户注册表", true, false, list);
            // User Disabled backup
            ReadRegistryStartup(Registry.CurrentUser, HkcuDisabledPath, "hkcu:", "当前用户注册表", false, false, list);

            // User Startup folder
            try
            {
                string userFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (Directory.Exists(userFolder))
                {
                    string[] files = Directory.GetFiles(userFolder);
                    for (int i = 0; i < files.Length; i++)
                    {
                        string f = files[i];
                        string fn = Path.GetFileName(f);
                        if (string.Equals(fn, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        bool disabled = fn.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                        string display = disabled ? fn.Substring(0, fn.Length - ".disabled".Length) : fn;
                        list.Add(new StartupItemDto
                        {
                            Id = "ufolder:" + fn,
                            Name = Path.GetFileNameWithoutExtension(display),
                            Command = f,
                            Source = "用户启动文件夹",
                            Enabled = !disabled,
                            ReadOnly = false,
                            IconKey = IconCache.RegisterOrGetIconKey(f),
                        });
                    }
                }
            }
            catch { }

            // System HKLM (read-only unless elevated)
            ReadRegistryStartup(Registry.LocalMachine, HklmRunPath, "hklm:", "系统级注册表", true, true, list);
            ReadRegistryStartup(Registry.LocalMachine, HklmRunWowPath, "hklm32:", "系统级注册表(32位)", true, true, list);

            try
            {
                string commonFolder = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
                if (Directory.Exists(commonFolder))
                {
                    string[] files = Directory.GetFiles(commonFolder);
                    for (int i = 0; i < files.Length; i++)
                    {
                        string f = files[i];
                        string fn = Path.GetFileName(f);
                        if (string.Equals(fn, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        list.Add(new StartupItemDto
                        {
                            Id = "cfolder:" + fn,
                            Name = Path.GetFileNameWithoutExtension(fn),
                            Command = f,
                            Source = "系统启动文件夹",
                            Enabled = true,
                            ReadOnly = true,
                            IconKey = IconCache.RegisterOrGetIconKey(f),
                        });
                    }
                }
            }
            catch { }

            list.Sort((a, b) =>
            {
                // Enabled startup items first; disabled items automatically sorted to the bottom
                int e = b.Enabled.CompareTo(a.Enabled);
                if (e != 0) return e;
                int c = a.ReadOnly.CompareTo(b.ReadOnly);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static void ReadRegistryStartup(RegistryKey hive, string subPath, string idPrefix, string source, bool enabled, bool readOnly, List<StartupItemDto> target)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(subPath, false))
                {
                    if (key == null) return;
                    string[] names = key.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string n = names[i];
                        if (string.IsNullOrEmpty(n)) continue;
                        object val = key.GetValue(n);
                        string cmd = val == null ? "" : val.ToString();
                        target.Add(new StartupItemDto
                        {
                            Id = idPrefix + n,
                            Name = n,
                            Command = cmd,
                            Source = source,
                            Enabled = enabled,
                            ReadOnly = readOnly,
                            IconKey = IconCache.RegisterOrGetIconKey(cmd),
                        });
                    }
                }
            }
            catch { }
        }

        public bool ToggleStartupItem(string id, bool enable, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(id))
            {
                message = "无效的启动项标识。";
                return false;
            }
            if (id.StartsWith("hkcu:", StringComparison.Ordinal))
            {
                string name = id.Substring("hkcu:".Length);
                try
                {
                    string srcPath = enable ? HkcuDisabledPath : HkcuRunPath;
                    string dstPath = enable ? HkcuRunPath : HkcuDisabledPath;
                    using (RegistryKey src = Registry.CurrentUser.CreateSubKey(srcPath))
                    using (RegistryKey dst = Registry.CurrentUser.CreateSubKey(dstPath))
                    {
                        object val = src.GetValue(name);
                        if (val == null)
                        {
                            message = "启动项状态已变更，请刷新列表。";
                            return false;
                        }
                        dst.SetValue(name, val);
                        src.DeleteValue(name, false);
                    }
                    message = string.Format("已{0}启动项「{1}」。", enable ? "启用" : "禁用", name);
                    return true;
                }
                catch (Exception ex)
                {
                    message = "切换失败: " + ex.Message;
                    return false;
                }
            }
            if (id.StartsWith("ufolder:", StringComparison.Ordinal))
            {
                string fn = id.Substring("ufolder:".Length);
                try
                {
                    string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                    string curPath = Path.Combine(folder, fn);
                    if (!File.Exists(curPath))
                    {
                        message = "文件不存在，请刷新列表。";
                        return false;
                    }
                    bool isDisabled = fn.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
                    string newFn = enable
                        ? (isDisabled ? fn.Substring(0, fn.Length - ".disabled".Length) : fn)
                        : (isDisabled ? fn : (fn + ".disabled"));
                    string dstPath = Path.Combine(folder, newFn);
                    if (!string.Equals(curPath, dstPath, StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(dstPath)) File.Delete(dstPath);
                        File.Move(curPath, dstPath);
                    }
                    message = string.Format("已{0}启动文件夹项「{1}」。", enable ? "启用" : "禁用", newFn);
                    return true;
                }
                catch (Exception ex)
                {
                    message = "切换失败: " + ex.Message;
                    return false;
                }
            }
            message = "系统级启动项为只读保护状态，如需修改请以管理员身份运行注册表或任务管理器。";
            return false;
        }

        private List<string> GetCategoryDirs(string id, out bool checkAgeMinutes)
        {
            checkAgeMinutes = false;
            List<string> dirs = new List<string>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (id == "temp")
            {
                checkAgeMinutes = true;
                dirs.Add(Path.GetTempPath());
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"));
            }
            else if (id == "crash")
            {
                dirs.Add(Path.Combine(local, "CrashDumps"));
                dirs.Add(Path.Combine(local, @"Microsoft\Windows\WER\ReportArchive"));
                dirs.Add(Path.Combine(local, @"Microsoft\Windows\WER\ReportQueue"));
            }
            else if (id == "browser_cache")
            {
                dirs.Add(Path.Combine(local, @"Microsoft\Edge\User Data\Default\Cache\Cache_Data"));
                dirs.Add(Path.Combine(local, @"Microsoft\Edge\User Data\Default\Code Cache\js"));
                dirs.Add(Path.Combine(local, @"Google\Chrome\User Data\Default\Cache\Cache_Data"));
                dirs.Add(Path.Combine(local, @"Google\Chrome\User Data\Default\Code Cache\js"));
            }
            return dirs;
        }

        public long QuickEstimateJunkBytes()
        {
            long total = 0;
            try
            {
                long rbCount;
                total += Win32.GetRecycleBinInfo(out rbCount);
                long dummyCount;
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-30);
                ScanDirStats(Path.GetTempPath(), cutoff, 5000, out dummyCount, ref total);
            }
            catch { }
            return total;
        }

        public Task<List<JunkCategoryDto>> ScanJunkAsync()
        {
            return Task.Factory.StartNew<List<JunkCategoryDto>>(() =>
            {
                List<JunkCategoryDto> result = new List<JunkCategoryDto>();

                result.Add(ScanCategory("temp", "系统与用户临时文件", "超过 30 分钟未修改的安全临时文件 (%TEMP%、Windows\\Temp)", true));
                result.Add(ScanCategory("crash", "崩溃转储与错误报告", "CrashDumps 与 Windows WER 历史报告", true));
                result.Add(ScanCategory("browser_cache", "浏览器纯网页缓存", "Edge / Chrome 静态图片与脚本缓存（绝不清除密码、Cookie、记录）", true));

                long rbCount;
                long rbBytes = Win32.GetRecycleBinInfo(out rbCount);
                result.Add(new JunkCategoryDto
                {
                    Id = "recycle_bin",
                    Name = "Windows 回收站",
                    Description = "清空回收站中已删除的冗余文件",
                    FileCount = rbCount,
                    TotalBytes = rbBytes,
                    DefaultChecked = rbBytes > 0,
                });

                return result;
            });
        }

        private JunkCategoryDto ScanCategory(string id, string name, string desc, bool defaultCheck)
        {
            bool checkAge;
            List<string> dirs = GetCategoryDirs(id, out checkAge);
            DateTime cutoff = checkAge ? DateTime.UtcNow.AddMinutes(-30) : DateTime.MaxValue;
            long count = 0;
            long bytes = 0;

            for (int i = 0; i < dirs.Count; i++)
            {
                ScanDirStats(dirs[i], cutoff, 30000, out count, ref bytes);
            }

            return new JunkCategoryDto
            {
                Id = id,
                Name = name,
                Description = desc,
                FileCount = count,
                TotalBytes = bytes,
                DefaultChecked = defaultCheck && bytes > 0,
            };
        }

        private static void ScanDirStats(string root, DateTime utcCutoff, long maxFiles, out long addedCount, ref long totalBytes)
        {
            addedCount = 0;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;

            Stack<string> stack = new Stack<string>();
            stack.Push(root);
            long seen = 0;

            while (stack.Count > 0 && seen < maxFiles)
            {
                string cur = stack.Pop();
                try
                {
                    DirectoryInfo di = new DirectoryInfo(cur);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                    FileInfo[] files = null;
                    try { files = di.GetFiles(); } catch { }
                    if (files != null)
                    {
                        for (int i = 0; i < files.Length; i++)
                        {
                            seen++;
                            FileInfo fi = files[i];
                            try
                            {
                                if (utcCutoff != DateTime.MaxValue && fi.LastWriteTimeUtc > utcCutoff) continue;
                                totalBytes += fi.Length;
                                addedCount++;
                            }
                            catch { }
                            if (seen >= maxFiles) break;
                        }
                    }

                    DirectoryInfo[] subs = null;
                    try { subs = di.GetDirectories(); } catch { }
                    if (subs != null)
                    {
                        for (int i = 0; i < subs.Length; i++)
                        {
                            try
                            {
                                if ((subs[i].Attributes & FileAttributes.ReparsePoint) == 0)
                                    stack.Push(subs[i].FullName);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        public Task<JunkCleanResultDto> CleanJunkAsync(IEnumerable<string> categoryIds)
        {
            HashSet<string> selected = new HashSet<string>(categoryIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
            return Task.Factory.StartNew<JunkCleanResultDto>(() =>
            {
                JunkCleanResultDto res = new JunkCleanResultDto();
                string[] fileCats = new string[] { "temp", "crash", "browser_cache" };
                for (int c = 0; c < fileCats.Length; c++)
                {
                    string id = fileCats[c];
                    if (!selected.Contains(id)) continue;
                    bool checkAge;
                    List<string> dirs = GetCategoryDirs(id, out checkAge);
                    DateTime cutoff = checkAge ? DateTime.UtcNow.AddMinutes(-30) : DateTime.MaxValue;
                    for (int i = 0; i < dirs.Count; i++)
                    {
                        CleanDirIterative(dirs[i], cutoff, res);
                    }
                }

                if (selected.Contains("recycle_bin"))
                {
                    long rbCount;
                    long rbBytes = Win32.GetRecycleBinInfo(out rbCount);
                    if (rbBytes > 0 || rbCount > 0)
                    {
                        if (Win32.EmptyRecycleBin())
                        {
                            res.DeletedFiles += rbCount;
                            res.FreedBytes += rbBytes;
                        }
                    }
                }
                return res;
            });
        }

        private static void CleanDirIterative(string root, DateTime utcCutoff, JunkCleanResultDto res)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            Stack<string> stack = new Stack<string>();
            stack.Push(root);
            List<string> subDirsToPrune = new List<string>();

            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                try
                {
                    DirectoryInfo di = new DirectoryInfo(cur);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                    FileInfo[] files = null;
                    try { files = di.GetFiles(); } catch { }
                    if (files != null)
                    {
                        for (int i = 0; i < files.Length; i++)
                        {
                            FileInfo fi = files[i];
                            try
                            {
                                if (utcCutoff != DateTime.MaxValue && fi.LastWriteTimeUtc > utcCutoff) continue;
                                long len = fi.Length;
                                fi.Delete();
                                res.DeletedFiles++;
                                res.FreedBytes += len;
                            }
                            catch
                            {
                                res.SkippedLockedFiles++;
                            }
                        }
                    }

                    DirectoryInfo[] subs = null;
                    try { subs = di.GetDirectories(); } catch { }
                    if (subs != null)
                    {
                        for (int i = 0; i < subs.Length; i++)
                        {
                            try
                            {
                                if ((subs[i].Attributes & FileAttributes.ReparsePoint) == 0)
                                {
                                    stack.Push(subs[i].FullName);
                                    subDirsToPrune.Add(subs[i].FullName);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            // Try removing empty sub-directories bottom-up
            for (int i = subDirsToPrune.Count - 1; i >= 0; i--)
            {
                try { Directory.Delete(subDirsToPrune[i], false); } catch { }
            }
        }

        public Task<LargeFileScanResultDto> ScanLargeFilesAsync(string rootPath, long minBytes, CancellationToken ct, Action<long, long> onProgress)
        {
            if (string.IsNullOrWhiteSpace(rootPath))
                rootPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (minBytes < 1024) minBytes = 100L * 1024 * 1024;

            return Task.Factory.StartNew<LargeFileScanResultDto>(() =>
            {
                LargeFileScanResultDto res = new LargeFileScanResultDto();
                res.RootPath = rootPath;
                if (!Directory.Exists(rootPath)) return res;

                List<LargeFileDto> hits = new List<LargeFileDto>();
                Stack<string> stack = new Stack<string>();
                stack.Push(rootPath);
                long dirs = 0, filesSeen = 0;

                while (stack.Count > 0)
                {
                    if (ct.IsCancellationRequested)
                    {
                        res.Cancelled = true;
                        break;
                    }
                    string cur = stack.Pop();
                    dirs++;
                    if (onProgress != null && (dirs % 250 == 0))
                        onProgress(dirs, filesSeen);

                    try
                    {
                        string lower = cur.ToLowerInvariant();
                        if (lower.Contains(@"\$recycle.bin") ||
                            lower.Contains(@"\system volume information") ||
                            lower.Contains(@"\windows\winsxs"))
                            continue;

                        DirectoryInfo di = new DirectoryInfo(cur);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        FileInfo[] files = null;
                        try { files = di.GetFiles(); } catch { }
                        if (files != null)
                        {
                            for (int i = 0; i < files.Length; i++)
                            {
                                filesSeen++;
                                FileInfo fi = files[i];
                                try
                                {
                                    if (fi.Length >= minBytes)
                                    {
                                        hits.Add(new LargeFileDto
                                        {
                                            Path = fi.FullName,
                                            Name = fi.Name,
                                            Directory = fi.DirectoryName ?? "",
                                            SizeBytes = fi.Length,
                                            LastModified = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                                        });
                                        if (hits.Count > 350)
                                        {
                                            hits.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
                                            hits.RemoveRange(150, hits.Count - 150);
                                        }
                                    }
                                }
                                catch { }
                            }
                        }

                        DirectoryInfo[] subs = null;
                        try { subs = di.GetDirectories(); } catch { }
                        if (subs != null)
                        {
                            for (int i = 0; i < subs.Length; i++)
                            {
                                try
                                {
                                    if ((subs[i].Attributes & FileAttributes.ReparsePoint) == 0)
                                        stack.Push(subs[i].FullName);
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }

                hits.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
                if (hits.Count > 150) hits.RemoveRange(150, hits.Count - 150);

                res.ScannedDirs = dirs;
                res.ScannedFiles = filesSeen;
                res.Files = hits;
                return res;
            });
        }

        public static void RevealInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else if (Directory.Exists(path))
                    Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch { }
        }

        public static bool TrashLargeFile(string path, out string message)
        {
            message = "";
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                message = "文件不存在或已被移动。";
                return false;
            }
            try
            {
                string full = Path.GetFullPath(path).ToLowerInvariant();
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant();
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).ToLowerInvariant();
                string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).ToLowerInvariant();
                if (full.StartsWith(winDir) || full.StartsWith(pf) || (!string.IsNullOrEmpty(pf86) && full.StartsWith(pf86)))
                {
                    message = "出于安全保护，禁止直接删除 Windows 或 Program Files 目录内的文件。";
                    return false;
                }
                FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                message = "已安全移入回收站。";
                return true;
            }
            catch (Exception ex)
            {
                message = "删除失败: " + ex.Message;
                return false;
            }
        }

        // ---------------- Installed Apps Uninstaller ----------------
        private static string ComputeShortSha256(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public List<InstalledAppDto> GetInstalledApps()
        {
            List<InstalledAppDto> list = new List<InstalledAppDto>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> nextCmds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> nextSelf = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            ReadUninstallHive(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "系统安装", seenNames, list, nextCmds, nextSelf);
            ReadUninstallHive(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "系统安装(32位)", seenNames, list, nextCmds, nextSelf);
            ReadUninstallHive(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "当前用户", seenNames, list, nextCmds, nextSelf);

            lock (_uninstallLock)
            {
                _uninstallCmdCache.Clear();
                foreach (KeyValuePair<string, string> kv in nextCmds) _uninstallCmdCache[kv.Key] = kv.Value;
                _selfAppIds.Clear();
                foreach (string s in nextSelf) _selfAppIds.Add(s);
            }

            list.Sort((a, b) =>
            {
                int c = b.SizeBytes.CompareTo(a.SizeBytes);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static void ReadUninstallHive(
            RegistryKey hive,
            string subPath,
            string scope,
            HashSet<string> seenNames,
            List<InstalledAppDto> target,
            Dictionary<string, string> cmdCache,
            HashSet<string> selfSet)
        {
            try
            {
                using (RegistryKey root = hive.OpenSubKey(subPath, false))
                {
                    if (root == null) return;
                    string[] keys = root.GetSubKeyNames();
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string k = keys[i];
                        try
                        {
                            using (RegistryKey sk = root.OpenSubKey(k, false))
                            {
                                if (sk == null) continue;
                                object sysComp = sk.GetValue("SystemComponent");
                                if (sysComp != null && Convert.ToInt32(sysComp) == 1) continue;
                                string parentKey = Convert.ToString(sk.GetValue("ParentKeyName") ?? "").Trim();
                                if (!string.IsNullOrEmpty(parentKey)) continue;
                                string relType = Convert.ToString(sk.GetValue("ReleaseType") ?? "").Trim();
                                if (relType.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                                string name = Convert.ToString(sk.GetValue("DisplayName") ?? "").Trim();
                                if (string.IsNullOrEmpty(name)) continue;

                                string uninst = Convert.ToString(sk.GetValue("UninstallString") ?? "").Trim();
                                if (string.IsNullOrEmpty(uninst))
                                    uninst = Convert.ToString(sk.GetValue("QuietUninstallString") ?? "").Trim();
                                if (string.IsNullOrEmpty(uninst)) continue;

                                string norm = name.ToLowerInvariant();
                                if (seenNames.Contains(norm)) continue;
                                seenNames.Add(norm);

                                string id = ComputeShortSha256(scope + "|" + subPath + "|" + k);
                                string publisher = Convert.ToString(sk.GetValue("Publisher") ?? "").Trim();
                                string ver = Convert.ToString(sk.GetValue("DisplayVersion") ?? "").Trim();
                                string rawDate = Convert.ToString(sk.GetValue("InstallDate") ?? "").Trim();
                                string fmtDate = rawDate;
                                if (rawDate.Length == 8)
                                {
                                    fmtDate = rawDate.Substring(0, 4) + "-" + rawDate.Substring(4, 2) + "-" + rawDate.Substring(6, 2);
                                }
                                long sizeBytes = 0;
                                object est = sk.GetValue("EstimatedSize");
                                if (est != null)
                                {
                                    long kb = 0;
                                    try { kb = Convert.ToInt64(est); } catch { }
                                    if (kb > 0) sizeBytes = kb * 1024L;
                                }
                                string loc = Convert.ToString(sk.GetValue("InstallLocation") ?? "").Trim().Trim('"');
                                string iconSpec = Convert.ToString(sk.GetValue("DisplayIcon") ?? "").Trim();
                                string iconKey = IconCache.DefaultKey;
                                if (!string.IsNullOrEmpty(iconSpec))
                                    iconKey = IconCache.RegisterOrGetIconKey(iconSpec);
                                if (iconKey == IconCache.DefaultKey && uninst.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0)
                                    iconKey = IconCache.RegisterOrGetIconKey(uninst);

                                bool isSelf = name.IndexOf("yxPcButler", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                              name.IndexOf("云霄电脑管家", StringComparison.OrdinalIgnoreCase) >= 0;

                                cmdCache[id] = uninst;
                                if (isSelf) selfSet.Add(id);

                                target.Add(new InstalledAppDto
                                {
                                    Id = id,
                                    Name = name,
                                    Publisher = publisher,
                                    Version = ver,
                                    InstallDate = fmtDate,
                                    SizeBytes = sizeBytes,
                                    InstallLocation = loc,
                                    Scope = scope,
                                    IconKey = iconKey,
                                    IsSelf = isSelf,
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        public bool LaunchUninstall(string id, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(id))
            {
                message = "无效的应用标识。";
                return false;
            }
            string rawCmd = null;
            bool isSelf = false;
            lock (_uninstallLock)
            {
                if (_uninstallCmdCache.Count == 0)
                {
                    // release lock lazily below
                }
                else
                {
                    _uninstallCmdCache.TryGetValue(id, out rawCmd);
                    isSelf = _selfAppIds.Contains(id);
                }
            }
            if (rawCmd == null)
            {
                GetInstalledApps();
                lock (_uninstallLock)
                {
                    _uninstallCmdCache.TryGetValue(id, out rawCmd);
                    isSelf = _selfAppIds.Contains(id);
                }
            }
            if (string.IsNullOrEmpty(rawCmd))
            {
                message = "未找到对应的卸载条目，请刷新列表。";
                return false;
            }
            if (isSelf)
            {
                message = "如需卸载云霄电脑管家，请使用开始菜单中的卸载程序。";
                return false;
            }

            try
            {
                string fileName;
                string arguments;
                SplitCommandLine(rawCmd, out fileName, out arguments);
                // Normalize MsiExec /I -> /X so it opens uninstall instead of repair
                if (fileName.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    arguments = System.Text.RegularExpressions.Regex.Replace(arguments, @"(?i)(^|\s)/i(\s|\{)", "$1/X$2");
                }
                ProcessStartInfo psi = new ProcessStartInfo(fileName, arguments) { UseShellExecute = true };
                Process.Start(psi);
                message = "已启动官方卸载程序，请按界面提示完成卸载。";
                return true;
            }
            catch (Exception ex)
            {
                message = "启动卸载程序失败: " + ex.Message;
                return false;
            }
        }

        private static void SplitCommandLine(string cmd, out string fileName, out string arguments)
        {
            string s = Environment.ExpandEnvironmentVariables((cmd ?? "").Trim());
            fileName = s;
            arguments = "";
            if (s.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = s.IndexOf('"', 1);
                if (end > 1)
                {
                    fileName = s.Substring(1, end - 1);
                    arguments = s.Substring(end + 1).Trim();
                    return;
                }
            }
            string lower = s.ToLowerInvariant();
            int exeIdx = lower.IndexOf(".exe", StringComparison.Ordinal);
            if (exeIdx >= 0)
            {
                fileName = s.Substring(0, exeIdx + 4).Trim();
                arguments = s.Substring(exeIdx + 4).Trim();
                return;
            }
            int sp = s.IndexOf(' ');
            if (sp > 0)
            {
                fileName = s.Substring(0, sp).Trim();
                arguments = s.Substring(sp + 1).Trim();
            }
        }

        // ---------------- Duplicate File Scanner (Size -> Head/Tail -> SHA-256) ----------------
        public Task<DuplicateScanResultDto> ScanDuplicateFilesAsync(string rootPath, long minBytes, CancellationToken ct, Action<long> onProgress)
        {
            if (string.IsNullOrWhiteSpace(rootPath))
                rootPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (minBytes < 1024) minBytes = 1024L * 1024L;

            return Task.Factory.StartNew<DuplicateScanResultDto>(() =>
            {
                DuplicateScanResultDto res = new DuplicateScanResultDto { RootPath = rootPath };
                if (!Directory.Exists(rootPath)) return res;

                Dictionary<long, List<string>> bySize = new Dictionary<long, List<string>>();
                Stack<string> stack = new Stack<string>();
                stack.Push(rootPath);
                long seen = 0;

                while (stack.Count > 0)
                {
                    if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                    string cur = stack.Pop();
                    try
                    {
                        string lower = cur.ToLowerInvariant();
                        if (lower.Contains(@"\$recycle.bin") || lower.Contains(@"\system volume information") || lower.Contains(@"\windows\winsxs"))
                            continue;
                        DirectoryInfo di = new DirectoryInfo(cur);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        FileInfo[] files = null;
                        try { files = di.GetFiles(); } catch { }
                        if (files != null)
                        {
                            for (int i = 0; i < files.Length; i++)
                            {
                                seen++;
                                if (onProgress != null && seen % 500 == 0) onProgress(seen);
                                FileInfo fi = files[i];
                                try
                                {
                                    long sz = fi.Length;
                                    if (sz < minBytes) continue;
                                    List<string> bucket;
                                    if (!bySize.TryGetValue(sz, out bucket))
                                    {
                                        bucket = new List<string>();
                                        bySize[sz] = bucket;
                                    }
                                    bucket.Add(fi.FullName);
                                }
                                catch { }
                            }
                        }

                        DirectoryInfo[] subs = null;
                        try { subs = di.GetDirectories(); } catch { }
                        if (subs != null)
                        {
                            for (int i = 0; i < subs.Length; i++)
                            {
                                try
                                {
                                    if ((subs[i].Attributes & FileAttributes.ReparsePoint) == 0)
                                        stack.Push(subs[i].FullName);
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }

                res.ScannedFiles = seen;

                // Stage 2: head/tail 8KB quick fingerprint on size collisions
                Dictionary<string, List<string>> byQuick = new Dictionary<string, List<string>>();
                foreach (KeyValuePair<long, List<string>> kv in bySize)
                {
                    if (kv.Value.Count < 2) continue;
                    if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        string fp = kv.Value[i];
                        string qh = ComputeQuickHash(fp, kv.Key);
                        if (qh == null) continue;
                        string k = kv.Key + "|" + qh;
                        List<string> qb;
                        if (!byQuick.TryGetValue(k, out qb))
                        {
                            qb = new List<string>();
                            byQuick[k] = qb;
                        }
                        qb.Add(fp);
                    }
                }

                // Stage 3: full SHA-256 verification
                Dictionary<string, List<string>> byFull = new Dictionary<string, List<string>>();
                Dictionary<string, long> fullSizes = new Dictionary<string, long>();
                foreach (KeyValuePair<string, List<string>> kv in byQuick)
                {
                    if (kv.Value.Count < 2) continue;
                    if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                    long sz = long.Parse(kv.Key.Substring(0, kv.Key.IndexOf('|')));
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        string fp = kv.Value[i];
                        string fh = ComputeFullSha256(fp);
                        if (fh == null) continue;
                        List<string> fb;
                        if (!byFull.TryGetValue(fh, out fb))
                        {
                            fb = new List<string>();
                            byFull[fh] = fb;
                            fullSizes[fh] = sz;
                        }
                        fb.Add(fp);
                    }
                }

                long totalWasted = 0;
                foreach (KeyValuePair<string, List<string>> kv in byFull)
                {
                    if (kv.Value.Count < 2) continue;
                    long sz = fullSizes[kv.Key];
                    long wasted = sz * (kv.Value.Count - 1);
                    totalWasted += wasted;
                    res.Groups.Add(new DuplicateGroupDto
                    {
                        Hash = kv.Key.Substring(0, 12),
                        FileSizeBytes = sz,
                        WastedBytes = wasted,
                        Paths = kv.Value,
                    });
                }
                res.Groups.Sort((a, b) => b.WastedBytes.CompareTo(a.WastedBytes));
                if (res.Groups.Count > 80) res.Groups.RemoveRange(80, res.Groups.Count - 80);
                res.TotalWastedBytes = totalWasted;
                return res;
            });
        }

        private static string ComputeQuickHash(string path, long size)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                using (SHA256 sha = SHA256.Create())
                {
                    int chunk = 8192;
                    byte[] head = new byte[Math.Min(chunk, (int)Math.Min(size, chunk))];
                    int nr = fs.Read(head, 0, head.Length);
                    sha.TransformBlock(head, 0, nr, null, 0);
                    if (size > chunk * 2)
                    {
                        fs.Seek(size - chunk, SeekOrigin.Begin);
                        byte[] tail = new byte[chunk];
                        int tr = fs.Read(tail, 0, tail.Length);
                        sha.TransformFinalBlock(tail, 0, tr);
                    }
                    else
                    {
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                    }
                    return BitConverter.ToString(sha.Hash).Replace("-", "").Substring(0, 16);
                }
            }
            catch { return null; }
        }

        private static string ComputeFullSha256(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(64);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return null; }
        }

        public static DuplicateDeleteCopiesResultDto TrashDuplicateCopies(List<DuplicateGroupDto> groups)
        {
            DuplicateDeleteCopiesResultDto res = new DuplicateDeleteCopiesResultDto();
            if (groups == null || groups.Count == 0) return res;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < groups.Count; i++)
            {
                DuplicateGroupDto grp = groups[i];
                if (grp == null || grp.Paths == null || grp.Paths.Count < 2) continue;

                bool keptOne = false;
                for (int j = 0; j < grp.Paths.Count; j++)
                {
                    string fp = grp.Paths[j];
                    if (string.IsNullOrEmpty(fp)) continue;
                    if (!File.Exists(fp)) continue;
                    if (!keptOne)
                    {
                        keptOne = true;
                        continue;
                    }
                    if (!seen.Add(fp)) continue;
                    long sz = 0;
                    try { sz = new FileInfo(fp).Length; } catch { sz = grp.FileSizeBytes; }
                    string msg;
                    if (TrashLargeFile(fp, out msg))
                    {
                        res.DeletedCount++;
                        res.FreedBytes += sz;
                    }
                    else
                    {
                        res.FailedCount++;
                    }
                }
            }
            return res;
        }
    }

    public class DuplicateDeleteCopiesResultDto
    {
        public int DeletedCount { get; set; }
        public int FailedCount { get; set; }
        public long FreedBytes { get; set; }
    }
}
