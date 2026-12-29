using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(EventName)) ev.Set();
                    }
                    catch { }
                    return;
                }

                using (EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName))
                {
                    try
                    {
                        Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                        AppConfig cfg = ConfigStore.Load();
                        TelemetryEngine telemetry = new TelemetryEngine();
                        SystemButler butler = new SystemButler();
                        RemoteAndTransfer remote = new RemoteAndTransfer(cfg);
                        LanServer server = new LanServer(cfg, telemetry, butler, remote);

                        telemetry.Start();
                        server.Start();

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

                        Task.Factory.StartNew(() =>
                        {
                            while (true)
                            {
                                activateEvent.WaitOne();
                                app.Dispatcher.BeginInvoke(new Action(() => mainWin.ShowPanel()));
                            }
                        }, TaskCreationOptions.LongRunning);

                        bool hidden = args.Any(a => string.Equals(a, "--hidden", StringComparison.OrdinalIgnoreCase));
                        if (!hidden) mainWin.Show();

                        // Trim working set shortly after startup to maintain ultra-low steady RAM
                        DispatcherTimer startupTrim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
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
                        MessageBox.Show("云霄电脑管家启动失败: " + ex.Message, "yxPcButler");
                    }
                }
            }
        }
    }
}
