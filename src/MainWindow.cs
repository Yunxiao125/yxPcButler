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
using System.Windows.Documents;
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
        public const string AppVersion = "1.1.0";

        private readonly AppConfig _cfg;
        private readonly TelemetryEngine _telemetry;
        private readonly SystemButler _butler;
        private readonly RemoteAndTransfer _remote;
        private readonly LanServer _server;
        private readonly Forms.NotifyIcon _tray;

        private class NavRailItem
        {
            public string Key;
            public Border Root;
            public Border Pill;
            public Border IconCircle;
            public System.Windows.Shapes.Path IconPath;
            public TextBlock Label;
        }

        private readonly Dictionary<string, NavRailItem> _navItems = new Dictionary<string, NavRailItem>();
        private readonly Dictionary<string, UIElement> _pages = new Dictionary<string, UIElement>();
        private string _activePage = "proc";
        private bool _isQuitting;
        private bool _syncingUi;

        private readonly Image _titleLogoImg = new Image();
        private readonly Image _brandImg = new Image();
        private readonly Image _logoPreviewImg = new Image();
        private readonly TextBlock _logoPathText = new TextBlock();
        private readonly TextBlock _titlePortTag = new TextBlock();
        private readonly GlowTextControl _yxWatermark;
        private readonly TextBlock _selfMemText = new TextBlock();
        private readonly TextBlock _toast = new TextBlock();
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
        private Button _restoreTrayBtn;

        // Page 1 (Default): 进程与自启 (proc)
        private readonly RingGaugeControl _pRamRing = new RingGaugeControl(58, 6, 13.5);
        private readonly RingGaugeControl _pCpuRing = new RingGaugeControl(58, 6, 13.5);
        private readonly RingGaugeControl _pDiskRing = new RingGaugeControl(58, 6, 13.5);
        private readonly VerticalCapsuleGauge _pRamCap = new VerticalCapsuleGauge("内存占用", 34, 15.5);
        private readonly VerticalCapsuleGauge _pTempCap = new VerticalCapsuleGauge("临时文件", 34, 15.5);
        private Button _pBoostBtn;
        private Button _segProcBtn;
        private Button _segStartBtn;
        private Button _filterAllBtn;
        private Button _filterAppsBtn;
        private bool _onlyAppsFilter;
        private string _procSubMode = "proc";
        private Grid _procSubPanel;
        private Grid _startSubPanel;
        private readonly TextBox _procSearchBox = new TextBox();
        private readonly ComboBox _procSortBox = new ComboBox();
        private readonly StackPanel _procListPanel = new StackPanel();
        private readonly StackPanel _startupListPanel = new StackPanel();
        private readonly CheckBox _ownAutoStartCheck = new CheckBox();
        private readonly Image _ownLogoImg = new Image();
        private List<ProcessItemDto> _procCache = new List<ProcessItemDto>();
        private readonly TextBlock _procCountHint = new TextBlock();

        // Page 2: 加速与体检 (home)
        private readonly RingGaugeControl _scoreRing = new RingGaugeControl(72, 7.5, 20);
        private readonly VerticalCapsuleGauge _hRamCap = new VerticalCapsuleGauge("内存占用", 34, 15.5);
        private readonly VerticalCapsuleGauge _hTempCap = new VerticalCapsuleGauge("临时文件", 34, 15.5);
        private readonly TextBlock _uptimeText = new TextBlock();
        private readonly StackPanel _issuesPanel = new StackPanel();
        private readonly RingGaugeControl _hCpuRing = new RingGaugeControl(54, 5.5, 12.5);
        private readonly RingGaugeControl _hMemRing = new RingGaugeControl(54, 5.5, 12.5);
        private readonly Polyline _cpuLine = new Polyline();
        private readonly Polygon _cpuArea = new Polygon();
        private readonly Polyline _ramLine = new Polyline();
        private readonly Polygon _ramArea = new Polygon();
        private readonly TextBlock _cpuSubText = new TextBlock();
        private readonly TextBlock _ramSubText = new TextBlock();
        private readonly TextBlock _netDownText = new TextBlock();
        private readonly TextBlock _netUpText = new TextBlock();
        private readonly TextBlock _diskIoText = new TextBlock();
        private readonly UniformGrid _drivesRingPanel = new UniformGrid { Columns = 2 };
        private Run _cardDiskNumRun;
        private Run _cardAppsNumRun;
        private Run _cardStartNumRun;
        private Button _btnHealthScan;
        private Button _btnHealthOpt;

        // Page 3: 存储 / 垃圾与大文件 (clean)
        private readonly RingGaugeControl _junkRing = new RingGaugeControl(62, 6, 12.5);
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

        // Page 4: 手机扫码互联 (connect)
        private readonly Image _qrImg = new Image();
        private readonly ComboBox _ipCombo = new ComboBox();
        private readonly TextBlock _urlText = new TextBlock();
        private readonly TextBlock _pinText = new TextBlock();
        private readonly TextBlock _onlineWsText = new TextBlock();
        private readonly StackPanel _devicesPanel = new StackPanel();
        private readonly StackPanel _activityPanel = new StackPanel();
        private readonly List<string> _activityLog = new List<string>();

        // Page 5: 快传与剪贴板 (files)
        private readonly StackPanel _transferListPanel = new StackPanel();
        private readonly TextBlock _transferDirText = new TextBlock();
        private readonly TextBox _clipBox = new TextBox();
        private readonly StackPanel _clipHistPanel = new StackPanel();

        // Page 6: 外观与设置 (settings)
        private readonly List<Button> _themeBtns = new List<Button>();
        private readonly List<Button> _fontBtns = new List<Button>();
        private readonly List<Button> _colorBtns = new List<Button>();
        private readonly Border _colorSwatch = new Border();
        private readonly TextBlock _colorStatText = new TextBlock();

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
            Width = 424;
            Height = 710;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            PositionAtBottomRight(0);

            ThemeManager.Apply(Resources, _cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _cardBtnTpl = MakeRoundedBtnTemplate(8);
            _darkComboTpl = MakeDarkComboTemplate();
            RegisterThemedStyles();

            SetResourceReference(BackgroundProperty, "BgBaseBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "AppFont");

            _yxWatermark = new GlowTextControl("yx", 15, FontWeights.Bold, 1.15, true, true);
            _yxWatermark.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);

            BuildUi();
            _tray = BuildTray();
            ApplyLogo(_cfg.CustomLogoPath);
            RefreshQrAndNetwork();
            RefreshDevicesList();
            RefreshTransferList();
            RefreshClipboardHistory();
            SyncAppearanceButtons();
            SwitchPage("proc"); // 进程与自启 placed FIRST & active on startup!
            _scoreRing.SetValue(0, "--", "待体检", true);

            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toast.Text = ""; };
            _telemetry.Updated += OnTelemetryUpdated;
            _server.DevicesChanged += () => Dispatcher.BeginInvoke(new Action(RefreshDevicesList));
            _server.WsCountChanged += () => Dispatcher.BeginInvoke(new Action(UpdateWsCountText));
            _remote.ActivityLogged += OnActivityLogged;
            _remote.FilesChanged += () => Dispatcher.BeginInvoke(new Action(RefreshTransferList));
            _remote.ClipboardChanged += (item) => Dispatcher.BeginInvoke(new Action(RefreshClipboardHistory));

            EnsureDesktopShortcutOnUpdate();

            SourceInitialized += (s, e) => PositionAtBottomRight(0);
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
                PositionAtBottomRight(0);
                ApplyTelemetryToUi(_telemetry.Latest);
                PopulateDrivesCombo();
            };
        }

        private void PositionAtBottomRight(double yOffset)
        {
            try
            {
                Rect wa = SystemParameters.WorkArea;
                Left = Math.Max(wa.Left, wa.Right - Width);
                Top = Math.Max(wa.Top, wa.Bottom - Height) + yOffset;
            }
            catch { }
        }

        private void SnapIfNearEdge()
        {
            try
            {
                Rect wa = SystemParameters.WorkArea;
                if (Math.Abs((wa.Right - Width) - Left) < 28) Left = wa.Right - Width;
                if (Math.Abs((wa.Bottom - Height) - Top) < 28) Top = wa.Bottom - Height;
                if (Math.Abs(wa.Left - Left) < 20) Left = wa.Left;
                if (Math.Abs(wa.Top - Top) < 20) Top = wa.Top;
            }
            catch { }
        }

        public void ShowPanel()
        {
            if (_restoreTrayBtn != null)
                _restoreTrayBtn.Visibility = _cfg.TrayHidden ? Visibility.Visible : Visibility.Collapsed;
            bool wasHidden = !IsVisible;
            if (wasHidden) PositionAtBottomRight(12);
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            if (wasHidden)
            {
                int step = 0;
                DispatcherTimer anim = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
                anim.Tick += (s, e) =>
                {
                    step++;
                    double t = Math.Min(1.0, step / 8.0);
                    double ease = 1.0 - (1.0 - t) * (1.0 - t);
                    PositionAtBottomRight((1.0 - ease) * 12.0);
                    if (t >= 1.0) anim.Stop();
                };
                anim.Start();
            }
        }

        public void SwitchToPageExternal(string key)
        {
            if (!string.IsNullOrEmpty(key) && _pages.ContainsKey(key)) SwitchPage(key);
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
            // Outer crisp 1px framed border for borderless flush docking
            Border outerFrame = new Border { BorderThickness = new Thickness(1) };
            outerFrame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            outerFrame.SetResourceReference(Border.BackgroundProperty, "BgBaseBrush");

            Grid shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) }); // Custom sleek titlebar
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ---- Top Custom Title Bar ----
            Border titleBar = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 0, 6, 0),
                Cursor = Cursors.Arrow,
            };
            titleBar.SetResourceReference(Border.BackgroundProperty, "BgBarBrush");
            titleBar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            titleBar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); SnapIfNearEdge(); } catch { }
                }
            };

            DockPanel tbDock = new DockPanel();
            StackPanel winBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button snapBtn = MakeMiniCaptionBtn("贴边", 40, (s, e) => { PositionAtBottomRight(0); ShowToast("已贴合屏幕右下角边缘"); });
            snapBtn.FontSize = 11;
            snapBtn.ToolTip = "吸附到右下角边缘";
            Button minBtn = MakeMiniCaptionBtn("─", 28, (s, e) => WindowState = WindowState.Minimized);
            minBtn.ToolTip = "最小化";
            Button closeBtn = MakeMiniCaptionBtn("✕", 28, (s, e) => { Hide(); Win32.TrimSelfMemory(); });
            closeBtn.ToolTip = "收起到系统托盘";
            winBtns.Children.Add(snapBtn);
            winBtns.Children.Add(minBtn);
            winBtns.Children.Add(closeBtn);
            DockPanel.SetDock(winBtns, Dock.Right);
            tbDock.Children.Add(winBtns);

            StackPanel titleLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _titleLogoImg.Width = 18;
            _titleLogoImg.Height = 18;
            _titleLogoImg.Margin = new Thickness(0, 0, 7, 0);
            RenderOptions.SetBitmapScalingMode(_titleLogoImg, BitmapScalingMode.HighQuality);
            titleLeft.Children.Add(_titleLogoImg);
            TextBlock appName = new TextBlock { Text = "云霄电脑管家", FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            appName.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            titleLeft.Children.Add(appName);
            _titlePortTag.Text = " · :" + _server.Port;
            _titlePortTag.FontSize = 10.5;
            _titlePortTag.VerticalAlignment = VerticalAlignment.Center;
            _titlePortTag.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            titleLeft.Children.Add(_titlePortTag);
            tbDock.Children.Add(titleLeft);
            titleBar.Child = tbDock;
            Grid.SetRow(titleBar, 0);
            shell.Children.Add(titleBar);

            // ---- Main Body: 64px Left Icon Rail + 360px Content ----
            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border sidebar = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(3, 10, 3, 8),
            };
            sidebar.SetResourceReference(Border.BackgroundProperty, "BgBarBrush");
            sidebar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Grid.SetColumn(sidebar, 0);

            Grid sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _brandImg.Width = 36;
            _brandImg.Height = 36;
            _brandImg.Margin = new Thickness(0, 0, 0, 10);
            _brandImg.HorizontalAlignment = HorizontalAlignment.Center;
            _brandImg.ToolTip = "云霄电脑管家 v" + AppVersion;
            RenderOptions.SetBitmapScalingMode(_brandImg, BitmapScalingMode.HighQuality);
            Grid.SetRow(_brandImg, 0);
            sideGrid.Children.Add(_brandImg);

            StackPanel navStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            navStack.Children.Add(MakeRailButton("proc", "进程", "M 3,4.5 C 3,3.7 3.7,3 4.5,3 L 8.5,3 C 9.3,3 10,3.7 10,4.5 L 10,8.5 C 10,9.3 9.3,10 8.5,10 L 4.5,10 C 3.7,10 3,9.3 3,8.5 Z M 3,13.5 C 3,12.7 3.7,12 4.5,12 L 8.5,12 C 9.3,12 10,12.7 10,13.5 L 10,17.5 C 10,18.3 9.3,19 8.5,19 L 4.5,19 C 3.7,19 3,18.3 3,17.5 Z M 12,13.5 C 12,12.7 12.7,12 13.5,12 L 17.5,12 C 18.3,12 19,12.7 19,13.5 L 19,17.5 C 19,18.3 18.3,19 17.5,19 L 13.5,19 C 12.7,19 12,18.3 12,17.5 Z M 15.5,2.2 L 19.8,6.5 L 15.5,10.8 L 11.2,6.5 Z"));
            navStack.Children.Add(MakeRailButton("home", "加速", "M 12.5,2.5 L 5.5,12.5 L 11,12.5 L 9.5,19.5 L 16.5,9.5 L 11,9.5 Z"));
            navStack.Children.Add(MakeRailButton("clean", "存储", "M 10,4.5 A 7,7 0 1 0 17.5,12 L 10,12 Z M 12.4,2.5 L 12.4,9.6 L 19.5,9.6 A 7.1,7.1 0 0 0 12.4,2.5 Z"));
            navStack.Children.Add(MakeRailButton("connect", "互联", "M 6.5,2.5 L 15.5,2.5 C 16.3,2.5 17,3.2 17,4 L 17,18 C 17,18.8 16.3,19.5 15.5,19.5 L 6.5,19.5 C 5.7,19.5 5,18.8 5,18 L 5,4 C 5,3.2 5.7,2.5 6.5,2.5 Z M 9.5,16.5 L 12.5,16.5"));
            navStack.Children.Add(MakeRailButton("files", "快传", "M 4,8 L 17,8 M 13.5,4.5 L 17.5,8 L 13.5,11.5 M 18,14.5 L 5,14.5 M 8.5,11 L 4.5,14.5 L 8.5,18"));
            navStack.Children.Add(MakeRailButton("settings", "外观", "M 4,6 L 18,6 M 4,11.5 L 18,11.5 M 4,17 L 18,17 M 8,4 L 8,8 M 14.5,9.5 L 14.5,13.5 M 10,15 L 10,19"));
            Grid.SetRow(navStack, 1);
            sideGrid.Children.Add(navStack);

            StackPanel foot = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            foot.Children.Add(_yxWatermark);
            _selfMemText.Text = "--M";
            _selfMemText.FontSize = 9.5;
            _selfMemText.HorizontalAlignment = HorizontalAlignment.Center;
            _selfMemText.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            foot.Children.Add(_selfMemText);
            Grid.SetRow(foot, 2);
            sideGrid.Children.Add(foot);

            sidebar.Child = sideGrid;
            body.Children.Add(sidebar);

            // Right Content Area
            Grid rightArea = new Grid();
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(rightArea, 1);

            Grid pageHost = new Grid { Margin = new Thickness(10, 10, 8, 6) };
            BuildPageProc();
            BuildPageHome();
            BuildPageClean();
            BuildPageConnect();
            BuildPageFiles();
            BuildPageSettings();
            foreach (KeyValuePair<string, UIElement> kv in _pages) pageHost.Children.Add(kv.Value);
            Grid.SetRow(pageHost, 0);
            rightArea.Children.Add(pageHost);

            Border statusBar = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 5, 10, 5),
            };
            statusBar.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            statusBar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            DockPanel sbDock = new DockPanel();
            _restoreTrayBtn = MakeButton("恢复托盘", false, (s, e) => SetTrayHidden(false));
            _restoreTrayBtn.Margin = new Thickness(6, 0, 0, 0);
            _restoreTrayBtn.Padding = new Thickness(7, 2, 7, 2);
            _restoreTrayBtn.FontSize = 10.5;
            _restoreTrayBtn.Visibility = _cfg.TrayHidden ? Visibility.Visible : Visibility.Collapsed;
            DockPanel.SetDock(_restoreTrayBtn, Dock.Right);
            sbDock.Children.Add(_restoreTrayBtn);

            _toast.FontSize = 11;
            _toast.VerticalAlignment = VerticalAlignment.Center;
            _toast.TextTrimming = TextTrimming.CharacterEllipsis;
            _toast.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            sbDock.Children.Add(_toast);
            statusBar.Child = sbDock;
            Grid.SetRow(statusBar, 1);
            rightArea.Children.Add(statusBar);

            body.Children.Add(rightArea);
            Grid.SetRow(body, 1);
            shell.Children.Add(body);

            outerFrame.Child = shell;
            Content = outerFrame;
        }

        private Button MakeMiniCaptionBtn(string label, double width, RoutedEventHandler onClick)
        {
            Button b = new Button
            {
                Content = label,
                Width = width,
                Height = 24,
                Margin = new Thickness(2, 0, 0, 0),
                FontSize = 11.5,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Template = _cardBtnTpl,
            };
            b.SetResourceReference(Button.ForegroundProperty, "MutedBrush");
            b.MouseEnter += (s, e) => { b.SetResourceReference(Button.BackgroundProperty, "SurfaceHoverBrush"); b.SetResourceReference(Button.ForegroundProperty, "TextStrongBrush"); };
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; b.SetResourceReference(Button.ForegroundProperty, "MutedBrush"); };
            b.Click += onClick;
            return b;
        }

        private Border MakeRailButton(string key, string label, string pathData)
        {
            Border itemRoot = new Border
            {
                Width = 56,
                Height = 56,
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
            };

            Grid g = new Grid();
            Border leftPill = new Border
            {
                Width = 3,
                Height = 20,
                CornerRadius = new CornerRadius(1.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1, 0, 0, 0),
                Visibility = Visibility.Collapsed,
            };
            leftPill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            g.Children.Add(leftPill);

            StackPanel sp = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Border circle = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = Brushes.Transparent,
            };
            System.Windows.Shapes.Path ico = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Width = 16.5,
                Height = 16.5,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.75,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            ico.SetResourceReference(Shape.StrokeProperty, "TextBrush");
            circle.Child = ico;
            sp.Children.Add(circle);

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(lbl);
            g.Children.Add(sp);
            itemRoot.Child = g;

            itemRoot.MouseEnter += (s, e) =>
            {
                if (_activePage != key) itemRoot.SetResourceReference(Border.BackgroundProperty, "SurfaceHoverBrush");
            };
            itemRoot.MouseLeave += (s, e) =>
            {
                if (_activePage != key) itemRoot.Background = Brushes.Transparent;
            };
            itemRoot.MouseLeftButtonUp += (s, e) => SwitchPage(key);

            _navItems[key] = new NavRailItem
            {
                Key = key,
                Root = itemRoot,
                Pill = leftPill,
                IconCircle = circle,
                IconPath = ico,
                Label = lbl,
            };
            return itemRoot;
        }

        private void SwitchPage(string key)
        {
            _activePage = key;
            foreach (KeyValuePair<string, UIElement> kv in _pages)
                kv.Value.Visibility = (kv.Key == key) ? Visibility.Visible : Visibility.Collapsed;
            foreach (KeyValuePair<string, NavRailItem> kv in _navItems)
            {
                bool active = (kv.Key == key);
                NavRailItem it = kv.Value;
                it.Pill.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                if (active)
                {
                    it.Root.SetResourceReference(Border.BackgroundProperty, "SurfaceHoverBrush");
                    it.IconCircle.SetResourceReference(Border.BackgroundProperty, "PrimaryBgBrush");
                    it.IconPath.SetResourceReference(Shape.StrokeProperty, "PrimaryFgBrush");
                    it.Label.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                    it.Label.FontWeight = FontWeights.Bold;
                }
                else
                {
                    it.Root.Background = Brushes.Transparent;
                    it.IconCircle.Background = Brushes.Transparent;
                    it.IconPath.SetResourceReference(Shape.StrokeProperty, "TextBrush");
                    it.Label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                    it.Label.FontWeight = FontWeights.Normal;
                }
            }

            if (key == "proc") { RefreshProcesses(); RefreshStartupItems(); }
            if (key == "clean") { if (_junkChecks.Count == 0) RunJunkScan(); PopulateDrivesCombo(); }
            if (key == "connect") { RefreshQrAndNetwork(); RefreshDevicesList(); }
            if (key == "files") { RefreshTransferList(); RefreshClipboardHistory(); }
        }

        // ---- PAGE 1 (FIRST & DEFAULT): 进程与自启 ----
        private void BuildPageProc()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border hero = MakeCard();
            hero.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            hero.Padding = new Thickness(12, 10, 12, 10);
            StackPanel hs = new StackPanel();

            // Row 1: 3 Circular Donut Rings (内存 / CPU / 系统盘)
            UniformGrid ringsRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 8) };
            ringsRow.Children.Add(WrapRingWithCaption(_pRamRing, "内存"));
            ringsRow.Children.Add(WrapRingWithCaption(_pCpuRing, "CPU"));
            ringsRow.Children.Add(WrapRingWithCaption(_pDiskRing, "系统盘"));
            hs.Children.Add(ringsRow);

            // Row 2: 2 Vertical Capsule Bars (Screenshot 2 style!)
            UniformGrid capsRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 9) };
            _pRamCap.HorizontalAlignment = HorizontalAlignment.Center;
            _pTempCap.HorizontalAlignment = HorizontalAlignment.Center;
            capsRow.Children.Add(_pRamCap);
            capsRow.Children.Add(_pTempCap);
            hs.Children.Add(capsRow);

            // Row 3: Full-width solid blue-green "立即加速" button
            _pBoostBtn = MakePrimaryButton("立即加速", (s, e) => RunQuickOptimize());
            _pBoostBtn.Height = 35;
            _pBoostBtn.FontSize = 14;
            _pBoostBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            hs.Children.Add(_pBoostBtn);
            hero.Child = hs;
            Grid.SetRow(hero, 0);
            g.Children.Add(hero);

            // Segmented Switcher
            Border segWrap = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(3),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8),
            };
            segWrap.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            segWrap.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Grid segGrid = new Grid();
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _segProcBtn = MakeButton("应用进程", false, (s, e) => SwitchProcSub("proc"));
            _segProcBtn.Padding = new Thickness(6, 5, 6, 5);
            _segProcBtn.FontSize = 12;
            _segStartBtn = MakeButton("开机自启", false, (s, e) => SwitchProcSub("start"));
            _segStartBtn.Padding = new Thickness(6, 5, 6, 5);
            _segStartBtn.FontSize = 12;
            Grid.SetColumn(_segProcBtn, 0);
            Grid.SetColumn(_segStartBtn, 1);
            segGrid.Children.Add(_segProcBtn);
            segGrid.Children.Add(_segStartBtn);
            segWrap.Child = segGrid;
            Grid.SetRow(segWrap, 1);
            g.Children.Add(segWrap);

            Grid subHost = new Grid();
            _procSubPanel = BuildProcSubPanel();
            _startSubPanel = BuildStartSubPanel();
            subHost.Children.Add(_procSubPanel);
            subHost.Children.Add(_startSubPanel);
            Grid.SetRow(subHost, 2);
            g.Children.Add(subHost);

            SwitchProcSub("proc");
            _pages["proc"] = g;
        }

        private StackPanel WrapRingWithCaption(RingGaugeControl ring, string caption)
        {
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(ring);
            TextBlock cap = new TextBlock { Text = caption, FontSize = 10.8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            cap.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(cap);
            return sp;
        }

        private Grid BuildProcSubPanel()
        {
            Border card = MakeCard();
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(9, 8, 9, 8);
            Grid pg = new Grid();
            pg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button rf = MakeButton("↻", false, (s, e) => RefreshProcesses());
            rf.Padding = new Thickness(7, 3, 7, 3);
            rf.FontSize = 12;
            rf.ToolTip = "刷新进程列表";
            DockPanel.SetDock(rf, Dock.Right);
            top.Children.Add(rf);

            _procSortBox.Template = _darkComboTpl;
            _procSortBox.Width = 74;
            _procSortBox.FontSize = 11.2;
            _procSortBox.Margin = new Thickness(0, 0, 4, 0);
            _procSortBox.Items.Add("按内存");
            _procSortBox.Items.Add("按CPU");
            _procSortBox.SelectedIndex = 0;
            _procSortBox.SelectionChanged += (s, e) => RenderProcesses();
            DockPanel.SetDock(_procSortBox, Dock.Right);
            top.Children.Add(_procSortBox);

            _filterAppsBtn = MakeButton("应用", false, (s, e) => { _onlyAppsFilter = true; SyncProcFilterBtns(); RenderProcesses(); });
            _filterAppsBtn.Padding = new Thickness(6, 3, 6, 3);
            _filterAppsBtn.FontSize = 11;
            _filterAppsBtn.Margin = new Thickness(0, 0, 3, 0);
            DockPanel.SetDock(_filterAppsBtn, Dock.Right);
            top.Children.Add(_filterAppsBtn);

            _filterAllBtn = MakeButton("全部", true, (s, e) => { _onlyAppsFilter = false; SyncProcFilterBtns(); RenderProcesses(); });
            _filterAllBtn.Padding = new Thickness(6, 3, 6, 3);
            _filterAllBtn.FontSize = 11;
            _filterAllBtn.Margin = new Thickness(0, 0, 3, 0);
            DockPanel.SetDock(_filterAllBtn, Dock.Right);
            top.Children.Add(_filterAllBtn);

            StyleDarkTextBox(_procSearchBox);
            _procSearchBox.Margin = new Thickness(0, 0, 4, 0);
            _procSearchBox.Padding = new Thickness(6, 3, 6, 3);
            _procSearchBox.FontSize = 11.5;
            _procSearchBox.ToolTip = "搜索进程";
            _procSearchBox.TextChanged += (s, e) => RenderProcesses();
            top.Children.Add(_procSearchBox);
            Grid.SetRow(top, 0);
            pg.Children.Add(top);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _procListPanel.Children.Add(new TextBlock { Text = "正在加载进程与应用图标…", Margin = new Thickness(6, 8, 6, 8), FontSize = 11.5 });
            sv.Content = _procListPanel;
            Grid.SetRow(sv, 1);
            pg.Children.Add(sv);
            card.Child = pg;

            Grid wrap = new Grid();
            wrap.Children.Add(card);
            return wrap;
        }

        private Grid BuildStartSubPanel()
        {
            Border card = MakeCard();
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(9, 8, 9, 8);
            Grid sg = new Grid();
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button rf = MakeButton("↻", false, (s, e) => RefreshStartupItems());
            rf.Padding = new Thickness(7, 3, 7, 3);
            rf.FontSize = 12;
            DockPanel.SetDock(rf, Dock.Right);
            top.Children.Add(rf);
            _procCountHint.Text = "用户级自启支持一键无损启停";
            _procCountHint.FontSize = 11.5;
            _procCountHint.VerticalAlignment = VerticalAlignment.Center;
            _procCountHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            top.Children.Add(_procCountHint);
            Grid.SetRow(top, 0);
            sg.Children.Add(top);

            Border ownCard = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
            };
            ownCard.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            ownCard.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            DockPanel ownRow = new DockPanel();
            _ownLogoImg.Width = 24;
            _ownLogoImg.Height = 24;
            _ownLogoImg.Margin = new Thickness(0, 0, 8, 0);
            RenderOptions.SetBitmapScalingMode(_ownLogoImg, BitmapScalingMode.HighQuality);
            DockPanel.SetDock(_ownLogoImg, Dock.Left);
            ownRow.Children.Add(_ownLogoImg);
            _ownAutoStartCheck.Content = "开机自动启动云霄电脑管家";
            _ownAutoStartCheck.IsChecked = _butler.GetOwnAutostart();
            _ownAutoStartCheck.FontSize = 12;
            _ownAutoStartCheck.VerticalAlignment = VerticalAlignment.Center;
            _ownAutoStartCheck.SetResourceReference(CheckBox.ForegroundProperty, "TextStrongBrush");
            _ownAutoStartCheck.Checked += (s, e) => { _butler.SetOwnAutostart(true); _cfg.Autostart = true; ConfigStore.Save(_cfg); ShowToast("已开启管家开机自启"); };
            _ownAutoStartCheck.Unchecked += (s, e) => { _butler.SetOwnAutostart(false); _cfg.Autostart = false; ConfigStore.Save(_cfg); ShowToast("已关闭管家开机自启"); };
            ownRow.Children.Add(_ownAutoStartCheck);
            ownCard.Child = ownRow;
            Grid.SetRow(ownCard, 1);
            sg.Children.Add(ownCard);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sv.Content = _startupListPanel;
            Grid.SetRow(sv, 2);
            sg.Children.Add(sv);
            card.Child = sg;

            Grid wrap = new Grid();
            wrap.Children.Add(card);
            return wrap;
        }

        private void SwitchProcSub(string sub)
        {
            _procSubMode = sub;
            _procSubPanel.Visibility = (sub == "proc") ? Visibility.Visible : Visibility.Collapsed;
            _startSubPanel.Visibility = (sub == "start") ? Visibility.Visible : Visibility.Collapsed;
            if (sub == "proc")
            {
                _segProcBtn.SetResourceReference(Button.BackgroundProperty, "SurfaceBrush");
                _segProcBtn.SetResourceReference(Button.BorderBrushProperty, "BorderStrongBrush");
                _segProcBtn.SetResourceReference(Button.ForegroundProperty, "AccentBrush");
                _segStartBtn.Background = Brushes.Transparent;
                _segStartBtn.BorderBrush = Brushes.Transparent;
                _segStartBtn.SetResourceReference(Button.ForegroundProperty, "MutedBrush");
            }
            else
            {
                _segStartBtn.SetResourceReference(Button.BackgroundProperty, "SurfaceBrush");
                _segStartBtn.SetResourceReference(Button.BorderBrushProperty, "BorderStrongBrush");
                _segStartBtn.SetResourceReference(Button.ForegroundProperty, "AccentBrush");
                _segProcBtn.Background = Brushes.Transparent;
                _segProcBtn.BorderBrush = Brushes.Transparent;
                _segProcBtn.SetResourceReference(Button.ForegroundProperty, "MutedBrush");
            }
        }

        private void SyncProcFilterBtns()
        {
            _filterAllBtn.SetResourceReference(Button.BorderBrushProperty, !_onlyAppsFilter ? "BorderStrongBrush" : "BorderBrush");
            _filterAppsBtn.SetResourceReference(Button.BorderBrushProperty, _onlyAppsFilter ? "BorderStrongBrush" : "BorderBrush");
        }

        private void RefreshProcesses()
        {
            Task.Factory.StartNew(() => _butler.GetProcesses(), TaskCreationOptions.LongRunning).ContinueWith(t =>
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
            List<ProcessItemDto> items = _procCache.Where(p =>
                (!_onlyAppsFilter || p.Category == "应用") &&
                (string.IsNullOrEmpty(kw) || (p.Name + " " + p.Title).ToLowerInvariant().Contains(kw))
            ).ToList();

            double maxMem = 128.0;
            for (int i = 0; i < items.Count; i++) if (items[i].MemMB > maxMem) maxMem = items[i].MemMB;

            if (byCpu) items.Sort((a, b) => b.CpuPercent.CompareTo(a.CpuPercent));
            else items.Sort((a, b) => b.MemMB.CompareTo(a.MemMB));

            int appCnt = 0;
            for (int i = 0; i < _procCache.Count; i++) if (_procCache[i].Category == "应用") appCnt++;
            _segProcBtn.Content = string.Format("应用进程 ({0}/{1})", appCnt, _procCache.Count);
            if (_cardAppsNumRun != null) _cardAppsNumRun.Text = appCnt.ToString();

            _procListPanel.Children.Clear();
            int show = Math.Min(65, items.Count);
            for (int i = 0; i < show; i++)
            {
                ProcessItemDto p = items[i];
                int capturedPid = p.Pid;
                string capturedName = p.Name;

                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 6, 4, 6) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();

                Image appIcon = new Image
                {
                    Width = 26,
                    Height = 26,
                    Source = IconCache.GetBitmapSource(p.IconKey),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                RenderOptions.SetBitmapScalingMode(appIcon, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(appIcon, Dock.Left);
                dp.Children.Add(appIcon);

                if (p.Protected)
                {
                    Border badge = new Border
                    {
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(5, 2, 5, 2),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(5, 0, 0, 0),
                    };
                    badge.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                    TextBlock tag = new TextBlock { Text = "保护", FontSize = 10 };
                    tag.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                    badge.Child = tag;
                    DockPanel.SetDock(badge, Dock.Right);
                    dp.Children.Add(badge);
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
                    kb.Padding = new Thickness(7, 2, 7, 2);
                    kb.FontSize = 10.8;
                    kb.Margin = new Thickness(5, 0, 0, 0);
                    kb.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(kb, Dock.Right);
                    dp.Children.Add(kb);
                }

                StackPanel memBox = new StackPanel { Width = 58, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0) };
                TextBlock memTxt = new TextBlock { Text = p.MemMB.ToString("F0") + "M", FontSize = 11.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right };
                memTxt.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                memBox.Children.Add(memTxt);
                Border barTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 0, 0) };
                barTrack.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                Border barFill = new Border
                {
                    Height = 4,
                    CornerRadius = new CornerRadius(2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = Math.Max(4, 58.0 * Math.Min(1.0, p.MemMB / maxMem)),
                };
                barFill.SetResourceReference(Border.BackgroundProperty, p.MemMB > 500 ? "WarnBrush" : "CapsuleFillBrush");
                barTrack.Child = barFill;
                memBox.Children.Add(barTrack);
                DockPanel.SetDock(memBox, Dock.Right);
                dp.Children.Add(memBox);

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock title = new TextBlock
                {
                    Text = string.IsNullOrEmpty(p.Title) ? p.Name : p.Title,
                    FontSize = 12.2,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                info.Children.Add(title);
                TextBlock sub = new TextBlock
                {
                    Text = string.Format("{0} · CPU {1:F1}%", p.Name, p.CpuPercent),
                    FontSize = 10,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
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
            int enCnt = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].Enabled) enCnt++;
            _segStartBtn.Content = string.Format("开机自启 ({0}/{1})", enCnt, items.Count);
            if (_cardStartNumRun != null) _cardStartNumRun.Text = enCnt.ToString();

            _startupListPanel.Children.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                StartupItemDto it = items[i];
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 6, 4, 6) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();

                Image appIcon = new Image
                {
                    Width = 26,
                    Height = 26,
                    Source = IconCache.GetBitmapSource(it.IconKey),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                RenderOptions.SetBitmapScalingMode(appIcon, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(appIcon, Dock.Left);
                dp.Children.Add(appIcon);

                if (it.ReadOnly)
                {
                    Border roBadge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 2, 5, 2), VerticalAlignment = VerticalAlignment.Center };
                    roBadge.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                    TextBlock ro = new TextBlock { Text = "系统", FontSize = 10 };
                    ro.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                    roBadge.Child = ro;
                    DockPanel.SetDock(roBadge, Dock.Right);
                    dp.Children.Add(roBadge);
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
                        _telemetry.TriggerMetaRefresh();
                    });
                    tb.Padding = new Thickness(7, 2, 7, 2);
                    tb.FontSize = 10.8;
                    tb.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(tb, Dock.Right);
                    dp.Children.Add(tb);
                }

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock title = new TextBlock { Text = it.Name, FontSize = 12.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, it.Enabled ? "TextStrongBrush" : "DimBrush");
                info.Children.Add(title);
                TextBlock sub = new TextBlock { Text = (it.Enabled ? "已启用 · " : "已禁用 · ") + it.Source, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                info.Children.Add(sub);
                dp.Children.Add(info);
                row.Child = dp;
                _startupListPanel.Children.Add(row);
            }
        }

        // ---- PAGE 2: 加速与体检 (Modeled After Screenshot 3!) ----
        private void BuildPageHome()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();

            Border hero = MakeCard();
            hero.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            hero.Padding = new Thickness(12, 11, 12, 11);
            StackPanel hs = new StackPanel();

            DockPanel headRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(_scoreRing, Dock.Right);
            headRow.Children.Add(_scoreRing);
            StackPanel hTitles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock bigTitle = new TextBlock { Text = "一键加速，飞速如新", FontSize = 18.5, FontWeight = FontWeights.Bold };
            bigTitle.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            _uptimeText.Text = "运行时间: --";
            _uptimeText.FontSize = 10.5;
            _uptimeText.Margin = new Thickness(0, 2, 0, 0);
            _uptimeText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            hTitles.Children.Add(bigTitle);
            hTitles.Children.Add(_uptimeText);
            headRow.Children.Add(hTitles);
            hs.Children.Add(headRow);

            UniformGrid capsRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 9) };
            _hRamCap.HorizontalAlignment = HorizontalAlignment.Center;
            _hTempCap.HorizontalAlignment = HorizontalAlignment.Center;
            capsRow.Children.Add(_hRamCap);
            capsRow.Children.Add(_hTempCap);
            hs.Children.Add(capsRow);

            UniformGrid btnRow = new UniformGrid { Columns = 2 };
            _btnHealthOpt = MakePrimaryButton("一键加速", (s, e) => RunQuickOptimize());
            _btnHealthOpt.Margin = new Thickness(0, 0, 4, 0);
            _btnHealthScan = MakeButton("全面体检", false, (s, e) => RunHealthScan());
            _btnHealthScan.Margin = new Thickness(4, 0, 0, 0);
            btnRow.Children.Add(_btnHealthOpt);
            btnRow.Children.Add(_btnHealthScan);
            hs.Children.Add(btnRow);

            _issuesPanel.Margin = new Thickness(0, 6, 0, 0);
            hs.Children.Add(_issuesPanel);
            hero.Child = hs;
            sp.Children.Add(hero);

            // Screenshot-3-style clickable white entry cards
            sp.Children.Add(MakeEntryCard(
                "M 3,5 L 19,5 L 19,16 L 3,16 Z M 7,19 L 15,19 M 11,16 L 11,19 M 6,11 L 9,11 L 10.5,8 L 12.5,13.5 L 14,11 L 16,11",
                "全面体检",
                new Inline[] { new Run("全面检测内存、垃圾、磁盘与自启") },
                () => RunHealthScan()));

            _cardDiskNumRun = new Run("-- GB") { FontWeight = FontWeights.Bold };
            _cardDiskNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard(
                "M 3,8 L 19,8 L 19,16 C 19,17 18,17.5 17,17.5 L 5,17.5 C 4,17.5 3,17 3,16 Z M 6.5,12.8 L 8,12.8 M 10.5,12.8 L 11,12.8",
                "系统存储空间管理",
                new Inline[] { new Run("系统盘可用空间: "), _cardDiskNumRun },
                () => SwitchPage("clean")));

            _cardAppsNumRun = new Run("--") { FontWeight = FontWeights.Bold };
            _cardAppsNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard(
                "M 3,4 L 18,4 L 18,17 L 3,17 Z M 3,8 L 18,8 M 8,11 L 8,14 M 12,11 L 15,11",
                "应用进程管理",
                new Inline[] { new Run("当前有 "), _cardAppsNumRun, new Run(" 个应用进行中") },
                () => { SwitchPage("proc"); SwitchProcSub("proc"); _onlyAppsFilter = true; SyncProcFilterBtns(); RenderProcesses(); }));

            _cardStartNumRun = new Run("--") { FontWeight = FontWeights.Bold };
            _cardStartNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard(
                "M 11,3 L 11,10.5 M 6.5,5.5 A 6.5,6.5 0 1 0 15.5,5.5",
                "开机启动项管理",
                new Inline[] { new Run("当前已启用 "), _cardStartNumRun, new Run(" 项开机自启") },
                () => { SwitchPage("proc"); SwitchProcSub("start"); }));

            // Stacked wide Ring + Area Waveform cards (crisp at 340px width!)
            sp.Children.Add(MakeRingChartCard("CPU 实时曲线", _hCpuRing, _cpuSubText, _cpuLine, _cpuArea));
            sp.Children.Add(MakeRingChartCard("内存实时曲线", _hMemRing, _ramSubText, _ramLine, _ramArea));

            Border ioCard = MakeCard();
            UniformGrid ug = new UniformGrid { Columns = 3 };
            ug.Children.Add(MakeMiniStat("网络 ↓", _netDownText));
            ug.Children.Add(MakeMiniStat("网络 ↑", _netUpText));
            ug.Children.Add(MakeMiniStat("磁盘 R/W", _diskIoText));
            ioCard.Child = ug;
            sp.Children.Add(ioCard);

            Border drvCard = MakeCard();
            StackPanel ds = new StackPanel();
            TextBlock dt = new TextBlock { Text = "磁盘分区圆环", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
            dt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ds.Children.Add(dt);
            ds.Children.Add(_drivesRingPanel);
            drvCard.Child = ds;
            sp.Children.Add(drvCard);

            sv.Content = sp;
            _pages["home"] = sv;
        }

        private Border MakeEntryCard(string iconData, string title, Inline[] subtitleInlines, Action onClick)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 10, 11, 10),
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
            };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            card.MouseEnter += (s, e) => card.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            card.MouseLeave += (s, e) => card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            card.MouseLeftButtonUp += (s, e) => { if (onClick != null) onClick(); };

            DockPanel dp = new DockPanel();
            Border iconBox = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            iconBox.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(iconData),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            p.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            iconBox.Child = p;
            DockPanel.SetDock(iconBox, Dock.Left);
            dp.Children.Add(iconBox);

            TextBlock chev = new TextBlock { Text = "›", FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, -2, 1, 0) };
            chev.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            DockPanel.SetDock(chev, Dock.Right);
            dp.Children.Add(chev);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock t = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Bold };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            texts.Children.Add(t);
            TextBlock sub = new TextBlock { FontSize = 11, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            for (int i = 0; i < subtitleInlines.Length; i++) sub.Inlines.Add(subtitleInlines[i]);
            texts.Children.Add(sub);
            dp.Children.Add(texts);

            card.Child = dp;
            return card;
        }

        private Border MakeRingChartCard(string title, RingGaugeControl ring, TextBlock subTxt, Polyline line, Polygon area)
        {
            Border b = MakeCard();
            b.Padding = new Thickness(11, 9, 11, 9);
            StackPanel sp = new StackPanel();
            TextBlock t = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            sp.Children.Add(t);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid.SetColumn(ring, 0); body.Children.Add(ring);
            Border box = new Border
            {
                Height = 52,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
            };
            box.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            box.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            area.Opacity = 0.22;
            area.SetResourceReference(Shape.FillProperty, "AccentBrush");
            line.StrokeThickness = 1.8;
            line.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            Canvas cv = new Canvas();
            cv.Children.Add(area);
            cv.Children.Add(line);
            box.Child = cv;
            Grid.SetColumn(box, 2); body.Children.Add(box);
            sp.Children.Add(body);

            subTxt.Text = "--";
            subTxt.FontSize = 10.2;
            subTxt.Margin = new Thickness(0, 4, 0, 0);
            subTxt.TextTrimming = TextTrimming.CharacterEllipsis;
            subTxt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(subTxt);
            b.Child = sp;
            return b;
        }

        private StackPanel MakeMiniStat(string label, TextBlock valTxt)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(2, 1, 2, 1) };
            TextBlock l = new TextBlock { Text = label, FontSize = 10.5 };
            l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            valTxt.Text = "0 B/s";
            valTxt.FontSize = 12.2;
            valTxt.FontWeight = FontWeights.Bold;
            valTxt.Margin = new Thickness(0, 2, 0, 0);
            valTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            sp.Children.Add(l);
            sp.Children.Add(valTxt);
            return sp;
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
            string ramShort = string.Format("{0:F0}%", d.RamPercent);
            string ramDetail = string.Format("{0:F1}/{1:F0}G", d.RamUsedBytes / 1073741824.0, d.RamTotalBytes / 1073741824.0);
            _pRamRing.SetValue(d.RamPercent, ramShort, ramDetail, false);
            _pCpuRing.SetValue(d.CpuPercent, string.Format("{0:F0}%", d.CpuPercent), d.CpuCores + "核", false);
            _pRamCap.SetValue(d.RamPercent, ramShort, "内存");

            double tempPct = Math.Min(100, (d.TempJunkBytes / (2.0 * 1073741824.0)) * 100.0);
            string tempStr = FormatUtil.Bytes(d.TempJunkBytes);
            _pTempCap.SetValue(tempPct, tempStr, "临时文件");
            _hRamCap.SetValue(d.RamPercent, ramShort, "内存占用");
            _hTempCap.SetValue(tempPct, tempStr, "临时文件");

            _hCpuRing.SetValue(d.CpuPercent, string.Format("{0:F0}%", d.CpuPercent), "", false);
            _hMemRing.SetValue(d.RamPercent, ramShort, "", false);
            _cpuSubText.Text = d.CpuCores + " 核 · " + d.CpuName;
            _ramSubText.Text = FormatUtil.Bytes((long)d.RamUsedBytes) + " / " + FormatUtil.Bytes((long)d.RamTotalBytes);

            _netDownText.Text = FormatUtil.Speed(d.NetDownBytesPerSec);
            _netUpText.Text = FormatUtil.Speed(d.NetUpBytesPerSec);
            _diskIoText.Text = FormatUtil.Speed(d.DiskReadBytesPerSec);
            _uptimeText.Text = "运行时间: " + FormatUtil.Uptime(d.UptimeSeconds) + (d.HasBattery ? (" · 电池 " + d.BatteryPercent + "%") : "");
            _selfMemText.Text = (d.SelfMemBytes / 1048576.0).ToString("F0") + "M";

            if (_cardAppsNumRun != null && d.RunningAppCount > 0) _cardAppsNumRun.Text = d.RunningAppCount.ToString();
            if (_cardStartNumRun != null && d.TotalStartupCount > 0) _cardStartNumRun.Text = d.EnabledStartupCount.ToString();

            DriveInfoDto sysDrive = null;
            for (int i = 0; i < d.Drives.Count; i++)
            {
                if (d.Drives[i].Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)) { sysDrive = d.Drives[i]; break; }
            }
            if (sysDrive == null && d.Drives.Count > 0) sysDrive = d.Drives[0];
            if (sysDrive != null)
            {
                _pDiskRing.SetValue(sysDrive.UsedPercent, string.Format("{0:F0}%", sysDrive.UsedPercent), FormatUtil.Bytes(sysDrive.FreeBytes), false);
                if (_cardDiskNumRun != null) _cardDiskNumRun.Text = FormatUtil.Bytes(sysDrive.FreeBytes);
            }

            UpdateAreaChart(_cpuLine, _cpuArea, d.CpuHistory);
            UpdateAreaChart(_ramLine, _ramArea, d.RamHistory);

            _drivesRingPanel.Children.Clear();
            for (int i = 0; i < d.Drives.Count; i++)
            {
                DriveInfoDto drv = d.Drives[i];
                Border dc = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 6, 7, 6),
                    Margin = new Thickness(0, 0, 6, 6),
                };
                dc.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                dc.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                StackPanel ds = new StackPanel { Orientation = Orientation.Horizontal };
                RingGaugeControl dr = new RingGaugeControl(44, 5, 10.5);
                dr.SetValue(drv.UsedPercent, string.Format("{0:F0}%", drv.UsedPercent), "", false);
                ds.Children.Add(dr);
                StackPanel di = new StackPanel { Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                TextBlock dn = new TextBlock { Text = drv.Name.TrimEnd('\\'), FontSize = 12.5, FontWeight = FontWeights.Bold };
                dn.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                TextBlock df = new TextBlock { Text = "余 " + FormatUtil.Bytes(drv.FreeBytes), FontSize = 10 };
                df.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                di.Children.Add(dn); di.Children.Add(df);
                ds.Children.Add(di);
                dc.Child = ds;
                _drivesRingPanel.Children.Add(dc);
            }
        }

        private void UpdateAreaChart(Polyline line, Polygon area, double[] data)
        {
            if (data == null || data.Length < 2) return;
            double w = 230;
            FrameworkElement parent = line.Parent as FrameworkElement;
            if (parent != null && parent.ActualWidth > 30) w = parent.ActualWidth;
            double h = 50;
            PointCollection pts = new PointCollection(data.Length);
            PointCollection apts = new PointCollection(data.Length + 2);
            apts.Add(new Point(0, h));
            for (int i = 0; i < data.Length; i++)
            {
                double x = (i * w) / (data.Length - 1);
                double y = h - 4 - (Math.Max(0, Math.Min(100, data[i])) / 100.0) * (h - 8);
                Point pt = new Point(x, y);
                pts.Add(pt);
                apts.Add(pt);
            }
            apts.Add(new Point(w, h));
            line.Points = pts;
            area.Points = apts;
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
                        ShowToast("体检完成：" + t.Result.Score + " 分 (" + t.Result.Grade + ")");
                    }
                }));
            });
        }

        private void RunQuickOptimize()
        {
            _pBoostBtn.IsEnabled = false;
            _btnHealthOpt.IsEnabled = false;
            ShowToast("正在释放空闲内存并清理过期临时文件…");
            Task.Factory.StartNew(() =>
            {
                JunkCleanResultDto c = _butler.CleanJunkAsync(new string[] { "temp" }).Result;
                long freed = Win32.OptimizeSystemMemory();
                _telemetry.TriggerMetaRefresh();
                HealthReportDto r = _telemetry.RunHealthCheckAsync(_butler).Result;
                return Tuple.Create(c.FreedBytes, freed, r);
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _pBoostBtn.IsEnabled = true;
                    _btnHealthOpt.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        RenderHealthReport(t.Result.Item3);
                        ShowToast(string.Format("已释放内存 {0}，清理 {1}", FormatUtil.Bytes(t.Result.Item2), FormatUtil.Bytes(t.Result.Item1)));
                        RefreshProcesses();
                    }
                }));
            });
        }

        private void RenderHealthReport(HealthReportDto rep)
        {
            _scoreRing.SetValue(rep.Score, rep.Score.ToString(), rep.Grade, true);
            _issuesPanel.Children.Clear();
            for (int i = 0; i < rep.Issues.Count; i++)
            {
                HealthIssueDto it = rep.Issues[i];
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1.5, 0, 1.5) };
                Ellipse dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 4, 6, 0), VerticalAlignment = VerticalAlignment.Top };
                dot.SetResourceReference(Shape.FillProperty, it.Severity == "bad" ? "BadBrush" : (it.Severity == "warn" ? "WarnBrush" : "GoodBrush"));
                row.Children.Add(dot);
                TextBlock txt = new TextBlock { Text = it.Title + "：" + it.Detail, FontSize = 10.8, TextWrapping = TextWrapping.Wrap };
                txt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                row.Children.Add(txt);
                _issuesPanel.Children.Add(row);
            }
        }

        // ---- PAGE 3: 存储 / 垃圾清理与大文件 ----
        private void BuildPageClean()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel head = MakePageHeader("存储与垃圾清理", "仅清理临时缓存/错误报告/纯网页缓存/回收站");
            Grid.SetRow(head, 0);
            g.Children.Add(head);

            Border jCard = MakeCard();
            jCard.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            StackPanel jOuter = new StackPanel();
            DockPanel jTop = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _junkRing.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(_junkRing, Dock.Left);
            jTop.Children.Add(_junkRing);
            StackPanel jListWrap = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            jListWrap.Children.Add(_junkListPanel);
            _junkSummaryText.FontSize = 11.2;
            _junkSummaryText.Margin = new Thickness(0, 3, 0, 0);
            _junkSummaryText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            jListWrap.Children.Add(_junkSummaryText);
            jTop.Children.Add(jListWrap);
            jOuter.Children.Add(jTop);

            UniformGrid jBtns = new UniformGrid { Columns = 2 };
            _btnJunkScan = MakeButton("重新扫描", false, (s, e) => RunJunkScan());
            _btnJunkScan.Margin = new Thickness(0, 0, 4, 0);
            _btnJunkClean = MakePrimaryButton("清理勾选项", (s, e) => RunJunkClean());
            _btnJunkClean.Margin = new Thickness(4, 0, 0, 0);
            jBtns.Children.Add(_btnJunkScan);
            jBtns.Children.Add(_btnJunkClean);
            jOuter.Children.Add(jBtns);
            jCard.Child = jOuter;
            Grid.SetRow(jCard, 1);
            g.Children.Add(jCard);

            Border lCard = MakeCard();
            lCard.Margin = new Thickness(0);
            lCard.Padding = new Thickness(10, 9, 10, 9);
            Grid lg = new Grid();
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel lRow1 = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _largeMinBox.Template = _darkComboTpl;
            _largeMinBox.Width = 86;
            _largeMinBox.Items.Add("≥ 50MB");
            _largeMinBox.Items.Add("≥ 100MB");
            _largeMinBox.Items.Add("≥ 500MB");
            _largeMinBox.Items.Add("≥ 1GB");
            _largeMinBox.SelectedIndex = 1;
            DockPanel.SetDock(_largeMinBox, Dock.Right);
            lRow1.Children.Add(_largeMinBox);
            _largeDriveBox.Template = _darkComboTpl;
            _largeDriveBox.Margin = new Thickness(0, 0, 6, 0);
            lRow1.Children.Add(_largeDriveBox);
            Grid.SetRow(lRow1, 0);
            lg.Children.Add(lRow1);

            DockPanel lRow2 = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _btnLargeCancel = MakeButton("取消", false, (s, e) => { if (_largeCts != null) _largeCts.Cancel(); });
            _btnLargeCancel.IsEnabled = false;
            _btnLargeCancel.Padding = new Thickness(10, 4, 10, 4);
            DockPanel.SetDock(_btnLargeCancel, Dock.Right);
            lRow2.Children.Add(_btnLargeCancel);
            _btnLargeScan = MakePrimaryButton("扫描大文件", (s, e) => RunLargeScan());
            _btnLargeScan.Padding = new Thickness(12, 4, 12, 4);
            _btnLargeScan.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(_btnLargeScan, Dock.Right);
            lRow2.Children.Add(_btnLargeScan);
            _largeStatText.Text = "大文件定位";
            _largeStatText.FontSize = 11.2;
            _largeStatText.VerticalAlignment = VerticalAlignment.Center;
            _largeStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            lRow2.Children.Add(_largeStatText);
            Grid.SetRow(lRow2, 1);
            lg.Children.Add(lRow2);

            ScrollViewer ls = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            ls.Content = _largeListPanel;
            Grid.SetRow(ls, 2);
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
            _junkSummaryText.Text = "正在扫描…";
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
                        DockPanel row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                        TextBlock sz = new TextBlock { Text = FormatUtil.Bytes(c.TotalBytes), FontSize = 11.2, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                        sz.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                        DockPanel.SetDock(sz, Dock.Right);
                        row.Children.Add(sz);
                        CheckBox chk = new CheckBox
                        {
                            Content = c.Name,
                            IsChecked = c.DefaultChecked,
                            FontSize = 11.5,
                            ToolTip = c.Description,
                        };
                        chk.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush");
                        _junkChecks[c.Id] = chk;
                        row.Children.Add(chk);
                        _junkListPanel.Children.Add(row);
                    }
                    double pct = Math.Min(100, (total / (2.0 * 1073741824.0)) * 100.0);
                    _junkRing.SetValue(pct, FormatUtil.Bytes(total), "可清理", false);
                    _junkSummaryText.Text = "共可清理：" + FormatUtil.Bytes(total);
                }));
            });
        }

        private void RunJunkClean()
        {
            List<string> selected = _junkChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
            if (selected.Count == 0) { ShowToast("请先勾选要清理的项目"); return; }
            _btnJunkClean.IsEnabled = false;
            _butler.CleanJunkAsync(selected).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnJunkClean.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        ShowToast(string.Format("清理 {0} 项，释放 {1}", t.Result.DeletedFiles, FormatUtil.Bytes(t.Result.FreedBytes)));
                        _telemetry.TriggerMetaRefresh();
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
            _largeStatText.Text = "扫描中…";
            _largeListPanel.Children.Clear();

            _butler.ScanLargeFilesAsync(root, minBytes, _largeCts.Token, (dirs, files) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _largeStatText.Text = string.Format("已扫描 {0} 文件…", files);
                }));
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnLargeScan.IsEnabled = true;
                    _btnLargeCancel.IsEnabled = false;
                    if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return;
                    LargeFileScanResultDto r = t.Result;
                    _largeStatText.Text = string.Format("{0} · {1} 个大文件", r.Cancelled ? "已取消" : "完成", r.Files.Count);
                    long maxSz = r.Files.Count > 0 ? Math.Max(1, r.Files[0].SizeBytes) : 1;
                    for (int i = 0; i < r.Files.Count; i++)
                    {
                        LargeFileDto f = r.Files[i];
                        string fp = f.Path;
                        Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 5, 2, 5) };
                        row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                        DockPanel dp = new DockPanel();
                        Button delBtn = MakeButton("删", false, (s, e) =>
                        {
                            if (MessageBox.Show("移入回收站？\n" + fp, "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                            string msg;
                            bool ok = SystemButler.TrashLargeFile(fp, out msg);
                            ShowToast(msg);
                            if (ok) _largeListPanel.Children.Remove(row);
                        });
                        delBtn.Padding = new Thickness(6, 2, 6, 2); delBtn.FontSize = 10.5;
                        DockPanel.SetDock(delBtn, Dock.Right); dp.Children.Add(delBtn);

                        Button openBtn = MakeButton("定位", false, (s, e) => SystemButler.RevealInExplorer(fp));
                        openBtn.Padding = new Thickness(6, 2, 6, 2); openBtn.FontSize = 10.5; openBtn.Margin = new Thickness(0, 0, 3, 0);
                        DockPanel.SetDock(openBtn, Dock.Right); dp.Children.Add(openBtn);

                        StackPanel info = new StackPanel();
                        DockPanel topLine = new DockPanel();
                        TextBlock sz = new TextBlock { Text = FormatUtil.Bytes(f.SizeBytes), FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 6, 0) };
                        sz.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                        DockPanel.SetDock(sz, Dock.Right); topLine.Children.Add(sz);
                        TextBlock nm = new TextBlock { Text = f.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                        nm.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                        topLine.Children.Add(nm);
                        info.Children.Add(topLine);
                        Border bt = new Border { Height = 3.5, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 6, 1) };
                        bt.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                        Border bf = new Border { Height = 3.5, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 180.0 * (f.SizeBytes / (double)maxSz)) };
                        bf.SetResourceReference(Border.BackgroundProperty, "CapsuleFillBrush");
                        bt.Child = bf; info.Children.Add(bt);
                        dp.Children.Add(info);
                        row.Child = dp;
                        _largeListPanel.Children.Add(row);
                    }
                }));
            });
        }

        // ---- PAGE 4: 手机扫码互联 (Stacked Phone Card Layout!) ----
        private void BuildPageConnect()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("手机扫码互联 (PWA)", "同一 Wi-Fi / 热点下扫码即开，可添加到主屏幕"));

            Border qrCard = MakeCard();
            qrCard.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            StackPanel qs = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };

            Border qrFrame = new Border
            {
                Background = Brushes.White,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8),
                Width = 176,
                Height = 176,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 10),
            };
            qrFrame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            RenderOptions.SetBitmapScalingMode(_qrImg, BitmapScalingMode.NearestNeighbor);
            qrFrame.Child = _qrImg;
            qs.Children.Add(qrFrame);

            _onlineWsText.FontSize = 11.2;
            _onlineWsText.HorizontalAlignment = HorizontalAlignment.Center;
            _onlineWsText.Margin = new Thickness(0, 0, 0, 8);
            _onlineWsText.SetResourceReference(TextBlock.ForegroundProperty, "GoodBrush");
            qs.Children.Add(_onlineWsText);

            _ipCombo.Template = _darkComboTpl;
            _ipCombo.Margin = new Thickness(0, 0, 0, 6);
            _ipCombo.SelectionChanged += (s, e) =>
            {
                if (_syncingUi) return;
                LanIpOption opt = _ipCombo.SelectedItem as LanIpOption;
                if (opt != null) { _cfg.PreferredLanIp = opt.Ip; ConfigStore.Save(_cfg); UpdateQrDisplayOnly(); }
            };
            qs.Children.Add(_ipCombo);

            _urlText.FontSize = 11;
            _urlText.TextWrapping = TextWrapping.Wrap;
            _urlText.TextAlignment = TextAlignment.Center;
            _urlText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            qs.Children.Add(_urlText);

            StackPanel pinRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 10) };
            TextBlock pl = new TextBlock { Text = "6 位配对码：", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            pl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            _pinText.FontSize = 22;
            _pinText.FontWeight = FontWeights.Bold;
            _pinText.FontFamily = ThemeManager.BuildDisplayEnFont();
            _pinText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            pinRow.Children.Add(pl); pinRow.Children.Add(_pinText);
            qs.Children.Add(pinRow);

            UniformGrid qBtns = new UniformGrid { Columns = 3 };
            Button cpBtn = MakePrimaryButton("复制链接", (s, e) => { try { Clipboard.SetText(_server.GetPairingUrl()); ShowToast("已复制配对链接"); } catch { } });
            cpBtn.Padding = new Thickness(6, 6, 6, 6); cpBtn.FontSize = 11.5; cpBtn.Margin = new Thickness(0, 0, 4, 0);
            Button rfBtn = MakeButton("换配对码", false, (s, e) => { _cfg.PinCode = ConfigStore.GeneratePin(); ConfigStore.Save(_cfg); UpdateQrDisplayOnly(); ShowToast("新配对码：" + _cfg.PinCode); });
            rfBtn.Padding = new Thickness(6, 6, 6, 6); rfBtn.FontSize = 11.5; rfBtn.Margin = new Thickness(2, 0, 2, 0);
            Button fwBtn = MakeButton("防火墙", false, (s, e) => { string msg; LanServer.AddFirewallRuleElevated(_server.Port, out msg); ShowToast(msg); });
            fwBtn.Padding = new Thickness(6, 6, 6, 6); fwBtn.FontSize = 11.5; fwBtn.Margin = new Thickness(4, 0, 0, 0);
            qBtns.Children.Add(cpBtn); qBtns.Children.Add(rfBtn); qBtns.Children.Add(fwBtn);
            qs.Children.Add(qBtns);
            qrCard.Child = qs;
            sp.Children.Add(qrCard);

            Border dCard = MakeCard();
            StackPanel ds = new StackPanel();
            TextBlock dt = new TextBlock { Text = "已配对手机设备", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) };
            dt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ds.Children.Add(dt); ds.Children.Add(_devicesPanel);
            dCard.Child = ds; sp.Children.Add(dCard);

            Border aCard = MakeCard();
            StackPanel acts = new StackPanel();
            TextBlock at = new TextBlock { Text = "远程互联动态", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) };
            at.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            acts.Children.Add(at); acts.Children.Add(_activityPanel);
            aCard.Child = acts; sp.Children.Add(aCard);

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
                for (int i = 0; i < ips.Count; i++) { _ipCombo.Items.Add(ips[i]); if (ips[i].Ip == targetIp) sel = i; }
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
            _onlineWsText.Text = string.Format("服务：{0} (端口 {1}) · 在线 {2} 台", _server.IsRunning ? "运行中" : "未启动", _server.Port, _server.OnlineWsCount);
        }

        private void RefreshDevicesList()
        {
            _devicesPanel.Children.Clear();
            List<PairedDevice> devs;
            lock (_cfg) { devs = new List<PairedDevice>(_cfg.PairedDevices); }
            if (devs.Count == 0)
            {
                TextBlock empty = new TextBlock { Text = "暂无已配对手机。", FontSize = 11.2 };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                _devicesPanel.Children.Add(empty);
                return;
            }
            for (int i = devs.Count - 1; i >= 0; i--)
            {
                PairedDevice dev = devs[i];
                string tok = dev.Token;
                DockPanel dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                Button rm = MakeButton("移除", false, (s, e) => { lock (_cfg) { _cfg.PairedDevices.RemoveAll(x => x.Token == tok); ConfigStore.Save(_cfg); } RefreshDevicesList(); ShowToast("已移除设备"); });
                rm.Padding = new Thickness(7, 2, 7, 2); rm.FontSize = 10.5;
                DockPanel.SetDock(rm, Dock.Right); dp.Children.Add(rm);
                TextBlock txt = new TextBlock { Text = string.Format("{0} · {1}", dev.DeviceName, dev.Ip), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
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
                if (_activityLog.Count > 10) _activityLog.RemoveRange(10, _activityLog.Count - 10);
                _activityPanel.Children.Clear();
                for (int i = 0; i < _activityLog.Count; i++)
                {
                    TextBlock t = new TextBlock { Text = _activityLog[i], FontSize = 10.8, Margin = new Thickness(0, 1, 0, 1) };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                    _activityPanel.Children.Add(t);
                }
            }));
        }

        // ---- PAGE 5: 快传与剪贴板 ----
        private void BuildPageFiles()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("快传与剪贴板", "拖拽文件发往手机，接收保存于 transfers 目录"));

            Border dropZone = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10),
                AllowDrop = true,
            };
            dropZone.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            dropZone.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            dropZone.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            dropZone.Drop += (s, e) =>
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) { for (int i = 0; i < files.Length; i++) _remote.AddSharedFileFromPc(files[i]); ShowToast("已共享 " + files.Length + " 个文件"); }
            };
            StackPanel dz = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock dzTitle = new TextBlock { Text = "拖拽文件至此共享给手机", FontSize = 13.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
            dzTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            dz.Children.Add(dzTitle);
            _transferDirText.Text = _remote.TransferDir;
            _transferDirText.FontSize = 9.8; _transferDirText.TextTrimming = TextTrimming.CharacterEllipsis;
            _transferDirText.Margin = new Thickness(0, 2, 0, 8); _transferDirText.MaxWidth = 290;
            _transferDirText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            dz.Children.Add(_transferDirText);
            UniformGrid dzBtns = new UniformGrid { Columns = 2 };
            Button pickBtn = MakePrimaryButton("选择文件", (s, e) =>
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true };
                if (dlg.ShowDialog() == true) { for (int i = 0; i < dlg.FileNames.Length; i++) _remote.AddSharedFileFromPc(dlg.FileNames[i]); ShowToast("已添加 " + dlg.FileNames.Length + " 个文件"); }
            });
            pickBtn.Margin = new Thickness(0, 0, 4, 0);
            Button openDirBtn = MakeButton("接收目录", false, (s, e) => { _remote.EnsureTransferDir(); SystemButler.RevealInExplorer(_remote.TransferDir); });
            openDirBtn.Margin = new Thickness(4, 0, 0, 0);
            dzBtns.Children.Add(pickBtn); dzBtns.Children.Add(openDirBtn);
            dz.Children.Add(dzBtns);
            dropZone.Child = dz;
            sp.Children.Add(dropZone);

            Border listCard = MakeCard();
            StackPanel ls = new StackPanel();
            TextBlock lt = new TextBlock { Text = "共享与接收文件", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) };
            lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ls.Children.Add(lt); ls.Children.Add(_transferListPanel);
            listCard.Child = ls; sp.Children.Add(listCard);

            Border clipCard = MakeCard();
            StackPanel cs = new StackPanel();
            TextBlock ct = new TextBlock { Text = "双向文字剪贴板", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) };
            ct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            cs.Children.Add(ct);
            StyleDarkTextBox(_clipBox);
            _clipBox.AcceptsReturn = true; _clipBox.Height = 56; _clipBox.TextWrapping = TextWrapping.Wrap;
            _clipBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            cs.Children.Add(_clipBox);
            UniformGrid cBtns = new UniformGrid { Columns = 2, Margin = new Thickness(0, 7, 0, 5) };
            Button pushBtn = MakePrimaryButton("推到手机", (s, e) => { string txt = _clipBox.Text ?? ""; if (string.IsNullOrEmpty(txt)) return; _remote.SetPcClipboardText(txt, "PC", false); ShowToast("已同步到手机"); });
            pushBtn.Margin = new Thickness(0, 0, 4, 0);
            Button readBtn = MakeButton("读取本机", false, (s, e) => { _clipBox.Text = _remote.GetPcClipboardText(); ShowToast("已读取本机剪贴板"); });
            readBtn.Margin = new Thickness(4, 0, 0, 0);
            cBtns.Children.Add(pushBtn); cBtns.Children.Add(readBtn);
            cs.Children.Add(cBtns); cs.Children.Add(_clipHistPanel);
            clipCard.Child = cs; sp.Children.Add(clipCard);

            sv.Content = sp;
            _pages["files"] = sv;
        }

        private void RefreshTransferList()
        {
            List<TransferFileDto> files = _remote.GetFiles();
            _transferListPanel.Children.Clear();
            if (files.Count == 0)
            {
                TextBlock empty = new TextBlock { Text = "暂无共享或接收的文件。", FontSize = 11.2 };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                _transferListPanel.Children.Add(empty);
                return;
            }
            for (int i = 0; i < files.Count; i++)
            {
                TransferFileDto f = files[i];
                string id = f.Id; string full = f.FullPath;
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 5, 2, 5) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                Button del = MakeButton("删", false, (s, e) => { string m; _remote.DeleteTransferFile(id, out m); ShowToast(m); });
                del.Padding = new Thickness(6, 2, 6, 2); del.FontSize = 10.5;
                DockPanel.SetDock(del, Dock.Right); dp.Children.Add(del);
                Button rev = MakeButton("定位", false, (s, e) => SystemButler.RevealInExplorer(full));
                rev.Padding = new Thickness(6, 2, 6, 2); rev.FontSize = 10.5; rev.Margin = new Thickness(0, 0, 3, 0);
                DockPanel.SetDock(rev, Dock.Right); dp.Children.Add(rev);
                StackPanel info = new StackPanel();
                TextBlock nm = new TextBlock { Text = f.Name, FontSize = 11.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                nm.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                TextBlock sb = new TextBlock { Text = string.Format("{0} · {1}", FormatUtil.Bytes(f.SizeBytes), f.Direction == "pc_to_phone" ? "电脑→手机" : "手机→电脑"), FontSize = 10 };
                sb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                info.Children.Add(nm); info.Children.Add(sb);
                dp.Children.Add(info);
                row.Child = dp;
                _transferListPanel.Children.Add(row);
            }
        }

        private void RefreshClipboardHistory()
        {
            List<ClipboardItemDto> list = _remote.GetClipboardHistory();
            _clipHistPanel.Children.Clear();
            for (int i = 0; i < Math.Min(5, list.Count); i++)
            {
                ClipboardItemDto it = list[i];
                TextBlock t = new TextBlock { Text = string.Format("[{0}] {1}", it.Source, it.Text.Replace("\r", " ").Replace("\n", " ")), FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 1) };
                t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                _clipHistPanel.Children.Add(t);
            }
        }

        // ---- PAGE 6: 外观与设置 ----
        private void BuildPageSettings()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("外观与设置", "默认纯圣白微软蓝绿 + 马善政毛笔字体"));

            Border tCard = MakeCard();
            StackPanel ts = new StackPanel();
            TextBlock tt = new TextBlock { Text = "主题配色", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
            tt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ts.Children.Add(tt);
            UniformGrid tw = new UniformGrid { Columns = 2 };
            foreach (KeyValuePair<string, ThemeManager.Palette> kv in ThemeManager.Palettes)
            {
                string key = kv.Key;
                Button b = MakeButton(kv.Value.Name, false, (s, e) => { _cfg.Theme = key; ConfigStore.Save(_cfg); ReapplyTheme(); });
                b.Tag = key; b.FontSize = 11.2; b.Padding = new Thickness(6, 5, 6, 5); b.Margin = new Thickness(0, 0, 6, 6);
                _themeBtns.Add(b); tw.Children.Add(b);
            }
            ts.Children.Add(tw); tCard.Child = ts; sp.Children.Add(tCard);

            Border fCard = MakeCard();
            StackPanel fs = new StackPanel();
            TextBlock ft = new TextBlock { Text = "应用字体", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
            ft.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            fs.Children.Add(ft);
            UniformGrid fw = new UniformGrid { Columns = 2 };
            Tuple<string, string>[] fonts = new Tuple<string, string>[]
            {
                Tuple.Create("brush", "马善政毛笔"),
                Tuple.Create("xiaowei", "小魏体"),
                Tuple.Create("magic", "魔法宋"),
                Tuple.Create("song", "系统宋体"),
            };
            for (int i = 0; i < fonts.Length; i++)
            {
                string fk = fonts[i].Item1;
                Button b = MakeButton(fonts[i].Item2, false, (s, e) => { _cfg.FontKey = fk; ConfigStore.Save(_cfg); ReapplyTheme(); });
                b.Tag = fk; b.FontSize = 11.5; b.Padding = new Thickness(6, 5, 6, 5); b.Margin = new Thickness(0, 0, 6, 6);
                _fontBtns.Add(b); fw.Children.Add(b);
            }
            fs.Children.Add(fw); fCard.Child = fs; sp.Children.Add(fCard);

            Border cCard = MakeCard();
            StackPanel cs = new StackPanel();
            TextBlock ct = new TextBlock { Text = "独立字体颜色", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
            ct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            cs.Children.Add(ct);
            WrapPanel cw = new WrapPanel();
            Tuple<string, string>[] colors = new Tuple<string, string>[]
            {
                Tuple.Create("", "随主题"),
                Tuple.Create("#008FA0", "蓝绿"),
                Tuple.Create("bombarda", "圣银"),
                Tuple.Create("patronus", "冰蓝"),
                Tuple.Create("obsidian", "金晕"),
            };
            for (int i = 0; i < colors.Length; i++)
            {
                string ck = colors[i].Item1;
                Button b = MakeButton(colors[i].Item2, false, (s, e) => { _cfg.CustomTextColor = ck; ConfigStore.Save(_cfg); ReapplyTheme(); });
                b.Tag = ck; b.FontSize = 11; b.Padding = new Thickness(8, 4, 8, 4); b.Margin = new Thickness(0, 0, 5, 5);
                _colorBtns.Add(b); cw.Children.Add(b);
            }
            Button pickColor = MakeButton("拾色…", false, (s, e) =>
            {
                Forms.ColorDialog dlg = new Forms.ColorDialog { FullOpen = true };
                if (dlg.ShowDialog() == Forms.DialogResult.OK) { _cfg.CustomTextColor = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B); ConfigStore.Save(_cfg); ReapplyTheme(); }
            });
            pickColor.FontSize = 11; pickColor.Padding = new Thickness(8, 4, 8, 4); pickColor.Margin = new Thickness(0, 0, 5, 5);
            cw.Children.Add(pickColor);
            cs.Children.Add(cw);
            StackPanel swRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            _colorSwatch.Width = 14; _colorSwatch.Height = 14; _colorSwatch.CornerRadius = new CornerRadius(3);
            _colorSwatch.BorderThickness = new Thickness(1);
            _colorSwatch.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            _colorSwatch.Margin = new Thickness(0, 0, 6, 0);
            _colorStatText.FontSize = 11; _colorStatText.VerticalAlignment = VerticalAlignment.Center;
            _colorStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            swRow.Children.Add(_colorSwatch); swRow.Children.Add(_colorStatText);
            cs.Children.Add(swRow); cCard.Child = cs; sp.Children.Add(cCard);

            Border lCard = MakeCard();
            StackPanel ls = new StackPanel();
            TextBlock lt = new TextBlock { Text = "Logo 与托盘", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
            lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ls.Children.Add(lt);
            StackPanel lr = new StackPanel { Orientation = Orientation.Horizontal };
            _logoPreviewImg.Width = 52; _logoPreviewImg.Height = 52;
            RenderOptions.SetBitmapScalingMode(_logoPreviewImg, BitmapScalingMode.HighQuality);
            lr.Children.Add(_logoPreviewImg);
            StackPanel lInfo = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _logoPathText.Text = "微软蓝绿盾徽 (下居中 yx)";
            _logoPathText.FontSize = 10.8;
            _logoPathText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            lInfo.Children.Add(_logoPathText);
            WrapPanel lBtns = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            Button chLogo = MakeButton("更换", false, (s, e) =>
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Filter = "图标或图片|*.ico;*.png;*.jpg;*.jpeg;*.bmp" };
                if (dlg.ShowDialog() == true) { _cfg.CustomLogoPath = dlg.FileName; ConfigStore.Save(_cfg); ApplyLogo(_cfg.CustomLogoPath); ShowToast("已更新 Logo"); }
            });
            chLogo.FontSize = 11; chLogo.Padding = new Thickness(8, 3, 8, 3); chLogo.Margin = new Thickness(0, 0, 4, 0);
            Button rsLogo = MakeButton("恢复", false, (s, e) => { _cfg.CustomLogoPath = ""; ConfigStore.Save(_cfg); ApplyLogo(""); ShowToast("已恢复默认 Logo"); });
            rsLogo.FontSize = 11; rsLogo.Padding = new Thickness(8, 3, 8, 3); rsLogo.Margin = new Thickness(0, 0, 4, 0);
            Button hideTray = MakeButton("隐托盘", false, (s, e) => SetTrayHidden(true));
            hideTray.FontSize = 11; hideTray.Padding = new Thickness(8, 3, 8, 3);
            lBtns.Children.Add(chLogo); lBtns.Children.Add(rsLogo); lBtns.Children.Add(hideTray);
            lInfo.Children.Add(lBtns);
            lr.Children.Add(lInfo); ls.Children.Add(lr); lCard.Child = ls; sp.Children.Add(lCard);

            sv.Content = sp;
            _pages["settings"] = sv;
        }

        private void ReapplyTheme()
        {
            ThemeManager.Apply(Resources, _cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _yxWatermark.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            SyncAppearanceButtons();
            SwitchPage(_activePage);
            SwitchProcSub(_procSubMode);
            ApplyTelemetryToUi(_telemetry.Latest);
        }

        private void SyncAppearanceButtons()
        {
            for (int i = 0; i < _themeBtns.Count; i++)
                _themeBtns[i].SetResourceReference(Button.BorderBrushProperty, Convert.ToString(_themeBtns[i].Tag) == _cfg.Theme ? "BorderStrongBrush" : "BorderBrush");
            for (int i = 0; i < _fontBtns.Count; i++)
                _fontBtns[i].SetResourceReference(Button.BorderBrushProperty, Convert.ToString(_fontBtns[i].Tag) == _cfg.FontKey ? "BorderStrongBrush" : "BorderBrush");
            for (int i = 0; i < _colorBtns.Count; i++)
                _colorBtns[i].SetResourceReference(Button.BorderBrushProperty, Convert.ToString(_colorBtns[i].Tag) == (_cfg.CustomTextColor ?? "") ? "BorderStrongBrush" : "BorderBrush");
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
                Dispatcher.BeginInvoke(new Action(() => ShowToast("已释放内存 " + FormatUtil.Bytes(freed))));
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
            ni.Click += (s, e) =>
            {
                Forms.MouseEventArgs me = e as Forms.MouseEventArgs;
                if (me != null && me.Button == Forms.MouseButtons.Left)
                    Dispatcher.BeginInvoke(new Action(ShowPanel));
            };
            return ni;
        }

        private void SetTrayHidden(bool hidden)
        {
            _cfg.TrayHidden = hidden;
            ConfigStore.Save(_cfg);
            _tray.Visible = !hidden;
            if (_restoreTrayBtn != null) _restoreTrayBtn.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
            ShowToast(hidden ? "已隐藏托盘图标，双击桌面快捷方式重开。" : "已恢复托盘图标。");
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
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(customPath); bi.EndInit(); bi.Freeze();
                    bmp = bi; _logoPathText.Text = customPath;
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
                            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = s; bi.EndInit(); bi.Freeze();
                            bmp = bi;
                        }
                    }
                }
                catch { }
                _logoPathText.Text = "微软蓝绿盾徽 (下居中 yx)";
            }

            if (bmp != null)
            {
                _titleLogoImg.Source = bmp;
                _brandImg.Source = bmp;
                _logoPreviewImg.Source = bmp;
                _ownLogoImg.Source = bmp;
                Icon = bmp;
            }

            try
            {
                if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath) && customPath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                    _tray.Icon = new System.Drawing.Icon(customPath);
                else
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                        if (s != null) _tray.Icon = new System.Drawing.Icon(s);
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
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
        }

        private StackPanel MakePageHeader(string title, string sub)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
            TextBlock t = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.Bold };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            TextBlock s = new TextBlock { Text = sub, FontSize = 10.8, Margin = new Thickness(0, 1, 0, 0), TextWrapping = TextWrapping.Wrap };
            s.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(t); sp.Children.Add(s);
            return sp;
        }

        private Border MakeCard()
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 10, 11, 10),
                Margin = new Thickness(0, 0, 0, 8),
            };
            b.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            return b;
        }

        private Button MakeButton(string text, bool highlightBorder, RoutedEventHandler onClick)
        {
            Button b = new Button
            {
                Content = text,
                Template = _cardBtnTpl,
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
            };
            b.SetResourceReference(Button.BackgroundProperty, "BtnBgBrush");
            b.SetResourceReference(Button.BorderBrushProperty, highlightBorder ? "BorderStrongBrush" : "BorderBrush");
            b.SetResourceReference(Button.ForegroundProperty, "TextStrongBrush");
            b.Click += onClick;
            return b;
        }

        private Button MakePrimaryButton(string text, RoutedEventHandler onClick)
        {
            Button b = new Button
            {
                Content = text,
                Template = _cardBtnTpl,
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0),
            };
            b.SetResourceReference(Button.BackgroundProperty, "PrimaryBgBrush");
            b.SetResourceReference(Button.ForegroundProperty, "PrimaryFgBrush");
            b.Click += onClick;
            return b;
        }

        private void StyleDarkTextBox(TextBox tb)
        {
            tb.Padding = new Thickness(7, 4, 7, 4);
            tb.FontSize = 11.8;
            tb.BorderThickness = new Thickness(1);
            tb.SetResourceReference(TextBox.BackgroundProperty, "Surface2Brush");
            tb.SetResourceReference(TextBox.ForegroundProperty, "TextStrongBrush");
            tb.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            tb.SetResourceReference(TextBox.CaretBrushProperty, "AccentBrush");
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
            hover.Setters.Add(new Setter(Border.OpacityProperty, 0.88, "bd"));
            tpl.Triggers.Add(hover);
            Trigger dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            dis.Setters.Add(new Setter(Border.OpacityProperty, 0.48, "bd"));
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
            tbd.SetValue(Border.PaddingProperty, new Thickness(6, 3, 18, 3));
            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.SetValue(TextBlock.TextProperty, "▾");
            arrow.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(TextBlock.MarginProperty, new Thickness(0, 0, -12, 0));
            arrow.SetValue(TextBlock.ForegroundProperty, new DynamicResourceExtension("MutedBrush"));
            tbd.AppendChild(arrow);
            toggleTpl.VisualTree = tbd;
            toggle.SetValue(ToggleButton.TemplateProperty, toggleTpl);
            grid.AppendChild(toggle);

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.IsHitTestVisibleProperty, false);
            content.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("SelectionBoxItem") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            content.SetValue(ContentPresenter.MarginProperty, new Thickness(7, 3, 18, 3));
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

        private void RegisterThemedStyles()
        {
            Style itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextStrongBrush")));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush")));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            Trigger hi = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hi.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SurfaceHoverBrush")));
            hi.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextStrongBrush")));
            itemStyle.Triggers.Add(hi);
            Resources[typeof(ComboBoxItem)] = itemStyle;

            // Slim 5px vertical ScrollBar (explicit MinWidth + Width so Windows never widens it to 17px!)
            try
            {
                string sbXaml =
                    "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>" +
                    "  <Grid Background='Transparent' Width='5'>" +
                    "    <Track Name='PART_Track' IsDirectionReversed='True'>" +
                    "      <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                    "      <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                    "        <Border CornerRadius='2.5' Background='{DynamicResource ScrollThumbBrush}' Margin='0'/>" +
                    "      </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                    "      <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                    "    </Track>" +
                    "  </Grid>" +
                    "</ControlTemplate>";
                ControlTemplate sbTpl = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(sbXaml);
                Style sbStyle = new Style(typeof(ScrollBar));
                sbStyle.Setters.Add(new Setter(FrameworkElement.WidthProperty, 5.0));
                sbStyle.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 5.0));
                sbStyle.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 5.0));
                sbStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
                sbStyle.Setters.Add(new Setter(Control.TemplateProperty, sbTpl));
                Resources[typeof(ScrollBar)] = sbStyle;
            }
            catch { }
        }
    }
}
