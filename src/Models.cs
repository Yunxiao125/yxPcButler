using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;

namespace YxPcButler
{
    public class PairedDevice
    {
        public string Token { get; set; }
        public string DeviceName { get; set; }
        public string Ip { get; set; }
        public long PairedAt { get; set; }

        public PairedDevice()
        {
            Token = "";
            DeviceName = "未知设备";
            Ip = "";
            PairedAt = 0;
        }
    }

    public class AppConfig
    {
        public int Port { get; set; }
        public string PinCode { get; set; }
        public string PreferredLanIp { get; set; }
        public string Theme { get; set; }
        public string FontKey { get; set; }
        public string CustomTextColor { get; set; }
        public string CustomLogoPath { get; set; }
        public bool Autostart { get; set; }
        public bool TrayHidden { get; set; }
        public string ShortcutVersion { get; set; }
        public string TransferDir { get; set; }
        public List<PairedDevice> PairedDevices { get; set; }

        public AppConfig()
        {
            Port = 19527;
            PinCode = "";
            PreferredLanIp = "";
            Theme = "bombarda";
            FontKey = "xiaowei";
            CustomTextColor = "";
            CustomLogoPath = "";
            Autostart = false;
            TrayHidden = false;
            ShortcutVersion = "";
            TransferDir = "";
            PairedDevices = new List<PairedDevice>();
        }
    }

