using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Forms;

namespace YxPcButler
{
    public class TransferFileDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public long SizeBytes { get; set; }
        public string Time { get; set; }
        public string Direction { get; set; } // "phone_to_pc" | "pc_to_phone"
        public string FullPath { get; set; }

        public TransferFileDto()
        {
            Id = "";
            Name = "";
            Time = "";
            Direction = "pc_to_phone";
            FullPath = "";
        }
    }

    public class ClipboardItemDto
    {
        public string Text { get; set; }
        public string Source { get; set; } // "PC" | "Phone"
        public string Time { get; set; }

        public ClipboardItemDto()
        {
            Text = "";
            Source = "PC";
            Time = "";
        }
    }

    public class RemoteAndTransfer
    {
        private readonly AppConfig _cfg;
        private readonly object _fileLock = new object();
        private readonly Dictionary<string, TransferFileDto> _sharedExternal = new Dictionary<string, TransferFileDto>();
        private readonly Dictionary<string, TransferFileDto> _idIndex = new Dictionary<string, TransferFileDto>();
        private readonly object _clipLock = new object();
        private readonly List<ClipboardItemDto> _clipHistory = new List<ClipboardItemDto>();

        public event Action<string> ActivityLogged;
        public event Action FilesChanged;
        public event Action<ClipboardItemDto> ClipboardChanged;

        public RemoteAndTransfer(AppConfig cfg)
        {
            _cfg = cfg;
            EnsureTransferDir();
            RefreshIndex();
        }

        public string TransferDir
        {
            get
            {
                string dir = _cfg.TransferDir;
                if (string.IsNullOrEmpty(dir)) dir = ConfigStore.DefaultTransferDir;
                return dir;
            }
        }

        public void EnsureTransferDir()
        {
            try { Directory.CreateDirectory(TransferDir); } catch { }
        }

        private void LogActivity(string text)
        {
            Action<string> h = ActivityLogged;
            if (h != null) h(DateTime.Now.ToString("HH:mm:ss") + " · " + text);
        }

        // ---------------- Remote Control ----------------
        public bool ExecuteAction(string action, Dictionary<string, object> args, out string message)
        {
            message = "";
            string a = (action ?? "").Trim().ToLowerInvariant();
            try
            {
                switch (a)
                {
                    case "lock":
                        Win32.LockWorkStation();
                        message = "已锁定电脑屏幕。";
                        LogActivity("手机远程锁屏");
                        return true;
                    case "screen_off":
                        Win32.TurnOffMonitor();
                        message = "已熄灭显示器。";
                        LogActivity("手机远程熄屏");
                        return true;
                    case "sleep":
                        LogActivity("手机远程休眠/睡眠");
                        System.Threading.Tasks.Task.Factory.StartNew(() =>
                        {
                            System.Threading.Thread.Sleep(500);
                            Win32.SetSuspendState(false, false, false);
                        });
                        message = "电脑即将进入睡眠状态。";
                        return true;
                    case "shutdown_timed":
                        int sec = GetInt(args, "seconds", 1800);
                        if (sec < 0) sec = 0;
                        Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t " + sec) { CreateNoWindow = true, UseShellExecute = false });
                        message = sec == 0 ? "已执行立即关机指令。" : string.Format("已设定 {0} 分钟后关机。", Math.Max(1, sec / 60));
                        LogActivity("手机设定定时关机 (" + sec + "s)");
                        return true;
                    case "reboot_timed":
                        int rsec = GetInt(args, "seconds", 60);
                        if (rsec < 0) rsec = 0;
                        Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t " + rsec) { CreateNoWindow = true, UseShellExecute = false });
                        message = rsec == 0 ? "已执行立即重启指令。" : string.Format("已设定 {0} 秒后重启。", rsec);
                        LogActivity("手机设定重启 (" + rsec + "s)");
                        return true;
                    case "shutdown_cancel":
                        Process.Start(new ProcessStartInfo("shutdown.exe", "/a") { CreateNoWindow = true, UseShellExecute = false });
                        message = "已取消计划中的关机/重启。";
                        LogActivity("手机取消定时关机");
                        return true;
                    case "set_volume":
                        int pct = GetInt(args, "value", 50);
                        Win32.SetMasterVolume(pct);
                        message = "音量已设为 " + Math.Max(0, Math.Min(100, pct)) + "%";
                        return true;
                    case "vol_up":
                        Win32.PressKey(Win32.VK_VOLUME_UP);
                        message = "音量 +";
                        return true;
                    case "vol_down":
                        Win32.PressKey(Win32.VK_VOLUME_DOWN);
                        message = "音量 -";
                        return true;
                    case "vol_mute":
                        bool muted;
                        Win32.ToggleMasterMute(out muted);
                        message = muted ? "已静音" : "已取消静音";
                        return true;
                    case "media_play_pause":
                        Win32.PressKey(Win32.VK_MEDIA_PLAY_PAUSE);
                        message = "播放 / 暂停";
                        return true;
                    case "media_next":
                        Win32.PressKey(Win32.VK_MEDIA_NEXT_TRACK);
                        message = "下一曲";
                        return true;
                    case "media_prev":
                        Win32.PressKey(Win32.VK_MEDIA_PREV_TRACK);
                        message = "上一曲";
                        return true;
                    case "mouse_move":
                        int dx = GetInt(args, "dx", 0);
                        int dy = GetInt(args, "dy", 0);
                        Win32.POINT pt;
                        if (Win32.GetCursorPos(out pt))
                        {
                            Win32.SetCursorPos(pt.X + dx, pt.Y + dy);
                        }
                        else
                        {
                            Win32.mouse_event(Win32.MOUSEEVENTF_MOVE, dx, dy, 0, UIntPtr.Zero);
                        }
                        message = "ok";
                        return true;
                    case "mouse_abs":
                        double rx = GetDouble(args, "xRatio", 0.5);
                        double ry = GetDouble(args, "yRatio", 0.5);
                        rx = Math.Max(0.0, Math.Min(1.0, rx));
                        ry = Math.Max(0.0, Math.Min(1.0, ry));
                        System.Drawing.Rectangle bnd = Screen.PrimaryScreen.Bounds;
                        int tx = bnd.X + (int)Math.Round(rx * Math.Max(1, bnd.Width - 1));
                        int ty = bnd.Y + (int)Math.Round(ry * Math.Max(1, bnd.Height - 1));
                        Win32.SetCursorPos(tx, ty);
                        message = "ok";
                        return true;
                    case "mouse_click":
                        string btn = GetStr(args, "button", "left").ToLowerInvariant();
                        if (btn == "right")
                        {
                            Win32.mouse_event(Win32.MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                            Win32.mouse_event(Win32.MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
                        }
                        else if (btn == "double")
                        {
                            Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                            Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                            Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                            Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                        }
                        else
                        {
                            Win32.mouse_event(Win32.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                            Win32.mouse_event(Win32.MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                        }
                        message = "ok";
                        return true;
                    case "mouse_scroll":
                        int delta = GetInt(args, "delta", 0);
                        Win32.mouse_event(Win32.MOUSEEVENTF_WHEEL, 0, 0, delta, UIntPtr.Zero);
                        message = "ok";
                        return true;
                    case "send_key":
                        return HandleSendKey(GetStr(args, "key", ""), args, out message);
                    case "type_text":
                        string txt = GetStr(args, "text", "");
                        if (txt.Length > 2000) txt = txt.Substring(0, 2000);
                        Win32.SendUnicodeText(txt);
                        message = "已发送文本输入。";
                        LogActivity("手机远程输入文本 (" + txt.Length + " 字)");
                        return true;
                    default:
                        message = "不支持的远程指令: " + a;
                        return false;
                }
            }
            catch (Exception ex)
            {
                message = "指令执行失败: " + ex.Message;
                return false;
            }
        }

        private bool HandleSendKey(string key, Dictionary<string, object> args, out string message)
        {
            string k = (key ?? "").Trim().ToLowerInvariant();
            message = "已发送按键: " + k;

            List<byte> mods = new List<byte>();
            if (args != null && args.ContainsKey("mods") && args["mods"] is object[])
            {
                object[] ma = (object[])args["mods"];
                for (int i = 0; i < ma.Length; i++)
                {
                    string m = (Convert.ToString(ma[i]) ?? "").Trim().ToLowerInvariant();
                    if (m == "ctrl") mods.Add(Win32.VK_CONTROL);
                    else if (m == "alt") mods.Add(Win32.VK_MENU);
                    else if (m == "shift") mods.Add(Win32.VK_SHIFT);
                    else if (m == "win") mods.Add(Win32.VK_LWIN);
                }
            }

            if (mods.Count == 0)
            {
                switch (k)
                {
                    case "win_d": Win32.PressKeyCombo(Win32.VK_LWIN, Win32.VK_D); message = "已切换显示桌面"; return true;
                    case "win_tab": Win32.PressKeyCombo(Win32.VK_LWIN, Win32.VK_TAB); message = "任务视图"; return true;
                    case "alt_tab": Win32.PressKeyCombo(Win32.VK_MENU, Win32.VK_TAB); message = "已切换窗口"; return true;
                    case "alt_f4": Win32.PressKeyCombo(Win32.VK_MENU, 0x73); message = "Alt+F4"; return true;
                    case "ctrl_c": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x43); return true;
                    case "ctrl_v": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x56); return true;
                    case "ctrl_x": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x58); return true;
                    case "ctrl_z": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x5A); return true;
                    case "ctrl_a": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x41); return true;
                    case "ctrl_s": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x53); return true;
                    case "ctrl_w": Win32.PressKeyCombo(Win32.VK_CONTROL, 0x57); return true;
                    case "ctrl_shift_esc":
                        Win32.PressKeyComboMulti(new byte[] { Win32.VK_CONTROL, Win32.VK_SHIFT }, Win32.VK_ESCAPE);
                        return true;
                }
            }

            byte vk;
            if (TryResolveVk(k, out vk))
            {
                if (mods.Count > 0) Win32.PressKeyComboMulti(mods.ToArray(), vk);
                else Win32.PressKey(vk);
                return true;
            }
            message = "未知按键: " + k;
            return false;
        }

        private static bool TryResolveVk(string k, out byte vk)
        {
            vk = 0;
            if (string.IsNullOrEmpty(k)) return false;
            if (k.Length == 1)
            {
                char ch = k[0];
                if (ch >= 'a' && ch <= 'z') { vk = (byte)('A' + (ch - 'a')); return true; }
                if (ch >= '0' && ch <= '9') { vk = (byte)ch; return true; }
            }
            if (k.StartsWith("f") && k.Length <= 3)
            {
                int fn;
                if (int.TryParse(k.Substring(1), out fn) && fn >= 1 && fn <= 12)
                {
                    vk = (byte)(0x70 + fn - 1);
                    return true;
                }
            }
            switch (k)
            {
                case "enter": vk = Win32.VK_RETURN; return true;
                case "backspace": case "back": vk = Win32.VK_BACK; return true;
                case "esc": vk = Win32.VK_ESCAPE; return true;
                case "space": vk = Win32.VK_SPACE; return true;
                case "tab": vk = Win32.VK_TAB; return true;
                case "caps": vk = Win32.VK_CAPITAL; return true;
                case "del": case "delete": vk = Win32.VK_DELETE; return true;
                case "home": vk = Win32.VK_HOME; return true;
                case "end": vk = Win32.VK_END; return true;
                case "pgup": vk = Win32.VK_PRIOR; return true;
                case "pgdn": vk = Win32.VK_NEXT; return true;
                case "prtsc": vk = Win32.VK_SNAPSHOT; return true;
                case "win": vk = Win32.VK_LWIN; return true;
                case "up": vk = Win32.VK_UP; return true;
                case "down": vk = Win32.VK_DOWN; return true;
                case "left": vk = Win32.VK_LEFT; return true;
                case "right": vk = Win32.VK_RIGHT; return true;
                case "minus": case "-": vk = 0xBD; return true;
                case "equal": case "=": vk = 0xBB; return true;
                case "comma": case ",": vk = 0xBC; return true;
                case "period": case ".": vk = 0xBE; return true;
                case "slash": case "/": vk = 0xBF; return true;
                case "semicolon": case ";": vk = 0xBA; return true;
                case "quote": case "'": vk = 0xDE; return true;
                case "lbracket": case "[": vk = 0xDB; return true;
                case "rbracket": case "]": vk = 0xDD; return true;
                case "backslash": case "\\": vk = 0xDC; return true;
                case "grave": case "`": vk = 0xC0; return true;
                default: return false;
            }
        }

        public static void GetNormalizedCursor(out double cx, out double cy)
        {
            cx = 0.5;
            cy = 0.5;
            try
            {
                System.Drawing.Rectangle b = Screen.PrimaryScreen.Bounds;
                Win32.POINT pt;
                if (Win32.GetCursorPos(out pt) && b.Width > 1 && b.Height > 1)
                {
                    cx = Math.Max(0.0, Math.Min(1.0, (pt.X - b.X) / (double)b.Width));
                    cy = Math.Max(0.0, Math.Min(1.0, (pt.Y - b.Y) / (double)b.Height));
                }
            }
            catch { }
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            try { return Convert.ToDouble(d[key]); } catch { return defVal; }
        }

        public byte[] CaptureScreenJpeg(int maxWidth, long quality)
        {
            try
            {
                System.Drawing.Rectangle bounds = Screen.PrimaryScreen.Bounds;
                using (Bitmap full = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(full))
                    {
                        g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                        Win32.DrawCursorOnGraphics(g, bounds);
                    }

                    int outW = bounds.Width;
                    int outH = bounds.Height;
                    if (outW > maxWidth && maxWidth > 100)
                    {
                        outH = (int)Math.Round(bounds.Height * (maxWidth / (double)bounds.Width));
                        outW = maxWidth;
                    }

                    using (Bitmap scaled = (outW == bounds.Width) ? null : new Bitmap(outW, outH, PixelFormat.Format24bppRgb))
                    {
                        Bitmap target = full;
                        if (scaled != null)
                        {
                            using (Graphics gs = Graphics.FromImage(scaled))
                            {
                                gs.InterpolationMode = InterpolationMode.Bilinear;
                                gs.DrawImage(full, 0, 0, outW, outH);
                            }
                            target = scaled;
                        }

                        ImageCodecInfo codec = FindJpegCodec();
                        using (MemoryStream ms = new MemoryStream())
                        {
                            if (codec != null)
                            {
                                EncoderParameters ep = new EncoderParameters(1);
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, Math.Max(30L, Math.Min(92L, quality)));
                                target.Save(ms, codec, ep);
                                ep.Dispose();
                            }
                            else
                            {
                                target.Save(ms, ImageFormat.Jpeg);
                            }
                            return ms.ToArray();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ConfigStore.LogError("ScreenSnapshot", ex);
                return null;
            }
        }

        private static ImageCodecInfo FindJpegCodec()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) return codecs[i];
            }
            return null;
        }

        // ---------------- File Transfer Hub ----------------
        private static string HashId(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string SanitizeFileName(string raw)
        {
            string name = Path.GetFileName(raw ?? "file.bin");
            if (string.IsNullOrWhiteSpace(name)) name = "file.bin";
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) name = name.Replace(bad[i], '_');
            return name.Trim();
        }

        private void RefreshIndex()
        {
            EnsureTransferDir();
            lock (_fileLock)
            {
                _idIndex.Clear();
                try
                {
                    string[] files = Directory.GetFiles(TransferDir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        FileInfo fi = new FileInfo(files[i]);
                        string id = HashId("dir|" + fi.FullName.ToLowerInvariant());
                        _idIndex[id] = new TransferFileDto
                        {
                            Id = id,
                            Name = fi.Name,
                            SizeBytes = fi.Length,
                            Time = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                            Direction = "phone_to_pc",
                            FullPath = fi.FullName,
                        };
                    }
                }
                catch { }

                List<string> stale = new List<string>();
                foreach (KeyValuePair<string, TransferFileDto> kv in _sharedExternal)
                {
                    if (!File.Exists(kv.Value.FullPath))
                    {
                        stale.Add(kv.Key);
                        continue;
                    }
                    try
                    {
                        FileInfo fi = new FileInfo(kv.Value.FullPath);
                        kv.Value.SizeBytes = fi.Length;
                        kv.Value.Time = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
                    }
                    catch { }
                    _idIndex[kv.Key] = kv.Value;
                }
                for (int i = 0; i < stale.Count; i++) _sharedExternal.Remove(stale[i]);
            }
        }

        public List<TransferFileDto> GetFiles()
        {
            RefreshIndex();
            lock (_fileLock)
            {
                List<TransferFileDto> list = _idIndex.Values.ToList();
                list.Sort((a, b) => string.Compare(b.Time, a.Time, StringComparison.Ordinal));
                return list;
            }
        }

        public TransferFileDto ResolveFile(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            RefreshIndex();
            lock (_fileLock)
            {
                TransferFileDto dto;
                if (_idIndex.TryGetValue(id, out dto) && File.Exists(dto.FullPath)) return dto;
                return null;
            }
        }

        public TransferFileDto AddSharedFileFromPc(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            FileInfo fi = new FileInfo(fullPath);
            string id = HashId("ext|" + fi.FullName.ToLowerInvariant());
            TransferFileDto dto = new TransferFileDto
            {
                Id = id,
                Name = fi.Name,
                SizeBytes = fi.Length,
                Time = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                Direction = "pc_to_phone",
                FullPath = fi.FullName,
            };
            lock (_fileLock)
            {
                _sharedExternal[id] = dto;
                _idIndex[id] = dto;
            }
            LogActivity("电脑共享文件到手机: " + fi.Name);
            NotifyFilesChanged();
            return dto;
        }

        public TransferFileDto SaveUploadedStream(string rawFileName, Stream bodyStream, byte[] prefixBytes, long contentLength)
        {
            EnsureTransferDir();
            string cleanName = SanitizeFileName(rawFileName);
            string target = Path.Combine(TransferDir, cleanName);
            if (File.Exists(target))
            {
                string stem = Path.GetFileNameWithoutExtension(cleanName);
                string ext = Path.GetExtension(cleanName);
                target = Path.Combine(TransferDir, stem + "_" + DateTime.Now.ToString("HHmmss") + ext);
            }

            long remaining = contentLength;
            try
            {
                using (FileStream fs = File.Create(target))
                {
                    if (prefixBytes != null && prefixBytes.Length > 0 && remaining > 0)
                    {
                        int toWrite = (int)Math.Min(prefixBytes.Length, remaining);
                        fs.Write(prefixBytes, 0, toWrite);
                        remaining -= toWrite;
                    }
                    byte[] buf = new byte[65536];
                    while (remaining > 0)
                    {
                        int ask = (int)Math.Min(buf.Length, remaining);
                        int read = bodyStream.Read(buf, 0, ask);
                        if (read <= 0) break;
                        fs.Write(buf, 0, read);
                        remaining -= read;
                    }
                }
            }
            catch
            {
                try { if (File.Exists(target)) File.Delete(target); } catch { }
                throw;
            }

            FileInfo fi = new FileInfo(target);
            string id = HashId("dir|" + fi.FullName.ToLowerInvariant());
            TransferFileDto dto = new TransferFileDto
            {
                Id = id,
                Name = fi.Name,
                SizeBytes = fi.Length,
                Time = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                Direction = "phone_to_pc",
                FullPath = fi.FullName,
            };
            lock (_fileLock) { _idIndex[id] = dto; }
            LogActivity("收到手机上传文件: " + fi.Name + " (" + FormatUtil.Bytes(fi.Length) + ")");
            NotifyFilesChanged();
            return dto;
        }

        public bool DeleteTransferFile(string id, out string message)
        {
            message = "";
            TransferFileDto dto = ResolveFile(id);
            if (dto == null)
            {
                message = "未找到对应文件。";
                return false;
            }
            lock (_fileLock)
            {
                if (_sharedExternal.ContainsKey(id))
                {
                    _sharedExternal.Remove(id);
                    _idIndex.Remove(id);
                    message = "已从手机共享列表移除（原文件未删除）。";
                }
                else
                {
                    try
                    {
                        string tdir = Path.GetFullPath(TransferDir).ToLowerInvariant();
                        string full = Path.GetFullPath(dto.FullPath).ToLowerInvariant();
                        if (full.StartsWith(tdir) && File.Exists(dto.FullPath))
                        {
                            File.Delete(dto.FullPath);
                        }
                        _idIndex.Remove(id);
                        message = "已删除文件: " + dto.Name;
                    }
                    catch (Exception ex)
                    {
                        message = "删除失败: " + ex.Message;
                        return false;
                    }
                }
            }
            NotifyFilesChanged();
            return true;
        }

        private void NotifyFilesChanged()
        {
            Action h = FilesChanged;
            if (h != null) h();
        }

        // ---------------- Clipboard Sync (STA Safe) ----------------
        public string GetPcClipboardText()
        {
            string result = "";
            try
            {
                System.Windows.Application app = System.Windows.Application.Current;
                if (app != null)
                {
                    app.Dispatcher.Invoke(new Action(() =>
                    {
                        try
                        {
                            if (System.Windows.Clipboard.ContainsText())
                                result = System.Windows.Clipboard.GetText() ?? "";
                        }
                        catch { }
                    }));
                }
            }
            catch { }
            return result;
        }

        public ClipboardItemDto SetPcClipboardText(string text, string source, bool openUrlIfHttp)
        {
            string val = text ?? "";
            if (val.Length > 20000) val = val.Substring(0, 20000);

            try
            {
                System.Windows.Application app = System.Windows.Application.Current;
                if (app != null)
                {
                    app.Dispatcher.Invoke(new Action(() =>
                    {
                        try { System.Windows.Clipboard.SetText(val); } catch { }
                    }));
                }
            }
            catch { }

            if (openUrlIfHttp && (val.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || val.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(val.Trim()) { UseShellExecute = true });
                    LogActivity(source + " 推送并在电脑打开链接");
                }
                catch { }
            }
            else
            {
                LogActivity(source + " 同步剪贴板 (" + val.Length + " 字符)");
            }

            ClipboardItemDto item = new ClipboardItemDto
            {
                Text = val,
                Source = source,
                Time = DateTime.Now.ToString("HH:mm:ss"),
            };
            lock (_clipLock)
            {
                _clipHistory.Insert(0, item);
                if (_clipHistory.Count > 10) _clipHistory.RemoveRange(10, _clipHistory.Count - 10);
            }
            Action<ClipboardItemDto> h = ClipboardChanged;
            if (h != null) h(item);
            return item;
        }

        public List<ClipboardItemDto> GetClipboardHistory()
        {
            lock (_clipLock)
            {
                return new List<ClipboardItemDto>(_clipHistory);
            }
        }

        private static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            try { return Convert.ToInt32(d[key]); } catch { return defVal; }
        }

        private static string GetStr(Dictionary<string, object> d, string key, string defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            return Convert.ToString(d[key]) ?? defVal;
        }
    }
}
