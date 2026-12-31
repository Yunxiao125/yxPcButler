using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows.Media.Imaging;

namespace YxPcButler
{
    public static class Win32
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;

            public ulong ToUInt64()
            {
                return (((ulong)dwHighDateTime) << 32) | dwLowDateTime;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        public struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public const uint SHERB_NOCONFIRMATION = 0x00000001;
        public const uint SHERB_NOPROGRESSUI = 0x00000002;
        public const uint SHERB_NOSOUND = 0x00000004;

        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_WHEEL = 0x0800;

        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_UNICODE = 0x0004;

        public const byte VK_BACK = 0x08;
        public const byte VK_TAB = 0x09;
        public const byte VK_RETURN = 0x0D;
        public const byte VK_SHIFT = 0x10;
        public const byte VK_CONTROL = 0x11;
        public const byte VK_MENU = 0x12;
        public const byte VK_CAPITAL = 0x14;
        public const byte VK_ESCAPE = 0x1B;
        public const byte VK_SPACE = 0x20;
        public const byte VK_PRIOR = 0x21;
        public const byte VK_NEXT = 0x22;
        public const byte VK_END = 0x23;
        public const byte VK_HOME = 0x24;
        public const byte VK_LEFT = 0x25;
        public const byte VK_UP = 0x26;
        public const byte VK_RIGHT = 0x27;
        public const byte VK_DOWN = 0x28;
        public const byte VK_SNAPSHOT = 0x2C;
        public const byte VK_DELETE = 0x2E;
        public const byte VK_LWIN = 0x5B;
        public const byte VK_D = 0x44;
        public const byte VK_G = 0x47;
        public const byte VK_VOLUME_MUTE = 0xAD;
        public const uint WM_CLOSE = 0x0010;
        public const byte VK_VOLUME_DOWN = 0xAE;
        public const byte VK_VOLUME_UP = 0xAF;
        public const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        public const byte VK_MEDIA_PREV_TRACK = 0xB1;
        public const byte VK_MEDIA_PLAY_PAUSE = 0xB3;

        private const uint WM_SYSCOMMAND = 0x0112;
        private const int SC_MONITORPOWER = 0xF170;
        private const int MONITOR_OFF = 2;

        private const uint PROCESS_QUERY_INFORMATION = 0x0400;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint PROCESS_SET_QUOTA = 0x0100;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool LockWorkStation();

        [DllImport("powrprof.dll", SetLastError = true)]
        public static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool GetCursorInfo(out CURSORINFO pci);

        [DllImport("user32.dll")]
        public static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

        [DllImport("user32.dll")]
        public static extern IntPtr CopyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyHeight, int istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

        public static string ResolveIndirectString(string source)
        {
            if (string.IsNullOrEmpty(source)) return "";
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int hr = SHLoadIndirectString(source, sb, sb.Capacity, IntPtr.Zero);
                if (hr == 0 && sb.Length > 0) return sb.ToString().Trim();
            }
            catch { }
            return "";
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public class VisibleWindowInfo
        {
            public IntPtr Hwnd;
            public int Pid;
            public string Title;
            public string ClassName;
        }

        public static List<VisibleWindowInfo> EnumVisibleWindows()
        {
            List<VisibleWindowInfo> list = new List<VisibleWindowInfo>();
            try
            {
                StringBuilder sbTitle = new StringBuilder(256);
                StringBuilder sbClass = new StringBuilder(128);
                EnumWindows((hWnd, lParam) =>
                {
                    try
                    {
                        if (!IsWindowVisible(hWnd)) return true;
                        uint upid;
                        GetWindowThreadProcessId(hWnd, out upid);
                        int pid = (int)upid;
                        if (pid <= 4) return true;
                        sbTitle.Length = 0;
                        int tLen = GetWindowTextLength(hWnd);
                        if (tLen > 0) GetWindowText(hWnd, sbTitle, sbTitle.Capacity);
                        sbClass.Length = 0;
                        GetClassName(hWnd, sbClass, sbClass.Capacity);
                        list.Add(new VisibleWindowInfo
                        {
                            Hwnd = hWnd,
                            Pid = pid,
                            Title = sbTitle.ToString().Trim(),
                            ClassName = sbClass.ToString().Trim(),
                        });
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        public static Dictionary<int, string> GetVisibleWindowTitlesByPid()
        {
            Dictionary<int, string> map = new Dictionary<int, string>();
            try
            {
                List<VisibleWindowInfo> wins = EnumVisibleWindows();
                for (int i = 0; i < wins.Count; i++)
                {
                    VisibleWindowInfo w = wins[i];
                    if (string.IsNullOrEmpty(w.Title) || map.ContainsKey(w.Pid)) continue;
                    if (string.Equals(w.Title, "Program Manager", StringComparison.OrdinalIgnoreCase)) continue;
                    map[w.Pid] = w.Title;
                }
            }
            catch { }
            return map;
        }

        public static string GetProcessExecutablePath(int pid)
        {
            if (pid <= 4) return "";
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int cap = sb.Capacity;
                if (QueryFullProcessImageName(h, 0, sb, ref cap) && cap > 0)
                    return sb.ToString(0, cap);
                return "";
            }
            catch { return ""; }
            finally { CloseHandle(h); }
        }

        public static MEMORYSTATUSEX GetMemoryStatus()
        {
            MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref mem);
            return mem;
        }

        public static void TrimSelfMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                IntPtr h = Process.GetCurrentProcess().Handle;
                EmptyWorkingSet(h);
                SetProcessWorkingSetSize(h, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        public static long OptimizeSystemMemory()
        {
            MEMORYSTATUSEX before = GetMemoryStatus();
            int selfPid = Process.GetCurrentProcess().Id;
            Process[] procs = Process.GetProcesses();
            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    if (p.Id <= 4) continue;
                    if (p.Id == selfPid)
                    {
                        EmptyWorkingSet(p.Handle);
                        continue;
                    }
                    IntPtr h = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_SET_QUOTA, false, p.Id);
                    if (h != IntPtr.Zero)
                    {
                        try { EmptyWorkingSet(h); }
                        finally { CloseHandle(h); }
                    }
                }
                catch { }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, false);
            MEMORYSTATUSEX after = GetMemoryStatus();
            long freed = (long)after.ullAvailPhys - (long)before.ullAvailPhys;
            return freed > 0 ? freed : 0;
        }

        public static void TurnOffMonitor()
        {
            try
            {
                SendMessage((IntPtr)0xFFFF, WM_SYSCOMMAND, (IntPtr)SC_MONITORPOWER, (IntPtr)MONITOR_OFF);
            }
            catch { }
        }

        public static void PressKey(byte vk)
        {
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void PressKeyCombo(byte modVk, byte vk)
        {
            keybd_event(modVk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(modVk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void PressKeyComboMulti(byte[] mods, byte vk)
        {
            if (mods != null)
            {
                for (int i = 0; i < mods.Length; i++) keybd_event(mods[i], 0, 0, UIntPtr.Zero);
            }
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            if (mods != null)
            {
                for (int i = mods.Length - 1; i >= 0; i--) keybd_event(mods[i], 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
        }

        public static void DrawCursorOnGraphics(Graphics g, Rectangle bounds)
        {
            try
            {
                CURSORINFO ci = new CURSORINFO();
                ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
                if (!GetCursorInfo(out ci) || (ci.flags & 0x00000001) == 0) return;

                int x = ci.ptScreenPos.X - bounds.X;
                int y = ci.ptScreenPos.Y - bounds.Y;
                if (x < -32 || y < -32 || x > bounds.Width + 32 || y > bounds.Height + 32) return;

                bool drew = false;
                if (ci.hCursor != IntPtr.Zero)
                {
                    IntPtr hCopy = CopyIcon(ci.hCursor);
                    if (hCopy != IntPtr.Zero)
                    {
                        try
                        {
                            ICONINFO ii;
                            if (GetIconInfo(hCopy, out ii))
                            {
                                try
                                {
                                    int drawX = x - ii.xHotspot;
                                    int drawY = y - ii.yHotspot;
                                    IntPtr hdc = g.GetHdc();
                                    try
                                    {
                                        drew = DrawIconEx(hdc, drawX, drawY, hCopy, 0, 0, 0, IntPtr.Zero, 0x0003);
                                    }
                                    finally { g.ReleaseHdc(hdc); }
                                }
                                finally
                                {
                                    if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                                    if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                                }
                            }
                        }
                        finally { DestroyIcon(hCopy); }
                    }
                }
                if (!drew)
                {
                    PointF[] arrow = new PointF[]
                    {
                        new PointF(x, y),
                        new PointF(x, y + 18),
                        new PointF(x + 4, y + 14),
                        new PointF(x + 8, y + 21),
                        new PointF(x + 11, y + 19.5f),
                        new PointF(x + 7, y + 12.5f),
                        new PointF(x + 13, y + 12.5f),
                    };
                    using (SolidBrush sb = new SolidBrush(Color.White))
                    using (Pen pen = new Pen(Color.Black, 1.5f))
                    {
                        g.FillPolygon(sb, arrow);
                        g.DrawPolygon(pen, arrow);
                    }
                }
            }
            catch { }
        }

        public static void SendUnicodeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            INPUT[] inputs = new INPUT[text.Length * 2];
            int idx = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\r') continue;
                if (ch == '\n')
                {
                    inputs[idx].type = 1;
                    inputs[idx].U.ki.wVk = VK_RETURN;
                    idx++;
                    inputs[idx].type = 1;
                    inputs[idx].U.ki.wVk = VK_RETURN;
                    inputs[idx].U.ki.dwFlags = KEYEVENTF_KEYUP;
                    idx++;
                    continue;
                }
                inputs[idx].type = 1;
                inputs[idx].U.ki.wScan = ch;
                inputs[idx].U.ki.dwFlags = KEYEVENTF_UNICODE;
                idx++;
                inputs[idx].type = 1;
                inputs[idx].U.ki.wScan = ch;
                inputs[idx].U.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
                idx++;
            }
            if (idx > 0)
            {
                SendInput((uint)idx, inputs, Marshal.SizeOf(typeof(INPUT)));
            }
        }

        public static long GetRecycleBinInfo(out long itemCount)
        {
            itemCount = 0;
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                int hr = SHQueryRecycleBin(null, ref info);
                if (hr == 0)
                {
                    itemCount = info.i64NumItems;
                    return info.i64Size > 0 ? info.i64Size : 0;
                }
            }
            catch { }
            return 0;
        }

        public static bool EmptyRecycleBin()
        {
            try
            {
                int hr = SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
                return hr == 0 || hr == unchecked((int)0x8000FFFF);
            }
            catch { return false; }
        }

        // ---- CoreAudio Master Volume COM Wrapper ----
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int NotImpl1();
            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out int pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, Guid pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, Guid pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, Guid pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, Guid pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, Guid pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        private static IAudioEndpointVolume GetEndpointVolume()
        {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice device = null;
            try
            {
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
                if (hr != 0 || device == null) return null;
                Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object o = null;
                hr = device.Activate(ref iid, 23, IntPtr.Zero, out o);
                if (hr != 0 || o == null) return null;
                return (IAudioEndpointVolume)o;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(enumerator);
            }
        }

        public static bool GetMasterVolume(out int percent, out bool muted)
        {
            percent = 0;
            muted = false;
            IAudioEndpointVolume vol = null;
            try
            {
                vol = GetEndpointVolume();
                if (vol == null) return false;
                float scalar;
                vol.GetMasterVolumeLevelScalar(out scalar);
                vol.GetMute(out muted);
                percent = (int)Math.Round(Math.Max(0f, Math.Min(1f, scalar)) * 100f);
                return true;
            }
            catch { return false; }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
            }
        }

        public static bool SetMasterVolume(int percent)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            IAudioEndpointVolume vol = null;
            try
            {
                vol = GetEndpointVolume();
                if (vol == null) return false;
                vol.SetMasterVolumeLevelScalar(clamped / 100f, Guid.Empty);
                if (clamped > 0) vol.SetMute(false, Guid.Empty);
                return true;
            }
            catch { return false; }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
            }
        }

        public static bool ToggleMasterMute(out bool muted)
        {
            muted = false;
            IAudioEndpointVolume vol = null;
            try
            {
                vol = GetEndpointVolume();
                if (vol == null)
                {
                    PressKey(VK_VOLUME_MUTE);
                    return false;
                }
                bool cur;
                vol.GetMute(out cur);
                muted = !cur;
                vol.SetMute(muted, Guid.Empty);
                return true;
            }
            catch
            {
                PressKey(VK_VOLUME_MUTE);
                return false;
            }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public int PrivilegeCount;
            public LUID Luid;
            public int Attributes;
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, int BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

        public static bool IsRunningAsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static bool EnableDebugPrivilege()
        {
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x0028u, out hToken)) return false;
                LUID luid;
                if (!LookupPrivilegeValue(null, "SeDebugPrivilege", out luid)) return false;
                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = 0x00000002,
                };
                return AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { return false; }
            finally
            {
                if (hToken != IntPtr.Zero) CloseHandle(hToken);
            }
        }

