using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    }
}