    public static class ConfigStore
    {
        private static readonly object SyncLock = new object();
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string DirPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "yxPcButler");
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(DirPath, "config.json"); }
        }

        public static string DefaultTransferDir
        {
            get
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                if (string.IsNullOrEmpty(exeDir)) exeDir = DirPath;
                return Path.Combine(exeDir, "transfers");
            }
        }

        public static string GeneratePin()
        {
            byte[] buf = new byte[4];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            uint val = BitConverter.ToUInt32(buf, 0) % 900000u + 100000u;
            return val.ToString("D6");
        }

        public static string GenerateToken()
        {
            byte[] buf = new byte[32];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            StringBuilder sb = new StringBuilder(64);
            for (int i = 0; i < buf.Length; i++)
            {
                sb.Append(buf[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static AppConfig Load()
        {
            lock (SyncLock)
            {
                AppConfig cfg = null;
                try
                {
                    if (File.Exists(FilePath))
                    {
                        string text = File.ReadAllText(FilePath, Encoding.UTF8);
                        cfg = Json.Deserialize<AppConfig>(text);
                    }
                }
                catch { cfg = null; }

                if (cfg == null) cfg = new AppConfig();
                if (cfg.Port < 1024 || cfg.Port > 65535) cfg.Port = 19527;
                if (string.IsNullOrEmpty(cfg.PinCode) || cfg.PinCode.Length != 6) cfg.PinCode = GeneratePin();
                if (string.IsNullOrEmpty(cfg.Theme)) cfg.Theme = "bombarda";
                if (string.IsNullOrEmpty(cfg.FontKey)) cfg.FontKey = "xiaowei";
                if (cfg.PairedDevices == null) cfg.PairedDevices = new List<PairedDevice>();
                if (string.IsNullOrEmpty(cfg.TransferDir)) cfg.TransferDir = DefaultTransferDir;
                try { Directory.CreateDirectory(DirPath); } catch { }
                try { Directory.CreateDirectory(cfg.TransferDir); } catch { }
                SaveInternal(cfg);
                return cfg;
            }
        }

        public static void Save(AppConfig cfg)
        {
            if (cfg == null) return;
            lock (SyncLock)
            {
                SaveInternal(cfg);
            }
        }

        private static void SaveInternal(AppConfig cfg)
        {
            try
            {
                Directory.CreateDirectory(DirPath);
                string json = Json.Serialize(cfg);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch { }
        }

        public static void LogError(string tag, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(DirPath);
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + tag + "] " + ex + "\r\n";
                File.AppendAllText(Path.Combine(DirPath, "error.log"), line, Encoding.UTF8);
            }
            catch { }
        }
    }

    public static class FormatUtil
    {
        public static string Bytes(long b)
        {
            if (b < 0) b = 0;
            if (b < 1024L) return b + " B";
            if (b < 1024L * 1024L) return (b / 1024.0).ToString("F1") + " KB";
            if (b < 1024L * 1024L * 1024L) return (b / (1024.0 * 1024.0)).ToString("F1") + " MB";
            return (b / (1024.0 * 1024.0 * 1024.0)).ToString("F2") + " GB";
        }

        public static string Speed(double bytesPerSec)
        {
            if (bytesPerSec < 1024.0) return ((int)bytesPerSec) + " B/s";
            if (bytesPerSec < 1024.0 * 1024.0) return (bytesPerSec / 1024.0).ToString("F1") + " KB/s";
            return (bytesPerSec / (1024.0 * 1024.0)).ToString("F2") + " MB/s";
        }

        public static string Uptime(ulong seconds)
        {
            ulong days = seconds / 86400UL;
            ulong hours = (seconds % 86400UL) / 3600UL;
            ulong mins = (seconds % 3600UL) / 60UL;
            if (days > 0) return days + "天 " + hours + "时 " + mins + "分";
            if (hours > 0) return hours + "时 " + mins + "分";
            return mins + "分 " + (seconds % 60UL) + "秒";
        }
    }

    public static class ThemeManager
    {
        public class Palette
        {
            public string Name;
            public Color BgBase, BgBar, Surface, Surface2, SurfaceHover, Border, BorderStrong;
            public Color TitleCore, H2Color, Text, TextStrong, Muted, Dim, Accent, BtnGradA, BtnGradB;
            public Color GlowCore, GlowStroke, GlowHalo, CardCenter;
            public bool DarkCoreGlow;
            public Color Good, Warn, Bad;
        }

        public static readonly Dictionary<string, Palette> Palettes = new Dictionary<string, Palette>
        {
            {
                "bombarda", new Palette
                {
                    Name = "爆破圣银星尘",
                    BgBase = (Color)ColorConverter.ConvertFromString("#101418"),
                    BgBar = (Color)ColorConverter.ConvertFromString("#0C1014"),
                    Surface = (Color)ColorConverter.ConvertFromString("#161C22"),
                    Surface2 = (Color)ColorConverter.ConvertFromString("#11161C"),
                    SurfaceHover = (Color)ColorConverter.ConvertFromString("#222B34"),
                    Border = (Color)ColorConverter.ConvertFromString("#33404C"),
                    BorderStrong = (Color)ColorConverter.ConvertFromString("#CBD7E3"),
                    TitleCore = (Color)ColorConverter.ConvertFromString("#F4F7FA"),
                    H2Color = (Color)ColorConverter.ConvertFromString("#ECF2F7"),
                    Text = (Color)ColorConverter.ConvertFromString("#E2E8EF"),
                    TextStrong = (Color)ColorConverter.ConvertFromString("#F4F7FA"),
                    Muted = (Color)ColorConverter.ConvertFromString("#9AA8B6"),
                    Dim = (Color)ColorConverter.ConvertFromString("#6C7A88"),
                    Accent = (Color)ColorConverter.ConvertFromString("#CFDBE6"),
                    BtnGradA = (Color)ColorConverter.ConvertFromString("#1B2229"),
                    BtnGradB = (Color)ColorConverter.ConvertFromString("#343E48"),
                    GlowCore = (Color)ColorConverter.ConvertFromString("#08090B"),
                    GlowStroke = (Color)ColorConverter.ConvertFromString("#F2F6FA"),
                    GlowHalo = (Color)ColorConverter.ConvertFromString("#BAC8D4"),
                    CardCenter = (Color)ColorConverter.ConvertFromString("#26303A"),
                    DarkCoreGlow = true,
                    Good = (Color)ColorConverter.ConvertFromString("#67D6A0"),
                    Warn = (Color)ColorConverter.ConvertFromString("#E8C56C"),
                    Bad = (Color)ColorConverter.ConvertFromString("#EB7373"),
                }
            },
            {
                "patronus", new Palette
                {
                    Name = "守护神暗黑冰蓝",
                    BgBase = (Color)ColorConverter.ConvertFromString("#050B12"),
                    BgBar = (Color)ColorConverter.ConvertFromString("#07101A"),
                    Surface = (Color)ColorConverter.ConvertFromString("#09141F"),
                    Surface2 = (Color)ColorConverter.ConvertFromString("#060E17"),
                    SurfaceHover = (Color)ColorConverter.ConvertFromString("#12263A"),
                    Border = (Color)ColorConverter.ConvertFromString("#1E3E5C"),
                    BorderStrong = (Color)ColorConverter.ConvertFromString("#60D0F2"),
                    TitleCore = (Color)ColorConverter.ConvertFromString("#9EEBFF"),
                    H2Color = (Color)ColorConverter.ConvertFromString("#BFEFFF"),
                    Text = (Color)ColorConverter.ConvertFromString("#D4F0FB"),
                    TextStrong = (Color)ColorConverter.ConvertFromString("#ECFBFF"),
                    Muted = (Color)ColorConverter.ConvertFromString("#84B8CF"),
                    Dim = (Color)ColorConverter.ConvertFromString("#5B8CA4"),
                    Accent = (Color)ColorConverter.ConvertFromString("#60D0F2"),
                    BtnGradA = (Color)ColorConverter.ConvertFromString("#072030"),
                    BtnGradB = (Color)ColorConverter.ConvertFromString("#124866"),
                    GlowCore = (Color)ColorConverter.ConvertFromString("#0A293D"),
                    GlowStroke = (Color)ColorConverter.ConvertFromString("#DAF8FF"),
                    GlowHalo = (Color)ColorConverter.ConvertFromString("#60D0F2"),
                    CardCenter = (Color)ColorConverter.ConvertFromString("#1A4E68"),
                    DarkCoreGlow = true,
                    Good = (Color)ColorConverter.ConvertFromString("#5DE0B8"),
                    Warn = (Color)ColorConverter.ConvertFromString("#E8C872"),
                    Bad = (Color)ColorConverter.ConvertFromString("#F07878"),
                }
            },
            {
                "obsidian", new Palette
                {
                    Name = "暗夜墨黑金晕",
                    BgBase = (Color)ColorConverter.ConvertFromString("#070B10"),
                    BgBar = (Color)ColorConverter.ConvertFromString("#0A0E14"),
                    Surface = (Color)ColorConverter.ConvertFromString("#11151C"),
                    Surface2 = (Color)ColorConverter.ConvertFromString("#0B0F15"),
                    SurfaceHover = (Color)ColorConverter.ConvertFromString("#22262E"),
                    Border = (Color)ColorConverter.ConvertFromString("#4A4231"),
                    BorderStrong = (Color)ColorConverter.ConvertFromString("#E8D8A8"),
                    TitleCore = (Color)ColorConverter.ConvertFromString("#FAF4DC"),
                    H2Color = (Color)ColorConverter.ConvertFromString("#F0E2B6"),
                    Text = (Color)ColorConverter.ConvertFromString("#E8DFC6"),
                    TextStrong = (Color)ColorConverter.ConvertFromString("#FAF4DC"),
                    Muted = (Color)ColorConverter.ConvertFromString("#B4AA8E"),
                    Dim = (Color)ColorConverter.ConvertFromString("#7F7864"),
                    Accent = (Color)ColorConverter.ConvertFromString("#D6CAA2"),
                    BtnGradA = (Color)ColorConverter.ConvertFromString("#161920"),
                    BtnGradB = (Color)ColorConverter.ConvertFromString("#2A261B"),
                    GlowCore = (Color)ColorConverter.ConvertFromString("#08090B"),
                    GlowStroke = (Color)ColorConverter.ConvertFromString("#FAF4DC"),
                    GlowHalo = (Color)ColorConverter.ConvertFromString("#D6CAA2"),
                    CardCenter = (Color)ColorConverter.ConvertFromString("#1A2836"),
                    DarkCoreGlow = true,
                    Good = (Color)ColorConverter.ConvertFromString("#7ED9A4"),
                    Warn = (Color)ColorConverter.ConvertFromString("#EED07A"),
                    Bad = (Color)ColorConverter.ConvertFromString("#EB7B7B"),
                }
            },
        };

        public static Palette GetPalette(string themeKey)
        {
            Palette p;
            if (!Palettes.TryGetValue(themeKey ?? "", out p)) p = Palettes["bombarda"];
            return p;
        }

        public static string FontsDir
        {
            get { return Path.Combine(ConfigStore.DirPath, "fonts"); }
        }

        private static string EnsureFontDir(string subDir, string ttfName)
        {
            string dir = Path.Combine(FontsDir, subDir);
            string dst = Path.Combine(dir, ttfName);
            if (!File.Exists(dst) || new FileInfo(dst).Length == 0)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    using (Stream raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(ttfName + ".gz"))
                    {
                        if (raw != null)
                        {
                            using (GZipStream gz = new GZipStream(raw, CompressionMode.Decompress))
                            using (FileStream fs = File.Create(dst))
                            {
                                gz.CopyTo(fs);
                            }
                        }
                    }
                }
                catch { }
            }
            return new Uri(dir.TrimEnd('\\') + "\\").AbsoluteUri;
        }

        public static FontFamily BuildFontFamily(string fontKey)
        {
            if (fontKey == "song") return new FontFamily("SimSun, NSimSun, Microsoft YaHei");

            string en = EnsureFontDir("en", "hp-en.ttf") + "#Cinzel Mixed";
            if (fontKey == "magic")
            {
                string cn = EnsureFontDir("magic", "hp-cn.ttf") + "#哈利波特魔幻宋云霄体";
                return new FontFamily(en + ", " + cn + ", Microsoft YaHei");
            }
            if (fontKey == "brush")
            {
                string br = EnsureFontDir("brush", "hp-brush.ttf") + "#Ma Shan Zheng";
                return new FontFamily(en + ", " + br + ", Microsoft YaHei");
            }
            // default: xiaowei (clean, sharp, luxury readable)
            string xw = EnsureFontDir("xiaowei", "hp-xiaowei.ttf") + "#ZCOOL XiaoWei";
            return new FontFamily(en + ", " + xw + ", Microsoft YaHei");
        }

        public static FontFamily BuildDisplayEnFont()
        {
            return new FontFamily(EnsureFontDir("en", "hp-en.ttf") + "#Cinzel Mixed, Georgia, Microsoft YaHei");
        }

        public static bool TryParseColor(string hex, out Color color)
        {
            color = Colors.White;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            try
            {
                color = (Color)ColorConverter.ConvertFromString(hex.Trim());
                return true;
            }
            catch { return false; }
        }

        public static void Apply(ResourceDictionary res, string themeKey, string fontKey, string customTextColor)
        {
            Palette p = GetPalette(themeKey);

            res["BgBaseBrush"] = FreezeBrush(p.BgBase);
            res["BgBarBrush"] = FreezeBrush(p.BgBar);
            res["SurfaceBrush"] = FreezeBrush(p.Surface);
            res["Surface2Brush"] = FreezeBrush(p.Surface2);
            res["SurfaceHoverBrush"] = FreezeBrush(p.SurfaceHover);
            res["BorderBrush"] = FreezeBrush(p.Border);
            res["GoodBrush"] = FreezeBrush(p.Good);
            res["WarnBrush"] = FreezeBrush(p.Warn);
            res["BadBrush"] = FreezeBrush(p.Bad);

            LinearGradientBrush g = new LinearGradientBrush(p.BtnGradA, p.BtnGradB, 35);
            g.Freeze();
            res["BtnBgBrush"] = g;

            Palette fp;
            Color c;
            if (!string.IsNullOrEmpty(customTextColor) && Palettes.TryGetValue(customTextColor, out fp))
            {
                res["BorderStrongBrush"] = FreezeBrush(fp.BorderStrong);
                res["TitleBrush"] = FreezeBrush(fp.TitleCore);
                res["H2Brush"] = FreezeBrush(fp.H2Color);
                res["TextBrush"] = FreezeBrush(fp.Text);
                res["TextStrongBrush"] = FreezeBrush(fp.TextStrong);
                res["MutedBrush"] = FreezeBrush(fp.Muted);
                res["DimBrush"] = FreezeBrush(fp.Dim);
                res["AccentBrush"] = FreezeBrush(fp.Accent);
            }
            else if (TryParseColor(customTextColor, out c))
            {
                res["TitleBrush"] = FreezeBrush(c);
                res["H2Brush"] = FreezeBrush(c);
                res["TextStrongBrush"] = FreezeBrush(c);
                res["TextBrush"] = FreezeBrush(Color.FromArgb(238, c.R, c.G, c.B));
                res["MutedBrush"] = FreezeBrush(Color.FromArgb(192, c.R, c.G, c.B));
                res["DimBrush"] = FreezeBrush(Color.FromArgb(150, c.R, c.G, c.B));
                res["AccentBrush"] = FreezeBrush(c);
                res["BorderStrongBrush"] = FreezeBrush(c);
            }
            else
            {
                res["BorderStrongBrush"] = FreezeBrush(p.BorderStrong);
                res["TitleBrush"] = FreezeBrush(p.TitleCore);
                res["H2Brush"] = FreezeBrush(p.H2Color);
                res["TextBrush"] = FreezeBrush(p.Text);
                res["TextStrongBrush"] = FreezeBrush(p.TextStrong);
                res["MutedBrush"] = FreezeBrush(p.Muted);
                res["DimBrush"] = FreezeBrush(p.Dim);
                res["AccentBrush"] = FreezeBrush(p.Accent);
            }

            res["AppFont"] = BuildFontFamily(fontKey);
        }

        private static SolidColorBrush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }
    }
}