        public static bool IsPidAlive(int pid)
        {
            if (pid <= 0) return false;
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                try
                {
                    uint code;
                    if (GetExitCodeProcess(h, out code)) return code == 259u; // STILL_ACTIVE
                    return true;
                }
                finally { CloseHandle(h); }
            }
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    int dummy = p.Id;
                    return dummy == pid;
                }
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, int Flags);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, int MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, int DeviceInterfaceDetailDataSize, out int RequiredSize, IntPtr DeviceInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, ref uint lpInBuffer, int nInBufferSize, byte[] lpOutBuffer, int nOutBufferSize, out int lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, byte[] lpInBuffer, int nInBufferSize, byte[] lpOutBuffer, int nOutBufferSize, out int lpBytesReturned, IntPtr lpOverlapped);

        public class BatteryHwInfo
        {
            public bool Found;
            public int DesignCapacityMWh;
            public int FullChargedCapacityMWh;
            public int CycleCount;
            public int VoltageMv;
            public int RateMw;
            public string Chemistry = "";
        }

        public static bool ReadHardwareBatteryInfo(out BatteryHwInfo info)
        {
            info = new BatteryHwInfo();
            IntPtr hDev = IntPtr.Zero;
            try
            {
                Guid guidBat = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
                hDev = SetupDiGetClassDevs(ref guidBat, IntPtr.Zero, IntPtr.Zero, 0x12);
                if (hDev == IntPtr.Zero || hDev == new IntPtr(-1)) return false;

                SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                for (int i = 0; SetupDiEnumDeviceInterfaces(hDev, IntPtr.Zero, ref guidBat, i, ref did); i++)
                {
                    int req = 0;
                    SetupDiGetDeviceInterfaceDetail(hDev, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 4) continue;
                    IntPtr buf = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(hDev, ref did, buf, req, out req, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringAuto(new IntPtr(buf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;

                        IntPtr hb = CreateFile(path, 0xC0000000u, 3u, IntPtr.Zero, 3u, 0x80u, IntPtr.Zero);
                        if (hb == new IntPtr(-1) || hb == IntPtr.Zero) continue;
                        try
                        {
                            uint wait = 0;
                            byte[] tagBuf = new byte[4];
                            int ret;
                            if (!DeviceIoControl(hb, 0x294040u, ref wait, 4, tagBuf, 4, out ret, IntPtr.Zero)) continue;
                            uint tag = BitConverter.ToUInt32(tagBuf, 0);
                            if (tag == 0) continue;

                            byte[] qInfo = new byte[12];
                            BitConverter.GetBytes(tag).CopyTo(qInfo, 0);
                            BitConverter.GetBytes(0).CopyTo(qInfo, 4); // BatteryInformation
                            byte[] bi = new byte[40];
                            if (DeviceIoControl(hb, 0x294044u, qInfo, 12, bi, 40, out ret, IntPtr.Zero) && ret >= 40)
                            {
                                info.Found = true;
                                info.Chemistry = Encoding.ASCII.GetString(bi, 8, 4).Trim('\0', ' ');
                                info.DesignCapacityMWh += Math.Max(0, BitConverter.ToInt32(bi, 12));
                                info.FullChargedCapacityMWh += Math.Max(0, BitConverter.ToInt32(bi, 16));
                                int cyc = BitConverter.ToInt32(bi, 36);
                                if (cyc > info.CycleCount) info.CycleCount = cyc;
                            }

                            byte[] qStatus = new byte[16];
                            BitConverter.GetBytes(tag).CopyTo(qStatus, 0);
                            byte[] bs = new byte[16];
                            if (DeviceIoControl(hb, 0x29404Cu, qStatus, 16, bs, 16, out ret, IntPtr.Zero) && ret >= 16)
                            {
                                int v = BitConverter.ToInt32(bs, 8);
                                int r = BitConverter.ToInt32(bs, 12);
                                if (v > 0 && v < 100000) info.VoltageMv = v;
                                if (r != int.MinValue && Math.Abs(r) < 500000) info.RateMw += r;
                            }
                        }
                        finally
                        {
                            CloseHandle(hb);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
                return info.Found;
            }
            catch { return false; }
            finally
            {
                if (hDev != IntPtr.Zero && hDev != new IntPtr(-1)) SetupDiDestroyDeviceInfoList(hDev);
            }
        }
    }

    /// <summary>
    /// Thread-safe extracted Windows application icon cache.
    /// Serves frozen WPF BitmapSources for desktop UI and PNG byte[] for /api/icon.png (Mobile PWA).
    /// </summary>
    public static class IconCache
    {
        public const string DefaultKey = "default_sys";
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, byte[]> PngMap = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BitmapSource> WpfMap = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly byte[] DefaultPng;
        private static readonly BitmapSource DefaultBmp;

        static IconCache()
        {
            DefaultPng = CreateDefaultIconPng();
            DefaultBmp = BytesToFrozenBitmap(DefaultPng);
            PngMap[DefaultKey] = DefaultPng;
            if (DefaultBmp != null) WpfMap[DefaultKey] = DefaultBmp;
        }

        private static byte[] CreateDefaultIconPng()
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (GraphicsPath gp = RoundedRect(2, 2, 28, 28, 7))
                    using (LinearGradientBrush br = new LinearGradientBrush(new Point(0, 0), new Point(32, 32), Color.FromArgb(0, 120, 212), Color.FromArgb(0, 180, 160)))
                    {
                        g.FillPath(br, gp);
                    }
                    using (Pen pen = new Pen(Color.White, 2f))
                    {
                        g.DrawRectangle(pen, 10, 10, 12, 12);
                    }
                    g.FillRectangle(Brushes.White, 13, 13, 6, 6);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static bool IsMostlyBrightOnTransparent(Bitmap bmp)
        {
            try
            {
                int stepX = Math.Max(1, bmp.Width / 16);
                int stepY = Math.Max(1, bmp.Height / 16);
                int opaque = 0, bright = 0, transparent = 0, total = 0;
                for (int y = 0; y < bmp.Height; y += stepY)
                {
                    for (int x = 0; x < bmp.Width; x += stepX)
                    {
                        total++;
                        Color c = bmp.GetPixel(x, y);
                        if (c.A < 40) { transparent++; continue; }
                        opaque++;
                        if (c.R > 210 && c.G > 210 && c.B > 210) bright++;
                    }
                }
                return transparent > total / 5 && opaque > 0 && ((double)bright / opaque) > 0.68;
            }
            catch { return false; }
        }

        private static GraphicsPath RoundedRect(int x, int y, int w, int h, int r)
        {
            GraphicsPath path = new GraphicsPath();
            int d = r * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static string HashKey(string lowerPath)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(lowerPath));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string ExtractTargetFilePath(string rawCommand)
        {
            if (string.IsNullOrWhiteSpace(rawCommand)) return "";
            string s = Environment.ExpandEnvironmentVariables(rawCommand.Trim());
            // Strip trailing ",0" / ",-101" icon index from Registry DisplayIcon values
            int commaIdx = s.LastIndexOf(',');
            if (commaIdx > 2 && commaIdx > s.LastIndexOf('\\'))
            {
                string after = s.Substring(commaIdx + 1).Trim().Trim('"');
                int dummyIdx;
                if (int.TryParse(after, out dummyIdx))
                    s = s.Substring(0, commaIdx).Trim();
            }
            if (s.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = s.IndexOf('"', 1);
                if (end > 1) s = s.Substring(1, end - 1);
                else s = s.Trim('"');
                if (File.Exists(s)) return s;
            }
            if (File.Exists(s)) return s;

            // Unquoted command with arguments: find first .exe / .lnk / .ico / .bat / .cmd marker
            string[] exts = new string[] { ".exe", ".lnk", ".ico", ".com" };
            string lower = s.ToLowerInvariant();
            for (int i = 0; i < exts.Length; i++)
            {
                int idx = lower.IndexOf(exts[i], StringComparison.Ordinal);
                if (idx >= 0)
                {
                    string cand = s.Substring(0, idx + exts[i].Length).Trim('"', ' ');
                    if (File.Exists(cand)) return cand;
                    string sysCand = Path.Combine(Environment.SystemDirectory, cand);
                    if (File.Exists(sysCand)) return sysCand;
                }
            }

            // Try bare filename before first space in SystemDirectory
            int sp = s.IndexOf(' ');
            string first = sp > 0 ? s.Substring(0, sp) : s;
            first = first.Trim('"', ' ');
            if (!string.IsNullOrEmpty(first))
            {
                if (File.Exists(first)) return first;
                string sys1 = Path.Combine(Environment.SystemDirectory, first);
                if (File.Exists(sys1)) return sys1;
                string sys2 = Path.Combine(Environment.SystemDirectory, first + ".exe");
                if (File.Exists(sys2)) return sys2;
            }
            return "";
        }

        public static string ResolveAppxLogoPath(string pkgRoot, string relLogo)
        {
            if (string.IsNullOrEmpty(pkgRoot) || string.IsNullOrEmpty(relLogo)) return "";
            try
            {
                string norm = relLogo.Replace('/', '\\').TrimStart('\\');
                string direct = Path.Combine(pkgRoot, norm);
                if (File.Exists(direct)) return direct;

                string dir = Path.GetDirectoryName(direct);
                string stem = Path.GetFileNameWithoutExtension(direct);
                string ext = Path.GetExtension(direct);
                if (string.IsNullOrEmpty(ext)) ext = ".png";
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    string[] scales = new string[] { ".scale-200", ".scale-150", ".scale-125", ".scale-100", ".targetsize-48", ".targetsize-32", ".targetsize-24" };
                    for (int i = 0; i < scales.Length; i++)
                    {
                        string cand = Path.Combine(dir, stem + scales[i] + ext);
                        if (File.Exists(cand)) return cand;
                    }
                    string[] matches = Directory.GetFiles(dir, stem + "*" + ext);
                    for (int i = 0; i < matches.Length; i++)
                    {
                        if (matches[i].IndexOf("contrast", StringComparison.OrdinalIgnoreCase) < 0)
                            return matches[i];
                    }
                    if (matches.Length > 0) return matches[0];
                }
            }
            catch { }
            return "";
        }

        public static string RegisterOrGetIconKey(string rawPathOrCommand)
        {
            string filePath = ExtractTargetFilePath(rawPathOrCommand);
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return DefaultKey;
            string key = HashKey(filePath.ToLowerInvariant());

            lock (Sync)
            {
                if (PngMap.ContainsKey(key)) return key;
            }

            byte[] png = null;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            try
            {
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp")
                {
                    using (Bitmap rawBmp = new Bitmap(filePath))
                    using (Bitmap sized = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
                    {
                        bool mostlyWhite = IsMostlyBrightOnTransparent(rawBmp);
                        using (Graphics g = Graphics.FromImage(sized))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.Clear(Color.Transparent);
                            if (mostlyWhite)
                            {
                                using (GraphicsPath gp = RoundedRect(1, 1, 30, 30, 7))
                                using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 20, 26, 34)))
                                {
                                    g.FillPath(bg, gp);
                                }
                                g.DrawImage(rawBmp, 4, 4, 24, 24);
                            }
                            else
                            {
                                g.DrawImage(rawBmp, 0, 0, 32, 32);
                            }
                        }
                        using (MemoryStream ms = new MemoryStream())
                        {
                            sized.Save(ms, ImageFormat.Png);
                            png = ms.ToArray();
                        }
                    }
                }
                else
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(filePath))
                    {
                        if (ico != null)
                        {
                            using (Bitmap rawBmp = ico.ToBitmap())
                            using (Bitmap sized = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
                            {
                                using (Graphics g = Graphics.FromImage(sized))
                                {
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    g.SmoothingMode = SmoothingMode.AntiAlias;
                                    g.Clear(Color.Transparent);
                                    g.DrawImage(rawBmp, 0, 0, 32, 32);
                                }
                                using (MemoryStream ms = new MemoryStream())
                                {
                                    sized.Save(ms, ImageFormat.Png);
                                    png = ms.ToArray();
                                }
                            }
                        }
                    }
                }
            }
            catch { png = null; }

            if (png == null || png.Length == 0)
            {
                lock (Sync) { PngMap[key] = DefaultPng; WpfMap[key] = DefaultBmp; }
                return DefaultKey;
            }

            BitmapSource bmp = BytesToFrozenBitmap(png);
            lock (Sync)
            {
                PngMap[key] = png;
                if (bmp != null) WpfMap[key] = bmp;
            }
            return key;
        }

        public static byte[] GetPngBytes(string key)
        {
            if (string.IsNullOrEmpty(key)) return DefaultPng;
            lock (Sync)
            {
                byte[] b;
                if (PngMap.TryGetValue(key, out b) && b != null) return b;
                return DefaultPng;
            }
        }

        public static BitmapSource GetBitmapSource(string key)
        {
            if (string.IsNullOrEmpty(key)) return DefaultBmp;
            lock (Sync)
            {
                BitmapSource b;
                if (WpfMap.TryGetValue(key, out b) && b != null) return b;
                return DefaultBmp;
            }
        }

        private static BitmapSource BytesToFrozenBitmap(byte[] png)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(png))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                    bi.Freeze();
                    return bi;
                }
            }
            catch { return null; }
        }
    }
}
