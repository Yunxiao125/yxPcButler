using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace YxPcButler
{
    public class MainWindow : Window
    {
        public const string AppVersion = "1.0.0";

        private readonly AppConfig _cfg;
        private readonly TelemetryEngine _telemetry;
        private readonly SystemButler _butler;
        private readonly RemoteAndTransfer _remote;
        private readonly LanServer _server;
        private readonly Forms.NotifyIcon _tray;

        private readonly Dictionary<string, Button> _navBtns = new Dictionary<string, Button>();
        private readonly Dictionary<string, UIElement> _pages = new Dictionary<string, UIElement>();
        private string _activePage = "home";
        private bool _isQuitting;
        private bool _syncingUi;

        private readonly Image _brandImg = new Image();
        private readonly Image _logoPreviewImg = new Image();
        private readonly TextBlock _logoPathText = new TextBlock();
        private readonly GlowTextControl _brandTitle;
        private readonly GlowTextControl _yxWatermark;
        private readonly TextBlock _selfMemText = new TextBlock();
        private readonly TextBlock _toast = new TextBlock();
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
        private Button _restoreTrayBtn;

        // Page 1: Health & Telemetry
        private readonly TextBlock _scoreNumText = new TextBlock();
        private readonly TextBlock _scoreGradeText = new TextBlock();
        private readonly System.Windows.Shapes.Path _scoreArc = new System.Windows.Shapes.Path();
        private readonly StackPanel _issuesPanel = new StackPanel();
        private readonly TextBlock _cpuValText = new TextBlock();
        private readonly TextBlock _cpuSubText = new TextBlock();
        private readonly Polyline _cpuLine = new Polyline();
        private readonly TextBlock _ramValText = new TextBlock();
        private readonly TextBlock _ramSubText = new TextBlock();
        private readonly Polyline _ramLine = new Polyline();
        private readonly TextBlock _netDownText = new TextBlock();
        private readonly TextBlock _netUpText = new TextBlock();
        private readonly TextBlock _diskIoText = new TextBlock();
        private readonly TextBlock _uptimeText = new TextBlock();
        private readonly StackPanel _drivesPanel = new StackPanel();
        private Button _btnHealthScan;
        private Button _btnHealthOpt;

        // Page 2: Process & Startup
        private readonly TextBox _procSearchBox = new TextBox();
        private readonly ComboBox _procSortBox = new ComboBox();
        private readonly StackPanel _procListPanel = new StackPanel();
        private readonly StackPanel _startupListPanel = new StackPanel();
        private readonly CheckBox _ownAutoStartCheck = new CheckBox();
        private List<ProcessItemDto> _procCache = new List<ProcessItemDto>();

        // Page 3: Junk & Large Files
        private readonly StackPanel _junkListPanel = new StackPanel();
        private readonly Dictionary<string, CheckBox> _junkChecks = new Dictionary<string, CheckBox>();
        private readonly TextBlock _junkSummaryText = new TextBlock();
        private Button _btnJunkScan;
        private Button _btnJunkClean;
        private readonly ComboBox _largeDriveBox = new ComboBox();
        private readonly ComboBox _largeMinBox = new ComboBox();
        private readonly TextBlock _largeStatText = new TextBlock();
        private readonly StackPanel _largeListPanel = new StackPanel();
        private Button _btnLargeScan;
        private Button _btnLargeCancel;
        private CancellationTokenSource _largeCts;

        // Page 4: Mobile QR & Remote
        private readonly Image _qrImg = new Image();
        private readonly ComboBox _ipCombo = new ComboBox();
        private readonly TextBlock _urlText = new TextBlock();
        private readonly TextBlock _pinText = new TextBlock();
        private readonly TextBlock _onlineWsText = new TextBlock();
        private readonly StackPanel _devicesPanel = new StackPanel();
        private readonly StackPanel _activityPanel = new StackPanel();
        private readonly List<string> _activityLog = new List<string>();

        // Page 5: File Transfer & Clipboard
        private readonly StackPanel _transferListPanel = new StackPanel();
        private readonly TextBlock _transferDirText = new TextBlock();
        private readonly TextBox _clipBox = new TextBox();
        private readonly StackPanel _clipHistPanel = new StackPanel();

        // Page 6: Appearance & Settings
        private readonly List<Button> _themeBtns = new List<Button>();
        private readonly List<Button> _fontBtns = new List<Button>();
        private readonly List<Button> _colorBtns = new List<Button>();
        private readonly Border _colorSwatch = new Border();
        private readonly TextBlock _colorStatText = new TextBlock();

        private ControlTemplate _pillTpl;
        private ControlTemplate _cardBtnTpl;
        private ControlTemplate _darkComboTpl;

        public MainWindow(AppConfig cfg, TelemetryEngine telemetry, SystemButler butler, RemoteAndTransfer remote, LanServer server)
        {
            _cfg = cfg;
            _telemetry = telemetry;
            _butler = butler;
            _remote = remote;
            _server = server;

            Title = "云霄电脑管家 yxPcButler v" + AppVersion;
            Width = 1060;
            Height = 760;
            MinWidth = 840;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            ThemeManager.Apply(Resources, _cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _pillTpl = MakeRoundedBtnTemplate(8);
            _cardBtnTpl = MakeRoundedBtnTemplate(10);
            _darkComboTpl = MakeDarkComboTemplate();
            RegisterDarkComboItemStyle();

            SetResourceReference(BackgroundProperty, "BgBaseBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "AppFont");

            _brandTitle = new GlowTextControl("云霄管家", 19, FontWeights.Bold, 0.9);
            _yxWatermark = new GlowTextControl("yx", 22, FontWeights.Bold, 1.15, true, true);
            _brandTitle.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _yxWatermark.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);

            BuildUi();
            _tray = BuildTray();
            ApplyLogo(_cfg.CustomLogoPath);
            RefreshQrAndNetwork();
            RefreshDevicesList();
            RefreshTransferList();
            RefreshClipboardHistory();
            SyncAppearanceButtons();
            SwitchPage("home");
            UpdateScoreArc(0, false);

            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toast.Text = ""; };
            _telemetry.Updated += OnTelemetryUpdated;
            _server.DevicesChanged += () => Dispatcher.BeginInvoke(new Action(RefreshDevicesList));
            _server.WsCountChanged += () => Dispatcher.BeginInvoke(new Action(UpdateWsCountText));
            _remote.ActivityLogged += OnActivityLogged;
            _remote.FilesChanged += () => Dispatcher.BeginInvoke(new Action(RefreshTransferList));
            _remote.ClipboardChanged += (item) => Dispatcher.BeginInvoke(new Action(RefreshClipboardHistory));

            EnsureDesktopShortcutOnUpdate();

            Closing += (s, e) =>
            {
                if (!_isQuitting)
                {
                    e.Cancel = true;
                    Hide();
                    Win32.TrimSelfMemory();
                }
            };
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Minimized) Win32.TrimSelfMemory();
            };
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) Win32.TrimSelfMemory();
                else ApplyTelemetryToUi(_telemetry.Latest);
            };
            Loaded += (s, e) =>
            {
                ApplyTelemetryToUi(_telemetry.Latest);
                PopulateDrivesCombo();
            };
        }

        public void ShowPanel()
        {
            if (_restoreTrayBtn != null)
                _restoreTrayBtn.Visibility = _cfg.TrayHidden ? Visibility.Visible : Visibility.Collapsed;
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        public void ShowPairingPage()
        {
            ShowPanel();
            SwitchPage("connect");
        }

        private void ShowToast(string msg)
        {
            _toast.Text = msg;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        // ---------------- UI Construction ----------------
        private void BuildUi()
        {
            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Sidebar
            Border sidebar = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(14, 16, 14, 14),
            };
            sidebar.SetResourceReference(Border.BackgroundProperty, "BgBarBrush");
            sidebar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Grid.SetColumn(sidebar, 0);

            Grid sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Brand header
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 0, 20) };
            _brandImg.Width = 42;
            _brandImg.Height = 42;
            RenderOptions.SetBitmapScalingMode(_brandImg, BitmapScalingMode.HighQuality);
            brandRow.Children.Add(_brandImg);
            StackPanel bt = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _brandTitle.HorizontalAlignment = HorizontalAlignment.Left;
            bt.Children.Add(_brandTitle);
            TextBlock ver = new TextBlock { Text = "PC BUTLER · v" + AppVersion, FontSize = 10, Margin = new Thickness(1, 1, 0, 0) };
            ver.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            bt.Children.Add(ver);
            brandRow.Children.Add(bt);
            Grid.SetRow(brandRow, 0);
            sideGrid.Children.Add(brandRow);

            // Nav menu
            StackPanel navStack = new StackPanel();
            navStack.Children.Add(MakeNavButton("home", "◈  体检与监控"));
            navStack.Children.Add(MakeNavButton("proc", "▤  进程与自启"));
            navStack.Children.Add(MakeNavButton("clean", "✦  垃圾与大文件"));
            navStack.Children.Add(MakeNavButton("connect", "▣  手机扫码互联"));
            navStack.Children.Add(MakeNavButton("files", "⇄  快传与剪贴板"));
            navStack.Children.Add(MakeNavButton("settings", "⚙  外观与设置"));
            Grid.SetRow(navStack, 1);
            sideGrid.Children.Add(navStack);

            // Sidebar footer with engraved silver-rim black-core 'yx' watermark & self RAM
            Border footCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
            };
            footCard.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            footCard.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            StackPanel footStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            footStack.Children.Add(_yxWatermark);
            _selfMemText.Text = "自身占用: -- MB";
            _selfMemText.FontSize = 11;
            _selfMemText.HorizontalAlignment = HorizontalAlignment.Center;
            _selfMemText.Margin = new Thickness(0, 2, 0, 0);
            _selfMemText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            footStack.Children.Add(_selfMemText);
            footCard.Child = footStack;
            Grid.SetRow(footCard, 2);
            sideGrid.Children.Add(footCard);

            sidebar.Child = sideGrid;
            root.Children.Add(sidebar);

            // Right Content Area
            Grid rightArea = new Grid();
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(rightArea, 1);

            Grid pageHost = new Grid { Margin = new Thickness(20, 18, 20, 10) };
            BuildPageHome();
            BuildPageProc();
            BuildPageClean();
            BuildPageConnect();
            BuildPageFiles();
            BuildPageSettings();
            foreach (KeyValuePair<string, UIElement> kv in _pages) pageHost.Children.Add(kv.Value);
            Grid.SetRow(pageHost, 0);
            rightArea.Children.Add(pageHost);

            // Bottom status bar with toast & restore tray button
            Border statusBar = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(20, 8, 20, 8),
            };
            statusBar.SetResourceReference(Border.BackgroundProperty, "BgBarBrush");
            statusBar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            DockPanel sbDock = new DockPanel();
            _restoreTrayBtn = MakeButton("恢复托盘图标", true, (s, e) => SetTrayHidden(false));
            _restoreTrayBtn.Margin = new Thickness(10, 0, 0, 0);
            _restoreTrayBtn.Padding = new Thickness(10, 3, 10, 3);
            _restoreTrayBtn.Visibility = _cfg.TrayHidden ? Visibility.Visible : Visibility.Collapsed;
            DockPanel.SetDock(_restoreTrayBtn, Dock.Right);
            sbDock.Children.Add(_restoreTrayBtn);

            _toast.FontSize = 12;
            _toast.VerticalAlignment = VerticalAlignment.Center;
            _toast.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            sbDock.Children.Add(_toast);
            statusBar.Child = sbDock;
            Grid.SetRow(statusBar, 1);
            rightArea.Children.Add(statusBar);

            root.Children.Add(rightArea);
            Content = root;
        }

        private Button MakeNavButton(string key, string label)
        {
            Button btn = new Button
            {
                Content = label,
                Template = _pillTpl,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 6),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
            };
            btn.Click += (s, e) => SwitchPage(key);
            _navBtns[key] = btn;
            return btn;
        }

        private void SwitchPage(string key)
        {
            _activePage = key;
            foreach (KeyValuePair<string, UIElement> kv in _pages)
                kv.Value.Visibility = (kv.Key == key) ? Visibility.Visible : Visibility.Collapsed;
            foreach (KeyValuePair<string, Button> kv in _navBtns)
            {
                bool active = (kv.Key == key);
                kv.Value.SetResourceReference(Button.BackgroundProperty, active ? "BtnBgBrush" : "BgBarBrush");
                kv.Value.SetResourceReference(Button.BorderBrushProperty, active ? "BorderStrongBrush" : "BgBarBrush");
                kv.Value.SetResourceReference(Button.ForegroundProperty, active ? "TextStrongBrush" : "MutedBrush");
            }

            if (key == "proc") { RefreshProcesses(); RefreshStartupItems(); }
            if (key == "clean") { if (_junkChecks.Count == 0) RunJunkScan(); PopulateDrivesCombo(); }
            if (key == "connect") { RefreshQrAndNetwork(); RefreshDevicesList(); }
            if (key == "files") { RefreshTransferList(); RefreshClipboardHistory(); }
        }

        // ---- PAGE 1: Health & Telemetry ----
        private void BuildPageHome()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("体检与实时监控", "低耗原生采集 · 1 秒无感刷新 · 一键释放内存与安全体检"));

            // Hero health card
            Border hero = MakeCard();
            Grid hg = new Grid();
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid ring = new Grid { Width = 116, Height = 116, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Ellipse bgCircle = new Ellipse { StrokeThickness = 9, Width = 110, Height = 110, Opacity = 0.22 };
            bgCircle.SetResourceReference(Shape.StrokeProperty, "MutedBrush");
            ring.Children.Add(bgCircle);
            _scoreArc.StrokeThickness = 9;
            _scoreArc.StrokeStartLineCap = PenLineCap.Round;
            _scoreArc.StrokeEndLineCap = PenLineCap.Round;
            _scoreArc.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            ring.Children.Add(_scoreArc);
            StackPanel rText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _scoreNumText.Text = "--";
            _scoreNumText.FontSize = 34;
            _scoreNumText.FontWeight = FontWeights.Bold;
            _scoreNumText.HorizontalAlignment = HorizontalAlignment.Center;
            _scoreNumText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            _scoreGradeText.Text = "等待体检";
            _scoreGradeText.FontSize = 11.5;
            _scoreGradeText.HorizontalAlignment = HorizontalAlignment.Center;
            _scoreGradeText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            rText.Children.Add(_scoreNumText);
            rText.Children.Add(_scoreGradeText);
            ring.Children.Add(rText);
            Grid.SetColumn(ring, 0);
            hg.Children.Add(ring);

            StackPanel hi = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock ht = new TextBlock { Text = Environment.MachineName + " · 系统健康中心", FontSize = 17, FontWeight = FontWeights.Bold };
            ht.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            hi.Children.Add(ht);
            _uptimeText.Text = "运行时间: --";
            _uptimeText.FontSize = 12;
            _uptimeText.Margin = new Thickness(0, 4, 0, 10);
            _uptimeText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            hi.Children.Add(_uptimeText);

            WrapPanel btns = new WrapPanel();
            _btnHealthScan = MakeButton("立即全面体检", true, (s, e) => RunHealthScan());
            _btnHealthScan.Margin = new Thickness(0, 0, 8, 6);
            _btnHealthOpt = MakeButton("一键加速优化", false, (s, e) => RunQuickOptimize());
            _btnHealthOpt.Margin = new Thickness(0, 0, 8, 6);
            Button btnRam = MakeButton("释放空闲内存", false, (s, e) =>
            {
                long freed = Win32.OptimizeSystemMemory();
                ShowToast("已安全释放空闲内存 " + FormatUtil.Bytes(freed));
            });
            btnRam.Margin = new Thickness(0, 0, 8, 6);
            btns.Children.Add(_btnHealthScan);
            btns.Children.Add(_btnHealthOpt);
            btns.Children.Add(btnRam);
            hi.Children.Add(btns);
            _issuesPanel.Margin = new Thickness(0, 6, 0, 0);
            hi.Children.Add(_issuesPanel);
            Grid.SetColumn(hi, 1);
            hg.Children.Add(hi);
            hero.Child = hg;
            sp.Children.Add(hero);

            // Live charts grid
            Grid charts = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border cpuCard = MakeMetricChartCard("CPU 实时占用", _cpuValText, _cpuSubText, _cpuLine);
            Grid.SetColumn(cpuCard, 0);
            charts.Children.Add(cpuCard);
            Border ramCard = MakeMetricChartCard("物理内存占用", _ramValText, _ramSubText, _ramLine);
            Grid.SetColumn(ramCard, 2);
            charts.Children.Add(ramCard);
            sp.Children.Add(charts);

            // Net & Disk IO strip
            Border ioCard = MakeCard();
            UniformGrid ug = new UniformGrid { Columns = 3 };
            ug.Children.Add(MakeMiniStat("网络 ↓ 下载", _netDownText));
            ug.Children.Add(MakeMiniStat("网络 ↑ 上传", _netUpText));
            ug.Children.Add(MakeMiniStat("磁盘 R/W 速率", _diskIoText));
            ioCard.Child = ug;
            sp.Children.Add(ioCard);

            // Drives card
            Border drvCard = MakeCard();
            StackPanel ds = new StackPanel();
            TextBlock dt = new TextBlock { Text = "磁盘分区状态", FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
            dt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ds.Children.Add(dt);
            ds.Children.Add(_drivesPanel);
            drvCard.Child = ds;
            sp.Children.Add(drvCard);

            sv.Content = sp;
            _pages["home"] = sv;
        }

        private Border MakeMetricChartCard(string title, TextBlock valTxt, TextBlock subTxt, Polyline line)
        {
            Border b = MakeCard();
            b.Margin = new Thickness(0);
            StackPanel sp = new StackPanel();
            DockPanel dp = new DockPanel();
            TextBlock t = new TextBlock { Text = title, FontSize = 12.5 };
            t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            dp.Children.Add(t);
            valTxt.Text = "--%";
            valTxt.FontSize = 22;
            valTxt.FontWeight = FontWeights.Bold;
            valTxt.HorizontalAlignment = HorizontalAlignment.Right;
            valTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            DockPanel.SetDock(valTxt, Dock.Right);
            dp.Children.Add(valTxt);
            sp.Children.Add(dp);

            Border chartBox = new Border
            {
                Height = 68,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 8, 0, 6),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
            };
            chartBox.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            chartBox.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            line.StrokeThickness = 2;
            line.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            Canvas cv = new Canvas();
            cv.Children.Add(line);
            chartBox.Child = cv;
            sp.Children.Add(chartBox);

            subTxt.Text = "--";
            subTxt.FontSize = 11.5;
            subTxt.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            sp.Children.Add(subTxt);
            b.Child = sp;
            return b;
        }

        private StackPanel MakeMiniStat(string label, TextBlock valTxt)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(6, 2, 6, 2) };
            TextBlock l = new TextBlock { Text = label, FontSize = 11.5 };
            l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            valTxt.Text = "0 B/s";
            valTxt.FontSize = 16;
            valTxt.FontWeight = FontWeights.Bold;
            valTxt.Margin = new Thickness(0, 3, 0, 0);
            valTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            sp.Children.Add(l);
            sp.Children.Add(valTxt);
            return sp;
        }

        private void UpdateScoreArc(int score, bool animateColor)
        {
            double clamped = Math.Max(0, Math.Min(100, score));
            double radius = 50.5;
            double cx = 58, cy = 58;
            if (clamped <= 0) { _scoreArc.Data = null; return; }
            if (clamped >= 100) clamped = 99.9;
            double angle = clamped * 3.6;
            double rad = (angle - 90.0) * Math.PI / 180.0;
            Point start = new Point(cx, cy - radius);
            Point end = new Point(cx + radius * Math.Cos(rad), cy + radius * Math.Sin(rad));
            PathFigure pf = new PathFigure { StartPoint = start };
            pf.Segments.Add(new ArcSegment
            {
                Point = end,
                Size = new Size(radius, radius),
                IsLargeArc = angle > 180,
                SweepDirection = SweepDirection.Clockwise,
            });
            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(pf);
            _scoreArc.Data = pg;
            if (animateColor)
                _scoreArc.SetResourceReference(Shape.StrokeProperty, score >= 85 ? "GoodBrush" : (score >= 60 ? "WarnBrush" : "BadBrush"));
        }

        private void OnTelemetryUpdated(TelemetrySnapshot snap)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsVisible || WindowState == WindowState.Minimized) return;
                ApplyTelemetryToUi(snap);
            }));
        }

        private void ApplyTelemetryToUi(TelemetrySnapshot d)
        {
            if (d == null) return;
            _cpuValText.Text = d.CpuPercent.ToString("F1") + "%";
            _cpuSubText.Text = d.CpuCores + " 逻辑核心 · " + d.CpuName;
            _ramValText.Text = d.RamPercent.ToString("F1") + "%";
            _ramSubText.Text = FormatUtil.Bytes((long)d.RamUsedBytes) + " / " + FormatUtil.Bytes((long)d.RamTotalBytes);
            _netDownText.Text = FormatUtil.Speed(d.NetDownBytesPerSec);
            _netUpText.Text = FormatUtil.Speed(d.NetUpBytesPerSec);
            _diskIoText.Text = FormatUtil.Speed(d.DiskReadBytesPerSec) + " / " + FormatUtil.Speed(d.DiskWriteBytesPerSec);
            _uptimeText.Text = "系统运行时间: " + FormatUtil.Uptime(d.UptimeSeconds) + (d.HasBattery ? (" · 电池 " + d.BatteryPercent + "%") : "");
            _selfMemText.Text = "自身占用: " + FormatUtil.Bytes(d.SelfMemBytes);

            UpdateChartLine(_cpuLine, d.CpuHistory);
            UpdateChartLine(_ramLine, d.RamHistory);

            _drivesPanel.Children.Clear();
            for (int i = 0; i < d.Drives.Count; i++)
            {
                DriveInfoDto drv = d.Drives[i];
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                DockPanel top = new DockPanel();
                TextBlock left = new TextBlock { Text = drv.Name + " " + drv.Label, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
                left.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                top.Children.Add(left);
                TextBlock right = new TextBlock { Text = string.Format("剩余 {0} / {1} ({2:F0}%)", FormatUtil.Bytes(drv.FreeBytes), FormatUtil.Bytes(drv.TotalBytes), drv.UsedPercent), FontSize = 11.5 };
                right.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                DockPanel.SetDock(right, Dock.Right);
                top.Children.Add(right);
                Grid.SetRow(top, 0);
                row.Children.Add(top);

                Border track = new Border { Height = 7, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 4, 0, 0), BorderThickness = new Thickness(1) };
                track.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                track.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                Border fill = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = Math.Max(4, (ActualWidth > 400 ? (ActualWidth - 300) : 500) * Math.Min(1.0, drv.UsedPercent / 100.0)),
                };
                fill.SetResourceReference(Border.BackgroundProperty, drv.UsedPercent > 90 ? "BadBrush" : (drv.UsedPercent > 80 ? "WarnBrush" : "AccentBrush"));
                track.Child = fill;
                Grid.SetRow(track, 1);
                row.Children.Add(track);
                _drivesPanel.Children.Add(row);
            }
        }

        private void UpdateChartLine(Polyline line, double[] data)
        {
            if (data == null || data.Length < 2) return;
            double w = 320;
            FrameworkElement parent = line.Parent as FrameworkElement;
            if (parent != null && parent.ActualWidth > 40) w = parent.ActualWidth;
            double h = 62;
            PointCollection pts = new PointCollection(data.Length);
            for (int i = 0; i < data.Length; i++)
            {
                double x = (i * w) / (data.Length - 1);
                double y = h - 4 - (Math.Max(0, Math.Min(100, data[i])) / 100.0) * (h - 8);
                pts.Add(new Point(x, y));
            }
            line.Points = pts;
        }

        private void RunHealthScan()
        {
            _btnHealthScan.IsEnabled = false;
            ShowToast("正在进行全面健康体检…");
            _telemetry.RunHealthCheckAsync(_butler).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnHealthScan.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    {
                        RenderHealthReport(t.Result);
                        ShowToast("体检完成，当前评分：" + t.Result.Score + " 分 (" + t.Result.Grade + ")");
                    }
                }));
            });
        }

        private void RunQuickOptimize()
        {
            _btnHealthOpt.IsEnabled = false;
            ShowToast("正在一键清理临时文件并回收空闲内存…");
            Task.Factory.StartNew(() =>
            {
                JunkCleanResultDto c = _butler.CleanJunkAsync(new string[] { "temp" }).Result;
                long freed = Win32.OptimizeSystemMemory();
                HealthReportDto r = _telemetry.RunHealthCheckAsync(_butler).Result;
                return Tuple.Create(c.FreedBytes, freed, r);
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnHealthOpt.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        RenderHealthReport(t.Result.Item3);
                        ShowToast(string.Format("优化完成！释放内存 {0}，清理垃圾 {1}", FormatUtil.Bytes(t.Result.Item2), FormatUtil.Bytes(t.Result.Item1)));
                    }
                }));
            });
        }

        private void RenderHealthReport(HealthReportDto rep)
        {
            _scoreNumText.Text = rep.Score.ToString();
            _scoreGradeText.Text = rep.Grade;
            UpdateScoreArc(rep.Score, true);
            _issuesPanel.Children.Clear();
            for (int i = 0; i < rep.Issues.Count; i++)
            {
                HealthIssueDto it = rep.Issues[i];
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                Ellipse dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 5, 7, 0), VerticalAlignment = VerticalAlignment.Top };
                dot.SetResourceReference(Shape.FillProperty, it.Severity == "bad" ? "BadBrush" : (it.Severity == "warn" ? "WarnBrush" : "GoodBrush"));
                row.Children.Add(dot);
                TextBlock txt = new TextBlock { Text = it.Title + "：" + it.Detail, FontSize = 11.8, TextWrapping = TextWrapping.Wrap };
                txt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                row.Children.Add(txt);
                _issuesPanel.Children.Add(row);
            }
        }

        // ---- PAGE 2: Process & Startup ----
        private void BuildPageProc()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel head = MakePageHeader("进程与启动项管理", "监控资源占用排行，安全拦截核心系统进程；支持用户级自启无损切换");
            Grid.SetRow(head, 0);
            g.Children.Add(head);

            Grid split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });

            // Processes Card
            Border pCard = MakeCard();
            pCard.Margin = new Thickness(0);
            Grid pg = new Grid();
            pg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel pTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button pRef = MakeButton("刷新", false, (s, e) => RefreshProcesses());
            DockPanel.SetDock(pRef, Dock.Right);
            pTop.Children.Add(pRef);
            _procSortBox.Template = _darkComboTpl;
            _procSortBox.Width = 100;
            _procSortBox.Margin = new Thickness(0, 0, 8, 0);
            _procSortBox.Items.Add("按内存");
            _procSortBox.Items.Add("按 CPU");
            _procSortBox.SelectedIndex = 0;
            _procSortBox.SelectionChanged += (s, e) => RenderProcesses();
            DockPanel.SetDock(_procSortBox, Dock.Right);
            pTop.Children.Add(_procSortBox);
            _procSearchBox.Text = "";
            StyleDarkTextBox(_procSearchBox);
            _procSearchBox.Margin = new Thickness(0, 0, 8, 0);
            _procSearchBox.TextChanged += (s, e) => RenderProcesses();
            pTop.Children.Add(_procSearchBox);
            Grid.SetRow(pTop, 0);
            pg.Children.Add(pTop);

            ScrollViewer pScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            pScroll.Content = _procListPanel;
            Grid.SetRow(pScroll, 1);
            pg.Children.Add(pScroll);
            pCard.Child = pg;
            Grid.SetColumn(pCard, 0);
            split.Children.Add(pCard);

            // Startup Card
            Border sCard = MakeCard();
            sCard.Margin = new Thickness(0);
            Grid sg = new Grid();
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel sTop = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button sRef = MakeButton("刷新", false, (s, e) => RefreshStartupItems());
            DockPanel.SetDock(sRef, Dock.Right);
            sTop.Children.Add(sRef);
            TextBlock st = new TextBlock { Text = "开机自启动项", FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            st.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            sTop.Children.Add(st);
            Grid.SetRow(sTop, 0);
            sg.Children.Add(sTop);

            _ownAutoStartCheck.Content = "开机自动启动云霄电脑管家（后台低耗静默）";
            _ownAutoStartCheck.IsChecked = _butler.GetOwnAutostart();
            _ownAutoStartCheck.Margin = new Thickness(0, 0, 0, 10);
            _ownAutoStartCheck.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush");
            _ownAutoStartCheck.Checked += (s, e) => { _butler.SetOwnAutostart(true); _cfg.Autostart = true; ConfigStore.Save(_cfg); ShowToast("已开启管家开机自启"); };
            _ownAutoStartCheck.Unchecked += (s, e) => { _butler.SetOwnAutostart(false); _cfg.Autostart = false; ConfigStore.Save(_cfg); ShowToast("已关闭管家开机自启"); };
            Grid.SetRow(_ownAutoStartCheck, 1);
            sg.Children.Add(_ownAutoStartCheck);

            ScrollViewer sScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sScroll.Content = _startupListPanel;
            Grid.SetRow(sScroll, 2);
            sg.Children.Add(sScroll);
            sCard.Child = sg;
            Grid.SetColumn(sCard, 2);
            split.Children.Add(sCard);

            Grid.SetRow(split, 1);
            g.Children.Add(split);
            _pages["proc"] = g;
        }

        private void RefreshProcesses()
        {
            Task.Factory.StartNew(() => _butler.GetProcesses()).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    {
                        _procCache = t.Result;
                        RenderProcesses();
                    }
                }));
            });
        }

        private void RenderProcesses()
        {
            string kw = (_procSearchBox.Text ?? "").Trim().ToLowerInvariant();
            bool byCpu = (_procSortBox.SelectedIndex == 1);
            List<ProcessItemDto> items = _procCache.Where(p => string.IsNullOrEmpty(kw) || (p.Name + " " + p.Title).ToLowerInvariant().Contains(kw)).ToList();
            if (byCpu) items.Sort((a, b) => b.CpuPercent.CompareTo(a.CpuPercent));
            else items.Sort((a, b) => b.MemMB.CompareTo(a.MemMB));

            _procListPanel.Children.Clear();
            int show = Math.Min(80, items.Count);
            for (int i = 0; i < show; i++)
            {
                ProcessItemDto p = items[i];
                int capturedPid = p.Pid;
                string capturedName = p.Name;
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 7, 4, 7) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                if (p.Protected)
                {
                    TextBlock tag = new TextBlock { Text = "系统保护", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                    tag.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                    DockPanel.SetDock(tag, Dock.Right);
                    dp.Children.Add(tag);
                }
                else
                {
                    Button kb = MakeButton("结束", false, (s, e) =>
                    {
                        if (MessageBox.Show("确定结束进程「" + capturedName + "」(PID " + capturedPid + ")？", "确认结束进程", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                        string msg;
                        _butler.KillProcess(capturedPid, out msg);
                        ShowToast(msg);
                        RefreshProcesses();
                    });
                    kb.Padding = new Thickness(9, 3, 9, 3);
                    kb.FontSize = 11.5;
                    DockPanel.SetDock(kb, Dock.Right);
                    dp.Children.Add(kb);
                }

                StackPanel info = new StackPanel();
                TextBlock title = new TextBlock { Text = p.Name + (string.IsNullOrEmpty(p.Title) ? "" : (" · " + p.Title)), FontSize = 12.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                info.Children.Add(title);
                TextBlock sub = new TextBlock { Text = string.Format("PID {0} · 内存 {1:F1} MB · CPU {2:F1}% · {3}", p.Pid, p.MemMB, p.CpuPercent, p.Category), FontSize = 11.2 };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                info.Children.Add(sub);
                dp.Children.Add(info);
                row.Child = dp;
                _procListPanel.Children.Add(row);
            }
        }

        private void RefreshStartupItems()
        {
            List<StartupItemDto> items = _butler.GetStartupItems();
            _startupListPanel.Children.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                StartupItemDto it = items[i];
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 7, 4, 7) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                if (it.ReadOnly)
                {
                    TextBlock ro = new TextBlock { Text = "系统级", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                    ro.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                    DockPanel.SetDock(ro, Dock.Right);
                    dp.Children.Add(ro);
                }
                else
                {
                    string idCap = it.Id;
                    bool nextEn = !it.Enabled;
                    Button tb = MakeButton(it.Enabled ? "禁用" : "启用", !it.Enabled, (s, e) =>
                    {
                        string msg;
                        _butler.ToggleStartupItem(idCap, nextEn, out msg);
                        ShowToast(msg);
                        RefreshStartupItems();
                    });
                    tb.Padding = new Thickness(9, 3, 9, 3);
                    tb.FontSize = 11.5;
                    DockPanel.SetDock(tb, Dock.Right);
                    dp.Children.Add(tb);
                }

                StackPanel info = new StackPanel();
                TextBlock title = new TextBlock { Text = it.Name + (it.Enabled ? "  [已启用]" : "  [已禁用]"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, it.Enabled ? "TextStrongBrush" : "DimBrush");
                info.Children.Add(title);
                TextBlock sub = new TextBlock { Text = it.Source + " · " + it.Command, FontSize = 10.8, TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                info.Children.Add(sub);
                dp.Children.Add(info);
                row.Child = dp;
                _startupListPanel.Children.Add(row);
            }
        }

        // ---- PAGE 3: Junk & Large Files ----
        private void BuildPageClean()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel head = MakePageHeader("垃圾清理与大文件扫描", "仅清理临时缓存/崩溃报告/网页静态缓存/回收站，绝不误删账号密码与个人文档");
            Grid.SetRow(head, 0);
            g.Children.Add(head);

            Border jCard = MakeCard();
            StackPanel js = new StackPanel();
            DockPanel jTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            _btnJunkClean = MakeButton("清理勾选项", true, (s, e) => RunJunkClean());
            DockPanel.SetDock(_btnJunkClean, Dock.Right);
            jTop.Children.Add(_btnJunkClean);
            _btnJunkScan = MakeButton("重新扫描", false, (s, e) => RunJunkScan());
            _btnJunkScan.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(_btnJunkScan, Dock.Right);
            jTop.Children.Add(_btnJunkScan);
            TextBlock jt = new TextBlock { Text = "系统安全垃圾扫描", FontSize = 14.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            jt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            jTop.Children.Add(jt);
            js.Children.Add(jTop);
            js.Children.Add(_junkListPanel);
            _junkSummaryText.FontSize = 12;
            _junkSummaryText.Margin = new Thickness(0, 6, 0, 0);
            _junkSummaryText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            js.Children.Add(_junkSummaryText);
            jCard.Child = js;
            Grid.SetRow(jCard, 1);
            g.Children.Add(jCard);

            // Large file scanner
            Border lCard = MakeCard();
            lCard.Margin = new Thickness(0);
            Grid lg = new Grid();
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel lTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            _btnLargeCancel = MakeButton("取消", false, (s, e) => { if (_largeCts != null) _largeCts.Cancel(); });
            _btnLargeCancel.IsEnabled = false;
            DockPanel.SetDock(_btnLargeCancel, Dock.Right);
            lTop.Children.Add(_btnLargeCancel);
            _btnLargeScan = MakeButton("扫描大文件", true, (s, e) => RunLargeScan());
            _btnLargeScan.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(_btnLargeScan, Dock.Right);
            lTop.Children.Add(_btnLargeScan);
            _largeMinBox.Template = _darkComboTpl;
            _largeMinBox.Width = 105;
            _largeMinBox.Margin = new Thickness(0, 0, 8, 0);
            _largeMinBox.Items.Add("≥ 50 MB");
            _largeMinBox.Items.Add("≥ 100 MB");
            _largeMinBox.Items.Add("≥ 500 MB");
            _largeMinBox.Items.Add("≥ 1 GB");
            _largeMinBox.SelectedIndex = 1;
            DockPanel.SetDock(_largeMinBox, Dock.Right);
            lTop.Children.Add(_largeMinBox);
            _largeDriveBox.Template = _darkComboTpl;
            _largeDriveBox.Width = 180;
            _largeDriveBox.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(_largeDriveBox, Dock.Right);
            lTop.Children.Add(_largeDriveBox);

            StackPanel lTitle = new StackPanel();
            TextBlock lt = new TextBlock { Text = "磁盘大文件扫描定位", FontSize = 14.5, FontWeight = FontWeights.Bold };
            lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            _largeStatText.Text = "选择磁盘或用户目录开始扫描";
            _largeStatText.FontSize = 11.5;
            _largeStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            lTitle.Children.Add(lt);
            lTitle.Children.Add(_largeStatText);
            lTop.Children.Add(lTitle);
            Grid.SetRow(lTop, 0);
            lg.Children.Add(lTop);

            ScrollViewer ls = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            ls.Content = _largeListPanel;
            Grid.SetRow(ls, 1);
            lg.Children.Add(ls);
            lCard.Child = lg;
            Grid.SetRow(lCard, 2);
            g.Children.Add(lCard);

            _pages["clean"] = g;
        }

        private void PopulateDrivesCombo()
        {
            if (_largeDriveBox.Items.Count > 0) return;
            _largeDriveBox.Items.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            List<DriveInfoDto> drives = _telemetry.Latest.Drives;
            for (int i = 0; i < drives.Count; i++) _largeDriveBox.Items.Add(drives[i].Name);
            _largeDriveBox.SelectedIndex = 0;
        }

        private void RunJunkScan()
        {
            _btnJunkScan.IsEnabled = false;
            _junkSummaryText.Text = "正在扫描安全垃圾目录…";
            _butler.ScanJunkAsync().ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnJunkScan.IsEnabled = true;
                    if (t.Status != TaskStatus.RanToCompletion) return;
                    _junkListPanel.Children.Clear();
                    _junkChecks.Clear();
                    long total = 0;
                    foreach (JunkCategoryDto c in t.Result)
                    {
                        total += c.TotalBytes;
                        DockPanel row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                        TextBlock sz = new TextBlock { Text = FormatUtil.Bytes(c.TotalBytes) + " (" + c.FileCount + " 项)", FontSize = 12.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                        sz.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                        DockPanel.SetDock(sz, Dock.Right);
                        row.Children.Add(sz);
                        CheckBox chk = new CheckBox
                        {
                            Content = c.Name + " — " + c.Description,
                            IsChecked = c.DefaultChecked,
                            FontSize = 12.5,
                        };
                        chk.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush");
                        _junkChecks[c.Id] = chk;
                        row.Children.Add(chk);
                        _junkListPanel.Children.Add(row);
                    }
                    _junkSummaryText.Text = "共发现可安全清理空间：" + FormatUtil.Bytes(total);
                }));
            });
        }

        private void RunJunkClean()
        {
            List<string> selected = _junkChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
            if (selected.Count == 0) { ShowToast("请先勾选要清理的项目。"); return; }
            _btnJunkClean.IsEnabled = false;
            ShowToast("正在清理选中垃圾分类…");
            _butler.CleanJunkAsync(selected).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnJunkClean.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        ShowToast(string.Format("清理完成：删除 {0} 项，释放 {1}（跳过占用 {2} 项）", t.Result.DeletedFiles, FormatUtil.Bytes(t.Result.FreedBytes), t.Result.SkippedLockedFiles));
                        RunJunkScan();
                    }
                }));
            });
        }

        private void RunLargeScan()
        {
            string root = Convert.ToString(_largeDriveBox.SelectedItem ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            long[] mins = new long[] { 50, 100, 500, 1024 };
            long minBytes = mins[Math.Max(0, _largeMinBox.SelectedIndex)] * 1024L * 1024L;
            if (_largeCts != null) _largeCts.Cancel();
            _largeCts = new CancellationTokenSource();
            _btnLargeScan.IsEnabled = false;
            _btnLargeCancel.IsEnabled = true;
            _largeStatText.Text = "正在扫描 " + root + " …";
            _largeListPanel.Children.Clear();

            _butler.ScanLargeFilesAsync(root, minBytes, _largeCts.Token, (dirs, files) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _largeStatText.Text = string.Format("已扫描 {0} 个目录 / {1} 个文件…", dirs, files);
                }));
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnLargeScan.IsEnabled = true;
                    _btnLargeCancel.IsEnabled = false;
                    if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return;
                    LargeFileScanResultDto r = t.Result;
                    _largeStatText.Text = string.Format("{0} · 扫描 {1} 个文件，发现 {2} 个大文件", r.Cancelled ? "已取消" : "扫描完成", r.ScannedFiles, r.Files.Count);
                    for (int i = 0; i < r.Files.Count; i++)
                    {
                        LargeFileDto f = r.Files[i];
                        string fp = f.Path;
                        Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 6, 4, 6) };
                        row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                        DockPanel dp = new DockPanel();
                        Button delBtn = MakeButton("移入回收站", false, (s, e) =>
                        {
                            if (MessageBox.Show("确定将以下文件移入 Windows 回收站？\n" + fp, "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                            string msg;
                            bool ok = SystemButler.TrashLargeFile(fp, out msg);
                            ShowToast(msg);
                            if (ok) _largeListPanel.Children.Remove(row);
                        });
                        delBtn.Padding = new Thickness(8, 3, 8, 3);
                        delBtn.FontSize = 11.2;
                        DockPanel.SetDock(delBtn, Dock.Right);
                        dp.Children.Add(delBtn);

                        Button openBtn = MakeButton("打开位置", false, (s, e) => SystemButler.RevealInExplorer(fp));
                        openBtn.Padding = new Thickness(8, 3, 8, 3);
                        openBtn.FontSize = 11.2;
                        openBtn.Margin = new Thickness(0, 0, 6, 0);
                        DockPanel.SetDock(openBtn, Dock.Right);
                        dp.Children.Add(openBtn);

                        TextBlock sz = new TextBlock { Text = FormatUtil.Bytes(f.SizeBytes), FontSize = 12.5, FontWeight = FontWeights.Bold, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                        sz.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                        DockPanel.SetDock(sz, Dock.Right);
                        dp.Children.Add(sz);

                        StackPanel info = new StackPanel();
                        TextBlock nm = new TextBlock { Text = f.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                        nm.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                        TextBlock dr = new TextBlock { Text = f.Directory + " · " + f.LastModified, FontSize = 10.8, TextTrimming = TextTrimming.CharacterEllipsis };
                        dr.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                        info.Children.Add(nm);
                        info.Children.Add(dr);
                        dp.Children.Add(info);
                        row.Child = dp;
                        _largeListPanel.Children.Add(row);
                    }
                }));
            });
        }

        // ---- PAGE 4: Mobile QR Connect ----
        private void BuildPageConnect()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("手机扫码互联 (PWA)", "同一 Wi-Fi 或热点下，手机微信/浏览器扫码即开，无需安装 APK，可添加到主屏幕当独立 App 使用"));

            Border qrCard = MakeCard();
            Grid qg = new Grid();
            qg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            qg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border qrFrame = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10),
                Width = 228,
                Height = 228,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            };
            RenderOptions.SetBitmapScalingMode(_qrImg, BitmapScalingMode.NearestNeighbor);
            qrFrame.Child = _qrImg;
            Grid.SetColumn(qrFrame, 0);
            qg.Children.Add(qrFrame);

            StackPanel qi = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock qt = new TextBlock { Text = "局域网直连配对信息", FontSize = 16, FontWeight = FontWeights.Bold };
            qt.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            qi.Children.Add(qt);

            _onlineWsText.FontSize = 12;
            _onlineWsText.Margin = new Thickness(0, 4, 0, 12);
            _onlineWsText.SetResourceReference(TextBlock.ForegroundProperty, "GoodBrush");
            qi.Children.Add(_onlineWsText);

            TextBlock ipLbl = new TextBlock { Text = "选择局域网网卡 IP：", FontSize = 12 };
            ipLbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            qi.Children.Add(ipLbl);
            _ipCombo.Template = _darkComboTpl;
            _ipCombo.Margin = new Thickness(0, 4, 0, 10);
            _ipCombo.SelectionChanged += (s, e) =>
            {
                if (_syncingUi) return;
                LanIpOption opt = _ipCombo.SelectedItem as LanIpOption;
                if (opt != null)
                {
                    _cfg.PreferredLanIp = opt.Ip;
                    ConfigStore.Save(_cfg);
                    UpdateQrDisplayOnly();
                }
            };
            qi.Children.Add(_ipCombo);

            _urlText.FontSize = 12.5;
            _urlText.TextWrapping = TextWrapping.Wrap;
            _urlText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            qi.Children.Add(_urlText);

            StackPanel pinRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 12) };
            TextBlock pl = new TextBlock { Text = "6 位安全配对码：", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            pl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            pinRow.Children.Add(pl);
            _pinText.FontSize = 24;
            _pinText.FontWeight = FontWeights.Bold;
            _pinText.FontFamily = ThemeManager.BuildDisplayEnFont();
            _pinText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            pinRow.Children.Add(_pinText);
            qi.Children.Add(pinRow);

            WrapPanel qBtns = new WrapPanel();
            Button cpBtn = MakeButton("复制配对链接", true, (s, e) =>
            {
                try { Clipboard.SetText(_server.GetPairingUrl()); ShowToast("已复制手机配对链接到剪贴板"); } catch { }
            });
            cpBtn.Margin = new Thickness(0, 0, 8, 6);
            Button rfBtn = MakeButton("刷新配对码", false, (s, e) =>
            {
                _cfg.PinCode = ConfigStore.GeneratePin();
                ConfigStore.Save(_cfg);
                UpdateQrDisplayOnly();
                ShowToast("已生成新配对码：" + _cfg.PinCode);
            });
            rfBtn.Margin = new Thickness(0, 0, 8, 6);
            Button fwBtn = MakeButton("一键放行防火墙", false, (s, e) =>
            {
                string msg;
                LanServer.AddFirewallRuleElevated(_server.Port, out msg);
                ShowToast(msg);
            });
            fwBtn.Margin = new Thickness(0, 0, 8, 6);
            qBtns.Children.Add(cpBtn);
            qBtns.Children.Add(rfBtn);
            qBtns.Children.Add(fwBtn);
            qi.Children.Add(qBtns);

            Grid.SetColumn(qi, 1);
            qg.Children.Add(qi);
            qrCard.Child = qg;
            sp.Children.Add(qrCard);

            // Paired devices
            Border dCard = MakeCard();
            StackPanel ds = new StackPanel();
            TextBlock dt = new TextBlock { Text = "已配对手机设备", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
            dt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ds.Children.Add(dt);
            ds.Children.Add(_devicesPanel);
            dCard.Child = ds;
            sp.Children.Add(dCard);

            // Activity log
            Border aCard = MakeCard();
            StackPanel acts = new StackPanel();
            TextBlock at = new TextBlock { Text = "跨端远程与互联动态", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
            at.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            acts.Children.Add(at);
            acts.Children.Add(_activityPanel);
            aCard.Child = acts;
            sp.Children.Add(aCard);

            sv.Content = sp;
            _pages["connect"] = sv;
        }

        private void RefreshQrAndNetwork()
        {
            _syncingUi = true;
            try
            {
                List<LanIpOption> ips = LanServer.GetLanIps();
                _ipCombo.Items.Clear();
                string targetIp = _server.GetPreferredLanIp();
                int sel = 0;
                for (int i = 0; i < ips.Count; i++)
                {
                    _ipCombo.Items.Add(ips[i]);
                    if (ips[i].Ip == targetIp) sel = i;
                }
                _ipCombo.SelectedIndex = sel;
            }
            finally { _syncingUi = false; }
            UpdateQrDisplayOnly();
            UpdateWsCountText();
        }

        private void UpdateQrDisplayOnly()
        {
            string url = _server.GetPairingUrl();
            _urlText.Text = url;
            _pinText.Text = _cfg.PinCode;
            try { _qrImg.Source = QrEncoder.RenderBitmapSource(url, 8, 3); } catch { }
        }

        private void UpdateWsCountText()
        {
            int cnt = _server.OnlineWsCount;
            _onlineWsText.Text = string.Format("服务状态：{0} (端口 {1}) · 当前实时在线手机：{2} 台", _server.IsRunning ? "运行中" : "启动失败", _server.Port, cnt);
        }

        private void RefreshDevicesList()
        {
            _devicesPanel.Children.Clear();
            List<PairedDevice> devs;
            lock (_cfg) { devs = new List<PairedDevice>(_cfg.PairedDevices); }
            if (devs.Count == 0)
            {
                TextBlock empty = new TextBlock { Text = "暂无已配对手机。请用手机相机或浏览器扫描上方二维码。", FontSize = 12 };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                _devicesPanel.Children.Add(empty);
                return;
            }
            for (int i = devs.Count - 1; i >= 0; i--)
            {
                PairedDevice dev = devs[i];
                string tok = dev.Token;
                DockPanel dp = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                Button rm = MakeButton("断开并移除", false, (s, e) =>
                {
                    lock (_cfg)
                    {
                        _cfg.PairedDevices.RemoveAll(x => x.Token == tok);
                        ConfigStore.Save(_cfg);
                    }
                    RefreshDevicesList();
                    ShowToast("已移除设备授权：" + dev.DeviceName);
                });
                rm.Padding = new Thickness(9, 3, 9, 3);
                rm.FontSize = 11.5;
                DockPanel.SetDock(rm, Dock.Right);
                dp.Children.Add(rm);
                TextBlock txt = new TextBlock { Text = string.Format("{0}  ·  IP {1}", dev.DeviceName, dev.Ip), FontSize = 12.8, VerticalAlignment = VerticalAlignment.Center };
                txt.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                dp.Children.Add(txt);
                _devicesPanel.Children.Add(dp);
            }
        }

        private void OnActivityLogged(string line)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _activityLog.Insert(0, line);
                if (_activityLog.Count > 15) _activityLog.RemoveRange(15, _activityLog.Count - 15);
                _activityPanel.Children.Clear();
                for (int i = 0; i < _activityLog.Count; i++)
                {
                    TextBlock t = new TextBlock { Text = _activityLog[i], FontSize = 11.8, Margin = new Thickness(0, 2, 0, 2) };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                    _activityPanel.Children.Add(t);
                }
            }));
        }

        // ---- PAGE 5: File Transfer & Clipboard ----
        private void BuildPageFiles()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("跨端文件与剪贴板互传", "将任意文件拖入下方区域即可发往手机；手机上传的文件默认保存于程序同级 transfers 目录"));

            Border dropZone = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 0, 0, 12),
                AllowDrop = true,
            };
            dropZone.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            dropZone.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            dropZone.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            dropZone.Drop += (s, e) =>
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    for (int i = 0; i < files.Length; i++) _remote.AddSharedFileFromPc(files[i]);
                    ShowToast("已共享 " + files.Length + " 个文件到手机下载列表");
                }
            };
            StackPanel dzStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock dzTitle = new TextBlock { Text = "拖拽文件到此处，立即共享给已连接手机", FontSize = 14.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
            dzTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            dzStack.Children.Add(dzTitle);
            _transferDirText.Text = "接收目录：" + _remote.TransferDir;
            _transferDirText.FontSize = 11.5;
            _transferDirText.Margin = new Thickness(0, 4, 0, 10);
            _transferDirText.HorizontalAlignment = HorizontalAlignment.Center;
            _transferDirText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            dzStack.Children.Add(_transferDirText);
            WrapPanel dzBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            Button pickBtn = MakeButton("选择文件发往手机", true, (s, e) =>
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "选择要共享给手机的文件" };
                if (dlg.ShowDialog() == true)
                {
                    for (int i = 0; i < dlg.FileNames.Length; i++) _remote.AddSharedFileFromPc(dlg.FileNames[i]);
                    ShowToast("已添加到手机下载列表 (" + dlg.FileNames.Length + " 个)");
                }
            });
            pickBtn.Margin = new Thickness(0, 0, 8, 0);
            Button openDirBtn = MakeButton("打开接收目录", false, (s, e) =>
            {
                _remote.EnsureTransferDir();
                SystemButler.RevealInExplorer(_remote.TransferDir);
            });
            dzBtns.Children.Add(pickBtn);
            dzBtns.Children.Add(openDirBtn);
            dzStack.Children.Add(dzBtns);
            dropZone.Child = dzStack;
            sp.Children.Add(dropZone);

            Border listCard = MakeCard();
            StackPanel ls = new StackPanel();
            TextBlock lt = new TextBlock { Text = "跨端共享与接收文件列表", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
            lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ls.Children.Add(lt);
            ls.Children.Add(_transferListPanel);
            listCard.Child = ls;
            sp.Children.Add(listCard);

            Border clipCard = MakeCard();
            StackPanel cs = new StackPanel();
            TextBlock ct = new TextBlock { Text = "双向文字剪贴板同步", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
            ct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            cs.Children.Add(ct);
            StyleDarkTextBox(_clipBox);
            _clipBox.AcceptsReturn = true;
            _clipBox.Height = 68;
            _clipBox.TextWrapping = TextWrapping.Wrap;
            _clipBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            cs.Children.Add(_clipBox);
            WrapPanel cBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
            Button pushBtn = MakeButton("推送到手机与本机剪贴板", true, (s, e) =>
            {
                string txt = _clipBox.Text ?? "";
                if (string.IsNullOrEmpty(txt)) { ShowToast("请输入要同步的内容"); return; }
                _remote.SetPcClipboardText(txt, "PC", false);
                ShowToast("已同步剪贴板到手机端");
            });
            pushBtn.Margin = new Thickness(0, 0, 8, 0);
            Button readBtn = MakeButton("读取当前电脑剪贴板", false, (s, e) =>
            {
                _clipBox.Text = _remote.GetPcClipboardText();
                ShowToast("已读取本机剪贴板内容");
            });
            cBtns.Children.Add(pushBtn);
            cBtns.Children.Add(readBtn);
            cs.Children.Add(cBtns);
            cs.Children.Add(_clipHistPanel);
            clipCard.Child = cs;
            sp.Children.Add(clipCard);

            sv.Content = sp;
            _pages["files"] = sv;
        }

        private void RefreshTransferList()
        {
            List<TransferFileDto> files = _remote.GetFiles();
            _transferListPanel.Children.Clear();
            if (files.Count == 0)
            {
                TextBlock empty = new TextBlock { Text = "暂无共享或接收的文件。", FontSize = 12 };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                _transferListPanel.Children.Add(empty);
                return;
            }
            for (int i = 0; i < files.Count; i++)
            {
                TransferFileDto f = files[i];
                string id = f.Id;
                string full = f.FullPath;
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 6, 4, 6) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                Button del = MakeButton("移除", false, (s, e) =>
                {
                    string msg;
                    _remote.DeleteTransferFile(id, out msg);
                    ShowToast(msg);
                });
                del.Padding = new Thickness(8, 3, 8, 3);
                del.FontSize = 11.2;
                DockPanel.SetDock(del, Dock.Right);
                dp.Children.Add(del);
                Button rev = MakeButton("定位", false, (s, e) => SystemButler.RevealInExplorer(full));
                rev.Padding = new Thickness(8, 3, 8, 3);
                rev.FontSize = 11.2;
                rev.Margin = new Thickness(0, 0, 6, 0);
                DockPanel.SetDock(rev, Dock.Right);
                dp.Children.Add(rev);

                StackPanel info = new StackPanel();
                TextBlock nm = new TextBlock { Text = f.Name, FontSize = 12.6, FontWeight = FontWeights.SemiBold };
                nm.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                TextBlock sb = new TextBlock { Text = string.Format("{0} · {1} · {2}", FormatUtil.Bytes(f.SizeBytes), f.Time, f.Direction == "pc_to_phone" ? "电脑共享 → 手机" : "手机上传 → 电脑"), FontSize = 11 };
                sb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                info.Children.Add(nm);
                info.Children.Add(sb);
                dp.Children.Add(info);
                row.Child = dp;
                _transferListPanel.Children.Add(row);
            }
        }

        private void RefreshClipboardHistory()
        {
            List<ClipboardItemDto> list = _remote.GetClipboardHistory();
            _clipHistPanel.Children.Clear();
            for (int i = 0; i < Math.Min(6, list.Count); i++)
            {
                ClipboardItemDto it = list[i];
                TextBlock t = new TextBlock { Text = string.Format("[{0} {1}] {2}", it.Time, it.Source, it.Text.Replace("\r", " ").Replace("\n", " ")), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 2) };
                t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                _clipHistPanel.Children.Add(t);
            }
        }

        // ---- PAGE 6: Appearance & Settings ----
        private void BuildPageSettings()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("外观与系统设置", "延续墨码书室 3 套暗夜配色与 4 套定制字体，支持独立调整字色晕光与自定义 Logo / ICO"));

            // Themes
            Border tCard = MakeCard();
            StackPanel ts = new StackPanel();
            TextBlock tt = new TextBlock { Text = "主题配色（无紫色）", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
            tt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ts.Children.Add(tt);
            WrapPanel tw = new WrapPanel();
            foreach (KeyValuePair<string, ThemeManager.Palette> kv in ThemeManager.Palettes)
            {
                string key = kv.Key;
                Button b = MakeButton(kv.Value.Name, false, (s, e) =>
                {
                    _cfg.Theme = key;
                    ConfigStore.Save(_cfg);
                    ReapplyTheme();
                });
                b.Tag = key;
                b.Margin = new Thickness(0, 0, 10, 6);
                _themeBtns.Add(b);
                tw.Children.Add(b);
            }
            ts.Children.Add(tw);
            tCard.Child = ts;
            sp.Children.Add(tCard);

            // Fonts
            Border fCard = MakeCard();
            StackPanel fs = new StackPanel();
            TextBlock ft = new TextBlock { Text = "应用字体", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
            ft.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            fs.Children.Add(ft);
            WrapPanel fw = new WrapPanel();
            Tuple<string, string>[] fonts = new Tuple<string, string>[]
            {
                Tuple.Create("xiaowei", "小魏体（推荐清晰）"),
                Tuple.Create("brush", "狂舞毛笔"),
                Tuple.Create("magic", "魔法宋"),
                Tuple.Create("song", "系统宋体"),
            };
            for (int i = 0; i < fonts.Length; i++)
            {
                string fk = fonts[i].Item1;
                Button b = MakeButton(fonts[i].Item2, false, (s, e) =>
                {
                    _cfg.FontKey = fk;
                    ConfigStore.Save(_cfg);
                    ReapplyTheme();
                });
                b.Tag = fk;
                b.Margin = new Thickness(0, 0, 10, 6);
                _fontBtns.Add(b);
                fw.Children.Add(b);
            }
            fs.Children.Add(fw);
            fCard.Child = fs;
            sp.Children.Add(fCard);

            // Independent Text Glow Color
            Border cCard = MakeCard();
            StackPanel cs = new StackPanel();
            TextBlock ct = new TextBlock { Text = "全局字体晕光颜色（独立叠加）", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
            ct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            cs.Children.Add(ct);
            WrapPanel cw = new WrapPanel();
            Tuple<string, string>[] colors = new Tuple<string, string>[]
            {
                Tuple.Create("", "跟随当前主题"),
                Tuple.Create("bombarda", "白银内黑芯"),
                Tuple.Create("patronus", "守护神冰蓝"),
                Tuple.Create("obsidian", "暗夜金晕"),
                Tuple.Create("#E8F0F8", "纯银白"),
            };
            for (int i = 0; i < colors.Length; i++)
            {
                string ck = colors[i].Item1;
                Button b = MakeButton(colors[i].Item2, false, (s, e) =>
                {
                    _cfg.CustomTextColor = ck;
                    ConfigStore.Save(_cfg);
                    ReapplyTheme();
                });
                b.Tag = ck;
                b.Margin = new Thickness(0, 0, 8, 6);
                _colorBtns.Add(b);
                cw.Children.Add(b);
            }
            Button pickColor = MakeButton("自定义拾色…", false, (s, e) =>
            {
                Forms.ColorDialog dlg = new Forms.ColorDialog { FullOpen = true };
                if (dlg.ShowDialog() == Forms.DialogResult.OK)
                {
                    _cfg.CustomTextColor = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B);
                    ConfigStore.Save(_cfg);
                    ReapplyTheme();
                }
            });
            pickColor.Margin = new Thickness(0, 0, 8, 6);
            cw.Children.Add(pickColor);
            cs.Children.Add(cw);
            StackPanel swRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            _colorSwatch.Width = 18;
            _colorSwatch.Height = 18;
            _colorSwatch.CornerRadius = new CornerRadius(4);
            _colorSwatch.BorderThickness = new Thickness(1);
            _colorSwatch.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            _colorSwatch.Margin = new Thickness(0, 0, 8, 0);
            _colorStatText.FontSize = 12;
            _colorStatText.VerticalAlignment = VerticalAlignment.Center;
            _colorStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            swRow.Children.Add(_colorSwatch);
            swRow.Children.Add(_colorStatText);
            cs.Children.Add(swRow);
            cCard.Child = cs;
            sp.Children.Add(cCard);

            // Logo & Tray Card
            Border lCard = MakeCard();
            StackPanel ls = new StackPanel();
            TextBlock lt = new TextBlock { Text = "应用 Logo 与系统托盘", FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
            lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ls.Children.Add(lt);
            StackPanel lr = new StackPanel { Orientation = Orientation.Horizontal };
            _logoPreviewImg.Width = 68;
            _logoPreviewImg.Height = 68;
            RenderOptions.SetBitmapScalingMode(_logoPreviewImg, BitmapScalingMode.HighQuality);
            lr.Children.Add(_logoPreviewImg);
            StackPanel lInfo = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _logoPathText.Text = "内置高定曜石白银盾徽（下居中 yx 白银黑芯水印）";
            _logoPathText.FontSize = 12;
            _logoPathText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            lInfo.Children.Add(_logoPathText);
            WrapPanel lBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button chLogo = MakeButton("更换 Logo / ICO…", false, (s, e) =>
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Filter = "图标或图片|*.ico;*.png;*.jpg;*.jpeg;*.bmp" };
                if (dlg.ShowDialog() == true)
                {
                    _cfg.CustomLogoPath = dlg.FileName;
                    ConfigStore.Save(_cfg);
                    ApplyLogo(_cfg.CustomLogoPath);
                    ShowToast("已更新应用图标与托盘 Logo");
                }
            });
            chLogo.Margin = new Thickness(0, 0, 8, 0);
            Button rsLogo = MakeButton("恢复默认高定 Logo", false, (s, e) =>
            {
                _cfg.CustomLogoPath = "";
                ConfigStore.Save(_cfg);
                ApplyLogo("");
                ShowToast("已恢复内置曜石白银 yx 水印 Logo");
            });
            rsLogo.Margin = new Thickness(0, 0, 8, 0);
            Button hideTray = MakeButton("隐藏托盘图标", false, (s, e) => SetTrayHidden(true));
            lBtns.Children.Add(chLogo);
            lBtns.Children.Add(rsLogo);
            lBtns.Children.Add(hideTray);
            lInfo.Children.Add(lBtns);
            lr.Children.Add(lInfo);
            ls.Children.Add(lr);
            lCard.Child = ls;
            sp.Children.Add(lCard);

            sv.Content = sp;
            _pages["settings"] = sv;
        }

        private void ReapplyTheme()
        {
            ThemeManager.Apply(Resources, _cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _brandTitle.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _yxWatermark.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            SyncAppearanceButtons();
            SwitchPage(_activePage);
        }

        private void SyncAppearanceButtons()
        {
            for (int i = 0; i < _themeBtns.Count; i++)
            {
                bool on = Convert.ToString(_themeBtns[i].Tag) == _cfg.Theme;
                _themeBtns[i].SetResourceReference(Button.BorderBrushProperty, on ? "BorderStrongBrush" : "BorderBrush");
            }
            for (int i = 0; i < _fontBtns.Count; i++)
            {
                bool on = Convert.ToString(_fontBtns[i].Tag) == _cfg.FontKey;
                _fontBtns[i].SetResourceReference(Button.BorderBrushProperty, on ? "BorderStrongBrush" : "BorderBrush");
            }
            for (int i = 0; i < _colorBtns.Count; i++)
            {
                bool on = Convert.ToString(_colorBtns[i].Tag) == (_cfg.CustomTextColor ?? "");
                _colorBtns[i].SetResourceReference(Button.BorderBrushProperty, on ? "BorderStrongBrush" : "BorderBrush");
            }
            _colorSwatch.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            _colorStatText.Text = string.IsNullOrEmpty(_cfg.CustomTextColor) ? "当前字色：跟随主题" : ("当前字色：" + _cfg.CustomTextColor);
        }

        // ---------------- Tray & Logo ----------------
        private Forms.NotifyIcon BuildTray()
        {
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开主面板", null, (s, e) => Dispatcher.BeginInvoke(new Action(ShowPanel)));
            menu.Items.Add("手机扫码互联", null, (s, e) => Dispatcher.BeginInvoke(new Action(ShowPairingPage)));
            menu.Items.Add("一键释放内存", null, (s, e) =>
            {
                long freed = Win32.OptimizeSystemMemory();
                Dispatcher.BeginInvoke(new Action(() => ShowToast("托盘加速：已释放 " + FormatUtil.Bytes(freed))));
            });
            menu.Items.Add("立即锁定屏幕", null, (s, e) => Win32.LockWorkStation());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("隐藏托盘图标", null, (s, e) => Dispatcher.BeginInvoke(new Action(() => SetTrayHidden(true))));
            menu.Items.Add("退出云霄管家", null, (s, e) => Dispatcher.BeginInvoke(new Action(QuitApp)));

            Forms.NotifyIcon ni = new Forms.NotifyIcon
            {
                Text = "云霄电脑管家 v" + AppVersion,
                ContextMenuStrip = menu,
                Visible = !_cfg.TrayHidden,
            };
            ni.DoubleClick += (s, e) => Dispatcher.BeginInvoke(new Action(ShowPanel));
            return ni;
        }

        private void SetTrayHidden(bool hidden)
        {
            _cfg.TrayHidden = hidden;
            ConfigStore.Save(_cfg);
            _tray.Visible = !hidden;
            if (_restoreTrayBtn != null) _restoreTrayBtn.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
            ShowToast(hidden ? "已隐藏托盘图标，双击桌面快捷方式可随时重开并一键恢复。" : "已恢复系统托盘图标。");
        }

        private void QuitApp()
        {
            _isQuitting = true;
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { _server.Dispose(); } catch { }
            try { _telemetry.Dispose(); } catch { }
            Application.Current.Shutdown();
        }

        private void ApplyLogo(string customPath)
        {
            BitmapSource bmp = null;
            if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath))
            {
                try
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.UriSource = new Uri(customPath);
                    bi.EndInit();
                    bi.Freeze();
                    bmp = bi;
                    _logoPathText.Text = customPath;
                }
                catch { bmp = null; }
            }
            if (bmp == null)
            {
                try
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                    {
                        if (s != null)
                        {
                            BitmapImage bi = new BitmapImage();
                            bi.BeginInit();
                            bi.CacheOption = BitmapCacheOption.OnLoad;
                            bi.StreamSource = s;
                            bi.EndInit();
                            bi.Freeze();
                            bmp = bi;
                        }
                    }
                }
                catch { }
                _logoPathText.Text = "内置高定曜石白银盾徽（下居中 yx 白银黑芯水印）";
            }

            if (bmp != null)
            {
                _brandImg.Source = bmp;
                _logoPreviewImg.Source = bmp;
                Icon = bmp;
            }

            try
            {
                if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath) && customPath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    _tray.Icon = new System.Drawing.Icon(customPath);
                }
                else
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                    {
                        if (s != null) _tray.Icon = new System.Drawing.Icon(s);
                    }
                }
            }
            catch { }
        }

        private void EnsureDesktopShortcutOnUpdate()
        {
            if (_cfg.ShortcutVersion == AppVersion) return;
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                if (!string.IsNullOrEmpty(desktop) && File.Exists(exe))
                {
                    string lnk = System.IO.Path.Combine(desktop, "yxPcButler.lnk");
                    Type wsType = Type.GetTypeFromProgID("WScript.Shell");
                    if (wsType != null)
                    {
                        object ws = Activator.CreateInstance(wsType);
                        object sc = wsType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, ws, new object[] { lnk });
                        sc.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { exe });
                        sc.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { System.IO.Path.GetDirectoryName(exe) });
                        sc.GetType().InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
                        sc.GetType().InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "云霄电脑管家 v" + AppVersion });
                        sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                    }
                    _cfg.ShortcutVersion = AppVersion;
                    ConfigStore.Save(_cfg);
                }
            }
            catch { }
        }

        // ---------------- Styling Helpers ----------------
        private ScrollViewer MakeScrollPage()
        {
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
        }

        private StackPanel MakePageHeader(string title, string sub)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            TextBlock t = new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.Bold };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            TextBlock s = new TextBlock { Text = sub, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) };
            s.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(t);
            sp.Children.Add(s);
            return sp;
        }

        private Border MakeCard()
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(15, 13, 15, 13),
                Margin = new Thickness(0, 0, 0, 12),
            };
            b.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            return b;
        }

        private Button MakeButton(string text, bool primary, RoutedEventHandler onClick)
        {
            Button b = new Button
            {
                Content = text,
                Template = _cardBtnTpl,
                Padding = new Thickness(13, 7, 13, 7),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
            };
            b.SetResourceReference(Button.BackgroundProperty, "BtnBgBrush");
            b.SetResourceReference(Button.BorderBrushProperty, primary ? "BorderStrongBrush" : "BorderBrush");
            b.SetResourceReference(Button.ForegroundProperty, "TextStrongBrush");
            b.Click += onClick;
            return b;
        }

        private void StyleDarkTextBox(TextBox tb)
        {
            tb.Padding = new Thickness(9, 6, 9, 6);
            tb.FontSize = 12.5;
            tb.BorderThickness = new Thickness(1);
            tb.SetResourceReference(TextBox.BackgroundProperty, "Surface2Brush");
            tb.SetResourceReference(TextBox.ForegroundProperty, "TextStrongBrush");
            tb.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            tb.SetResourceReference(TextBox.CaretBrushProperty, "TextStrongBrush");
        }

        private static ControlTemplate MakeRoundedBtnTemplate(double radius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetBinding(ContentPresenter.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.OpacityProperty, 0.90, "bd"));
            tpl.Triggers.Add(hover);
            Trigger dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            dis.Setters.Add(new Setter(Border.OpacityProperty, 0.45, "bd"));
            tpl.Triggers.Add(dis);
            return tpl;
        }

        private ControlTemplate MakeDarkComboTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(ComboBox));
            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));

            FrameworkElementFactory toggle = new FrameworkElementFactory(typeof(ToggleButton), "tb");
            toggle.SetValue(ToggleButton.FocusableProperty, false);
            toggle.SetValue(ToggleButton.ClickModeProperty, ClickMode.Press);
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding("IsDropDownOpen")
            {
                Mode = System.Windows.Data.BindingMode.TwoWay,
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
            });
            ControlTemplate toggleTpl = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory tbd = new FrameworkElementFactory(typeof(Border));
            tbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            tbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            tbd.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("Surface2Brush"));
            tbd.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
            tbd.SetValue(Border.PaddingProperty, new Thickness(8, 5, 22, 5));
            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.SetValue(TextBlock.TextProperty, "▾");
            arrow.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(TextBlock.MarginProperty, new Thickness(0, 0, -14, 0));
            arrow.SetValue(TextBlock.ForegroundProperty, new DynamicResourceExtension("MutedBrush"));
            tbd.AppendChild(arrow);
            toggleTpl.VisualTree = tbd;
            toggle.SetValue(ToggleButton.TemplateProperty, toggleTpl);
            grid.AppendChild(toggle);

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.IsHitTestVisibleProperty, false);
            content.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("SelectionBoxItem") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            content.SetValue(ContentPresenter.MarginProperty, new Thickness(10, 5, 26, 5));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextStrongBrush"));
            grid.AppendChild(content);

            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup));
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetBinding(Popup.IsOpenProperty, new System.Windows.Data.Binding("IsDropDownOpen") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            FrameworkElementFactory pbd = new FrameworkElementFactory(typeof(Border));
            pbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            pbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            pbd.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
            pbd.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("BorderStrongBrush"));
            pbd.SetBinding(Border.MinWidthProperty, new System.Windows.Data.Binding("ActualWidth") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory items = new FrameworkElementFactory(typeof(StackPanel));
            items.SetValue(StackPanel.IsItemsHostProperty, true);
            pbd.AppendChild(items);
            popup.AppendChild(pbd);
            grid.AppendChild(popup);

            tpl.VisualTree = grid;
            return tpl;
        }

        private void RegisterDarkComboItemStyle()
        {
            Style itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextStrongBrush")));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush")));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 6, 10, 6)));
            Trigger hi = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hi.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SurfaceHoverBrush")));
            hi.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextStrongBrush")));
            itemStyle.Triggers.Add(hi);
            Resources[typeof(ComboBoxItem)] = itemStyle;
        }
    }
}
