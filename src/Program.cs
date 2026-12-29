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
            string previewPath = GetArgValue(args, "--preview-ui");
            string previewPage = GetArgValue(args, "--page");
            bool isPreview = !string.IsNullOrEmpty(previewPath);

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
                    TelemetryEngine telemetry = new TelemetryEngine();
                    SystemButler butler = new SystemButler();
                    RemoteAndTransfer remote = new RemoteAndTransfer(cfg);
                    LanServer server = new LanServer(cfg, telemetry, butler, remote);

                    telemetry.Start();
                    if (!isPreview) server.Start();

                    MainWindow mainWin = new MainWindow(cfg, telemetry, butler, remote, server);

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
                        if (!string.IsNullOrEmpty(previewPage)) mainWin.SwitchToPageExternal(previewPage);
                        mainWin.Show();
                        DispatcherTimer shotTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(3500) };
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
                            try { telemetry.Dispose(); } catch { }
                            app.Shutdown();
                        };
                        shotTimer.Start();
                        app.Run();
                        return;
                    }

                    Task.Factory.StartNew(() =>
                    {
                        while (true)
                        {
                            activateEvent.WaitOne();
                            app.Dispatcher.BeginInvoke(new Action(() => mainWin.ShowPanel()));
                        }
                    }, TaskCreationOptions.LongRunning);

                    bool hidden = args.Any(a => string.Equals(a, "--hidden", StringComparison.OrdinalIgnoreCase));
                    if (!hidden) mainWin.ShowPanel();

                    DispatcherTimer startupTrim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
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
