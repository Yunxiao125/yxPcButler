using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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
        public int CostMs { get; set; }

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
        private const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080u;
        private const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x000700A0u;
        private const uint IOCTL_DISK_GET_DISK_ATTRIBUTES = 0x000700F0u;
        private const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000u;
        private const uint IOCTL_VOLUME_OFFLINE = 0x0056C00Cu;
        private const uint IOCTL_VOLUME_ONLINE = 0x0056C008u;
        private const uint IOCTL_VOLUME_IS_OFFLINE = 0x00560010u;
        private const uint FSCTL_LOCK_VOLUME = 0x00090018u;
        private const uint FSCTL_DISMOUNT_VOLUME = 0x00090020u;

        private const int BUS_TYPE_USB = 7;

        private const uint DIGCF_PRESENT = 0x02u;
        private const uint DIGCF_DEVICEINTERFACE = 0x10u;
        private const uint SPDRP_DEVICEDESC = 0u;
        private const uint SPDRP_FRIENDLYNAME = 12u;

        private const uint DN_HAS_PROBLEM = 0x00000400u;
        private const uint CM_PROB_NEED_RESTART = 14u;
        private const uint CM_PROB_DISABLED = 22u;
        private const uint CM_PROB_HELD_FOR_EJECT = 47u;
        private const uint CM_LOCATE_DEVNODE_NORMAL = 0u;
        private const uint CM_LOCATE_DEVNODE_PHANTOM = 1u;

        private const int WM_DEVICECHANGE = 0x0219;
        private const int DBT_DEVICEARRIVAL = 0x8000;
        private const int DBT_DEVICEQUERYREMOVE = 0x8001;
        private const int DBT_DEVICEQUERYREMOVEFAILED = 0x8002;
        private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        private const int DBT_DEVTYP_VOLUME = 2;

        private static readonly Guid GUID_DEVINTERFACE_DISK = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");
        private static readonly Guid GUID_DEVCLASS_USB = new Guid("36fc9e60-c465-11cf-8056-444553540000");

        private static readonly byte[] ATA_STANDBY_IMMEDIATE_CDB = new byte[]
        {
            0x85, 0x06, 0x0C, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xA0, 0xE0, 0
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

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
        private static extern bool SetVolumeMountPointW(string lpszVolumeMountPoint, string lpszVolumeName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetDriveTypeW(string lpRootPathName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindFirstVolumeW(StringBuilder lpszVolumeName, uint cchBufferLength);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool FindNextVolumeW(IntPtr hFindVolume, StringBuilder lpszVolumeName, uint cchBufferLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindVolumeClose(IntPtr hFindVolume);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetVolumePathNamesForVolumeNameW(string lpszVolumeName, char[] lpszVolumePathNames, uint cchBufferLength, out uint lpcchReturnLength);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetVolumeInformationW(string lpRootPathName, StringBuilder lpVolumeNameBuffer, uint nVolumeNameSize, IntPtr lpVolumeSerialNumber, IntPtr lpMaximumComponentLength, IntPtr lpFileSystemFlags, StringBuilder lpFileSystemNameBuffer, uint nFileSystemNameSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterDeviceNotificationW(IntPtr hRecipient, ref DEV_BROADCAST_HDR notificationFilter, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterDeviceNotification(IntPtr handle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid ClassGuid, string Enumerator, IntPtr hwndParent, uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, uint MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, uint MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, uint DeviceInterfaceDetailDataSize, out uint RequiredSize, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, uint Property, IntPtr PropertyRegDataType, byte[] PropertyBuffer, uint PropertyBufferSize, out uint RequiredSize);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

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

        private static bool IsSystemLetter(string l)
        {
            return !string.IsNullOrEmpty(l) && string.Equals(l.Trim(), GetSystemDriveLetter(), StringComparison.OrdinalIgnoreCase);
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
            if (m == "SSD" || ml.Contains("ssd") || ml.Contains("nvme"))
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

        private static SafeFileHandle OpenHandle(string path, uint desiredAccess)
        {
            SafeFileHandle h = CreateFileW(path, desiredAccess, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h != null && !h.IsInvalid) return h;
            if (h != null) h.Dispose();
            return null;
        }

        private static SafeFileHandle OpenRw(string path)
        {
            return OpenHandle(path, GENERIC_READ | GENERIC_WRITE);
        }

        private static string ReadAsciiCStr(byte[] data, int len, uint off)
        {
            if (off == 0 || off >= len) return "";
            int end = (int)off;
            while (end < len && data[end] != 0) end++;
            return Encoding.ASCII.GetString(data, (int)off, end - (int)off).Trim();
        }

        private static void QueryStorageDescriptor(SafeFileHandle h, out int busType, out string vendor, out string product, out string serial)
        {
            busType = -1;
            vendor = "";
            product = "";
            serial = "";
            byte[] q = new byte[12];
            byte[] outBuf = new byte[1024];
            uint ret;
            if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, q.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero) || ret < 32)
                return;
            uint vOff = BitConverter.ToUInt32(outBuf, 12);
            uint pOff = BitConverter.ToUInt32(outBuf, 16);
            uint sOff = BitConverter.ToUInt32(outBuf, 24);
            busType = BitConverter.ToInt32(outBuf, 28);
            int validLen = (int)Math.Min(ret, (uint)outBuf.Length);
            vendor = ReadAsciiCStr(outBuf, validLen, vOff);
            product = ReadAsciiCStr(outBuf, validLen, pOff);
            serial = ReadAsciiCStr(outBuf, validLen, sOff);
        }

        private static int QueryBusType(SafeFileHandle h)
        {
            int bus;
            string v, p, s;
            QueryStorageDescriptor(h, out bus, out v, out p, out s);
            return bus;
        }

        private static bool? QuerySeekPenalty(SafeFileHandle h)
        {
            byte[] q = new byte[12];
            q[0] = 7; // StorageDeviceSeekPenaltyProperty
            byte[] outBuf = new byte[32];
            uint ret;
            if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, q.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero) && ret >= 9)
                return outBuf[8] != 0;
            return null;
        }

        private static bool IsVolumeOfflineHandle(SafeFileHandle hv)
        {
            uint ret;
            return DeviceIoControlPtr(hv, IOCTL_VOLUME_IS_OFFLINE, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
        }

        private static bool QueryDiskOfflineAttr(SafeFileHandle hd)
        {
            byte[] da = new byte[32];
            uint ret;
            if (DeviceIoControl(hd, IOCTL_DISK_GET_DISK_ATTRIBUTES, null, 0, da, da.Length, out ret, IntPtr.Zero) && ret >= 16)
            {
                ulong attrs = BitConverter.ToUInt64(da, 8);
                return (attrs & 1UL) != 0;
            }
            return false;
        }

        private static long QueryDiskSize(SafeFileHandle hd)
        {
            byte[] geo = new byte[32];
            uint ret;
            if (DeviceIoControl(hd, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, 0, geo, geo.Length, out ret, IntPtr.Zero) && ret >= 32)
                return BitConverter.ToInt64(geo, 24);
            return 0L;
        }

        private static string QueryVolumeLabel(string letter)
        {
            if (string.IsNullOrEmpty(letter)) return "";
            StringBuilder lbl = new StringBuilder(260);
            StringBuilder fs = new StringBuilder(64);
            if (GetVolumeInformationW(letter + @":\", lbl, (uint)lbl.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, fs, (uint)fs.Capacity))
                return lbl.ToString().Trim();
            return "";
        }

        private static string CleanModelName(string name)
        {
            string s = (name ?? "").Trim();
            string[] suffixes = new[] { " USB Device", " SCSI Disk Device", " Disk Drive" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (s.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                    s = s.Substring(0, s.Length - suffixes[i].Length).Trim();
            }
            return s;
        }

        private static string SetupDiPropStr(IntPtr hdev, ref SP_DEVINFO_DATA devinfo, uint prop)
        {
            byte[] buf = new byte[520];
            uint req;
            if (SetupDiGetDeviceRegistryPropertyW(hdev, ref devinfo, prop, IntPtr.Zero, buf, (uint)buf.Length, out req))
            {
                int byteLen = (int)Math.Min(req, (uint)buf.Length);
                return Encoding.Unicode.GetString(buf, 0, byteLen).TrimEnd('\0').Trim();
            }
            return "";
        }

        private sealed class RawVolInfo
        {
            public long Offset;
            public string Letter;
            public string Label;
            public bool VolOffline;
            public string GuidPath;
            public int PartitionNumber;
        }

        private static Dictionary<int, List<RawVolInfo>> CollectVolumesByDisk()
        {
            Dictionary<int, List<RawVolInfo>> byDisk = new Dictionary<int, List<RawVolInfo>>();
            StringBuilder vbuf = new StringBuilder(1024);
            IntPtr vh = FindFirstVolumeW(vbuf, (uint)vbuf.Capacity);
            if (vh == IntPtr.Zero || vh == new IntPtr(-1)) return byDisk;

            string sysL = GetSystemDriveLetter();
            char[] pbuf = new char[1024];

            try
            {
                do
                {
                    string vguidSlash = vbuf.ToString();
                    string vguid = vguidSlash.TrimEnd('\\');
                    string letter = "";
                    uint req;
                    if (GetVolumePathNamesForVolumeNameW(vguidSlash, pbuf, (uint)pbuf.Length, out req) && req > 0)
                    {
                        string multi = new string(pbuf, 0, (int)Math.Min(req, (uint)pbuf.Length));
                        string[] parts = multi.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int i = 0; i < parts.Length; i++)
                        {
                            string pt = parts[i];
                            if (pt.Length >= 2 && pt[1] == ':' && char.IsLetter(pt[0]))
                            {
                                letter = char.ToUpperInvariant(pt[0]).ToString();
                                break;
                            }
                        }
                    }

                    if (letter == sysL) continue;

                    using (SafeFileHandle hv = OpenHandle(vguid, 0u))
                    {
                        if (hv == null) continue;
                        byte[] ext = new byte[64];
                        uint ret;
                        int dnum = -1;
                        long startOff = 0;
                        if (DeviceIoControl(hv, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, 0, ext, ext.Length, out ret, IntPtr.Zero) && ret >= 24)
                        {
                            uint cnt = BitConverter.ToUInt32(ext, 0);
                            if (cnt >= 1)
                            {
                                dnum = BitConverter.ToInt32(ext, 8);
                                startOff = BitConverter.ToInt64(ext, 16);
                            }
                        }
                        if (dnum >= 0 && QueryBusType(hv) == BUS_TYPE_USB)
                        {
                            bool volOff = IsVolumeOfflineHandle(hv);
                            string label = (!string.IsNullOrEmpty(letter) && !volOff) ? QueryVolumeLabel(letter) : "";
                            List<RawVolInfo> plist;
                            if (!byDisk.TryGetValue(dnum, out plist))
                            {
                                plist = new List<RawVolInfo>();
                                byDisk[dnum] = plist;
                            }
                            plist.Add(new RawVolInfo
                            {
                                Offset = startOff,
                                Letter = letter,
                                Label = label,
                                VolOffline = volOff,
                                GuidPath = vguid,
                            });
                        }
                    }
                }
                while (FindNextVolumeW(vh, vbuf, (uint)vbuf.Capacity));
            }
            finally
            {
                FindVolumeClose(vh);
            }

            foreach (KeyValuePair<int, List<RawVolInfo>> kv in byDisk)
            {
                kv.Value.Sort((a, b) => a.Offset.CompareTo(b.Offset));
                for (int i = 0; i < kv.Value.Count; i++) kv.Value[i].PartitionNumber = i + 1;
            }
            return byDisk;
        }

        public static List<UsbDiskDto> EnumerateUsbDisks(AppConfig cfg)
        {
            List<UsbDiskDto> outList = new List<UsbDiskDto>();
            HashSet<int> seenNums = new HashSet<int>();
            Dictionary<int, List<RawVolInfo>> volsByDisk = CollectVolumesByDisk();
            int detailCb = IntPtr.Size == 8 ? 8 : 6;

            Guid diskGuid = GUID_DEVINTERFACE_DISK;
            IntPtr hdev = SetupDiGetClassDevsW(ref diskGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (hdev == IntPtr.Zero || hdev == new IntPtr(-1)) return outList;

            try
            {
                uint idx = 0;
                while (true)
                {
                    SP_DEVICE_INTERFACE_DATA ifd = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                    if (!SetupDiEnumDeviceInterfaces(hdev, IntPtr.Zero, ref diskGuid, idx++, ref ifd)) break;

                    uint req = 0;
                    SP_DEVINFO_DATA dummyInfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    SetupDiGetDeviceInterfaceDetailW(hdev, ref ifd, IntPtr.Zero, 0, out req, ref dummyInfo);
                    if (req < 8) continue;

                    IntPtr detailBuf = Marshal.AllocHGlobal((int)req);
                    string devPath = "";
                    SP_DEVINFO_DATA devinfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    try
                    {
                        Marshal.WriteInt32(detailBuf, 0, detailCb);
                        uint r2;
                        if (!SetupDiGetDeviceInterfaceDetailW(hdev, ref ifd, detailBuf, req, out r2, ref devinfo)) continue;
                        devPath = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4)) ?? "";
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuf);
                    }

                    if (string.IsNullOrEmpty(devPath)) continue;

                    int dnum = -1;
                    long sizeBytes = 0;
                    bool diskOffline = false;
                    bool? seekPenalty = null;
                    string vendor, product, serial;

                    using (SafeFileHandle hd = OpenHandle(devPath, 0u))
                    {
                        if (hd == null) continue;
                        int bus;
                        QueryStorageDescriptor(hd, out bus, out vendor, out product, out serial);
                        if (bus != BUS_TYPE_USB) continue;

                        byte[] sdn = new byte[16];
                        uint ret;
                        if (!DeviceIoControl(hd, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, 0, sdn, sdn.Length, out ret, IntPtr.Zero) || ret < 8)
                            continue;
                        dnum = BitConverter.ToInt32(sdn, 4);
                        if (seenNums.Contains(dnum)) continue;

                        sizeBytes = QueryDiskSize(hd);
                        diskOffline = QueryDiskOfflineAttr(hd);
                        seekPenalty = QuerySeekPenalty(hd);
                    }

                    string friendly = SetupDiPropStr(hdev, ref devinfo, SPDRP_FRIENDLYNAME);
                    if (string.IsNullOrEmpty(friendly)) friendly = SetupDiPropStr(hdev, ref devinfo, SPDRP_DEVICEDESC);
                    string model = CleanModelName(friendly);
                    if (string.IsNullOrEmpty(model))
                    {
                        model = (vendor + " " + product).Trim();
                        if (string.IsNullOrEmpty(model)) model = "USB 存储设备";
                    }

                    StringBuilder pnpBuf = new StringBuilder(512);
                    string pnpId = CM_Get_Device_IDW(devinfo.DevInst, pnpBuf, pnpBuf.Capacity, 0) == 0 ? pnpBuf.ToString().Trim() : "";
                    string parentId = "";
                    uint parDn;
                    if (CM_Get_Parent(out parDn, devinfo.DevInst, 0) == 0)
                    {
                        StringBuilder parBuf = new StringBuilder(512);
                        if (CM_Get_Device_IDW(parDn, parBuf, parBuf.Capacity, 0) == 0)
                            parentId = parBuf.ToString().Trim();
                    }

                    List<RawVolInfo> rawParts;
                    volsByDisk.TryGetValue(dnum, out rawParts);
                    List<UsbPartitionDto> parts = new List<UsbPartitionDto>();
                    List<string> letters = new List<string>();
                    bool hasSys = false;

                    if (rawParts != null)
                    {
                        for (int j = 0; j < rawParts.Count; j++)
                        {
                            RawVolInfo rp = rawParts[j];
                            if (IsSystemLetter(rp.Letter)) { hasSys = true; continue; }
                            bool isOff = rp.VolOffline || diskOffline;
                            parts.Add(new UsbPartitionDto
                            {
                                PartitionNumber = rp.PartitionNumber,
                                Letter = rp.Letter,
                                Label = rp.Label,
                                Status = isOff ? "Offline" : "Online",
                                GuidPaths = new List<string> { rp.GuidPath },
                            });
                            if (!string.IsNullOrEmpty(rp.Letter) && !letters.Contains(rp.Letter)) letters.Add(rp.Letter);
                        }
                    }
                    if (hasSys && parts.Count == 0) continue;

                    seenNums.Add(dnum);
                    letters.Sort(StringComparer.OrdinalIgnoreCase);

                    string mediaHint = seekPenalty.HasValue ? (seekPenalty.Value ? "HDD" : "SSD") : "";
                    string kind;
                    bool hasMotor;
                    ClassifyMedia(model, mediaHint, sizeBytes, out kind, out hasMotor);

                    bool anyOffline = false;
                    bool anyOnline = false;
                    string firstLabel = "";
                    for (int j = 0; j < parts.Count; j++)
                    {
                        if (string.IsNullOrEmpty(firstLabel) && !string.IsNullOrEmpty(parts[j].Label)) firstLabel = parts[j].Label;
                        if (parts[j].Status == "Offline") anyOffline = true;
                        else if (parts[j].Status == "Online") anyOnline = true;
                    }

                    bool isAllOffline = parts.Count > 0 && anyOffline && !anyOnline;
                    List<string> dispParts = new List<string>();
                    for (int j = 0; j < letters.Count; j++) dispParts.Add(letters[j] + ":");
                    string dispLetters = dispParts.Count > 0 ? string.Join("、", dispParts.ToArray()) : "(无盘符)";
                    if (!string.IsNullOrEmpty(firstLabel)) dispLetters += " " + firstLabel;

                    string statusText;
                    if (isAllOffline) statusText = "脱机保护中（已弹出停转）";
                    else if (anyOnline) statusText = "在线使用中";
                    else if (parts.Count == 0) statusText = "未分区 / 裸盘";
                    else statusText = "就绪";

                    outList.Add(new UsbDiskDto
                    {
                        Number = dnum,
                        Model = model,
                        Serial = serial,
                        SizeBytes = sizeBytes,
                        SizeText = sizeBytes > 0 ? FormatUtil.Bytes(sizeBytes) : "未知",
                        MediaType = mediaHint,
                        Kind = kind,
                        HasMotor = hasMotor,
                        Letters = letters,
                        DisplayLetters = dispLetters,
                        StatusText = statusText,
                        IsOffline = isAllOffline,
                        IsEncryptedBridge = model.IndexOf("EAGET", StringComparison.OrdinalIgnoreCase) >= 0,
                        PnpId = pnpId,
                        ParentId = parentId,
                        IsEjectedParent = false,
                        Partitions = parts,
                    });
                }
            }
            catch (Exception ex)
            {
                ConfigStore.LogError("UsbDiskManager.Enumerate", ex);
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(hdev);
            }

            outList.Sort((a, b) => a.Number.CompareTo(b.Number));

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

            if (cfg != null) ReconcileHiddenDrives(cfg, outList);

            return outList;
        }

        public static void ReconcileHiddenDrives(AppConfig cfg, List<UsbDiskDto> knownDisks = null)
        {
            if (cfg == null) return;
            int ourMask;
            lock (cfg) { ourMask = cfg.UsbNoDrivesOurMask; }
            if (ourMask == 0) return;

            List<UsbDiskDto> disks = knownDisks ?? EnumerateUsbDisks(null);
            HashSet<string> offlineUsbLetters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < disks.Count; i++)
            {
                UsbDiskDto d = disks[i];
                if (d == null || d.Partitions == null) continue;
                for (int j = 0; j < d.Partitions.Count; j++)
                {
                    UsbPartitionDto p = d.Partitions[j];
                    if (p != null && !string.IsNullOrEmpty(p.Letter)
                        && string.Equals(p.Status, "Offline", StringComparison.OrdinalIgnoreCase))
                    {
                        offlineUsbLetters.Add(p.Letter.ToUpperInvariant());
                    }
                }
            }

            List<string> stale = new List<string>();
            for (int bit = 0; bit < 26; bit++)
            {
                if ((ourMask & (1 << bit)) == 0) continue;
                string l = ((char)('A' + bit)).ToString();
                if (!offlineUsbLetters.Contains(l)) stale.Add(l);
            }
            if (stale.Count > 0) SetDriveLettersHidden(cfg, stale, false);
        }

        public static List<UsbDiskDto> EnumerateEjectedUsbParents(AppConfig cfg, HashSet<string> activeParents)
        {
            List<UsbDiskDto> outList = new List<UsbDiskDto>();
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

            Guid usbGuid = GUID_DEVCLASS_USB;
            IntPtr hdev = SetupDiGetClassDevsW(ref usbGuid, null, IntPtr.Zero, DIGCF_PRESENT);
            if (hdev == IntPtr.Zero || hdev == new IntPtr(-1)) return outList;

            try
            {
                uint idx = 0;
                while (true)
                {
                    SP_DEVINFO_DATA devinfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    if (!SetupDiEnumDeviceInfo(hdev, idx++, ref devinfo)) break;

                    StringBuilder idBuf = new StringBuilder(512);
                    if (CM_Get_Device_IDW(devinfo.DevInst, idBuf, idBuf.Capacity, 0) != 0) continue;
                    string pid = idBuf.ToString().Trim();
                    if (!pid.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase)
                        || (activeParents != null && activeParents.Contains(pid)))
                        continue;

                    uint st, prob;
                    if (CM_Get_DevNode_Status(out st, out prob, devinfo.DevInst, 0) != 0) continue;
                    if ((st & DN_HAS_PROBLEM) == 0) continue;
                    if (prob != CM_PROB_HELD_FOR_EJECT && prob != CM_PROB_DISABLED && prob != CM_PROB_NEED_RESTART) continue;

                    string friendly = SetupDiPropStr(hdev, ref devinfo, SPDRP_FRIENDLYNAME);
                    if (string.IsNullOrEmpty(friendly)) friendly = SetupDiPropStr(hdev, ref devinfo, SPDRP_DEVICEDESC);
                    if (friendly.IndexOf("Mass Storage", StringComparison.OrdinalIgnoreCase) < 0 && !cacheMap.ContainsKey(pid))
                        continue;

                    UsbParentCacheItem cached;
                    cacheMap.TryGetValue(pid, out cached);
                    List<string> letters = cached != null && cached.Letters != null ? new List<string>(cached.Letters) : new List<string>();
                    string model = cached != null && !string.IsNullOrEmpty(cached.Model) ? cached.Model : friendly;
                    if (string.IsNullOrEmpty(model)) model = "USB 存储设备";
                    long sizeBytes = cached != null ? cached.SizeBytes : 0L;
                    string stTxt = prob == CM_PROB_HELD_FOR_EJECT
                        ? "被系统弹出锁定（可免拔线重置恢复）"
                        : (prob == CM_PROB_DISABLED ? "已被禁用（可点击重置恢复）" : "设备待重置");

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
                        ParentId = pid,
                        IsEjectedParent = true,
                    });
                }
            }
            catch (Exception ex)
            {
                ConfigStore.LogError("UsbDiskManager.EnumerateEjected", ex);
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(hdev);
            }
            return outList;
        }

        public static List<UsbDiskDto> EnumerateAllUsbEntries(AppConfig cfg, out double elapsedMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            List<UsbDiskDto> active = EnumerateUsbDisks(cfg);
            HashSet<string> activeParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < active.Count; i++)
            {
                if (!string.IsNullOrEmpty(active[i].ParentId)) activeParents.Add(active[i].ParentId);
            }
            List<UsbDiskDto> ejected = EnumerateEjectedUsbParents(cfg, activeParents);
            if (ejected.Count > 0) active.AddRange(ejected);
            sw.Stop();
            elapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
            return active;
        }

        public static List<UsbDiskDto> EnumerateAllUsbEntries(AppConfig cfg)
        {
            double dummy;
            return EnumerateAllUsbEntries(cfg, out dummy);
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
                    TimeOutValue = 6,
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

        private static List<string> QueryDiskOfflineNative(UsbDiskDto disk, List<KeyValuePair<string, string>> openers)
        {
            List<string> statuses = new List<string>();
            if (openers != null && openers.Count > 0)
            {
                for (int i = 0; i < openers.Count; i++)
                {
                    using (SafeFileHandle hv = OpenHandle(openers[i].Key, 0u))
                    {
                        if (hv != null) statuses.Add(IsVolumeOfflineHandle(hv) ? "Offline" : "Online");
                    }
                }
                if (statuses.Count > 0) return statuses;
            }
            if (disk != null && disk.Number >= 0)
            {
                using (SafeFileHandle hd = OpenHandle(@"\\.\PhysicalDrive" + disk.Number, 0u))
                {
                    if (hd != null) statuses.Add(QueryDiskOfflineAttr(hd) ? "Offline" : "Online");
                }
            }
            return statuses;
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
                UIntPtr dummyRes;
                SendMessageTimeoutW(new IntPtr(0xFFFF), 0x001Au, UIntPtr.Zero, "Policy", 2u, 400u, out dummyRes);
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

        private static VolumeEjectOutcome EjectOneVolume(string path, bool sendMotorStop)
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

                int[] lockDelays = new[] { 40, 60, 100, 150, 200 };
                int dummyErr;
                for (int i = 0; i < lockDelays.Length; i++)
                {
                    if (Fsctl(h, FSCTL_LOCK_VOLUME, out dummyErr)) { info.LockOk = true; break; }
                    Thread.Sleep(lockDelays[i]);
                }

                int[] disDelays = new[] { 50, 100, 150 };
                for (int i = 0; i < disDelays.Length; i++)
                {
                    int err;
                    if (Fsctl(h, FSCTL_DISMOUNT_VOLUME, out err)) { info.DismountOk = true; break; }
                    info.BusyErr = err;
                    Thread.Sleep(disDelays[i]);
                }

                int[] offDelays = new[] { 50, 100, 150, 200 };
                uint ret;
                for (int i = 0; i < offDelays.Length; i++)
                {
                    if (DeviceIoControlPtr(h, IOCTL_VOLUME_OFFLINE, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
                    {
                        info.OfflineOk = true;
                        break;
                    }
                    Thread.Sleep(offDelays[i]);
                }

                if (sendMotorStop)
                {
                    bool st = SendAtaStandbyImmediate(h);
                    if (!st)
                    {
                        Thread.Sleep(150);
                        st = SendAtaStandbyImmediate(h);
                    }
                    info.StandbyOk = st;
                }
            }
            return info;
        }

        private static string ParseDriveLetter(string selector)
        {
            if (string.IsNullOrEmpty(selector)) return "";
            string s = selector.Trim();
            Match m = Regex.Match(s, @"([A-Za-z]):");
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
            if (s.Length == 1 && char.IsLetter(s[0])) return s.ToUpperInvariant();
            return "";
        }

        private static UsbDiskDto FindDiskBySelector(List<UsbDiskDto> disks, string selector)
        {
            if (disks == null || string.IsNullOrEmpty(selector)) return null;
            string letter = ParseDriveLetter(selector);
            if (!string.IsNullOrEmpty(letter))
            {
                for (int i = 0; i < disks.Count; i++)
                {
                    if (disks[i].Letters != null && disks[i].Letters.Exists(l => string.Equals(l, letter, StringComparison.OrdinalIgnoreCase)))
                        return disks[i];
                }
            }
            string trimmed = selector.Trim().TrimStart('#');
            int num;
            if (int.TryParse(trimmed, out num))
            {
                for (int i = 0; i < disks.Count; i++)
                {
                    if (disks[i].Number == num) return disks[i];
                }
            }
            return null;
        }

        public static UsbOpResultDto EjectBySelector(AppConfig cfg, string selector, bool hideDriveIcons)
        {
            List<UsbDiskDto> disks = EnumerateUsbDisks(cfg);
            UsbDiskDto d = FindDiskBySelector(disks, selector);
            if (d == null)
            {
                return new UsbOpResultDto
                {
                    Ok = false,
                    Message = "没有找到对应的 USB 移动磁盘（仅支持 USB 总线外接盘，内置与系统盘已拒绝操作）。",
                };
            }
            return EjectAndSpinDown(cfg, d.Number, hideDriveIcons);
        }

        public static UsbOpResultDto RestoreBySelector(AppConfig cfg, string selector)
        {
            List<UsbDiskDto> disks = EnumerateUsbDisks(cfg);
            UsbDiskDto d = FindDiskBySelector(disks, selector);
            if (d != null) return RestoreAndMount(cfg, d.Number, d.ParentId, false);
            return AdminResetRestore(cfg, "", new List<string> { ParseDriveLetter(selector) }, selector);
        }

        public static UsbOpResultDto EjectAndSpinDown(AppConfig cfg, int diskNumber, bool hideDriveIcons)
        {
            Stopwatch sw = Stopwatch.StartNew();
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
                int lastIdx = openers.Count - 1;
                for (int i = 0; i < openers.Count; i++)
                    results.Add(EjectOneVolume(openers[i].Key, i == lastIdx));

                bool anySb = false;
                for (int i = 0; i < results.Count; i++) if (results[i].StandbyOk) anySb = true;
                if (!anySb && disk.Number >= 0)
                {
                    using (SafeFileHandle hr = OpenRw(@"\\.\PhysicalDrive" + disk.Number))
                    {
                        if (hr != null && QueryBusType(hr) == BUS_TYPE_USB && SendAtaStandbyImmediate(hr))
                            results[results.Count - 1].StandbyOk = true;
                    }
                }

                for (int i = 0; i < results.Count; i++)
                {
                    VolumeEjectOutcome r = results[i];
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

            bool anyOnline = false;
            bool partCountGt0 = disk.Partitions.Count > 0;
            for (int poll = 0; poll < 10; poll++)
            {
                List<string> statuses = QueryDiskOfflineNative(disk, openers);
                anyOnline = false;
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i] == "Online") { anyOnline = true; break; }
                }
                if (!partCountGt0 || !anyOnline) break;
                Thread.Sleep(50);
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
                    VolumeEjectOutcome r2 = EjectOneVolume(openers[i].Key, false);
                    if (r2.OfflineOk) pass2Ok = true;
                }
                offlineVerified = pass2Ok;
                unplugSafe = false;
            }

            sw.Stop();
            res.CostMs = (int)sw.ElapsedMilliseconds;
            res.LockSent = lockCount > 0;
            res.StandbySent = standbyOkCount > 0;
            res.OfflineVerified = offlineVerified;
            res.DismountAll = dismountAll;
            res.UnplugSafe = unplugSafe;
            res.Ok = offlineVerified;

            if (unplugSafe)
            {
                if (res.StandbySent && disk.HasMotor)
                    res.Message = string.Format("已干净弹出并停转！（耗时 {0}ms）{1} NTFS 日志已关闭、分区脱机、马达停转；现可直接拔线收纳，或下次点「恢复挂载」免拔线使用。", res.CostMs, disk.Model);
                else
                    res.Message = string.Format("已干净弹出卸载！（耗时 {0}ms）{1}（{2}）已完成 NTFS 卸载与脱机保护，可直接拔线或下次点「恢复挂载」。", res.CostMs, disk.Model, disk.Kind);
            }
            else if (offlineVerified)
            {
                res.Message = string.Format(
                    "已完成脱机与停转（耗时 {0}ms），但 NTFS 卷卸载未完全成功（{1}）。请关闭停留在 {2} 盘的窗口或应用后重新点一次「弹出并停转」。",
                    res.CostMs,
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
            Stopwatch sw = Stopwatch.StartNew();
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
                    int[] delays = new[] { 80, 150, 200 };
                    for (int retry = 0; retry < delays.Length; retry++)
                    {
                        if (DeviceIoControlPtr(h, IOCTL_VOLUME_ONLINE, IntPtr.Zero, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero))
                        {
                            ok = true;
                            break;
                        }
                        Thread.Sleep(delays[retry]);
                    }
                    if (ok) onOkCount++;
                    res.Logs.Add(string.Format("{0} ONLINE={1}", path, ok ? "成功" : "失败"));
                }
            }

            if (disk.Letters.Count > 0) SetDriveLettersHidden(cfg, disk.Letters, false);

            bool anyOnline = false;
            bool hasAccess = false;
            bool mountTried = false;

            for (int step = 0; step < 25; step++)
            {
                hasAccess = false;
                for (int i = 0; i < disk.Letters.Count; i++)
                {
                    if (Directory.Exists(disk.Letters[i] + @":\")) { hasAccess = true; break; }
                }
                List<string> statuses = QueryDiskOfflineNative(disk, openers);
                anyOnline = false;
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i] == "Online") { anyOnline = true; break; }
                }

                if (hasAccess || (anyOnline && disk.Letters.Count == 0)) break;

                if (step == 4 && !mountTried)
                {
                    mountTried = true;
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
                Thread.Sleep(60);
            }

            for (int i = 0; i < disk.Letters.Count; i++)
            {
                IntPtr p = Marshal.StringToHGlobalUni(disk.Letters[i] + @":\");
                try { SHChangeNotify(0x00000040, 0x1005u, p, IntPtr.Zero); }
                finally { Marshal.FreeHGlobal(p); }
            }

            sw.Stop();
            res.CostMs = (int)sw.ElapsedMilliseconds;
            res.Ok = anyOnline || hasAccess || (onOkCount > 0 && disk.Letters.Count == 0);
            res.Message = res.Ok
                ? string.Format("恢复并挂载成功！（耗时 {0}ms）{1}（{2}）已重新上线，可直接打开使用。", res.CostMs, disk.Model, disk.DisplayLetters)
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

        private static bool VerifyUsbStorageParent(AppConfig cfg, string parentId, out List<string> cachedLetters)
        {
            cachedLetters = null;
            if (string.IsNullOrEmpty(parentId) || !parentId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase))
                return false;

            if (cfg != null)
            {
                lock (cfg)
                {
                    if (cfg.UsbParentCache != null)
                    {
                        for (int i = 0; i < cfg.UsbParentCache.Count; i++)
                        {
                            if (string.Equals(cfg.UsbParentCache[i].ParentId, parentId, StringComparison.OrdinalIgnoreCase))
                            {
                                if (cfg.UsbParentCache[i].Letters != null)
                                    cachedLetters = new List<string>(cfg.UsbParentCache[i].Letters);
                                return true;
                            }
                        }
                    }
                }
            }

            Guid usbGuid = GUID_DEVCLASS_USB;
            IntPtr hdev = SetupDiGetClassDevsW(ref usbGuid, null, IntPtr.Zero, DIGCF_PRESENT);
            if (hdev == IntPtr.Zero || hdev == new IntPtr(-1)) return false;
            try
            {
                uint idx = 0;
                while (true)
                {
                    SP_DEVINFO_DATA devinfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    if (!SetupDiEnumDeviceInfo(hdev, idx++, ref devinfo)) break;
                    StringBuilder idBuf = new StringBuilder(512);
                    if (CM_Get_Device_IDW(devinfo.DevInst, idBuf, idBuf.Capacity, 0) == 0
                        && string.Equals(idBuf.ToString().Trim(), parentId, StringComparison.OrdinalIgnoreCase))
                    {
                        string friendly = SetupDiPropStr(hdev, ref devinfo, SPDRP_FRIENDLYNAME);
                        if (string.IsNullOrEmpty(friendly)) friendly = SetupDiPropStr(hdev, ref devinfo, SPDRP_DEVICEDESC);
                        return friendly.IndexOf("Mass Storage", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(hdev);
            }
            return false;
        }

        private static string FindTargetParentId(AppConfig cfg, string hint)
        {
            List<UsbDiskDto> ejected = EnumerateEjectedUsbParents(cfg, null);
            HashSet<string> ejectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ejected.Count; i++) ejectedIds.Add(ejected[i].ParentId);

            if (cfg != null)
            {
                lock (cfg)
                {
                    List<UsbParentCacheItem> cache = cfg.UsbParentCache ?? new List<UsbParentCacheItem>();
                    string letter = ParseDriveLetter(hint);
                    if (!string.IsNullOrEmpty(letter))
                    {
                        for (int i = 0; i < cache.Count; i++)
                        {
                            UsbParentCacheItem c = cache[i];
                            if (c == null || string.IsNullOrEmpty(c.ParentId)) continue;
                            if (c.Letters != null && c.Letters.Exists(l => string.Equals(l, letter, StringComparison.OrdinalIgnoreCase)))
                            {
                                if (ejectedIds.Contains(c.ParentId) || cache.Count == 1) return c.ParentId;
                            }
                        }
                    }
                    if (ejected.Count == 1) return ejected[0].ParentId;
                    if (!string.IsNullOrEmpty(hint))
                    {
                        for (int i = 0; i < cache.Count; i++)
                        {
                            UsbParentCacheItem c = cache[i];
                            if (c != null && !string.IsNullOrEmpty(c.Model) && hint.IndexOf(c.Model, StringComparison.OrdinalIgnoreCase) >= 0 && ejectedIds.Contains(c.ParentId))
                                return c.ParentId;
                        }
                    }
                    if (ejected.Count == 0 && cache.Count > 0) return cache[0].ParentId;
                }
            }
            return ejected.Count > 0 ? ejected[0].ParentId : "";
        }

        public static UsbOpResultDto AdminResetRestore(AppConfig cfg, string parentId, List<string> cachedLetters, string modelHint)
        {
            Stopwatch sw = Stopwatch.StartNew();
            UsbOpResultDto res = new UsbOpResultDto();
            string targetPid = (parentId ?? "").Trim();
            if (string.IsNullOrEmpty(targetPid)) targetPid = FindTargetParentId(cfg, modelHint);

            if (string.IsNullOrEmpty(targetPid) || !targetPid.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase))
            {
                res.Ok = false;
                res.Message = "未能定位可安全重置的 USB 存储父节点（为保护键鼠等 USB Hub，已拒绝盲目重置）。请确认 USB 线仍插在电脑上。";
                return res;
            }

            List<string> fromCacheLetters;
            if (!VerifyUsbStorageParent(cfg, targetPid, out fromCacheLetters))
            {
                res.Ok = false;
                res.Message = string.Format("目标节点 {0} 不是 USB 大容量存储设备，已拒绝禁用/启用操作。", targetPid);
                return res;
            }
            if ((cachedLetters == null || cachedLetters.Count == 0) && fromCacheLetters != null)
                cachedLetters = fromCacheLetters;

            res.Logs.Add("开始高速 CfgMgr32 重置 USB 父节点：" + targetPid);

            uint devInst = 0, st0 = 0, prob0 = 0;
            int locRc = CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_NORMAL);
            if (locRc != 0) locRc = CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM);
            if (locRc == 0) CM_Get_DevNode_Status(out st0, out prob0, devInst, 0);
            res.Logs.Add(string.Format("BEFORE loc={0} prob={1}", locRc, prob0));

            if (prob0 == CM_PROB_HELD_FOR_EJECT || prob0 == CM_PROB_NEED_RESTART)
            {
                int rcPnp;
                RunPnputil("/restart-device \"" + targetPid + "\"", out rcPnp);
                res.Logs.Add("PNPUTIL_RESTART exit=" + rcPnp);
                for (int p = 0; p < 12; p++)
                {
                    Thread.Sleep(150);
                    if (CM_Get_DevNode_Status(out st0, out prob0, devInst, 0) == 0 && prob0 == 0) break;
                }
            }

            int disRc = devInst != 0 ? CM_Disable_DevNode(devInst, 0) : -1;
            if (disRc != 0)
            {
                int rcPnp;
                RunPnputil("/restart-device \"" + targetPid + "\"", out rcPnp);
                Thread.Sleep(350);
                if (CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM) == 0)
                    disRc = CM_Disable_DevNode(devInst, 0);
            }
            res.Logs.Add("CM_Disable rc=" + disRc);

            for (int p = 0; p < 10; p++)
            {
                Thread.Sleep(100);
                uint stTmp, prTmp;
                if (CM_Get_DevNode_Status(out stTmp, out prTmp, devInst, 0) == 0 && prTmp == CM_PROB_DISABLED) break;
            }

            int enRc = devInst != 0 ? CM_Enable_DevNode(devInst, 0) : -1;
            if (enRc != 0)
            {
                Thread.Sleep(300);
                if (CM_Locate_DevNodeW(out devInst, targetPid, CM_LOCATE_DEVNODE_PHANTOM) == 0)
                    enRc = CM_Enable_DevNode(devInst, 0);
            }
            res.Logs.Add("CM_Enable rc=" + enRc);

            uint finalProb = 999;
            for (int p = 0; p < 20; p++)
            {
                Thread.Sleep(120);
                uint stNow, prNow;
                if (CM_Get_DevNode_Status(out stNow, out prNow, devInst, 0) == 0)
                {
                    finalProb = prNow;
                    if (finalProb == 0) break;
                }
            }

            if (finalProb != 0)
            {
                uint parDn;
                if (CM_Get_Parent(out parDn, devInst, 0) == 0) CM_Reenumerate_DevNode(parDn, 0);
                else
                {
                    int rcScan;
                    RunPnputil("/scan-devices", out rcScan);
                }
                for (int p = 0; p < 12; p++)
                {
                    Thread.Sleep(150);
                    uint stNow, prNow;
                    if (CM_Get_DevNode_Status(out stNow, out prNow, devInst, 0) == 0)
                    {
                        finalProb = prNow;
                        if (finalProb == 0) break;
                    }
                }
            }
            res.Logs.Add("FINAL prob=" + finalProb);

            if (enRc == 0 && finalProb == 0)
            {
                for (int attempt = 0; attempt < 30; attempt++)
                {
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
                            sw.Stop();
                            res.CostMs = (int)sw.ElapsedMilliseconds;
                            res.Ok = true;
                            res.Message = string.Format("USB 桥接重置恢复成功！（总耗时 {0}ms）{1}（{2}）已免拔线重新初始化并上线。",
                                res.CostMs, match.Model, match.DisplayLetters);
                            return res;
                        }
                    }
                    Thread.Sleep(150);
                }
            }

            sw.Stop();
            res.CostMs = (int)sw.ElapsedMilliseconds;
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

        // ---------------- Explorer Drive Right-Click Context Menu ----------------
        public static void GetContextMenuStatus(out bool registered, out bool matchesCurrent, out string registeredCmd)
        {
            registered = false;
            matchesCurrent = false;
            registeredCmd = "";
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string expected = string.Format("\"{0}\" --usb-eject \"%1\"", exePath);
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Drive\shell\USBSpinDown\command", false))
                {
                    if (k != null)
                    {
                        registeredCmd = Convert.ToString(k.GetValue("", "")) ?? "";
                        registered = !string.IsNullOrEmpty(registeredCmd);
                        matchesCurrent = string.Equals(registeredCmd.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch { }
        }

        public static bool InstallContextMenu(out string msg)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string[] keys = new[] { "USBSpinDown", "USBSpinDownRestore" };
                string[] labels = new[] { "弹出并停转此盘", "恢复并挂载此盘" };
                string[] flags = new[] { "--usb-eject", "--usb-restore" };

                for (int i = 0; i < keys.Length; i++)
                {
                    string basePath = @"Software\Classes\Drive\shell\" + keys[i];
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(basePath))
                    {
                        k.SetValue("", labels[i], RegistryValueKind.String);
                        k.SetValue("Icon", exePath + ",0", RegistryValueKind.String);
                    }
                    using (RegistryKey ck = Registry.CurrentUser.CreateSubKey(basePath + @"\command"))
                    {
                        ck.SetValue("", string.Format("\"{0}\" {1} \"%1\"", exePath, flags[i]), RegistryValueKind.String);
                    }
                }
                msg = "已为「此电脑」右键盘符绑定「弹出并停转此盘」与「恢复并挂载此盘」";
                return true;
            }
            catch (Exception ex)
            {
                msg = "写入右键菜单失败：" + ex.Message;
                return false;
            }
        }

        public static bool UninstallContextMenu(out string msg)
        {
            try
            {
                string[] keys = new[] { "USBSpinDown", "USBSpinDownRestore" };
                for (int i = 0; i < keys.Length; i++)
                {
                    try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Drive\shell\" + keys[i], false); }
                    catch { }
                }
                msg = "已移除「此电脑」盘符右键停转/恢复菜单";
                return true;
            }
            catch (Exception ex)
            {
                msg = "移除右键菜单失败：" + ex.Message;
                return false;
            }
        }

        public static void ShowQuickUsbPopup(string title, string text, bool ok)
        {
            try
            {
                Application.EnableVisualStyles();
                Form frm = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    ShowInTaskbar = false,
                    TopMost = true,
                    BackColor = Color.FromArgb(248, 250, 252),
                    Width = 430,
                    Height = 165,
                };
                Panel bar = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = ok ? Color.FromArgb(13, 122, 62) : Color.FromArgb(201, 71, 18) };
                Label lblT = new Label
                {
                    Text = title,
                    Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(24, 26, 31),
                    Location = new Point(16, 14),
                    AutoSize = true,
                };
                Label lblB = new Label
                {
                    Text = text,
                    Font = new Font("Microsoft YaHei UI", 9.2f),
                    ForeColor = Color.FromArgb(71, 85, 105),
                    Location = new Point(16, 44),
                    Size = new Size(398, 72),
                };
                Button btn = new Button
                {
                    Text = "确定",
                    Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold),
                    BackColor = Color.FromArgb(37, 99, 235),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(76, 28),
                    Location = new Point(338, 124),
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.Click += (s, e) => frm.Close();
                frm.Controls.Add(btn);
                frm.Controls.Add(lblB);
                frm.Controls.Add(lblT);
                frm.Controls.Add(bar);

                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                frm.Location = new Point(wa.Right - frm.Width - 20, wa.Bottom - frm.Height - 20);
                System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer { Interval = 7500 };
                tm.Tick += (s, e) => { tm.Stop(); frm.Close(); };
                tm.Start();
                Application.Run(frm);
            }
            catch
            {
                MessageBox.Show(text, title, MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }

        // ---------------- System Tray Eject Linkage Monitor ----------------
        public static event Action<string> MonitorLog;
        private static readonly object _monLock = new object();
        private static AppConfig _monCfg;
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
                        if (wp == DBT_DEVICEARRIVAL)
                        {
                            ClearHiddenLettersFromEvent(m.LParam, true);
                        }
                        else if (wp == DBT_DEVICEQUERYREMOVEFAILED)
                        {
                            ClearHiddenLettersFromEvent(m.LParam, false);
                            EmitMonitorLog("[系统弹出联动] 系统弹出因其他占用被取消（可点一次恢复挂载重新上线）。");
                        }
                        else if (wp == DBT_DEVICEREMOVECOMPLETE)
                        {
                            ClearHiddenLettersFromEvent(m.LParam, false);
                            EmitMonitorLog("[系统弹出联动] USB 存储卷已安全从系统移除，拔线或重插均会自动保持盘符可见。");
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

        private static void ClearHiddenLettersFromEvent(IntPtr lParam, bool arrival)
        {
            if (lParam == IntPtr.Zero) return;
            AppConfig cfg = _monCfg;
            if (cfg == null) return;
            uint devType = (uint)Marshal.ReadInt32(lParam, 4);
            if (devType != DBT_DEVTYP_VOLUME) return;

            uint unitMask = (uint)Marshal.ReadInt32(lParam, 12);
            List<string> unhide = new List<string>();
            int ourMask;
            lock (cfg) { ourMask = cfg.UsbNoDrivesOurMask; }
            for (int bit = 0; bit < 26; bit++)
            {
                if (((unitMask >> bit) & 1u) == 0u) continue;
                if ((ourMask & (1 << bit)) != 0)
                    unhide.Add(((char)('A' + bit)).ToString());
            }
            if (unhide.Count > 0)
            {
                SetDriveLettersHidden(cfg, unhide, false);
                if (arrival)
                    EmitMonitorLog("检测到设备重新接入 -> 已自动恢复盘符显示：" + string.Join("、", unhide.ToArray()));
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
                    Thread.Sleep(100);
                }
                for (int i = 0; i < 2; i++)
                {
                    if (Fsctl(h, FSCTL_DISMOUNT_VOLUME, out dummyErr)) { dismountOk = true; break; }
                    Thread.Sleep(120);
                }
                bool st = SendAtaStandbyImmediate(h);
                if (!st)
                {
                    Thread.Sleep(150);
                    st = SendAtaStandbyImmediate(h);
                }
                standbyOk = st;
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

        public static string StartEjectMonitor(AppConfig cfg = null)
        {
            lock (_monLock)
            {
                if (cfg != null) _monCfg = cfg;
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
