using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace YxPcButler
{
    public static class Program
    {
        private const string MutexName = "Global\\yxPcButler_SingleInstance_Mutex";
        private const string EventName = "Global\\yxPcButler_Activate_Event";

        [STAThread]
        public static void Main(string[] args)
        {
            Win32.EnableDebugPrivilege();
            string usbEjectTarget = GetArgValue(args, "--usb-eject");
            if (!string.IsNullOrEmpty(usbEjectTarget))
            {
                AppConfig ucfg = ConfigStore.Load();
                UsbOpResultDto res = UsbDiskManager.EjectBySelector(ucfg, usbEjectTarget, false);
                UsbDiskManager.ShowQuickUsbPopup("弹出并停转" + (res.Ok ? "成功" : "提示"), res.Message, res.Ok);
                return;
            }
            string usbRestoreTarget = GetArgValue(args, "--usb-restore");
            if (!string.IsNullOrEmpty(usbRestoreTarget))
            {
                AppConfig ucfg = ConfigStore.Load();
                UsbOpResultDto res = UsbDiskManager.RestoreBySelector(ucfg, usbRestoreTarget);
                UsbDiskManager.ShowQuickUsbPopup("恢复并挂载" + (res.Ok ? "成功" : "提示"), res.Message, res.Ok);
                return;
            }

            string previewPath = GetArgValue(args, "--preview-ui");
            string previewWidgetPath = GetArgValue(args, "--preview-widget");
            string previewPage = GetArgValue(args, "--page");
            string previewSub = GetArgValue(args, "--sub");
            string previewTheme = GetArgValue(args, "--theme");
            bool forceLan = args.Any(a => string.Equals(a, "--force-lan", StringComparison.OrdinalIgnoreCase));
            bool isPreview = !string.IsNullOrEmpty(previewPath) || !string.IsNullOrEmpty(previewWidgetPath);

            bool createdNew = true;
            using (Mutex mutex = isPreview ? null : new Mutex(true, MutexName, out createdNew))
            {
                if (!isPreview && !createdNew)
                {
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(EventName)) ev.Set();
                    }
                    catch { }
                    return;
                }

                EventWaitHandle activateEvent = isPreview ? null : new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
                try
                {
                    Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    AppConfig cfg = ConfigStore.Load();
                    if (isPreview && !string.IsNullOrEmpty(previewTheme))
                    {
                        cfg.Theme = previewTheme;
                        cfg.CustomTextColor = "";
                    }
                    TelemetryEngine telemetry = new TelemetryEngine();
                    SystemButler butler = new SystemButler();
                    RemoteAndTransfer remote = new RemoteAndTransfer(cfg);
                    ProtectionManager protection = new ProtectionManager(cfg);
                    if (!isPreview) telemetry.AttachServices(cfg, protection);
                    LanServer server = new LanServer(cfg, telemetry, butler, remote, protection);

                    telemetry.Start();
                    if (!isPreview)
                    {
                        UsbDiskManager.ReconcileHiddenDrives(cfg, null);
                        protection.StartPopupMonitor();
                        if (cfg.LanServiceEnabled || forceLan) server.Start();
                        if (cfg.UsbWatchSystemEject) UsbDiskManager.StartEjectMonitor(cfg);
                    }

                    MainWindow mainWin = new MainWindow(cfg, telemetry, butler, remote, protection, server);

                    app.DispatcherUnhandledException += (s, e) =>
                    {
                        ConfigStore.LogError("DispatcherUnhandled", e.Exception);
                        e.Handled = true;
                    };
                    AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                    {
                        Exception ex = e.ExceptionObject as Exception;
                        if (ex != null) ConfigStore.LogError("DomainUnhandled", ex);
                    };

                    if (isPreview)
                    {
                        if (!string.IsNullOrEmpty(previewWidgetPath))
                        {
                            FloatingWidgetWindow pw = new FloatingWidgetWindow(mainWin);
                            pw.SetPreviewMode(true);
                            pw.ApplyTheme(cfg.Theme, cfg.FontKey, cfg.CustomTextColor);
                            pw.Show();
                            if (string.Equals(previewSub, "open", StringComparison.OrdinalIgnoreCase))
                                pw.SetDrawerOpen(true);
                            else if (string.Equals(previewSub, "dock", StringComparison.OrdinalIgnoreCase))
                                pw.DockToEdge();
                            pw.UpdateMetrics(telemetry.Latest.RamPercent);
                            DispatcherTimer wTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                            wTimer.Tick += (s, e) =>
                            {
                                wTimer.Stop();
                                try
                                {
                                    pw.UpdateLayout();
                                    Window targetWin = string.Equals(previewSub, "open", StringComparison.OrdinalIgnoreCase)
                                        ? (Window)pw.OwnedWindows.OfType<Window>().FirstOrDefault() ?? pw
                                        : pw;
                                    if (string.Equals(previewSub, "open", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Window dr = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x != mainWin && x != pw);
                                        if (dr != null) targetWin = dr;
                                    }
                                    targetWin.UpdateLayout();
                                    int ww = Math.Max(1, (int)Math.Ceiling(targetWin.ActualWidth));
                                    int wh = Math.Max(1, (int)Math.Ceiling(targetWin.ActualHeight));
                                    RenderTargetBitmap wrtb = new RenderTargetBitmap(ww, wh, 96, 96, PixelFormats.Pbgra32);
                                    wrtb.Render(targetWin);
                                    PngBitmapEncoder wenc = new PngBitmapEncoder();
                                    wenc.Frames.Add(BitmapFrame.Create(wrtb));
                                    string wdir = Path.GetDirectoryName(previewWidgetPath);
                                    if (!string.IsNullOrEmpty(wdir)) Directory.CreateDirectory(wdir);
                                    using (FileStream fs = File.Create(previewWidgetPath)) wenc.Save(fs);
                                }
                                catch (Exception ex) { ConfigStore.LogError("PreviewWidget", ex); }
                                try { pw.Close(); protection.Dispose(); telemetry.Dispose(); } catch { }
                                app.Shutdown();
                            };
                            wTimer.Start();
                            app.Run();
                            return;
                        }
                        if (!string.IsNullOrEmpty(previewPage)) mainWin.SwitchToPageExternal(previewPage, previewSub);
                        mainWin.Show();
                        DispatcherTimer shotTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(3600) };
                        shotTimer.Tick += (s, e) =>
                        {
                            shotTimer.Stop();
                            try
                            {
                                Win32.TrimSelfMemory();
                                mainWin.UpdateLayout();
                                int w = Math.Max(1, (int)Math.Ceiling(mainWin.ActualWidth));
                                int h = Math.Max(1, (int)Math.Ceiling(mainWin.ActualHeight));
                                RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                                rtb.Render(mainWin);
                                PngBitmapEncoder enc = new PngBitmapEncoder();
                                enc.Frames.Add(BitmapFrame.Create(rtb));
                                string dir = Path.GetDirectoryName(previewPath);
                                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                                using (FileStream fs = File.Create(previewPath)) enc.Save(fs);
                                Console.WriteLine(string.Format("PREVIEW_OK pos=({0:F0},{1:F0}) size=({2}x{3}) -> {4}", mainWin.Left, mainWin.Top, w, h, previewPath));
                            }
                            catch (Exception ex)
                            {
                                ConfigStore.LogError("PreviewUI", ex);
                            }
                            try { protection.Dispose(); telemetry.Dispose(); } catch { }
                            app.Shutdown();
                        };
                        shotTimer.Start();
                        app.Run();
                        return;
                    }

                    bool hidden = args.Any(a => string.Equals(a, "--hidden", StringComparison.OrdinalIgnoreCase));
                    FloatingWidgetWindow widget = new FloatingWidgetWindow(mainWin);
                    mainWin.AttachWidget(widget);
                    if (!hidden && cfg.ShowFloatingWidget)
                    {
                        widget.Show();
                        widget.UpdateMetrics(telemetry.Latest.RamPercent);
                    }

                    Task.Factory.StartNew(() =>
                    {
                        while (true)
                        {
                            activateEvent.WaitOne();
                            app.Dispatcher.BeginInvoke(new Action(() => mainWin.ShowPanel()));
                        }
                    }, TaskCreationOptions.LongRunning);

                    if (!hidden) mainWin.ShowPanel();

                    DispatcherTimer startupTrim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
                    startupTrim.Tick += (s, e) =>
                    {
                        startupTrim.Stop();
                        Win32.TrimSelfMemory();
                    };
                    startupTrim.Start();

                    app.Run();
                }
                catch (Exception ex)
                {
                    ConfigStore.LogError("FATAL", ex);
                    if (!isPreview) MessageBox.Show("云霄电脑管家启动失败: " + ex.Message, "yxPcButler");
                }
                finally
                {
                    try { UsbDiskManager.StopEjectMonitor(); } catch { }
                    if (activateEvent != null) activateEvent.Dispose();
                }
            }
        }

        private static string GetArgValue(string[] args, string flag)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
