using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace YxPcButler
{
    public class UsbPartitionDto
    {
        public int PartitionNumber { get; set; }
        public string Letter { get; set; }
        public string Label { get; set; }
        public string Status { get; set; }
        public List<string> GuidPaths { get; set; }

        public UsbPartitionDto()
        {
            Letter = "";
            Label = "";
            Status = "";
            GuidPaths = new List<string>();
        }
    }

    public class UsbDiskDto
    {
        public int Number { get; set; }
        public string Model { get; set; }
        public string Serial { get; set; }
        public long SizeBytes { get; set; }
        public string SizeText { get; set; }
        public string MediaType { get; set; }
        public string Kind { get; set; }
        public bool HasMotor { get; set; }
        public List<string> Letters { get; set; }
        public string DisplayLetters { get; set; }
        public string StatusText { get; set; }
        public bool IsOffline { get; set; }
        public bool IsEncryptedBridge { get; set; }
        public string PnpId { get; set; }
        public string ParentId { get; set; }
        public bool IsEjectedParent { get; set; }
        public List<UsbPartitionDto> Partitions { get; set; }

        public UsbDiskDto()
        {
            Model = "";
            Serial = "";
            SizeText = "";
            MediaType = "";
            Kind = "";
            Letters = new List<string>();
            DisplayLetters = "";
            StatusText = "";
            PnpId = "";
            ParentId = "";
            Partitions = new List<UsbPartitionDto>();
        }
    }

    public class UsbOpResultDto
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public List<string> Logs { get; set; }
        public bool LockSent { get; set; }
        public bool StandbySent { get; set; }
        public bool OfflineVerified { get; set; }
        public bool DismountAll { get; set; }
        public bool UnplugSafe { get; set; }

        public UsbOpResultDto()
        {
            Message = "";
            Logs = new List<string>();
        }
    }

    public static class UsbDiskManager
    {
        private const uint GENERIC_READ = 0x80000000u;
        private const uint GENERIC_WRITE = 0x40000000u;
        private const uint FILE_SHARE_ALL = 0x00000007u;
        private const uint OPEN_EXISTING = 3u;

        private const uint IOCTL_SCSI_PASS_THROUGH_DIRECT = 0x0004D014u;
        private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400u;
        private const uint IOCTL_VOLUME_OFFLINE = 0x0056C00Cu;
        private const uint IOCTL_VOLUME_ONLINE = 0x0056C008u;
        private const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000u;
        private const uint FSCTL_LOCK_VOLUME = 0x00090018u;
        private const uint FSCTL_DISMOUNT_VOLUME = 0x00090020u;

        private const int BUS_TYPE_USB = 7;

        private const int WM_DEVICECHANGE = 0x0219;
        private const int DBT_DEVICEQUERYREMOVE = 0x8001;
        private const int DBT_DEVICEQUERYREMOVEFAILED = 0x8002;
        private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        private const int DBT_DEVTYP_VOLUME = 2;

        private const uint CM_LOCATE_DEVNODE_NORMAL = 0u;
        private const uint CM_LOCATE_DEVNODE_PHANTOM = 1u;
        private const uint CM_PROB_NEED_RESTART = 14u;
        private const uint CM_PROB_DISABLED = 22u;
        private const uint CM_PROB_HELD_FOR_EJECT = 47u;

        private static readonly byte[] ATA_STANDBY_IMMEDIATE_CDB = new byte[]
        {
            0x85, 0x06, 0x0C, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xA0, 0xE0, 0
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct SCSI_PASS_THROUGH_DIRECT
        {
            public ushort Length;
            public byte ScsiStatus;
            public byte PathId;
            public byte TargetId;
            public byte Lun;
            public byte CdbLength;
            public byte SenseInfoLength;
            public byte DataIn;
            public uint DataTransferLength;
            public uint TimeOutValue;
            public IntPtr DataBuffer;
            public uint SenseInfoOffset;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Cdb;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEV_BROADCAST_HDR
        {
            public uint dbch_size;
            public uint dbch_devicetype;
            public uint dbch_reserved;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            byte[] lpInBuffer,
            int nInBufferSize,
            byte[] lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "DeviceIoControl")]
        private static extern bool DeviceIoControlPtr(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            int nInBufferSize,
            IntPtr lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushFileBuffers(SafeFileHandle hFile);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint QueryDosDeviceW(string lpDeviceName, StringBuilder lpTargetPath, int ucchMax);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetVolumeMountPointW(string lpszVolumeMountPoint, string lpszVolumeName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetDriveTypeW(string lpRootPathName);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterDeviceNotificationW(IntPtr hRecipient, ref DEV_BROADCAST_HDR notificationFilter, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterDeviceNotification(IntPtr handle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_IDW(uint dnDevInst, StringBuilder Buffer, int BufferLen, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_DevNode_Status(out uint pulStatus, out uint pulProblemNumber, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Disable_DevNode(uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Enable_DevNode(uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Reenumerate_DevNode(uint dnDevInst, uint ulFlags);

        private static string GetSystemDriveLetter()
        {
            string sys = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
            return sys.Length > 0 ? char.ToUpperInvariant(sys[0]).ToString() : "C";
        }

        private static void ClassifyMedia(string model, string mediaType, long size, out string kind, out bool hasMotor)
        {
            string m = (mediaType ?? "").Trim().ToUpperInvariant();
            string ml = (model ?? "").Trim().ToLowerInvariant();
            if (m == "HDD" || ml.Contains("hard drive"))
            {
                kind = "移动机械硬盘";
                hasMotor = true;
                return;
            }
            if (m == "SSD")
            {
                kind = "移动固态硬盘";
                hasMotor = false;
                return;
            }
            if (ml.Contains("flash") || ml.Contains("u盘") || ml.Contains("usb disk") || ml.Contains("mass storage")
                || (size > 0 && size < 64L * 1024L * 1024L * 1024L && m != "HDD"))
            {
                kind = "U盘 / 闪存盘";
                hasMotor = false;
                return;
            }
            kind = "移动硬盘";
            hasMotor = true;
        }

        private static string ResolveParentDeviceIdFast(string pnpId)
        {
            if (string.IsNullOrEmpty(pnpId)) return "";
            try
            {
                uint dn, parent;
                if (CM_Locate_DevNodeW(out dn, pnpId, CM_LOCATE_DEVNODE_NORMAL) == 0 && CM_Get_Parent(out parent, dn, 0) == 0)
                {
                    StringBuilder buf = new StringBuilder(512);
                    if (CM_Get_Device_IDW(parent, buf, buf.Capacity, 0) == 0)
                        return buf.ToString().Trim();
                }
            }
            catch { }
            return "";
        }

        private static string MapPartitionStatus(object rawStatus)
        {
            if (rawStatus == null) return "";
            int st;
            try { st = Convert.ToInt32(rawStatus); }
            catch { return Convert.ToString(rawStatus) ?? ""; }
            switch (st)
            {
                case 1: return "Online";
                case 5: return "Offline";
                case 3: return "NoMedia";
                case 4: return "Failed";
                default: return st.ToString();
            }
        }

        private static string MapPhysicalMediaType(object rawMedia)
        {
            if (rawMedia == null) return "";
            int mt;
            try { mt = Convert.ToInt32(rawMedia); }
            catch { return Convert.ToString(rawMedia) ?? ""; }
            switch (mt)
            {
                case 3: return "HDD";
                case 4: return "SSD";
                case 5: return "SCM";
                default: return "";
            }
        }

        public static List<UsbDiskDto> EnumerateUsbDisks(AppConfig cfg)
        {
            List<UsbDiskDto> outList = new List<UsbDiskDto>();
            try
            {
                // Run Storage PhysicalDisk, Win32_DiskDrive (for PNP ID -> cfgmgr32 parent), and MSFT_Disk in fast native WMI queries
                Dictionary<int, string> mediaByDisk = new Dictionary<int, string>();
                Dictionary<int, string> pnpByDisk = new Dictionary<int, string>();

                Task tMedia = Task.Factory.StartNew(() =>
                {
                    try
                    {
                        using (ManagementObjectSearcher pd = new ManagementObjectSearcher(
                            @"root\Microsoft\Windows\Storage",
                            "SELECT DeviceId, MediaType FROM MSFT_PhysicalDisk WHERE BusType = 7"))
                        {
                            foreach (ManagementObject o in pd.Get())
                            {
                                int devNum;
                                if (int.TryParse(Convert.ToString(o["DeviceId"]), out devNum))
                                    mediaByDisk[devNum] = MapPhysicalMediaType(o["MediaType"]);
                            }
                        }
                    }
                    catch { }
                });

                Task tPnp = Task.Factory.StartNew(() =>
                {
                    try
                    {
                        using (ManagementObjectSearcher wd = new ManagementObjectSearcher(
                            @"root\CIMV2",
                            "SELECT Index, PNPDeviceID FROM Win32_DiskDrive WHERE InterfaceType = 'USB'"))
                        {
                            foreach (ManagementObject o in wd.Get())
                            {
                                int idx = Convert.ToInt32(o["Index"]);
                                string pnp = Convert.ToString(o["PNPDeviceID"]) ?? "";
                                if (!string.IsNullOrEmpty(pnp)) pnpByDisk[idx] = pnp;
                            }
                        }
                    }
                    catch { }
                });

                List<UsbDiskDto> rawDisks = new List<UsbDiskDto>();
                using (ManagementObjectSearcher ds = new ManagementObjectSearcher(
                    @"root\Microsoft\Windows\Storage",
                    "SELECT Number, FriendlyName, SerialNumber, Size, BusType FROM MSFT_Disk WHERE BusType = 7"))
                {
                    foreach (ManagementObject d in ds.Get())
                    {
                        int num = Convert.ToInt32(d["Number"]);
                        long sizeBytes = 0;
                        try { sizeBytes = Convert.ToInt64(d["Size"]); } catch { }
                        string model = (Convert.ToString(d["FriendlyName"]) ?? "").Trim();
                        if (string.IsNullOrEmpty(model)) model = "USB 存储设备";
                        string serial = (Convert.ToString(d["SerialNumber"]) ?? "").Trim();

                        rawDisks.Add(new UsbDiskDto
                        {
                            Number = num,
                            Model = model,
                            Serial = serial,
                            SizeBytes = sizeBytes,
                            SizeText = sizeBytes > 0 ? FormatUtil.Bytes(sizeBytes) : "未知",
                        });
                    }
                }

                Task.WaitAll(tMedia, tPnp);
                string sysLetter = GetSystemDriveLetter();

                for (int i = 0; i < rawDisks.Count; i++)
                {
                    UsbDiskDto dto = rawDisks[i];
                    string media;
                    if (mediaByDisk.TryGetValue(dto.Number, out media)) dto.MediaType = media;

                    string pnpId;
                    if (pnpByDisk.TryGetValue(dto.Number, out pnpId))
                    {
                        dto.PnpId = pnpId;
                        dto.ParentId = ResolveParentDeviceIdFast(pnpId);
                    }

                    string kind;
                    bool hasMotor;
                    ClassifyMedia(dto.Model, dto.MediaType, dto.SizeBytes, out kind, out hasMotor);
                    dto.Kind = kind;
                    dto.HasMotor = hasMotor;

                    List<UsbPartitionDto> parts = new List<UsbPartitionDto>();
                    List<string> letters = new List<string>();
                    using (ManagementObjectSearcher ps = new ManagementObjectSearcher(
                        @"root\Microsoft\Windows\Storage",
                        "SELECT PartitionNumber, DriveLetter, OperationalStatus, AccessPaths, IsSystem, IsBoot FROM MSFT_Partition WHERE DiskNumber = " + dto.Number))
                    {
                        foreach (ManagementObject p in ps.Get())
                        {
                            string letter = "";
                            object rawL = p["DriveLetter"];
                            if (rawL != null)
                            {
                                string ls = Convert.ToString(rawL).Trim().ToUpperInvariant();
                                if (ls.Length == 1 && ls[0] >= 'A' && ls[0] <= 'Z') letter = ls;
                            }

                            bool isSys = false;
                            try { isSys = Convert.ToBoolean(p["IsSystem"]) || Convert.ToBoolean(p["IsBoot"]); } catch { }
                            if (isSys || (!string.IsNullOrEmpty(letter) && letter == sysLetter)) continue;

                            string stStr = MapPartitionStatus(p["OperationalStatus"]);
                            string label = "";
                            if (!string.IsNullOrEmpty(letter) && stStr == "Online")
                            {
                                try { label = (new DriveInfo(letter + @":\").VolumeLabel ?? "").Trim(); }
                                catch { label = ""; }
                            }

                            List<string> guids = new List<string>();
                            string[] paths = p["AccessPaths"] as string[];
                            if (paths != null)
                            {
                                for (int k = 0; k < paths.Length; k++)
                                {
                                    string ap = paths[k] ?? "";
                                    if (ap.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
                                        guids.Add(ap.TrimEnd('\\'));
                                }
                            }

                            parts.Add(new UsbPartitionDto
                            {
                                PartitionNumber = Convert.ToInt32(p["PartitionNumber"]),
                                Letter = letter,
                                Label = label,
                                Status = stStr,
                                GuidPaths = guids,
                            });
                            if (!string.IsNullOrEmpty(letter) && !letters.Contains(letter)) letters.Add(letter);
                        }
                    }

                    letters.Sort(StringComparer.OrdinalIgnoreCase);
                    bool anyOffline = false;
                    bool anyOnline = false;
                    string firstLabel = "";
                    for (int j = 0; j < parts.Count; j++)
                    {
                        if (string.IsNullOrEmpty(firstLabel) && !string.IsNullOrEmpty(parts[j].Label))
                            firstLabel = parts[j].Label;
                        if (parts[j].Status == "Offline") anyOffline = true;
                        else if (parts[j].Status == "Online") anyOnline = true;
                    }

                    bool isAllOffline = parts.Count > 0 && anyOffline && !anyOnline;
                    List<string> dispParts = new List<string>();
                    for (int j = 0; j < letters.Count; j++) dispParts.Add(letters[j] + ":");
                    string dispLetters = dispParts.Count > 0 ? string.Join("、", dispParts.ToArray()) : "(无盘符)";
                    if (!string.IsNullOrEmpty(firstLabel)) dispLetters += " " + firstLabel;

                    dto.Letters = letters;
                    dto.DisplayLetters = dispLetters;
                    dto.IsOffline = isAllOffline;
                    dto.IsEncryptedBridge = dto.Model.IndexOf("EAGET", StringComparison.OrdinalIgnoreCase) >= 0;
                    dto.Partitions = parts;

                    if (isAllOffline) dto.StatusText = "脱机保护中（已弹出停转）";
                    else if (anyOnline) dto.StatusText = "在线使用中";
                    else if (parts.Count == 0) dto.StatusText = "未分区 / 裸盘";
                    else dto.StatusText = "就绪";

                    outList.Add(dto);
                }

                // Cache online USB storage parent InstanceIds so system-tray ejected disks remain recoverable without replugging
                if (cfg != null && outList.Count > 0)
                {
                    bool changed = false;
                    lock (cfg)
                    {
                        if (cfg.UsbParentCache == null) cfg.UsbParentCache = new List<UsbParentCacheItem>();
                        Dictionary<string, UsbParentCacheItem> map = new Dictionary<string, UsbParentCacheItem>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < cfg.UsbParentCache.Count; i++)
                        {
                            UsbParentCacheItem ci = cfg.UsbParentCache[i];
                            if (ci != null && !string.IsNullOrEmpty(ci.ParentId)) map[ci.ParentId] = ci;
                        }
                        for (int i = 0; i < outList.Count; i++)
                        {
                            UsbDiskDto it = outList[i];
                            if (string.IsNullOrEmpty(it.ParentId) || !it.ParentId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase)) continue;
                            UsbParentCacheItem existing;
                            string joinedL = string.Join(",", it.Letters.ToArray());
                            if (!map.TryGetValue(it.ParentId, out existing)
                                || existing.Model != it.Model
                                || existing.SizeBytes != it.SizeBytes
                                || string.Join(",", (existing.Letters ?? new List<string>()).ToArray()) != joinedL)
                            {
                                map[it.ParentId] = new UsbParentCacheItem
                                {
                                    ParentId = it.ParentId,
                                    Model = it.Model,
                                    Letters = new List<string>(it.Letters),
                                    SizeBytes = it.SizeBytes,
                                };
                                changed = true;
                            }
                        }
                        if (changed)
                        {
                            List<UsbParentCacheItem> next = new List<UsbParentCacheItem>(map.Values);
                            if (next.Count > 30) next.RemoveRange(30, next.Count - 30);
                            cfg.UsbParentCache = next;
                            ConfigStore.Save(cfg);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ConfigStore.LogError("UsbDiskManager.Enumerate", ex);
            }
            return outList;
        }

        private sealed class RawEjectedNode
        {
            public string ParentId;
            public string FriendlyName;
            public uint Problem;
        }

        private static List<RawEjectedNode> QueryEjectedUsbNodesRaw(AppConfig cfg)
        {
            Dictionary<string, RawEjectedNode> found = new Dictionary<string, RawEjectedNode>(StringComparer.OrdinalIgnoreCase);

            // Fast (< 1ms) cfgmgr32 check over known cached storage bridges first
            if (cfg != null)
            {
                List<UsbParentCacheItem> cacheCopy;
                lock (cfg) { cacheCopy = cfg.UsbParentCache != null ? new List<UsbParentCacheItem>(cfg.UsbParentCache) : new List<UsbParentCacheItem>(); }
                for (int i = 0; i < cacheCopy.Count; i++)
                {
                    string pid = cacheCopy[i].ParentId;
                    if (string.IsNullOrEmpty(pid)) continue;
                    uint dn;
                    if (CM_Locate_DevNodeW(out dn, pid, CM_LOCATE_DEVNODE_PHANTOM) == 0)
                    {
                        uint st, prob;
                        if (CM_Get_DevNode_Status(out st, out prob, dn, 0) == 0
                            && (prob == CM_PROB_HELD_FOR_EJECT || prob == CM_PROB_DISABLED || prob == CM_PROB_NEED_RESTART))
                        {
                            found[pid] = new RawEjectedNode { ParentId = pid, FriendlyName = cacheCopy[i].Model, Problem = prob };
                        }
                    }
                }
            }

            // Also scan Win32_PnPEntity for any uncached Mass Storage device in error state
            try
            {
                using (ManagementObjectSearcher pn = new ManagementObjectSearcher(
                    @"root\CIMV2",
                    "SELECT DeviceID, Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass = 'USB' AND ConfigManagerErrorCode <> 0"))
                {
                    foreach (ManagementObject o in pn.Get())
                    {
                        string pid = (Convert.ToString(o["DeviceID"]) ?? "").Trim();
                        if (string.IsNullOrEmpty(pid) || !pid.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase)) continue;
                        uint prob = 0;
                        try { prob = Convert.ToUInt32(o["ConfigManagerErrorCode"]); } catch { }
                        if (prob != CM_PROB_HELD_FOR_EJECT && prob != CM_PROB_DISABLED && prob != CM_PROB_NEED_RESTART) continue;

                        string name = (Convert.ToString(o["Name"]) ?? "").Trim();
                        if (!found.ContainsKey(pid) && name.IndexOf("Mass Storage", StringComparison.OrdinalIgnoreCase) >= 0)
                            found[pid] = new RawEjectedNode { ParentId = pid, FriendlyName = name, Problem = prob };
                    }
                }
            }
            catch { }

            return new List<RawEjectedNode>(found.Values);
        }

        private static List<UsbDiskDto> BuildEjectedParentDtos(AppConfig cfg, List<RawEjectedNode> rawNodes, HashSet<string> activeParents)
        {
            List<UsbDiskDto> outList = new List<UsbDiskDto>();
            if (rawNodes == null || rawNodes.Count == 0) return outList;

            Dictionary<string, UsbParentCacheItem> cacheMap = new Dictionary<string, UsbParentCacheItem>(StringComparer.OrdinalIgnoreCase);
            if (cfg != null)
            {
                lock (cfg)
                {
                    if (cfg.UsbParentCache != null)
                    {
                        for (int i = 0; i < cfg.UsbParentCache.Count; i++)
                        {
                            UsbParentCacheItem ci = cfg.UsbParentCache[i];
                            if (ci != null && !string.IsNullOrEmpty(ci.ParentId)) cacheMap[ci.ParentId] = ci;
                        }
                    }
                }
            }

            for (int i = 0; i < rawNodes.Count; i++)
            {
                RawEjectedNode n = rawNodes[i];
                if (activeParents != null && activeParents.Contains(n.ParentId)) continue;

                UsbParentCacheItem cached;
                cacheMap.TryGetValue(n.ParentId, out cached);
                List<string> letters = cached != null && cached.Letters != null ? new List<string>(cached.Letters) : new List<string>();
                string model = cached != null && !string.IsNullOrEmpty(cached.Model) ? cached.Model : n.FriendlyName;
                if (string.IsNullOrEmpty(model)) model = "USB 存储设备";
                long sizeBytes = cached != null ? cached.SizeBytes : 0L;
                string stTxt = n.Problem == CM_PROB_HELD_FOR_EJECT
                    ? "被系统弹出锁定（可免拔线重置恢复）"
                    : (n.Problem == CM_PROB_DISABLED ? "已被禁用（可点击重置恢复）" : "设备待重置");

                List<string> dispParts = new List<string>();
                for (int j = 0; j < letters.Count; j++) dispParts.Add(letters[j] + ":");
                string dispLetters = dispParts.Count > 0 ? string.Join("、", dispParts.ToArray()) : "(已系统弹出)";

                outList.Add(new UsbDiskDto
                {
                    Number = -1,
                    Model = model,
                    SizeBytes = sizeBytes,
                    SizeText = sizeBytes > 0 ? FormatUtil.Bytes(sizeBytes) : "待重联",
                    Kind = "USB 存储设备（系统弹出/禁用状态）",
                    HasMotor = true,
                    Letters = letters,
                    DisplayLetters = dispLetters,
                    StatusText = stTxt,
                    IsOffline = true,
                    IsEncryptedBridge = model.IndexOf("EAGET", StringComparison.OrdinalIgnoreCase) >= 0,
                    ParentId = n.ParentId,
                    IsEjectedParent = true,
                });
            }
            return outList;
        }

        public static List<UsbDiskDto> EnumerateAllUsbEntries(AppConfig cfg)
        {
            Task<List<RawEjectedNode>> tEjected = Task.Factory.StartNew(() => QueryEjectedUsbNodesRaw(cfg));
            List<UsbDiskDto> active = EnumerateUsbDisks(cfg);
            HashSet<string> activeParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < active.Count; i++)
            {
                if (!string.IsNullOrEmpty(active[i].ParentId)) activeParents.Add(active[i].ParentId);
            }
            List<UsbDiskDto> ejected = BuildEjectedParentDtos(cfg, tEjected.Result, activeParents);
            if (ejected.Count > 0) active.AddRange(ejected);
            return active;
        }

        private static SafeFileHandle OpenRw(string path)
        {
            SafeFileHandle h = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h != null && !h.IsInvalid) return h;
            if (h != null) h.Dispose();
            return null;
        }

        private static int QueryBusType(SafeFileHandle h)
        {
            byte[] q = new byte[12];
            byte[] outBuf = new byte[1024];
            uint ret;
            bool ok = DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, q.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero);
            if (!ok || ret < 32) return -1;
            return BitConverter.ToInt32(outBuf, 28);
        }

        private static bool SendAtaStandbyImmediate(SafeFileHandle h)
        {
            int sptdSize = Marshal.SizeOf(typeof(SCSI_PASS_THROUGH_DIRECT));
            int totalSize = sptdSize + 32 + 16;
            IntPtr buf = Marshal.AllocHGlobal(totalSize);
            try
            {
                for (int i = 0; i < totalSize; i++) Marshal.WriteByte(buf, i, 0);
                SCSI_PASS_THROUGH_DIRECT s = new SCSI_PASS_THROUGH_DIRECT
                {
                    Length = (ushort)sptdSize,
                    CdbLength = 16,
                    SenseInfoLength = 32,
                    DataIn = 2,
                    DataTransferLength = 0,
                    TimeOutValue = 8,
                    DataBuffer = IntPtr.Add(buf, sptdSize + 32),
                    SenseInfoOffset = (uint)sptdSize,
                    Cdb = (byte[])ATA_STANDBY_IMMEDIATE_CDB.Clone(),
                };
                Marshal.StructureToPtr(s, buf, false);
                uint ret;
                bool ok = DeviceIoControlPtr(h, IOCTL_SCSI_PASS_THROUGH_DIRECT, buf, totalSize, buf, totalSize, out ret, IntPtr.Zero);
                byte scsiStatus = Marshal.ReadByte(buf, 2);
                return ok && scsiStatus == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        private static bool Fsctl(SafeFileHandle h, uint code, out int winErr)
        {
            uint ret;
            bool ok = DeviceIoControlPtr(h, code, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
            winErr = ok ? 0 : Marshal.GetLastWin32Error();
            return ok;
        }

        private static string ExplainWinErr(int err)
        {
            switch (err)
            {
                case 5: return "拒绝访问（权限不足）";
                case 21: return "设备未就绪";
                case 31: return "设备内部错误";
                case 32: return "该卷上有文件正被其他程序打开占用";
                case 33: return "卷锁定被其他打开的句柄阻挡";
                case 170: return "资源正被占用（等待超时）";
                case 430: return "卷正在被其他进程使用";
                default: return "系统错误码 " + err;
            }
        }

        private static List<string> QueryDiskPartitionStatuses(int diskNumber)
        {
            List<string> vals = new List<string>();
            if (diskNumber < 0) return vals;
            try
            {
                using (ManagementObjectSearcher ps = new ManagementObjectSearcher(
                    @"root\Microsoft\Windows\Storage",
                    "SELECT OperationalStatus, IsSystem, IsBoot FROM MSFT_Partition WHERE DiskNumber = " + diskNumber))
                {
                    foreach (ManagementObject p in ps.Get())
                    {
                        bool isSys = false;
                        try { isSys = Convert.ToBoolean(p["IsSystem"]) || Convert.ToBoolean(p["IsBoot"]); } catch { }
                        if (isSys) continue;
                        string st = MapPartitionStatus(p["OperationalStatus"]);
                        if (!string.IsNullOrEmpty(st)) vals.Add(st);
                    }
                }
            }
            catch { }
            return vals;
        }

        private static List<KeyValuePair<string, string>> CollectVolumeOpeners(UsbDiskDto disk)
        {
            List<KeyValuePair<string, string>> openers = new List<KeyValuePair<string, string>>();
            HashSet<string> seenLetters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string sysLetter = GetSystemDriveLetter();
            if (disk == null || disk.Partitions == null) return openers;

            for (int i = 0; i < disk.Partitions.Count; i++)
            {
                UsbPartitionDto p = disk.Partitions[i];
                string l = (p.Letter ?? "").Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(l) && (l == sysLetter || seenLetters.Contains(l))) continue;

                string gp = "";
                if (p.GuidPaths != null)
                {
                    for (int j = 0; j < p.GuidPaths.Count; j++)
                    {
                        string cand = p.GuidPaths[j];
                        if (!string.IsNullOrEmpty(cand) && cand.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
                        {
                            gp = cand.TrimEnd('\\');
                            break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(gp))
                    openers.Add(new KeyValuePair<string, string>(gp, l));
                else if (!string.IsNullOrEmpty(l))
                    openers.Add(new KeyValuePair<string, string>(@"\\.\" + l + ":", l));
                else
                    continue;

                if (!string.IsNullOrEmpty(l)) seenLetters.Add(l);
            }
            return openers;
        }

        private static bool SetDriveLettersHidden(AppConfig cfg, List<string> letters, bool hide)
        {
            if (letters == null || letters.Count == 0 || cfg == null) return false;
            int maskBits = 0;
            List<string> validLetters = new List<string>();
            for (int i = 0; i < letters.Count; i++)
            {
                string l = (letters[i] ?? "").Trim().ToUpperInvariant();
                if (l.Length == 1 && l[0] >= 'A' && l[0] <= 'Z')
                {
                    maskBits |= 1 << (l[0] - 'A');
                    validLetters.Add(l);
                }
            }
            if (maskBits == 0) return false;

            const string subKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey))
                {
                    if (key == null) return false;
                    object curObj = key.GetValue("NoDrives", null);
                    bool hadVal = curObj != null;
                    int curVal = hadVal ? Convert.ToInt32(curObj) : 0;

                    lock (cfg)
                    {
                        int ourMask = cfg.UsbNoDrivesOurMask;
                        if (hide)
                        {
                            if (ourMask == 0)
                            {
                                cfg.UsbNoDrivesSavedMask = curVal;
                                cfg.UsbNoDrivesHadValue = hadVal;
                            }
                            ourMask |= maskBits;
                            key.SetValue("NoDrives", curVal | maskBits, RegistryValueKind.DWord);
                        }
                        else
                        {
                            int saved = cfg.UsbNoDrivesSavedMask;
                            int remainingOur = ourMask & ~maskBits;
                            int newVal = (curVal & ~ourMask) | remainingOur | (saved & maskBits);
                            ourMask = remainingOur;
                            if (newVal != 0 || (ourMask == 0 && cfg.UsbNoDrivesHadValue))
                                key.SetValue("NoDrives", newVal, RegistryValueKind.DWord);
                            else
                                key.DeleteValue("NoDrives", false);
                        }
                        cfg.UsbNoDrivesOurMask = ourMask;
                        ConfigStore.Save(cfg);
                    }
                }

                for (int i = 0; i < validLetters.Count; i++)
                {
                    string root = validLetters[i] + @":\";
                    IntPtr p = Marshal.StringToHGlobalUni(root);
                    try { SHChangeNotify(hide ? 0x00000080 : 0x00000040, 0x1005u, p, IntPtr.Zero); }
                    finally { Marshal.FreeHGlobal(p); }
                }
                SHChangeNotify(0x08000000, 0x0000u, IntPtr.Zero, IntPtr.Zero);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private sealed class VolumeEjectOutcome
        {
            public string Path;
            public bool LockOk;
            public bool DismountOk;
            public bool OfflineOk;
            public bool StandbyOk;
            public int BusyErr;
        }

        private static VolumeEjectOutcome EjectOneVolume(string path)
        {
            VolumeEjectOutcome info = new VolumeEjectOutcome { Path = path };
            using (SafeFileHandle h = OpenRw(path))
            {
                if (h == null)
                {
                    info.BusyErr = Marshal.GetLastWin32Error();
                    return info;
                }
                if (QueryBusType(h) != BUS_TYPE_USB)
                {
                    info.BusyErr = -999;
                    return info;
                }

                FlushFileBuffers(h);

                int dummyErr;
                for (int retry = 0; retry < 8; retry++)
                {
                    if (Fsctl(h, FSCTL_LOCK_VOLUME, out dummyErr))
                    {
                        info.LockOk = true;
                        break;
                    }
                    Thread.Sleep(120);
                }

                for (int retry = 0; retry < 3; retry++)
                {
                    int err;
                    if (Fsctl(h, FSCTL_DISMOUNT_VOLUME, out err))
                    {
                        info.DismountOk = true;
                        break;
                    }
                    info.BusyErr = err;
                    Thread.Sleep(120);
                }

                uint ret;
                for (int retry = 0; retry < 4; retry++)
                {
                    if (DeviceIoControlPtr(h, IOCTL_VOLUME_OFFLINE, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
                    {
                        info.OfflineOk = true;
                        break;
                    }
                    Thread.Sleep(120);
                }

                bool st1 = SendAtaStandbyImmediate(h);
                Thread.Sleep(350);
                bool st2 = SendAtaStandbyImmediate(h);
                info.StandbyOk = st1 || st2;
            }
            return info;
        }

        public static UsbOpResultDto EjectAndSpinDown(AppConfig cfg, int diskNumber, bool hideDriveIcons)
        {
            UsbOpResultDto res = new UsbOpResultDto();
            List<UsbDiskDto> disks = EnumerateUsbDisks(cfg);
            UsbDiskDto disk = null;
            for (int i = 0; i < disks.Count; i++)
            {
                if (disks[i].Number == diskNumber) { disk = disks[i]; break; }
            }
            if (disk == null)
            {
                res.Ok = false;
                res.Message = "没有找到对应的 USB 移动磁盘（仅支持 USB 总线外接盘，内置与系统盘已拦截保护）。";
                return res;
            }

            string letterDesc = disk.Letters.Count > 0 ? string.Join(",", disk.Letters.ToArray()) : "无盘符";
            string labelDesc = string.Format("Disk {0} ({1}) [{2}]", disk.Number, disk.Model, letterDesc);
            res.Logs.Add("目标：" + labelDesc);

            List<KeyValuePair<string, string>> openers = CollectVolumeOpeners(disk);
            List<VolumeEjectOutcome> results = new List<VolumeEjectOutcome>();

            if (openers.Count > 0)
            {
                for (int i = 0; i < openers.Count; i++)
                {
                    VolumeEjectOutcome r = EjectOneVolume(openers[i].Key);
                    results.Add(r);
                    res.Logs.Add(string.Format(
                        "{0} 锁卷={1} 卸载NTFS={2} OFFLINE={3} STANDBY={4}{5}",
                        r.Path,
                        r.LockOk ? "Y" : "N",
                        r.DismountOk ? "Y" : "N",
                        r.OfflineOk ? "Y" : "N",
                        r.StandbyOk ? "Y" : "N",
                        r.BusyErr != 0 && !r.DismountOk ? (" (" + ExplainWinErr(r.BusyErr) + ")") : ""));
                }
            }
            else
            {
                string raw = @"\\.\PhysicalDrive" + disk.Number;
                using (SafeFileHandle hr = OpenRw(raw))
                {
                    if (hr != null && QueryBusType(hr) == BUS_TYPE_USB)
                    {
                        FlushFileBuffers(hr);
                        bool sb = SendAtaStandbyImmediate(hr);
                        results.Add(new VolumeEjectOutcome
                        {
                            Path = raw,
                            LockOk = true,
                            DismountOk = true,
                            OfflineOk = true,
                            StandbyOk = sb,
                        });
                        res.Logs.Add(string.Format("裸盘 {0} STANDBY={1}", raw, sb ? "Y" : "N"));
                    }
                }
            }

            if (results.Count == 0)
            {
                res.Ok = false;
                res.Message = string.Format("无法打开 {0} 的 USB 卷句柄。若此前点过系统托盘“弹出”，请点「重置USB桥」免拔线恢复。", disk.Model);
                return res;
            }

            if (hideDriveIcons && disk.Letters.Count > 0)
                SetDriveLettersHidden(cfg, disk.Letters, true);

            // Fast polling instead of fixed 1800ms sleep + slow PowerShell
            bool anyOnline = false;
            bool partCountGt0 = disk.Partitions.Count > 0;
            for (int poll = 0; poll < 7; poll++)
            {
                Thread.Sleep(200);
                List<string> statuses = QueryDiskPartitionStatuses(disk.Number);
                anyOnline = false;
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i] == "Online") { anyOnline = true; break; }
                }
                if (!partCountGt0 || !anyOnline) break;
            }

            bool offOkAny = false;
            int standbyOkCount = 0;
            int lockCount = 0;
            bool dismountAll = true;
            List<string> busyMsgs = new List<string>();

            for (int i = 0; i < results.Count; i++)
            {
                VolumeEjectOutcome r = results[i];
                if (r.OfflineOk) offOkAny = true;
                if (r.StandbyOk) standbyOkCount++;
                if (r.LockOk) lockCount++;
                if ((r.OfflineOk || r.DismountOk) && !r.DismountOk) dismountAll = false;
                if (r.BusyErr != 0 && !r.DismountOk && r.BusyErr != -999)
                {
                    string ex = ExplainWinErr(r.BusyErr);
                    if (!busyMsgs.Contains(ex)) busyMsgs.Add(ex);
                }
            }

            bool offlineVerified = offOkAny && (!partCountGt0 || !anyOnline);
            bool unplugSafe = offlineVerified && dismountAll && busyMsgs.Count == 0;

            if (!offlineVerified)
            {
                bool pass2Ok = false;
                for (int i = 0; i < openers.Count; i++)
                {
                    VolumeEjectOutcome r2 = EjectOneVolume(openers[i].Key);
                    if (r2.OfflineOk) pass2Ok = true;
                    if (r2.StandbyOk) standbyOkCount++;
                }
                offlineVerified = pass2Ok;
                unplugSafe = false;
            }

            res.LockSent = lockCount > 0;
            res.StandbySent = standbyOkCount > 0;
            res.OfflineVerified = offlineVerified;
            res.DismountAll = dismountAll;
            res.UnplugSafe = unplugSafe;
            res.Ok = offlineVerified;

            if (unplugSafe)
            {
                if (res.StandbySent && disk.HasMotor)
                    res.Message = string.Format("已干净弹出并停转！{0} NTFS 事务日志已关闭、分区脱机、马达停转；现在可直接拔线收纳，或下次点「恢复挂载」免拔线使用。", disk.Model);
                else
                    res.Message = string.Format("已干净弹出卸载！{0}（{1}）已完成 NTFS 卸载与脱机保护，可直接拔线或下次点「恢复挂载」。", disk.Model, disk.Kind);
            }
            else if (offlineVerified)
            {
                res.Message = string.Format(
                    "已完成脱机与停转，但 NTFS 卷卸载未完全成功（{0}）。请先关闭停留在 {1} 盘的文件夹窗口或播放器后重新点一次「弹出并停转」，确认干净后再拔线。",
                    busyMsgs.Count > 0 ? string.Join("；", busyMsgs.ToArray()) : "系统句柄暂忙",
                    letterDesc);
            }
            else
            {
                res.Message = string.Format("未能完全脱机：{0}，请先关闭正在占用该盘的窗口或程序后重试。", disk.Model);
            }
            return res;
        }

        private static UsbOpResultDto OnlineVolumes(AppConfig cfg, UsbDiskDto disk)
        {
            UsbOpResultDto res = new UsbOpResultDto();
            res.Logs.Add(string.Format("恢复目标：Disk {0} ({1})", disk.Number, disk.Model));
            List<KeyValuePair<string, string>> openers = CollectVolumeOpeners(disk);
            int onOkCount = 0;

            for (int i = 0; i < openers.Count; i++)
            {
                string path = openers[i].Key;
                using (SafeFileHandle h = OpenRw(path))
                {
                    if (h == null) continue;
                    if (QueryBusType(h) != BUS_TYPE_USB) continue;
                    bool ok = false;
                    uint ret;
                    for (int retry = 0; retry < 4; retry++)
                    {
                        if (DeviceIoControlPtr(h, IOCTL_VOLUME_ONLINE, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
                        {
                            ok = true;
                            break;
                        }
                        Thread.Sleep(150);
                    }
                    if (ok) onOkCount++;
                    res.Logs.Add(string.Format("{0} ONLINE={1}", path, ok ? "成功" : "失败"));
                }
            }

            if (disk.Letters.Count > 0) SetDriveLettersHidden(cfg, disk.Letters, false);

            bool anyOnline = false;
            bool hasAccess = false;
            bool remountedOnce = false;

            for (int poll = 0; poll < 8; poll++)
            {
                Thread.Sleep(200);
                if (!remountedOnce && poll >= 2)
                {
                    remountedOnce = true;
                    for (int i = 0; i < disk.Letters.Count; i++)
                    {
                        string l = disk.Letters[i];
                        string root = l + @":\";
                        if (!Directory.Exists(root))
                        {
                            for (int j = 0; j < disk.Partitions.Count; j++)
                            {
                                UsbPartitionDto pt = disk.Partitions[j];
                                if (string.Equals(pt.Letter, l, StringComparison.OrdinalIgnoreCase) && pt.GuidPaths.Count > 0)
                                {
                                    SetVolumeMountPointW(root, pt.GuidPaths[0] + @"\");
                                    break;
                                }
                            }
                        }
                    }
                }

                List<string> statuses = QueryDiskPartitionStatuses(disk.Number);
                anyOnline = false;
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i] == "Online") { anyOnline = true; break; }
                }
                hasAccess = false;
                for (int i = 0; i < disk.Letters.Count; i++)
                {
                    if (Directory.Exists(disk.Letters[i] + @":\")) { hasAccess = true; break; }
                }

                if ((disk.Letters.Count == 0 && (anyOnline || onOkCount > 0)) || (anyOnline && hasAccess))
                    break;
            }

            for (int i = 0; i < disk.Letters.Count; i++)
            {
                IntPtr p = Marshal.StringToHGlobalUni(disk.Letters[i] + @":\");
                try { SHChangeNotify(0x00000040, 0x1005u, p, IntPtr.Zero); }
                finally { Marshal.FreeHGlobal(p); }
            }

            res.Ok = anyOnline || hasAccess || (onOkCount > 0 && disk.Letters.Count == 0);
            res.Message = res.Ok
                ? string.Format("恢复并挂载成功！{0}（{1}）已重新上线，可直接打开使用。", disk.Model, disk.DisplayLetters)
                : string.Format("尚未确认卷上线：{0}", disk.Model);
            return res;
        }

        private static string RunPnputil(string args, out int exitCode)
        {
            exitCode = -1;
            try
            {
                string pnp = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
                if (!File.Exists(pnp)) pnp = "pnputil.exe";
                ProcessStartInfo psi = new ProcessStartInfo(pnp, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using (Process p = Process.Start(psi))
                {
                    string outTxt = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return "TIMEOUT"; }
                    exitCode = p.ExitCode;
                    return (outTxt ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private static string FindTargetParentId(AppConfig cfg, string hint)
        {
            List<RawEjectedNode> ejected = QueryEjectedUsbNodesRaw(cfg);
            HashSet<string> ejectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ejected.Count; i++) ejectedIds.Add(ejected[i].ParentId);

            if (cfg != null)
            {
                lock (cfg)
                {
                    List<UsbParentCacheItem> cache = cfg.UsbParentCache ?? new List<UsbParentCacheItem>();
                    if (!string.IsNullOrEmpty(hint))
                    {
                        for (int i = 0; i < cache.Count; i++)
                        {
                            UsbParentCacheItem c = cache[i];
                            if (c == null || string.IsNullOrEmpty(c.ParentId)) continue;
                            if (c.Letters != null && c.Letters.Exists(l => hint.IndexOf(l, StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                if (ejectedIds.Contains(c.ParentId) || cache.Count == 1) return c.ParentId;
                            }
                        }
                    }
                    if (ejected.Count == 1) return ejected[0].ParentId;
                    if (ejected.Count == 0 && cache.Count > 0) return cache[0].ParentId;
                }
            }
            return ejected.Count > 0 ? ejected[0].ParentId : "";
        }

        public static UsbOpResultDto AdminResetRestore(AppConfig cfg, string parentId, List<string> cachedLetters, string modelHint)
        {
            UsbOpResultDto res = new UsbOpResultDto();
            string targetPid = (parentId ?? "").Trim();
            if (string.IsNullOrEmpty(targetPid)) targetPid = FindTargetParentId(cfg, modelHint);

            if (string.IsNullOrEmpty(targetPid) || !targetPid.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase))
            {
                res.Ok = false;
                res.Message = "未能定位可安全重置的 USB 存储父节点（为保护键鼠等 USB Hub，已拒绝盲目重置）。请确认 USB 线仍插在电脑上。";
                return res;
            }

            // Secondary safety guard: must be in cached storage bridge list OR report 'Mass Storage'
            bool inCache = false;
            if (cfg != null)
            {
                lock (cfg)
                {
                    if (cfg.UsbParentCache != null)
                    {
                        for (int i = 0; i < cfg.UsbParentCache.Count; i++)
                        {
                            if (string.Equals(cfg.UsbParentCache[i].ParentId, targetPid, StringComparison.OrdinalIgnoreCase))
                            {
                                inCache = true;
                                if ((cachedLetters == null || cachedLetters.Count == 0) && cfg.UsbParentCache[i].Letters != null)
                                    cachedLetters = new List<string>(cfg.UsbParentCache[i].Letters);
                                break;
                            }
                        }
                    }
                }
            }

            if (!inCache)
            {
                string devName = "";
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                        @"root\CIMV2",
                        "SELECT Name FROM Win32_PnPEntity WHERE DeviceID = '" + targetPid.Replace(@"\", @"\\").Replace("'", @"\'") + "'"))
                    {
                        foreach (ManagementObject o in s.Get()) devName = Convert.ToString(o["Name"]) ?? "";
                    }
                }
                catch { }
                if (devName.IndexOf("Mass Storage", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    res.Ok = false;
                    res.Message = string.Format("目标节点 {0} 不是 USB 大容量存储设备，已拒绝禁用/启用操作。", targetPid);
                    return res;
                }
            }

            res.Logs.Add("开始快速重置 USB 桥接父节点：" + targetPid);

            uint devInst = 0, st0 = 0, prob0 = 0;
            int locRc = CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM);
            if (locRc == 0) CM_Get_DevNode_Status(out st0, out prob0, devInst, 0);
            res.Logs.Add(string.Format("BEFORE loc={0} prob={1}", locRc, prob0));

            if (prob0 == CM_PROB_HELD_FOR_EJECT || prob0 == CM_PROB_NEED_RESTART)
            {
                int rcPnp;
                RunPnputil("/restart-device \"" + targetPid + "\"", out rcPnp);
                res.Logs.Add("PNPUTIL_RESTART exit=" + rcPnp);
                Thread.Sleep(800);
                CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM);
            }

            int disRc = devInst != 0 ? CM_Disable_DevNode(devInst, 0) : -1;
            if (disRc != 0)
            {
                int rcPnp;
                RunPnputil("/restart-device \"" + targetPid + "\"", out rcPnp);
                Thread.Sleep(600);
                if (CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM) == 0)
                    disRc = CM_Disable_DevNode(devInst, 0);
            }
            res.Logs.Add("CM_Disable rc=" + disRc);

            Thread.Sleep(700);
            int enRc = devInst != 0 ? CM_Enable_DevNode(devInst, 0) : -1;
            if (enRc != 0)
            {
                Thread.Sleep(600);
                if (CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM) == 0)
                    enRc = CM_Enable_DevNode(devInst, 0);
            }
            res.Logs.Add("CM_Enable rc=" + enRc);

            if (enRc != 0 || prob0 != 0)
            {
                uint rootInst;
                if (CM_Locate_DevNodeW(out rootInst, null, 0) == 0) CM_Reenumerate_DevNode(rootInst, 0);
                int rcScan;
                RunPnputil("/scan-devices", out rcScan);
                res.Logs.Add("SCAN_DEVICES exit=" + rcScan);
            }

            uint finalProb = 999;
            for (int p = 0; p < 10; p++)
            {
                Thread.Sleep(300);
                uint dnNow, stNow, prNow;
                if (CM_Locate_DevNodeW(out dnNow, targetPid, CM_LOCATE_DEVNODE_NORMAL) == 0
                    && CM_Get_DevNode_Status(out stNow, out prNow, dnNow, 0) == 0)
                {
                    finalProb = prNow;
                    if (finalProb == 0) break;
                }
            }
            res.Logs.Add("FINAL prob=" + finalProb);

            if (enRc == 0 || finalProb == 0)
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    Thread.Sleep(500);
                    List<UsbDiskDto> now = EnumerateUsbDisks(cfg);
                    UsbDiskDto match = null;
                    for (int i = 0; i < now.Count; i++)
                    {
                        if (string.Equals(now[i].ParentId, targetPid, StringComparison.OrdinalIgnoreCase)) { match = now[i]; break; }
                    }
                    if (match == null && now.Count == 1) match = now[0];
                    if (match != null)
                    {
                        if (match.Letters.Count == 0 && cachedLetters != null && cachedLetters.Count > 0)
                            match.Letters = new List<string>(cachedLetters);
                        UsbOpResultDto onRes = OnlineVolumes(cfg, match);
                        for (int k = 0; k < onRes.Logs.Count; k++) res.Logs.Add(onRes.Logs[k]);
                        if (onRes.Ok)
                        {
                            res.Ok = true;
                            res.Message = string.Format("USB 桥接重置恢复成功！{0}（{1}）已免拔线重新初始化并上线。", match.Model, match.DisplayLetters);
                            return res;
                        }
                    }
                }
            }

            res.Ok = false;
            res.Message = "已尝试禁用再启用 USB 父节点，但尚未确认卷上线，请再点一次「重置USB桥」或重插一次 USB 线。";
            return res;
        }

        public static UsbOpResultDto RestoreAndMount(AppConfig cfg, int diskNumber, string parentId, bool forceReset)
        {
            if (forceReset || diskNumber < 0)
                return AdminResetRestore(cfg, parentId, null, "");

            List<UsbDiskDto> disks = EnumerateUsbDisks(cfg);
            UsbDiskDto disk = null;
            for (int i = 0; i < disks.Count; i++)
            {
                if (disks[i].Number == diskNumber) { disk = disks[i]; break; }
            }

            if (disk != null && !disk.IsEjectedParent && disk.Partitions.Count > 0)
            {
                UsbOpResultDto quick = OnlineVolumes(cfg, disk);
                if (quick.Ok) return quick;
                UsbOpResultDto resetFallback = AdminResetRestore(cfg, !string.IsNullOrEmpty(disk.ParentId) ? disk.ParentId : parentId, disk.Letters, disk.Model);
                for (int i = 0; i < quick.Logs.Count; i++) resetFallback.Logs.Insert(i, quick.Logs[i]);
                return resetFallback;
            }

            return AdminResetRestore(cfg, parentId, null, "");
        }

        // ---------------- System Tray Eject Linkage Monitor ----------------
        public static event Action<string> MonitorLog;
        private static readonly object _monLock = new object();
        private static Mutex _monMutex;
        private static bool _monOwnedMutex;
        private static Thread _monThread;
        private static NativeWindow _monWindow;
        private static bool _monRunning;
        private static readonly Dictionary<string, DateTime> _ejectLastTs = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public static bool IsEjectMonitorRunning
        {
            get { lock (_monLock) { return _monRunning; } }
        }

        private sealed class EjectMonitorWindow : NativeWindow
        {
            private IntPtr _hNotify = IntPtr.Zero;

            public void StartWindow()
            {
                CreateParams cp = new CreateParams
                {
                    Caption = "yxPcButlerUsbEjectMonitor",
                    X = 0,
                    Y = 0,
                    Width = 0,
                    Height = 0,
                    Style = 0,
                    Parent = IntPtr.Zero,
                };
                CreateHandle(cp);

                DEV_BROADCAST_HDR hdr = new DEV_BROADCAST_HDR
                {
                    dbch_size = (uint)Marshal.SizeOf(typeof(DEV_BROADCAST_HDR)),
                    dbch_devicetype = DBT_DEVTYP_VOLUME,
                    dbch_reserved = 0,
                };
                _hNotify = RegisterDeviceNotificationW(Handle, ref hdr, 0);
            }

            public void StopWindow()
            {
                if (_hNotify != IntPtr.Zero)
                {
                    try { UnregisterDeviceNotification(_hNotify); } catch { }
                    _hNotify = IntPtr.Zero;
                }
                if (Handle != IntPtr.Zero)
                {
                    try { DestroyHandle(); } catch { }
                }
            }

            protected override void WndProc(ref Message m)
            {
                try
                {
                    if (m.Msg == WM_DEVICECHANGE)
                    {
                        int wp = m.WParam.ToInt32();
                        if (wp == DBT_DEVICEQUERYREMOVE)
                        {
                            HandleQueryRemove(m.LParam);
                            m.Result = new IntPtr(1);
                            return;
                        }
                        if (wp == DBT_DEVICEQUERYREMOVEFAILED)
                        {
                            EmitMonitorLog("[系统弹出联动] 系统弹出因其他占用被取消（可点一次恢复挂载重新上线）。");
                        }
                        else if (wp == DBT_DEVICEREMOVECOMPLETE)
                        {
                            EmitMonitorLog("[系统弹出联动] USB 存储卷已安全从系统移除，现可直接拔线或用「重置USB桥」免拔线重连。");
                        }
                    }
                    else if (m.Msg == 0x0010)
                    {
                        StopWindow();
                        Application.ExitThread();
                        return;
                    }
                }
                catch { }
                base.WndProc(ref m);
            }
        }

        private static void EmitMonitorLog(string msg)
        {
            Action<string> h = MonitorLog;
            if (h != null)
            {
                try { h(msg); } catch { }
            }
        }

        private static void HandleQueryRemove(IntPtr lParam)
        {
            if (lParam == IntPtr.Zero) return;
            uint devType = (uint)Marshal.ReadInt32(lParam, 4);
            if (devType != DBT_DEVTYP_VOLUME) return;

            uint unitMask = (uint)Marshal.ReadInt32(lParam, 12);
            string sysLetter = GetSystemDriveLetter();
            DateTime now = DateTime.UtcNow;

            for (int bit = 0; bit < 26; bit++)
            {
                if (((unitMask >> bit) & 1u) == 0u) continue;
                string letter = ((char)('A' + bit)).ToString();
                if (string.Equals(letter, sysLetter, StringComparison.OrdinalIgnoreCase)) continue;

                DateTime prev;
                lock (_ejectLastTs)
                {
                    if (_ejectLastTs.TryGetValue(letter, out prev) && (now - prev).TotalSeconds < 6.0) continue;
                }

                uint drvType = GetDriveTypeW(letter + @":\");
                if (drvType != 2u && drvType != 3u) continue;

                lock (_ejectLastTs) { _ejectLastTs[letter] = now; }
                string msg = PreStopForSystemEject(letter);
                if (!string.IsNullOrEmpty(msg))
                    EmitMonitorLog("检测到系统托盘弹出请求 -> " + msg);
            }
        }

        private static string PreStopForSystemEject(string letter)
        {
            string volPath = @"\\.\" + letter + ":";
            int diskNum = -1;
            bool lockOk = false;
            bool dismountOk = false;
            bool standbyOk = false;

            using (SafeFileHandle h = OpenRw(volPath))
            {
                if (h == null) return "";
                if (QueryBusType(h) != BUS_TYPE_USB) return "";

                byte[] extOut = new byte[64];
                uint retN;
                if (DeviceIoControl(h, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, 0, extOut, extOut.Length, out retN, IntPtr.Zero) && retN >= 12)
                    diskNum = BitConverter.ToInt32(extOut, 8);

                FlushFileBuffers(h);
                int dummyErr;
                for (int i = 0; i < 5; i++)
                {
                    if (Fsctl(h, FSCTL_LOCK_VOLUME, out dummyErr)) { lockOk = true; break; }
                    Thread.Sleep(120);
                }
                for (int i = 0; i < 2; i++)
                {
                    if (Fsctl(h, FSCTL_DISMOUNT_VOLUME, out dummyErr)) { dismountOk = true; break; }
                    Thread.Sleep(120);
                }
                bool s1 = SendAtaStandbyImmediate(h);
                Thread.Sleep(150);
                bool s2 = SendAtaStandbyImmediate(h);
                standbyOk = s1 || s2;
            }

            if (diskNum >= 0)
            {
                using (SafeFileHandle hr = OpenRw(@"\\.\PhysicalDrive" + diskNum))
                {
                    if (hr != null && QueryBusType(hr) == BUS_TYPE_USB)
                        standbyOk = SendAtaStandbyImmediate(hr) || standbyOk;
                }
            }

            return string.Format("{0}: 联动锁卷={1} 卸载NTFS={2} 马达停转={3}",
                letter,
                lockOk ? "成功" : "跳过",
                dismountOk ? "成功" : "占忙",
                standbyOk ? "成功" : "已下发");
        }

        public static string StartEjectMonitor()
        {
            lock (_monLock)
            {
                if (_monRunning) return "系统托盘弹出联动监听已在运行中";
                bool created;
                try
                {
                    _monMutex = new Mutex(false, @"Local\USBSpinDownEjectMonitorMutex", out created);
                    if (!created)
                    {
                        _monMutex.Dispose();
                        _monMutex = null;
                        return "检测到独立版移动硬盘助手监听已在运行（不重复开启）";
                    }
                    _monOwnedMutex = true;
                }
                catch
                {
                    _monOwnedMutex = false;
                }

                ManualResetEvent readyEv = new ManualResetEvent(false);
                _monRunning = true;
                _monThread = new Thread(() =>
                {
                    EjectMonitorWindow win = new EjectMonitorWindow();
                    try
                    {
                        win.StartWindow();
                        _monWindow = win;
                    }
                    catch { }
                    finally { readyEv.Set(); }

                    try
                    {
                        if (win.Handle != IntPtr.Zero) Application.Run();
                    }
                    catch { }
                    finally
                    {
                        try { win.StopWindow(); } catch { }
                    }
                });
                _monThread.IsBackground = true;
                _monThread.SetApartmentState(ApartmentState.STA);
                _monThread.Start();
                readyEv.WaitOne(2000);
                readyEv.Dispose();
                return "已开启系统托盘弹出联动停转监听";
            }
        }

        public static void StopEjectMonitor()
        {
            lock (_monLock)
            {
                _monRunning = false;
                if (_monWindow != null && _monWindow.Handle != IntPtr.Zero)
                {
                    try { PostMessageW(_monWindow.Handle, 0x0010u, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                if (_monOwnedMutex && _monMutex != null)
                {
                    try { _monMutex.Dispose(); } catch { }
                    _monMutex = null;
                    _monOwnedMutex = false;
                }
                _monWindow = null;
                _monThread = null;
            }
        }
    }
}
