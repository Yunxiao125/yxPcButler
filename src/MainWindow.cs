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
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace YxPcButler
{
    public class MainWindow : Window
    {
        public const string AppVersion = "1.2.14";
        private const double NormalWidth = 439.0;
        private const double NormalHeight = 604.0;

        private readonly AppConfig _cfg;
        private readonly TelemetryEngine _telemetry;
        private readonly SystemButler _butler;
        private readonly RemoteAndTransfer _remote;
        private readonly ProtectionManager _protection;
        private readonly LanServer _server;
        private readonly Forms.NotifyIcon _tray;
        private FloatingWidgetWindow _widget;

        private bool _isMaximized;
        private Rect _restoreBounds;
        private Button _maxBtn;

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

        // Page 1 (Default): 进程 / 自启 / 卸载 (proc)
        private readonly RingGaugeControl _pRamRing = new RingGaugeControl(54, 5.2, 12.5);
        private readonly RingGaugeControl _pCpuRing = new RingGaugeControl(54, 5.2, 12.5);
        private readonly RingGaugeControl _pGpuRing = new RingGaugeControl(54, 5.2, 12.5);
        private readonly RingGaugeControl _pDiskRing = new RingGaugeControl(54, 5.2, 12.5);
        private readonly VerticalCapsuleGauge _pRamCap = new VerticalCapsuleGauge("内存", 28, 13.5);
        private readonly VerticalCapsuleGauge _pTempCap = new VerticalCapsuleGauge("临时文件", 28, 13.5);
        private Button _pBoostBtn;
        private Button _segProcBtn;
        private Button _segStartBtn;
        private Button _segAppsBtn;
        private Button _filterAllBtn;
        private Button _filterAppsBtn;
        private bool _onlyAppsFilter;
        private string _procSubMode = "proc";
        private Grid _procSubPanel;
        private Grid _startSubPanel;
        private Grid _appsSubPanel;
        private readonly TextBox _procSearchBox = new TextBox();
        private readonly ComboBox _procSortBox = new ComboBox();
        private readonly StackPanel _procListPanel = new StackPanel();
        private readonly StackPanel _startupListPanel = new StackPanel();
        private readonly CheckBox _ownAutoStartCheck = new CheckBox();
        private readonly Image _ownLogoImg = new Image();
        private List<ProcessItemDto> _procCache = new List<ProcessItemDto>();
        private readonly TextBlock _procCountHint = new TextBlock();

        private readonly TextBox _appSearchBox = new TextBox();
        private readonly ComboBox _appSortBox = new ComboBox();
        private readonly StackPanel _appsListPanel = new StackPanel();
        private readonly TextBlock _appsStatText = new TextBlock();
        private List<InstalledAppDto> _appsCache = new List<InstalledAppDto>();
        private bool _appsLoadedOnce;

        // Page 2: 加速与体检 (home)
        private readonly RingGaugeControl _scoreRing = new RingGaugeControl(72, 7.5, 20);
        private readonly VerticalCapsuleGauge _hRamCap = new VerticalCapsuleGauge("内存占用", 32, 15);
        private readonly VerticalCapsuleGauge _hTempCap = new VerticalCapsuleGauge("临时文件", 32, 15);
        private readonly TextBlock _uptimeText = new TextBlock();
        private readonly CheckBox _smartBoostCheck = new CheckBox();
        private readonly StackPanel _issuesPanel = new StackPanel();
        private readonly RingGaugeControl _hCpuRing = new RingGaugeControl(52, 5.5, 12);
        private readonly RingGaugeControl _hMemRing = new RingGaugeControl(52, 5.5, 12);
        private readonly RingGaugeControl _hGpuRing = new RingGaugeControl(52, 5.5, 12);
        private readonly RingGaugeControl _batHealthRing = new RingGaugeControl(52, 5.2, 12);
        private readonly TextBlock _batTitleText = new TextBlock();
        private readonly TextBlock _batCapText = new TextBlock();
        private readonly TextBlock _batMetaText = new TextBlock();
        private readonly Polyline _cpuLine = new Polyline();
        private readonly Polygon _cpuArea = new Polygon();
        private readonly Polyline _ramLine = new Polyline();
        private readonly Polygon _ramArea = new Polygon();
        private readonly Polyline _gpuLine = new Polyline();
        private readonly Polygon _gpuArea = new Polygon();
        private readonly TextBlock _cpuSubText = new TextBlock();
        private readonly TextBlock _ramSubText = new TextBlock();
        private readonly TextBlock _gpuSubText = new TextBlock();
        private readonly TextBlock _netDownText = new TextBlock();
        private readonly TextBlock _netUpText = new TextBlock();
        private readonly TextBlock _diskIoText = new TextBlock();
        private readonly UniformGrid _drivesRingPanel = new UniformGrid { Columns = 2 };
        private Run _cardDiskNumRun;
        private Run _cardAppsNumRun;
        private Run _cardStartNumRun;
        private Run _cardInstalledNumRun;
        private Run _cardPopupNumRun;
        private Button _btnHealthScan;
        private Button _btnHealthOpt;

        // Page 3: 系统保护 (protect)
        private readonly Border _avBadge = new Border();
        private readonly TextBlock _avBadgeText = new TextBlock();
        private readonly TextBlock _avHeadlineText = new TextBlock();
        private readonly TextBlock _defStatusText = new TextBlock();
        private Button _btnDefQuick;
        private Button _btnDefFull;
        private Button _btnDefCancel;
        private Button _btnOpenThreatUi;
        private Button _btnOpenSecCenter;
        private Button _btnOpenActiveAv;
        private AvProtectionStatusDto _lastAvStatus = new AvProtectionStatusDto();
        private CancellationTokenSource _defCts;
        private readonly CheckBox _popupToggleCheck = new CheckBox();
        private readonly TextBlock _popupStatText = new TextBlock();
        private readonly TextBox _popupRuleBox = new TextBox();
        private readonly StackPanel _popupRulesPanel = new StackPanel();
        private readonly StackPanel _popupLogPanel = new StackPanel();

        // Page 4: 存储 (clean: 深度清理 / 大文件 / 重复文件 / 移动磁盘)
        private string _cleanSubMode = "junk";
        private Button _segJunkBtn;
        private Button _segLargeBtn;
        private Button _segDupBtn;
        private Button _segUsbBtn;
        private Grid _junkSubPanel;
        private Grid _largeSubPanel;
        private Grid _dupSubPanel;
        private Grid _usbSubPanel;
        private readonly TextBlock _usbStatText = new TextBlock();
        private readonly TextBlock _usbLogText = new TextBlock();
        private readonly CheckBox _usbHideIconCheck = new CheckBox();
        private readonly CheckBox _usbWatchEjectCheck = new CheckBox();
        private readonly StackPanel _usbListPanel = new StackPanel();
        private Button _btnUsbRefresh;
        private Button _btnUsbCtxMenu;
        private bool _usbBusy;
        private bool _usbLoadedOnce;
        private double _usbLastScanMs;
        private List<UsbDiskDto> _usbDisksCache = new List<UsbDiskDto>();
        private readonly RingGaugeControl _junkRing = new RingGaugeControl(58, 5.8, 12);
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

        private readonly ComboBox _dupDriveBox = new ComboBox();
        private readonly ComboBox _dupMinBox = new ComboBox();
        private readonly TextBlock _dupStatText = new TextBlock();
        private readonly StackPanel _dupListPanel = new StackPanel();
        private Button _btnDupScan;
        private Button _btnDupCancel;
        private Button _btnDupDeleteAll;
        private List<DuplicateGroupDto> _dupGroups = new List<DuplicateGroupDto>();
        private CancellationTokenSource _dupCts;

        // Page 5: 工具箱 (tools)
        private readonly CheckBox _widgetToggleCheck = new CheckBox();
        private TextBlock _recTileLabel;
        private Border _recTileBorder;
        private ComboBox _recFpsBox;
        private ComboBox _recQualityBox;
        private ComboBox _recScaleBox;
        private TextBlock _recStatusText;
        private Button _btnRecFull;
        private Button _btnRecRegion;
        private Button _btnRecStop;
        private System.Drawing.Rectangle _lastRecRegion = System.Drawing.Rectangle.Empty;
        private readonly DispatcherTimer _recUiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
        private readonly TextBox _scNameBox = new TextBox();
        private readonly TextBox _scTargetBox = new TextBox();
        private readonly StackPanel _customShortcutsPanel = new StackPanel();

        // Page 6: 互联与快传 (connect: 扫码配对 / 快传剪贴)
        private string _connectSubMode = "qr";
        private Button _segQrBtn;
        private Button _segFilesBtn;
        private UIElement _qrSubPanel;
        private UIElement _filesSubPanel;
        private readonly Image _qrImg = new Image();
        private readonly ComboBox _ipCombo = new ComboBox();
        private readonly TextBlock _urlText = new TextBlock();
        private readonly TextBlock _pinText = new TextBlock();
        private readonly TextBlock _onlineWsText = new TextBlock();
        private readonly StackPanel _devicesPanel = new StackPanel();
        private readonly StackPanel _activityPanel = new StackPanel();
        private readonly List<string> _activityLog = new List<string>();
        private Border _lanSwitchTrack;
        private Border _lanSwitchThumb;
        private TextBlock _lanSwitchStateTxt;
        private Border _qrDisabledMask;
        private Forms.ToolStripMenuItem _trayLanToggleItem;
        private readonly StackPanel _transferListPanel = new StackPanel();
        private readonly TextBlock _transferDirText = new TextBlock();
        private readonly TextBox _clipBox = new TextBox();
        private readonly StackPanel _clipHistPanel = new StackPanel();

        // Page 7: 外观与设置 (settings)
        private readonly List<Button> _themeBtns = new List<Button>();
        private readonly List<Button> _fontBtns = new List<Button>();
        private readonly List<Button> _colorBtns = new List<Button>();
        private readonly Border _colorSwatch = new Border();
        private readonly TextBlock _colorStatText = new TextBlock();
        private readonly CheckBox _settingsWidgetCheck = new CheckBox();

        private ControlTemplate _cardBtnTpl;
        private ControlTemplate _darkComboTpl;

        public MainWindow(AppConfig cfg, TelemetryEngine telemetry, SystemButler butler, RemoteAndTransfer remote, ProtectionManager protection, LanServer server)
        {
            _cfg = cfg;
            _telemetry = telemetry;
            _butler = butler;
            _remote = remote;
            _protection = protection;
            _server = server;

            Title = "云霄电脑管家 yxPcButler v" + AppVersion;
            Width = NormalWidth;
            Height = NormalHeight;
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
            RefreshPopupRulesAndLogs();
            RefreshCustomShortcuts();
            SyncAppearanceButtons();
            SwitchPage("proc");
            _scoreRing.SetValue(0, "--", "待体检", true);

            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toast.Text = ""; };
            _telemetry.Updated += OnTelemetryUpdated;
            _telemetry.SmartBoostTriggered += (ram, junk) => Dispatcher.BeginInvoke(new Action(() =>
            {
                ShowToast(string.Format("智能加速已释放内存 {0}" + (junk > 0 ? ("，清理 " + FormatUtil.Bytes(junk)) : ""), FormatUtil.Bytes(ram)));
            }));
            _protection.PopupBlocked += (log) => Dispatcher.BeginInvoke(new Action(RefreshPopupRulesAndLogs));
            _server.DevicesChanged += () => Dispatcher.BeginInvoke(new Action(RefreshDevicesList));
            _server.WsCountChanged += () => Dispatcher.BeginInvoke(new Action(UpdateWsCountText));
            _server.StateChanged += () => Dispatcher.BeginInvoke(new Action(UpdateLanSwitchUi));
            _remote.ActivityLogged += OnActivityLogged;
            _remote.FilesChanged += () => Dispatcher.BeginInvoke(new Action(RefreshTransferList));
            _remote.ClipboardChanged += (item) => Dispatcher.BeginInvoke(new Action(RefreshClipboardHistory));

            EnsureShortcutsOnUpdate();

            SourceInitialized += (s, e) => { if (!_isMaximized) PositionAtBottomRight(0); };
            SizeChanged += (s, e) =>
            {
                Dispatcher.BeginInvoke(new Action(() => ApplyTelemetryToUi(_telemetry.Latest)), DispatcherPriority.Loaded);
            };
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
                if (!_isMaximized) PositionAtBottomRight(0);
                ApplyTelemetryToUi(_telemetry.Latest);
                PopulateDrivesCombo();
            };
        }

        public void AttachWidget(FloatingWidgetWindow widget)
        {
            _widget = widget;
            if (_widget != null)
            {
                _widget.ApplyTheme(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
                _widget.HideRequested += () => SetFloatingWidgetVisible(false);
            }
        }

        public void SetFloatingWidgetVisible(bool show)
        {
            _cfg.ShowFloatingWidget = show;
            ConfigStore.Save(_cfg);
            _syncingUi = true;
            try
            {
                if (_widgetToggleCheck != null) _widgetToggleCheck.IsChecked = show;
                if (_settingsWidgetCheck != null) _settingsWidgetCheck.IsChecked = show;
            }
            finally { _syncingUi = false; }

            if (_widget != null)
            {
                if (show) { _widget.Show(); _widget.UpdateMetrics(_telemetry.Latest.RamPercent); }
                else _widget.Hide();
            }
            ShowToast(show ? "已开启桌面加速悬浮球。" : "已隐藏桌面悬浮球，可在顶部或工具箱重新打开。");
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

        private void ClampToWorkArea()
        {
            if (_isMaximized) return;
            try
            {
                Rect wa = SystemParameters.WorkArea;
                if (Width > wa.Width) Width = wa.Width;
                if (Height > wa.Height) Height = wa.Height;
                if (Left < wa.Left) Left = wa.Left;
                if (Top < wa.Top) Top = wa.Top;
                if (Left + Width > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
                if (Top + Height > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
            }
            catch { }
        }

        private void SnapIfNearEdge()
        {
            if (_isMaximized) return;
            try
            {
                Rect wa = SystemParameters.WorkArea;
                if (Math.Abs((wa.Right - Width) - Left) < 28) Left = wa.Right - Width;
                if (Math.Abs((wa.Bottom - Height) - Top) < 28) Top = wa.Bottom - Height;
                if (Math.Abs(wa.Left - Left) < 20) Left = wa.Left;
                if (Math.Abs(wa.Top - Top) < 20) Top = wa.Top;
                ClampToWorkArea();
            }
            catch { }
        }

        private void ToggleMaximize()
        {
            Rect wa = SystemParameters.WorkArea;
            if (!_isMaximized)
            {
                _restoreBounds = new Rect(Left, Top, Width, Height);
                Left = wa.Left;
                Top = wa.Top;
                Width = wa.Width;
                Height = wa.Height;
                _isMaximized = true;
                if (_maxBtn != null) { _maxBtn.Content = "❐"; _maxBtn.ToolTip = "还原窗口"; }
            }
            else
            {
                Width = NormalWidth;
                Height = NormalHeight;
                Left = _restoreBounds.Width > 100 ? _restoreBounds.Left : Math.Max(wa.Left, wa.Right - NormalWidth);
                Top = _restoreBounds.Height > 100 ? _restoreBounds.Top : Math.Max(wa.Top, wa.Bottom - NormalHeight);
                _isMaximized = false;
                if (_maxBtn != null) { _maxBtn.Content = "□"; _maxBtn.ToolTip = "放大窗口"; }
            }
        }

        public void ShowPanel()
        {
            if (_restoreTrayBtn != null)
                _restoreTrayBtn.Visibility = _cfg.TrayHidden ? Visibility.Visible : Visibility.Collapsed;
            bool wasHidden = !IsVisible;
            if (wasHidden && !_isMaximized) PositionAtBottomRight(12);
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            if (wasHidden && !_isMaximized)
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

        public void SwitchToPageExternal(string key, string subKey)
        {
            if (!string.IsNullOrEmpty(key) && _pages.ContainsKey(key)) SwitchPage(key);
            if (!string.IsNullOrEmpty(subKey))
            {
                if (key == "proc") SwitchProcSub(subKey);
                else if (key == "clean") SwitchCleanSub(subKey);
                else if (key == "connect") SwitchConnectSub(subKey);
            }
        }

        public void ShowPairingPage()
        {
            ShowPanel();
            SwitchPage("connect");
            SwitchConnectSub("qr");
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
            Border outerFrame = new Border { BorderThickness = new Thickness(1) };
            outerFrame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            outerFrame.SetResourceReference(Border.BackgroundProperty, "BgBaseBrush");

            Grid shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ---- Custom Titlebar ----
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
                if (e.ClickCount == 2) { ToggleMaximize(); return; }
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    if (_isMaximized)
                    {
                        Point cur = PointToScreen(e.GetPosition(this));
                        _isMaximized = false;
                        Width = NormalWidth;
                        Height = NormalHeight;
                        Left = cur.X - NormalWidth / 2.0;
                        Top = Math.Max(SystemParameters.WorkArea.Top, cur.Y - 16);
                        if (_maxBtn != null) { _maxBtn.Content = "□"; _maxBtn.ToolTip = "放大窗口"; }
                    }
                    try { DragMove(); SnapIfNearEdge(); } catch { }
                }
            };

            DockPanel tbDock = new DockPanel();
            StackPanel winBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button ballBtn = MakeMiniCaptionBtn("悬浮球", 44, (s, e) => SetFloatingWidgetVisible(!_cfg.ShowFloatingWidget));
            ballBtn.FontSize = 10.5;
            ballBtn.ToolTip = "显示 / 隐藏桌面加速悬浮球";
            Button snapBtn = MakeMiniCaptionBtn("贴边", 36, (s, e) =>
            {
                if (_isMaximized)
                {
                    _isMaximized = false;
                    Width = NormalWidth;
                    Height = NormalHeight;
                    if (_maxBtn != null) { _maxBtn.Content = "□"; _maxBtn.ToolTip = "放大窗口"; }
                }
                PositionAtBottomRight(0);
                ShowToast("已贴合右下角边缘");
            });
            snapBtn.FontSize = 10.5;
            Button minBtn = MakeMiniCaptionBtn("─", 26, (s, e) => WindowState = WindowState.Minimized);
            minBtn.ToolTip = "最小化";
            _maxBtn = MakeMiniCaptionBtn("□", 26, (s, e) => ToggleMaximize());
            _maxBtn.ToolTip = "放大窗口";
            Button closeBtn = MakeMiniCaptionBtn("✕", 26, (s, e) => { Hide(); Win32.TrimSelfMemory(); });
            closeBtn.ToolTip = "收起到系统托盘";

            winBtns.Children.Add(ballBtn);
            winBtns.Children.Add(snapBtn);
            winBtns.Children.Add(minBtn);
            winBtns.Children.Add(_maxBtn);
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
            _titlePortTag.Text = " v" + AppVersion + (Win32.IsRunningAsAdmin() ? " · 管理员" : "");
            _titlePortTag.FontSize = 10;
            _titlePortTag.VerticalAlignment = VerticalAlignment.Center;
            _titlePortTag.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            titleLeft.Children.Add(_titlePortTag);
            tbDock.Children.Add(titleLeft);
            titleBar.Child = tbDock;
            Grid.SetRow(titleBar, 0);
            shell.Children.Add(titleBar);

            // ---- Main Body: 64px Left Icon Rail + Star Content ----
            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border sidebar = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(3, 8, 3, 6),
            };
            sidebar.SetResourceReference(Border.BackgroundProperty, "BgBarBrush");
            sidebar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Grid.SetColumn(sidebar, 0);

            Grid sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _brandImg.Width = 34;
            _brandImg.Height = 34;
            _brandImg.Margin = new Thickness(0, 0, 0, 8);
            _brandImg.HorizontalAlignment = HorizontalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(_brandImg, BitmapScalingMode.HighQuality);
            Grid.SetRow(_brandImg, 0);
            sideGrid.Children.Add(_brandImg);

            StackPanel navStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            navStack.Children.Add(MakeRailButton("proc", "进程", "M 3,4.5 C 3,3.7 3.7,3 4.5,3 L 8.5,3 C 9.3,3 10,3.7 10,4.5 L 10,8.5 C 10,9.3 9.3,10 8.5,10 L 4.5,10 C 3.7,10 3,9.3 3,8.5 Z M 3,13.5 C 3,12.7 3.7,12 4.5,12 L 8.5,12 C 9.3,12 10,12.7 10,13.5 L 10,17.5 C 10,18.3 9.3,19 8.5,19 L 4.5,19 C 3.7,19 3,18.3 3,17.5 Z M 12,13.5 C 12,12.7 12.7,12 13.5,12 L 17.5,12 C 18.3,12 19,12.7 19,13.5 L 19,17.5 C 19,18.3 18.3,19 17.5,19 L 13.5,19 C 12.7,19 12,18.3 12,17.5 Z M 15.5,2.2 L 19.8,6.5 L 15.5,10.8 L 11.2,6.5 Z"));
            navStack.Children.Add(MakeRailButton("home", "加速", "M 12.5,2.5 L 5.5,12.5 L 11,12.5 L 9.5,19.5 L 16.5,9.5 L 11,9.5 Z"));
            navStack.Children.Add(MakeRailButton("protect", "保护", "M 11,2.5 L 18,5.2 L 18,10.8 C 18,15.2 15,18.4 11,19.8 C 7,18.4 4,15.2 4,10.8 L 4,5.2 Z M 8,11 L 10.3,13.3 L 14.5,8.8"));
            navStack.Children.Add(MakeRailButton("clean", "存储", "M 10,4.5 A 7,7 0 1 0 17.5,12 L 10,12 Z M 12.4,2.5 L 12.4,9.6 L 19.5,9.6 A 7.1,7.1 0 0 0 12.4,2.5 Z"));
            navStack.Children.Add(MakeRailButton("tools", "工具", "M 4,4 L 10,4 L 10,10 L 4,10 Z M 12,4 L 18,4 L 18,10 L 12,10 Z M 4,12 L 10,12 L 10,18 L 4,18 Z M 15,12 L 15,18 M 12,15 L 18,15"));
            navStack.Children.Add(MakeRailButton("connect", "互联", "M 6.5,2.5 L 15.5,2.5 C 16.3,2.5 17,3.2 17,4 L 17,18 C 17,18.8 16.3,19.5 15.5,19.5 L 6.5,19.5 C 5.7,19.5 5,18.8 5,18 L 5,4 C 5,3.2 5.7,2.5 6.5,2.5 Z M 9.5,16.5 L 12.5,16.5"));
            navStack.Children.Add(MakeRailButton("settings", "外观", "M 4,6 L 18,6 M 4,11.5 L 18,11.5 M 4,17 L 18,17 M 8,4 L 8,8 M 14.5,9.5 L 14.5,13.5 M 10,15 L 10,19"));
            Grid.SetRow(navStack, 1);
            sideGrid.Children.Add(navStack);

            StackPanel foot = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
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

            Grid rightArea = new Grid();
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(rightArea, 1);

            Grid pageHost = new Grid { Margin = new Thickness(10, 8, 8, 6) };
            BuildPageProc();
            BuildPageHome();
            BuildPageProtect();
            BuildPageClean();
            BuildPageTools();
            BuildPageConnect();
            BuildPageSettings();
            foreach (KeyValuePair<string, UIElement> kv in _pages) pageHost.Children.Add(kv.Value);
            Grid.SetRow(pageHost, 0);
            rightArea.Children.Add(pageHost);

            Border statusBar = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 4, 10, 4),
            };
            statusBar.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            statusBar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            DockPanel sbDock = new DockPanel();
            _restoreTrayBtn = MakeButton("恢复托盘", false, (s, e) => SetTrayHidden(false));
            _restoreTrayBtn.Margin = new Thickness(6, 0, 0, 0);
            _restoreTrayBtn.Padding = new Thickness(7, 1, 7, 1);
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
                Height = 23,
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
                Height = 50,
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(0, 0, 0, 3),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
            };

            Grid g = new Grid();
            Border leftPill = new Border
            {
                Width = 3,
                Height = 18,
                CornerRadius = new CornerRadius(1.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1, 0, 0, 0),
                Visibility = Visibility.Collapsed,
            };
            leftPill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            g.Children.Add(leftPill);

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            Border circle = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent };
            System.Windows.Shapes.Path ico = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Width = 15.5,
                Height = 15.5,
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

            TextBlock lbl = new TextBlock { Text = label, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(lbl);
            g.Children.Add(sp);
            itemRoot.Child = g;

            itemRoot.MouseEnter += (s, e) => { if (_activePage != key) itemRoot.SetResourceReference(Border.BackgroundProperty, "SurfaceHoverBrush"); };
            itemRoot.MouseLeave += (s, e) => { if (_activePage != key) itemRoot.Background = Brushes.Transparent; };
            itemRoot.MouseLeftButtonUp += (s, e) => SwitchPage(key);

            _navItems[key] = new NavRailItem { Key = key, Root = itemRoot, Pill = leftPill, IconCircle = circle, IconPath = ico, Label = lbl };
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

            if (key == "proc") { RefreshProcesses(); RefreshStartupItems(); if (!_appsLoadedOnce) RefreshInstalledApps(); }
            if (key == "protect") { RefreshPopupRulesAndLogs(); RefreshAvStatus(); }
            if (key == "clean") { if (_junkChecks.Count == 0) RunJunkScan(); PopulateDrivesCombo(); }
            if (key == "tools") RefreshCustomShortcuts();
            if (key == "connect") { RefreshQrAndNetwork(); RefreshDevicesList(); RefreshTransferList(); RefreshClipboardHistory(); }
        }

        // ---- PAGE 1 (DEFAULT): 进程 / 自启 / 应用卸载 ----
        private void BuildPageProc()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border hero = MakeCard();
            hero.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            hero.Padding = new Thickness(8, 8, 8, 9);
            hero.Margin = new Thickness(0, 0, 0, 6);
            StackPanel hs = new StackPanel();

            // Row 1: 4 balanced rings (内存 / CPU / GPU / 系统盘)
            Grid ringsBand = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            ringsBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ringsBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ringsBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ringsBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement r1 = WrapRingWithCaption(_pRamRing, "内存"); Grid.SetColumn(r1, 0); ringsBand.Children.Add(r1);
            UIElement r2 = WrapRingWithCaption(_pCpuRing, "CPU"); Grid.SetColumn(r2, 1); ringsBand.Children.Add(r2);
            UIElement r3 = WrapRingWithCaption(_pGpuRing, "GPU"); Grid.SetColumn(r3, 2); ringsBand.Children.Add(r3);
            UIElement r4 = WrapRingWithCaption(_pDiskRing, "系统盘"); Grid.SetColumn(r4, 3); ringsBand.Children.Add(r4);
            hs.Children.Add(ringsBand);

            // Row 2: Vertical Capsules + Microsoft PC Manager style inline Boost button
            Grid actionBand = new Grid();
            actionBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
            actionBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            actionBand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            _pRamCap.HorizontalAlignment = HorizontalAlignment.Left; _pRamCap.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(_pRamCap, 0); actionBand.Children.Add(_pRamCap);
            _pTempCap.HorizontalAlignment = HorizontalAlignment.Left; Grid.SetColumn(_pTempCap, 1); actionBand.Children.Add(_pTempCap);

            _pBoostBtn = MakePrimaryButton("立即加速", (s, e) => RunQuickOptimize());
            _pBoostBtn.Height = 33;
            _pBoostBtn.FontSize = 13;
            _pBoostBtn.Padding = new Thickness(8, 0, 8, 0);
            _pBoostBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            _pBoostBtn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_pBoostBtn, 2);
            actionBand.Children.Add(_pBoostBtn);
            hs.Children.Add(actionBand);
            hero.Child = hs;
            Grid.SetRow(hero, 0);
            g.Children.Add(hero);

            // 3-way segmented switcher: 应用进程 | 开机自启 | 应用卸载
            Border segWrap = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 6) };
            segWrap.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            segWrap.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            UniformGrid segGrid = new UniformGrid { Columns = 3 };
            _segProcBtn = MakeButton("应用进程", false, (s, e) => SwitchProcSub("proc"));
            _segProcBtn.Padding = new Thickness(4, 4, 4, 4); _segProcBtn.FontSize = 11.8;
            _segStartBtn = MakeButton("开机自启", false, (s, e) => SwitchProcSub("start"));
            _segStartBtn.Padding = new Thickness(4, 4, 4, 4); _segStartBtn.FontSize = 11.8;
            _segAppsBtn = MakeButton("应用卸载", false, (s, e) => SwitchProcSub("apps"));
            _segAppsBtn.Padding = new Thickness(4, 4, 4, 4); _segAppsBtn.FontSize = 11.8;
            segGrid.Children.Add(_segProcBtn); segGrid.Children.Add(_segStartBtn); segGrid.Children.Add(_segAppsBtn);
            segWrap.Child = segGrid;
            Grid.SetRow(segWrap, 1);
            g.Children.Add(segWrap);

            Grid subHost = new Grid();
            _procSubPanel = BuildProcSubPanel();
            _startSubPanel = BuildStartSubPanel();
            _appsSubPanel = BuildAppsSubPanel();
            subHost.Children.Add(_procSubPanel);
            subHost.Children.Add(_startSubPanel);
            subHost.Children.Add(_appsSubPanel);
            Grid.SetRow(subHost, 2);
            g.Children.Add(subHost);

            SwitchProcSub("proc");
            _pages["proc"] = g;
        }

        private StackPanel WrapRingWithCaption(RingGaugeControl ring, string caption)
        {
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(ring);
            TextBlock cap = new TextBlock { Text = caption, FontSize = 10.2, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) };
            cap.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(cap);
            return sp;
        }

        private Button MakeRefreshButton(Action onRefresh)
        {
            RotateTransform rot = new RotateTransform();
            TextBlock glyph = new TextBlock
            {
                Text = "↻",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = rot,
            };
            Button btn = MakeButton("", false, (s, e) =>
            {
                DoubleAnimation anim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(560)))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                };
                rot.BeginAnimation(RotateTransform.AngleProperty, anim);
                if (onRefresh != null) onRefresh();
            });
            btn.Content = glyph;
            btn.Padding = new Thickness(7, 3, 7, 3);
            btn.ToolTip = "刷新列表";
            return btn;
        }

        private Grid BuildProcSubPanel()
        {
            Border card = MakeCard(); card.Margin = new Thickness(0); card.Padding = new Thickness(9, 7, 9, 7);
            Grid pg = new Grid();
            pg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Button rf = MakeRefreshButton(() => RefreshProcesses());
            DockPanel.SetDock(rf, Dock.Right); top.Children.Add(rf);
            _procSortBox.Template = _darkComboTpl; _procSortBox.Width = 74; _procSortBox.FontSize = 11; _procSortBox.Margin = new Thickness(0, 0, 4, 0);
            _procSortBox.Items.Add("按内存"); _procSortBox.Items.Add("按CPU"); _procSortBox.Items.Add("按GPU"); _procSortBox.SelectedIndex = 0;
            _procSortBox.SelectionChanged += (s, e) => RenderProcesses();
            DockPanel.SetDock(_procSortBox, Dock.Right); top.Children.Add(_procSortBox);
            _filterAppsBtn = MakeButton("应用", false, (s, e) => { _onlyAppsFilter = true; SyncProcFilterBtns(); RenderProcesses(); });
            _filterAppsBtn.Padding = new Thickness(7, 3, 7, 3); _filterAppsBtn.FontSize = 11; _filterAppsBtn.Margin = new Thickness(0, 0, 3, 0);
            DockPanel.SetDock(_filterAppsBtn, Dock.Right); top.Children.Add(_filterAppsBtn);
            _filterAllBtn = MakeButton("全部", true, (s, e) => { _onlyAppsFilter = false; SyncProcFilterBtns(); RenderProcesses(); });
            _filterAllBtn.Padding = new Thickness(7, 3, 7, 3); _filterAllBtn.FontSize = 11; _filterAllBtn.Margin = new Thickness(0, 0, 3, 0);
            DockPanel.SetDock(_filterAllBtn, Dock.Right); top.Children.Add(_filterAllBtn);
            StyleDarkTextBox(_procSearchBox); _procSearchBox.Margin = new Thickness(0, 0, 4, 0); _procSearchBox.Padding = new Thickness(6, 3, 6, 3);
            _procSearchBox.FontSize = 11.2; _procSearchBox.TextChanged += (s, e) => RenderProcesses();
            top.Children.Add(_procSearchBox);
            Grid.SetRow(top, 0); pg.Children.Add(top);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _procListPanel.Children.Add(new TextBlock { Text = "正在加载进程与应用图标…", Margin = new Thickness(6, 8, 6, 8), FontSize = 11.5 });
            sv.Content = _procListPanel;
            Grid.SetRow(sv, 1); pg.Children.Add(sv);
            card.Child = pg;
            Grid wrap = new Grid(); wrap.Children.Add(card); return wrap;
        }

        private Grid BuildStartSubPanel()
        {
            Border card = MakeCard(); card.Margin = new Thickness(0); card.Padding = new Thickness(9, 7, 9, 7);
            Grid sg = new Grid();
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Button rf = MakeRefreshButton(() => RefreshStartupItems());
            DockPanel.SetDock(rf, Dock.Right); top.Children.Add(rf);
            _procCountHint.Text = "用户级自启支持无损一键启停"; _procCountHint.FontSize = 11.2; _procCountHint.VerticalAlignment = VerticalAlignment.Center;
            _procCountHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); top.Children.Add(_procCountHint);
            Grid.SetRow(top, 0); sg.Children.Add(top);

            Border ownCard = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 5) };
            ownCard.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush"); ownCard.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            DockPanel ownRow = new DockPanel();
            _ownLogoImg.Width = 22; _ownLogoImg.Height = 22; _ownLogoImg.Margin = new Thickness(0, 0, 8, 0);
            RenderOptions.SetBitmapScalingMode(_ownLogoImg, BitmapScalingMode.HighQuality);
            DockPanel.SetDock(_ownLogoImg, Dock.Left); ownRow.Children.Add(_ownLogoImg);
            _ownAutoStartCheck.Content = "开机自动启动云霄电脑管家"; _ownAutoStartCheck.IsChecked = _butler.GetOwnAutostart();
            _ownAutoStartCheck.FontSize = 11.8; _ownAutoStartCheck.VerticalAlignment = VerticalAlignment.Center;
            _ownAutoStartCheck.SetResourceReference(CheckBox.ForegroundProperty, "TextStrongBrush");
            _ownAutoStartCheck.Checked += (s, e) => { _butler.SetOwnAutostart(true); _cfg.Autostart = true; ConfigStore.Save(_cfg); ShowToast("已开启管家开机自启"); };
            _ownAutoStartCheck.Unchecked += (s, e) => { _butler.SetOwnAutostart(false); _cfg.Autostart = false; ConfigStore.Save(_cfg); ShowToast("已关闭管家开机自启"); };
            ownRow.Children.Add(_ownAutoStartCheck); ownCard.Child = ownRow;
            Grid.SetRow(ownCard, 1); sg.Children.Add(ownCard);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sv.Content = _startupListPanel;
            Grid.SetRow(sv, 2); sg.Children.Add(sv);
            card.Child = sg;
            Grid wrap = new Grid(); wrap.Children.Add(card); return wrap;
        }

        private Grid BuildAppsSubPanel()
        {
            Border card = MakeCard(); card.Margin = new Thickness(0); card.Padding = new Thickness(9, 7, 9, 7);
            Grid ag = new Grid();
            ag.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ag.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ag.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            Button rf = MakeRefreshButton(() => RefreshInstalledApps());
            DockPanel.SetDock(rf, Dock.Right); top.Children.Add(rf);
            _appSortBox.Template = _darkComboTpl; _appSortBox.Width = 78; _appSortBox.FontSize = 11; _appSortBox.Margin = new Thickness(0, 0, 4, 0);
            _appSortBox.Items.Add("按大小"); _appSortBox.Items.Add("按名称"); _appSortBox.Items.Add("按日期"); _appSortBox.SelectedIndex = 0;
            _appSortBox.SelectionChanged += (s, e) => RenderInstalledApps();
            DockPanel.SetDock(_appSortBox, Dock.Right); top.Children.Add(_appSortBox);
            StyleDarkTextBox(_appSearchBox); _appSearchBox.Margin = new Thickness(0, 0, 4, 0); _appSearchBox.Padding = new Thickness(6, 3, 6, 3);
            _appSearchBox.FontSize = 11.2; _appSearchBox.TextChanged += (s, e) => RenderInstalledApps();
            top.Children.Add(_appSearchBox);
            Grid.SetRow(top, 0); ag.Children.Add(top);

            _appsStatText.Text = "正在读取已安装应用…"; _appsStatText.FontSize = 10.6; _appsStatText.Margin = new Thickness(2, 0, 0, 4);
            _appsStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            Grid.SetRow(_appsStatText, 1); ag.Children.Add(_appsStatText);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sv.Content = _appsListPanel;
            Grid.SetRow(sv, 2); ag.Children.Add(sv);
            card.Child = ag;
            Grid wrap = new Grid(); wrap.Children.Add(card); return wrap;
        }

        private void SwitchProcSub(string sub)
        {
            _procSubMode = sub;
            _procSubPanel.Visibility = (sub == "proc") ? Visibility.Visible : Visibility.Collapsed;
            _startSubPanel.Visibility = (sub == "start") ? Visibility.Visible : Visibility.Collapsed;
            _appsSubPanel.Visibility = (sub == "apps") ? Visibility.Visible : Visibility.Collapsed;

            ApplySegStyle(_segProcBtn, sub == "proc");
            ApplySegStyle(_segStartBtn, sub == "start");
            ApplySegStyle(_segAppsBtn, sub == "apps");

            if (sub == "apps" && !_appsLoadedOnce) RefreshInstalledApps();
        }

        private void ApplySegStyle(Button btn, bool active)
        {
            if (btn == null) return;
            if (active)
            {
                btn.SetResourceReference(Button.BackgroundProperty, "SurfaceBrush");
                btn.SetResourceReference(Button.BorderBrushProperty, "BorderStrongBrush");
                btn.SetResourceReference(Button.ForegroundProperty, "AccentBrush");
                btn.BorderThickness = new Thickness(1);
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.BorderBrush = Brushes.Transparent;
                btn.SetResourceReference(Button.ForegroundProperty, "MutedBrush");
                btn.BorderThickness = new Thickness(1);
            }
        }

        private void SyncProcFilterBtns()
        {
            _filterAllBtn.SetResourceReference(Button.BorderBrushProperty, !_onlyAppsFilter ? "BorderStrongBrush" : "BorderBrush");
            _filterAppsBtn.SetResourceReference(Button.BorderBrushProperty, _onlyAppsFilter ? "BorderStrongBrush" : "BorderBrush");
        }

        private void kb_StartKill(int pid)
        {
            ShowToast("正在结束进程 PID " + pid + " …");
            Task.Factory.StartNew(() =>
            {
                string msg;
                _butler.KillProcess(pid, out msg);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ShowToast(msg);
                    RefreshProcesses();
                }));
            });
        }

        private void RefreshProcesses()
        {
            Task.Factory.StartNew(() => _butler.GetProcesses(), TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null) { _procCache = t.Result; RenderProcesses(); }
                }));
            });
        }

        private void RenderProcesses()
        {
            string kw = (_procSearchBox.Text ?? "").Trim().ToLowerInvariant();
            bool byCpu = (_procSortBox.SelectedIndex == 1);
            bool byGpu = (_procSortBox.SelectedIndex == 2);
            List<ProcessItemDto> items = _procCache.Where(p =>
                (!_onlyAppsFilter || p.Category == "应用") &&
                (string.IsNullOrEmpty(kw) || (p.Name + " " + p.Title).ToLowerInvariant().Contains(kw))).ToList();
            double maxMem = 128.0;
            double maxGpu = 10.0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].MemMB > maxMem) maxMem = items[i].MemMB;
                if (items[i].GpuPercent > maxGpu) maxGpu = items[i].GpuPercent;
            }
            if (byGpu) items.Sort((a, b) => { int c = b.GpuPercent.CompareTo(a.GpuPercent); return c != 0 ? c : b.MemMB.CompareTo(a.MemMB); });
            else if (byCpu) items.Sort((a, b) => { int c = b.CpuPercent.CompareTo(a.CpuPercent); return c != 0 ? c : b.MemMB.CompareTo(a.MemMB); });
            else items.Sort((a, b) => b.MemMB.CompareTo(a.MemMB));

            int appCnt = 0;
            for (int i = 0; i < _procCache.Count; i++) if (_procCache[i].Category == "应用") appCnt++;
            _segProcBtn.Content = string.Format("进程 ({0}/{1})", appCnt, _procCache.Count);
            if (_cardAppsNumRun != null) _cardAppsNumRun.Text = appCnt.ToString();

            _procListPanel.Children.Clear();
            int show = Math.Min(65, items.Count);
            for (int i = 0; i < show; i++)
            {
                ProcessItemDto p = items[i];
                int capturedPid = p.Pid; string capturedName = p.Name;
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 5, 4, 5) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                Image appIcon = new Image { Width = 26, Height = 26, Source = IconCache.GetBitmapSource(p.IconKey), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(appIcon, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(appIcon, Dock.Left); dp.Children.Add(appIcon);

                if (p.Protected)
                {
                    Border badge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                    badge.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                    TextBlock tag = new TextBlock { Text = "保护", FontSize = 10 }; tag.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                    badge.Child = tag; DockPanel.SetDock(badge, Dock.Right); dp.Children.Add(badge);
                }
                else
                {
                    Button kb = MakeButton("结束", false, (s, e) =>
                    {
                        if (MessageBox.Show("确定结束进程「" + capturedName + "」(PID " + capturedPid + ")？", "确认结束进程", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                        kb_StartKill(capturedPid);
                    });
                    kb.Padding = new Thickness(8, 2, 8, 2); kb.FontSize = 10.8; kb.Margin = new Thickness(6, 0, 0, 0); kb.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(kb, Dock.Right); dp.Children.Add(kb);
                }

                StackPanel memBox = new StackPanel { Width = 66, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0) };
                string metricText = byGpu ? string.Format("GPU {0:F1}%", p.GpuPercent) : (byCpu ? string.Format("CPU {0:F1}%", p.CpuPercent) : (p.MemMB.ToString("F0") + "M"));
                double barRatio = byGpu ? Math.Min(1.0, p.GpuPercent / maxGpu) : (byCpu ? Math.Min(1.0, p.CpuPercent / 50.0) : Math.Min(1.0, p.MemMB / maxMem));
                bool isWarn = byGpu ? (p.GpuPercent >= 25.0) : (byCpu ? (p.CpuPercent >= 25.0) : (p.MemMB > 500));
                TextBlock memTxt = new TextBlock { Text = metricText, FontSize = (byGpu || byCpu) ? 10.5 : 11.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right };
                memTxt.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); memBox.Children.Add(memTxt);
                Border barTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 0, 0) };
                barTrack.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                Border barFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, 66.0 * barRatio) };
                barFill.SetResourceReference(Border.BackgroundProperty, isWarn ? "WarnBrush" : "CapsuleFillBrush");
                barTrack.Child = barFill; memBox.Children.Add(barTrack);
                DockPanel.SetDock(memBox, Dock.Right); dp.Children.Add(memBox);

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock title = new TextBlock { Text = string.IsNullOrEmpty(p.Title) ? p.Name : p.Title, FontSize = 12.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); info.Children.Add(title);
                string subInfo = byGpu
                    ? string.Format("{0} · {1:F0}M · CPU {2:F1}%", p.Name, p.MemMB, p.CpuPercent)
                    : (byCpu
                        ? string.Format("{0} · {1:F0}M · GPU {2:F1}%", p.Name, p.MemMB, p.GpuPercent)
                        : string.Format("CPU {0:F1}% · GPU {1:F1}%", p.CpuPercent, p.GpuPercent));
                TextBlock sub = new TextBlock { Text = subInfo, FontSize = 9.8, TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); info.Children.Add(sub);
                dp.Children.Add(info); row.Child = dp; _procListPanel.Children.Add(row);
            }
        }

        private void RefreshStartupItems()
        {
            List<StartupItemDto> items = _butler.GetStartupItems();
            int enCnt = 0; for (int i = 0; i < items.Count; i++) if (items[i].Enabled) enCnt++;
            _segStartBtn.Content = string.Format("自启 ({0}/{1})", enCnt, items.Count);
            if (_cardStartNumRun != null) _cardStartNumRun.Text = enCnt.ToString();

            _startupListPanel.Children.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                StartupItemDto it = items[i];
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 5, 4, 5) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                Image appIcon = new Image { Width = 26, Height = 26, Source = IconCache.GetBitmapSource(it.IconKey), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(appIcon, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(appIcon, Dock.Left); dp.Children.Add(appIcon);

                if (it.ReadOnly)
                {
                    Border roBadge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center };
                    roBadge.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                    TextBlock ro = new TextBlock { Text = "系统", FontSize = 10 }; ro.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
                    roBadge.Child = ro; DockPanel.SetDock(roBadge, Dock.Right); dp.Children.Add(roBadge);
                }
                else
                {
                    string idCap = it.Id; bool nextEn = !it.Enabled;
                    Button tb = MakeButton(it.Enabled ? "禁用" : "启用", !it.Enabled, (s, e) =>
                    {
                        string msg; _butler.ToggleStartupItem(idCap, nextEn, out msg); ShowToast(msg); RefreshStartupItems(); _telemetry.TriggerMetaRefresh();
                    });
                    tb.Padding = new Thickness(8, 2, 8, 2); tb.FontSize = 10.8; tb.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(tb, Dock.Right); dp.Children.Add(tb);
                }

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock title = new TextBlock { Text = it.Name, FontSize = 12.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, it.Enabled ? "TextStrongBrush" : "DimBrush"); info.Children.Add(title);
                TextBlock sub = new TextBlock { Text = (it.Enabled ? "已启用 · " : "已禁用 · ") + it.Source, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); info.Children.Add(sub);
                dp.Children.Add(info); row.Child = dp; _startupListPanel.Children.Add(row);
            }
        }

        private void RefreshInstalledApps()
        {
            _appsLoadedOnce = true;
            _appsStatText.Text = "正在读取已安装应用与图标…";
            Task.Factory.StartNew(() => _butler.GetInstalledApps(), TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    {
                        _appsCache = t.Result;
                        _segAppsBtn.Content = string.Format("卸载 ({0})", _appsCache.Count);
                        if (_cardInstalledNumRun != null) _cardInstalledNumRun.Text = _appsCache.Count.ToString();
                        RenderInstalledApps();
                    }
                }));
            });
        }

        private void RenderInstalledApps()
        {
            string kw = (_appSearchBox.Text ?? "").Trim().ToLowerInvariant();
            List<InstalledAppDto> items = _appsCache.Where(a =>
                string.IsNullOrEmpty(kw) || (a.Name + " " + a.Publisher).ToLowerInvariant().Contains(kw)).ToList();

            if (_appSortBox.SelectedIndex == 1) items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            else if (_appSortBox.SelectedIndex == 2) items.Sort((a, b) => string.Compare(b.InstallDate, a.InstallDate, StringComparison.Ordinal));
            else items.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));

            long totalBytes = 0;
            for (int i = 0; i < items.Count; i++) totalBytes += items[i].SizeBytes;
            _appsStatText.Text = string.Format("共 {0} 款软件 · 估算占用 {1}", items.Count, FormatUtil.Bytes(totalBytes));

            _appsListPanel.Children.Clear();
            int show = Math.Min(400, items.Count);
            for (int i = 0; i < show; i++)
            {
                InstalledAppDto app = items[i];
                string idCap = app.Id; string nameCap = app.Name; string locCap = app.InstallLocation; string scopeCap = app.Scope;
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 6, 4, 6) };
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();

                Image ico = new Image { Width = 28, Height = 28, Source = IconCache.GetBitmapSource(app.IconKey), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(ico, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(ico, Dock.Left); dp.Children.Add(ico);

                if (app.IsSelf)
                {
                    Border selfBadge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
                    selfBadge.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                    TextBlock sbTxt = new TextBlock { Text = "本应用", FontSize = 10 }; sbTxt.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                    selfBadge.Child = sbTxt; DockPanel.SetDock(selfBadge, Dock.Right); dp.Children.Add(selfBadge);
                }
                else
                {
                    Button ub = null;
                    ub = MakeButton("卸载", false, (s, e) =>
                    {
                        if (MessageBox.Show("确定卸载「" + nameCap + "」？" + (scopeCap == "商店/MSIX" ? "\n（商店应用将直接从当前账户卸载）" : "\n（将启动官方卸载程序）"), "确认卸载应用", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        ub.IsEnabled = false;
                        ub.Content = "卸载中…";
                        ShowToast("正在卸载「" + nameCap + "」…");
                        Task.Factory.StartNew(() =>
                        {
                            string msg;
                            bool ok = _butler.LaunchUninstall(idCap, out msg);
                            return Tuple.Create(ok, msg);
                        }, TaskCreationOptions.LongRunning).ContinueWith(t =>
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bool ok = t.Status == TaskStatus.RanToCompletion && t.Result != null && t.Result.Item1;
                                string msg = (t.Status == TaskStatus.RanToCompletion && t.Result != null) ? t.Result.Item2 : "卸载执行异常，请重试。";
                                ShowToast(msg);
                                if (ok)
                                {
                                    _telemetry.TriggerMetaRefresh();
                                    if (scopeCap == "商店/MSIX")
                                    {
                                        _appsCache.RemoveAll(x => x.Id == idCap);
                                        _segAppsBtn.Content = string.Format("卸载 ({0})", _appsCache.Count);
                                        if (_cardInstalledNumRun != null) _cardInstalledNumRun.Text = _appsCache.Count.ToString();
                                        RenderInstalledApps();
                                        RefreshInstalledApps();
                                    }
                                    else
                                    {
                                        ub.IsEnabled = true;
                                        ub.Content = "卸载";
                                    }
                                }
                                else
                                {
                                    ub.IsEnabled = true;
                                    ub.Content = "卸载";
                                    if (MessageBox.Show(msg + "\n\n是否打开 Windows「已安装的应用」设置页手动处理？", "卸载提示", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                                    {
                                        string dm; ProtectionManager.OpenSystemUri("ms-settings:appsfeatures", out dm);
                                    }
                                }
                            }));
                        });
                    });
                    ub.Padding = new Thickness(8, 2, 8, 2); ub.FontSize = 10.8; ub.Margin = new Thickness(4, 0, 0, 0); ub.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(ub, Dock.Right); dp.Children.Add(ub);
                }

                if (!string.IsNullOrEmpty(locCap) && Directory.Exists(locCap))
                {
                    Button db = MakeButton("目录", false, (s, e) => SystemButler.RevealInExplorer(locCap));
                    db.Padding = new Thickness(6, 2, 6, 2); db.FontSize = 10.5; db.Margin = new Thickness(4, 0, 0, 0); db.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(db, Dock.Right); dp.Children.Add(db);
                }

                TextBlock sz = new TextBlock { Text = app.SizeBytes > 0 ? FormatUtil.Bytes(app.SizeBytes) : "--", FontSize = 11, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0) };
                sz.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                DockPanel.SetDock(sz, Dock.Right); dp.Children.Add(sz);

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock title = new TextBlock { Text = app.Name, FontSize = 12.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); info.Children.Add(title);
                string subText = string.Format("{0}{1}{2}", string.IsNullOrEmpty(app.Version) ? "" : ("v" + app.Version + " · "), string.IsNullOrEmpty(app.Publisher) ? app.Scope : app.Publisher, string.IsNullOrEmpty(app.InstallDate) ? "" : (" · " + app.InstallDate));
                TextBlock sub = new TextBlock { Text = subText, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); info.Children.Add(sub);
                dp.Children.Add(info); row.Child = dp; _appsListPanel.Children.Add(row);
            }
        }

        // ---- PAGE 2: 加速与体检 ----
        private void BuildPageHome()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();

            Border hero = MakeCard();
            hero.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            hero.Padding = new Thickness(12, 10, 12, 10);
            StackPanel hs = new StackPanel();

            DockPanel headRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(_scoreRing, Dock.Right); headRow.Children.Add(_scoreRing);
            StackPanel hTitles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock bigTitle = new TextBlock { Text = "一键加速，飞速如新", FontSize = 19, FontWeight = FontWeights.Bold };
            bigTitle.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            _uptimeText.Text = "运行时间: --"; _uptimeText.FontSize = 10.5; _uptimeText.Margin = new Thickness(0, 2, 0, 0);
            _uptimeText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            hTitles.Children.Add(bigTitle); hTitles.Children.Add(_uptimeText);
            headRow.Children.Add(hTitles); hs.Children.Add(headRow);

            UniformGrid capsRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 8) };
            _hRamCap.HorizontalAlignment = HorizontalAlignment.Center; _hTempCap.HorizontalAlignment = HorizontalAlignment.Center;
            capsRow.Children.Add(_hRamCap); capsRow.Children.Add(_hTempCap); hs.Children.Add(capsRow);

            UniformGrid btnRow = new UniformGrid { Columns = 2 };
            _btnHealthOpt = MakePrimaryButton("一键加速", (s, e) => RunQuickOptimize()); _btnHealthOpt.Margin = new Thickness(0, 0, 4, 0);
            _btnHealthScan = MakeButton("全面体检", false, (s, e) => RunHealthScan()); _btnHealthScan.Margin = new Thickness(4, 0, 0, 0);
            btnRow.Children.Add(_btnHealthOpt); btnRow.Children.Add(_btnHealthScan); hs.Children.Add(btnRow);

            _smartBoostCheck.Content = string.Format("自动智能加速（内存 ≥{0}% 或临时 ≥1GB 时自动释放）", _cfg.SmartBoostRamThreshold);
            _smartBoostCheck.IsChecked = _cfg.SmartBoostEnabled;
            _smartBoostCheck.FontSize = 11; _smartBoostCheck.Margin = new Thickness(0, 7, 0, 0);
            _smartBoostCheck.SetResourceReference(CheckBox.ForegroundProperty, "MutedBrush");
            _smartBoostCheck.Checked += (s, e) => { _cfg.SmartBoostEnabled = true; ConfigStore.Save(_cfg); ShowToast("已开启自动智能加速"); };
            _smartBoostCheck.Unchecked += (s, e) => { _cfg.SmartBoostEnabled = false; ConfigStore.Save(_cfg); ShowToast("已关闭自动智能加速"); };
            hs.Children.Add(_smartBoostCheck);

            _issuesPanel.Margin = new Thickness(0, 5, 0, 0); hs.Children.Add(_issuesPanel);
            hero.Child = hs; sp.Children.Add(hero);

            // Battery Health Card
            Border batCard = MakeCard();
            DockPanel batDock = new DockPanel();
            _batHealthRing.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(_batHealthRing, Dock.Left); batDock.Children.Add(_batHealthRing);
            StackPanel batBtns = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            Button btnBatRef = MakeButton("刷新", false, (s, e) => { _telemetry.TriggerBatteryHealthRefresh(true); ShowToast("正在刷新电池健康度…"); });
            btnBatRef.FontSize = 10.2; btnBatRef.Padding = new Thickness(8, 3, 8, 3); btnBatRef.Margin = new Thickness(0, 0, 0, 4);
            Button btnBatRep = MakeButton("报告", false, (s, e) => { string m; TelemetryEngine.GenerateAndOpenBatteryReportHtml(out m); ShowToast(m); });
            btnBatRep.FontSize = 10.2; btnBatRep.Padding = new Thickness(8, 3, 8, 3);
            batBtns.Children.Add(btnBatRef); batBtns.Children.Add(btnBatRep);
            DockPanel.SetDock(batBtns, Dock.Right); batDock.Children.Add(batBtns);
            StackPanel batInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _batTitleText.Text = "电池健康度检测中…"; _batTitleText.FontSize = 12.6; _batTitleText.FontWeight = FontWeights.Bold;
            _batTitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            _batCapText.Text = "正在读取电池设计容量与满充容量"; _batCapText.FontSize = 10.5; _batCapText.Margin = new Thickness(0, 2, 0, 0); _batCapText.TextTrimming = TextTrimming.CharacterEllipsis;
            _batCapText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            _batMetaText.Text = "--"; _batMetaText.FontSize = 10.2; _batMetaText.Margin = new Thickness(0, 1, 0, 0); _batMetaText.TextTrimming = TextTrimming.CharacterEllipsis;
            _batMetaText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            batInfo.Children.Add(_batTitleText); batInfo.Children.Add(_batCapText); batInfo.Children.Add(_batMetaText);
            batDock.Children.Add(batInfo);
            batCard.Child = batDock; sp.Children.Add(batCard);

            _cardPopupNumRun = new Run("0") { FontWeight = FontWeights.Bold }; _cardPopupNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard("M 11,2.5 L 18,5.2 L 18,10.8 C 18,15.2 15,18.4 11,19.8 C 7,18.4 4,15.2 4,10.8 L 4,5.2 Z M 8,11 L 10.3,13.3 L 14.5,8.8", "系统保护与病毒查杀", new Inline[] { new Run("Windows Defender · 已拦截弹窗 "), _cardPopupNumRun, new Run(" 次") }, () => SwitchPage("protect")));

            _cardDiskNumRun = new Run("-- GB") { FontWeight = FontWeights.Bold }; _cardDiskNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard("M 3,8 L 19,8 L 19,16 C 19,17 18,17.5 17,17.5 L 5,17.5 C 4,17.5 3,17 3,16 Z M 6.5,12.8 L 8,12.8 M 10.5,12.8 L 11,12.8", "存储与重复文件管理", new Inline[] { new Run("系统盘可用空间: "), _cardDiskNumRun }, () => SwitchPage("clean")));

            _cardAppsNumRun = new Run("--") { FontWeight = FontWeights.Bold }; _cardAppsNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard("M 3,4 L 18,4 L 18,17 L 3,17 Z M 3,8 L 18,8 M 8,11 L 8,14 M 12,11 L 15,11", "应用进程管理", new Inline[] { new Run("当前有 "), _cardAppsNumRun, new Run(" 个应用进行中") }, () => { SwitchPage("proc"); SwitchProcSub("proc"); _onlyAppsFilter = true; SyncProcFilterBtns(); RenderProcesses(); }));

            _cardStartNumRun = new Run("--") { FontWeight = FontWeights.Bold }; _cardStartNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard("M 11,3 L 11,10.5 M 6.5,5.5 A 6.5,6.5 0 1 0 15.5,5.5", "开机启动项管理", new Inline[] { new Run("当前已启用 "), _cardStartNumRun, new Run(" 项开机自启") }, () => { SwitchPage("proc"); SwitchProcSub("start"); }));

            _cardInstalledNumRun = new Run("--") { FontWeight = FontWeights.Bold }; _cardInstalledNumRun.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
            sp.Children.Add(MakeEntryCard("M 4,6 L 18,6 M 8.5,6 L 9.2,3.5 L 12.8,3.5 L 13.5,6 M 6,6 L 6.8,18.2 C 6.9,19 7.5,19.5 8.3,19.5 L 13.7,19.5 C 14.5,19.5 15.1,19 15.2,18.2 L 16,6", "应用卸载管理", new Inline[] { new Run("已安装 "), _cardInstalledNumRun, new Run(" 款软件，点击清理") }, () => { SwitchPage("proc"); SwitchProcSub("apps"); }));

            sp.Children.Add(MakeRingChartCard("CPU 实时曲线", _hCpuRing, _cpuSubText, _cpuLine, _cpuArea));
            sp.Children.Add(MakeRingChartCard("内存实时曲线", _hMemRing, _ramSubText, _ramLine, _ramArea));
            sp.Children.Add(MakeRingChartCard("GPU 实时曲线", _hGpuRing, _gpuSubText, _gpuLine, _gpuArea));

            Border ioCard = MakeCard();
            UniformGrid ug = new UniformGrid { Columns = 3 };
            ug.Children.Add(MakeMiniStat("网络 ↓", _netDownText)); ug.Children.Add(MakeMiniStat("网络 ↑", _netUpText)); ug.Children.Add(MakeMiniStat("磁盘 R/W", _diskIoText));
            ioCard.Child = ug; sp.Children.Add(ioCard);

            sv.Content = sp; _pages["home"] = sv;
        }

        // ---- PAGE 3: 系统保护 (Defender + 主防检测 + 弹窗拦截 + 修复) ----
        private void BuildPageProtect()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("系统保护与弹窗拦截", "检测系统主防与 Defender 状态，拦截第三方广告弹窗"));

            Border defCard = MakeCard();
            defCard.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            StackPanel ds = new StackPanel();

            DockPanel defHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _avBadge.CornerRadius = new CornerRadius(10);
            _avBadge.Padding = new Thickness(8, 2, 8, 2);
            _avBadge.VerticalAlignment = VerticalAlignment.Center;
            _avBadge.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            _avBadgeText.Text = "检测中"; _avBadgeText.FontSize = 10.2; _avBadgeText.FontWeight = FontWeights.Bold;
            _avBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            _avBadge.Child = _avBadgeText;
            DockPanel.SetDock(_avBadge, Dock.Right); defHdr.Children.Add(_avBadge);

            TextBlock dt = new TextBlock { Text = "安全引擎与病毒查杀", FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            dt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); defHdr.Children.Add(dt);
            ds.Children.Add(defHdr);

            Border avBox = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 0, 0, 8) };
            avBox.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            avBox.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            StackPanel avs = new StackPanel();
            _avHeadlineText.Text = "正在检测系统安全引擎…"; _avHeadlineText.FontSize = 11.8; _avHeadlineText.FontWeight = FontWeights.Bold; _avHeadlineText.TextWrapping = TextWrapping.Wrap;
            _avHeadlineText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); avs.Children.Add(_avHeadlineText);
            _defStatusText.Text = "就绪 · 准备调用 Windows Defender 或跳转安全中心"; _defStatusText.FontSize = 10.8; _defStatusText.Margin = new Thickness(0, 3, 0, 0); _defStatusText.TextWrapping = TextWrapping.Wrap;
            _defStatusText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); avs.Children.Add(_defStatusText);
            avBox.Child = avs; ds.Children.Add(avBox);

            UniformGrid dBtns = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 6) };
            _btnDefQuick = MakePrimaryButton("快速查杀", (s, e) => RunDefenderScan(false)); _btnDefQuick.Margin = new Thickness(0, 0, 4, 0);
            _btnDefFull = MakeButton("全盘查杀", false, (s, e) => RunDefenderScan(true)); _btnDefFull.Margin = new Thickness(2, 0, 2, 0);
            _btnDefCancel = MakeButton("取消", false, (s, e) => { if (_defCts != null) _defCts.Cancel(); }); _btnDefCancel.IsEnabled = false; _btnDefCancel.Margin = new Thickness(4, 0, 0, 0);
            dBtns.Children.Add(_btnDefQuick); dBtns.Children.Add(_btnDefFull); dBtns.Children.Add(_btnDefCancel);
            ds.Children.Add(dBtns);

            // Direct one-click guidance bar for Windows Security / Threat Protection / Active AV
            UniformGrid guideBtns = new UniformGrid { Columns = 3 };
            _btnOpenThreatUi = MakeButton("威胁防护页", false, (s, e) => { string m; ProtectionManager.OpenSystemUri("windowsdefender://threat", out m); ShowToast(m); });
            _btnOpenThreatUi.FontSize = 10.8; _btnOpenThreatUi.Padding = new Thickness(4, 5, 4, 5); _btnOpenThreatUi.Margin = new Thickness(0, 0, 3, 0);
            _btnOpenThreatUi.ToolTip = "直达 Windows 安全中心「病毒和威胁防护」（可开启定期扫描）";

            _btnOpenSecCenter = MakeButton("安全中心", false, (s, e) => { string m; ProtectionManager.OpenSystemUri("windowsdefender://", out m); ShowToast(m); });
            _btnOpenSecCenter.FontSize = 10.8; _btnOpenSecCenter.Padding = new Thickness(4, 5, 4, 5); _btnOpenSecCenter.Margin = new Thickness(2, 0, 2, 0);

            _btnOpenActiveAv = MakeButton("刷新引擎", false, (s, e) => OnActiveAvBtnClick());
            _btnOpenActiveAv.FontSize = 10.8; _btnOpenActiveAv.Padding = new Thickness(4, 5, 4, 5); _btnOpenActiveAv.Margin = new Thickness(3, 0, 0, 0);

            guideBtns.Children.Add(_btnOpenThreatUi); guideBtns.Children.Add(_btnOpenSecCenter); guideBtns.Children.Add(_btnOpenActiveAv);
            ds.Children.Add(guideBtns);

            defCard.Child = ds; sp.Children.Add(defCard);

            Border popCard = MakeCard();
            StackPanel ps = new StackPanel();
            DockPanel pHead = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Button scanPopBtn = MakeButton("立即扫描", false, (s, e) =>
            {
                int n = _protection.ScanAndBlockPopupsOnce();
                RefreshPopupRulesAndLogs();
                ShowToast(string.Format("弹窗扫描完成，本次关闭 {0} 个广告弹窗。", n));
            });
            scanPopBtn.Padding = new Thickness(9, 3, 9, 3); scanPopBtn.FontSize = 11.2;
            DockPanel.SetDock(scanPopBtn, Dock.Right); pHead.Children.Add(scanPopBtn);
            TextBlock pt = new TextBlock { Text = "应用弹窗管理", FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            pt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); pHead.Children.Add(pt);
            ps.Children.Add(pHead);

            _popupToggleCheck.Content = "开启后台静默广告弹窗拦截（安全白名单保护系统进程）";
            _popupToggleCheck.IsChecked = _cfg.PopupBlockEnabled; _popupToggleCheck.FontSize = 11.5;
            _popupToggleCheck.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush");
            _popupToggleCheck.Checked += (s, e) => { _cfg.PopupBlockEnabled = true; ConfigStore.Save(_cfg); ShowToast("已开启弹窗拦截"); };
            _popupToggleCheck.Unchecked += (s, e) => { _cfg.PopupBlockEnabled = false; ConfigStore.Save(_cfg); ShowToast("已关闭弹窗拦截"); };
            ps.Children.Add(_popupToggleCheck);

            _popupStatText.FontSize = 11; _popupStatText.Margin = new Thickness(0, 4, 0, 6);
            _popupStatText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); ps.Children.Add(_popupStatText);

            DockPanel addRuleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button addRuleBtn = MakePrimaryButton("添加规则", (s, e) =>
            {
                string r = (_popupRuleBox.Text ?? "").Trim();
                if (r.Length < 2) { ShowToast("请输入至少 2 个字符的进程名或标题关键词"); return; }
                lock (_cfg)
                {
                    if (_cfg.PopupRules == null) _cfg.PopupRules = new List<string>();
                    if (!_cfg.PopupRules.Any(x => string.Equals(x, r, StringComparison.OrdinalIgnoreCase)))
                        _cfg.PopupRules.Add(r);
                    ConfigStore.Save(_cfg);
                }
                _popupRuleBox.Text = ""; RefreshPopupRulesAndLogs(); ShowToast("已添加弹窗拦截规则：" + r);
            });
            addRuleBtn.Padding = new Thickness(10, 4, 10, 4); addRuleBtn.FontSize = 11.2;
            DockPanel.SetDock(addRuleBtn, Dock.Right); addRuleRow.Children.Add(addRuleBtn);
            StyleDarkTextBox(_popupRuleBox); _popupRuleBox.Margin = new Thickness(0, 0, 6, 0);
            _popupRuleBox.ToolTip = "输入要拦截的进程名或弹窗标题关键词";
            addRuleRow.Children.Add(_popupRuleBox); ps.Children.Add(addRuleRow);

            ps.Children.Add(_popupRulesPanel);
            TextBlock logHdr = new TextBlock { Text = "最近拦截记录", FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 3) };
            logHdr.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); ps.Children.Add(logHdr);
            ps.Children.Add(_popupLogPanel);
            popCard.Child = ps; sp.Children.Add(popCard);

            // System protection quick repairs
            sp.Children.Add(MakeEntryCard("M 11,3 L 18,6 L 18,11 C 18,15 15,18 11,19 C 7,18 4,15 4,11 L 4,6 Z", "Windows 安全中心", new Inline[] { new Run("管理隔离区、防火墙与实时防护") }, () => { string m; ProtectionManager.OpenSystemUri("windowsdefender://", out m); ShowToast(m); }));
            sp.Children.Add(MakeEntryCard("M 4,11 A 7,7 0 1 1 17.5,14 M 18,9 L 18,14 L 13,14", "检查 Windows 更新", new Inline[] { new Run("获取最新系统安全补丁") }, () => { string m; ProtectionManager.OpenSystemUri("ms-settings:windowsupdate", out m); ShowToast(m); }));
            sp.Children.Add(MakeEntryCard("M 3,15 L 19,15 L 19,18 L 3,18 Z M 6,6 L 16,6 L 16,12 L 6,12 Z", "一键修复任务栏", new Inline[] { new Run("安全重启桌面资源管理器解决任务栏假死") }, () =>
            {
                if (MessageBox.Show("将短暂重启 Explorer 以修复任务栏（桌面闪烁约 1 秒），是否继续？", "修复任务栏", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                Task.Factory.StartNew(() => { string m; ProtectionManager.RestartTaskbarExplorer(out m); return m; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => ShowToast(t.Result))));
            }));
            sp.Children.Add(MakeEntryCard("M 4,5 L 18,5 L 18,17 L 4,17 Z M 8,10 L 14,10 M 8,13 L 12,13", "默认应用设置", new Inline[] { new Run("查看或恢复默认浏览器与应用关联") }, () => { string m; ProtectionManager.OpenSystemUri("ms-settings:defaultapps", out m); ShowToast(m); }));

            sv.Content = sp; _pages["protect"] = sv;
        }

        private void RefreshAvStatus()
        {
            Task.Factory.StartNew(() => _protection.QueryAvProtectionStatus()).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                        ApplyAvStatusToUi(t.Result, false);
                }));
            });
        }

        private void ApplyAvStatusToUi(AvProtectionStatusDto st, bool keepStatusText)
        {
            if (st == null) return;
            _lastAvStatus = st;
            _avBadgeText.Text = st.BadgeText;
            _avHeadlineText.Text = st.Headline;
            if (!keepStatusText && !string.IsNullOrEmpty(st.Guidance))
                _defStatusText.Text = st.Guidance;

            if (st.PolicyBlocked || !st.DefenderRunning)
            {
                _avBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
                _btnOpenThreatUi.SetResourceReference(Button.BorderBrushProperty, "BorderStrongBrush");
                _btnOpenThreatUi.SetResourceReference(Button.ForegroundProperty, "AccentBrush");
            }
            else
            {
                _avBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "GoodBrush");
                _btnOpenThreatUi.SetResourceReference(Button.BorderBrushProperty, "BorderBrush");
                _btnOpenThreatUi.SetResourceReference(Button.ForegroundProperty, "TextStrongBrush");
            }

            if (st.TakeoverByThirdParty && !string.IsNullOrEmpty(st.ActiveAvExe) && File.Exists(st.ActiveAvExe))
            {
                string shortName = st.ActiveAvName.Length > 6 ? "启动主防" : st.ActiveAvName;
                _btnOpenActiveAv.Content = shortName;
                _btnOpenActiveAv.ToolTip = "打开当前主防：" + st.ActiveAvName;
            }
            else
            {
                _btnOpenActiveAv.Content = "刷新状态";
                _btnOpenActiveAv.ToolTip = "重新检测 WinDefend 与安全中心状态";
            }
        }

        private void OnActiveAvBtnClick()
        {
            if (_lastAvStatus != null && _lastAvStatus.TakeoverByThirdParty &&
                !string.IsNullOrEmpty(_lastAvStatus.ActiveAvExe) && File.Exists(_lastAvStatus.ActiveAvExe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(_lastAvStatus.ActiveAvExe) { UseShellExecute = true });
                    ShowToast("已启动主防：" + _lastAvStatus.ActiveAvName);
                    return;
                }
                catch { }
            }
            RefreshAvStatus();
            ShowToast("已重新检测安全引擎状态");
        }

        private void RunDefenderScan(bool full)
        {
            if (_defCts != null) _defCts.Cancel();
            _defCts = new CancellationTokenSource();
            _btnDefQuick.IsEnabled = false; _btnDefFull.IsEnabled = false; _btnDefCancel.IsEnabled = true;
            _defStatusText.Text = full ? "正在检查安全引擎并启动全盘查杀…" : "正在检查安全引擎并启动快速查杀…";
            _protection.RunDefenderScanAsync(full, _defCts.Token).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnDefQuick.IsEnabled = true; _btnDefFull.IsEnabled = true; _btnDefCancel.IsEnabled = false;
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    {
                        _defStatusText.Text = t.Result.Summary;
                        ApplyAvStatusToUi(_protection.QueryAvProtectionStatus(), true);
                        ShowToast(t.Result.Summary);
                    }
                }));
            });
        }

        private void RefreshPopupRulesAndLogs()
        {
            _popupStatText.Text = string.Format("累计拦截广告弹窗：{0} 次（内置 14 条高危广告规则 + 自定义规则）", _protection.BlockedCount);
            if (_cardPopupNumRun != null) _cardPopupNumRun.Text = _protection.BlockedCount.ToString();

            _popupRulesPanel.Children.Clear();
            List<string> rules;
            lock (_cfg) { rules = _cfg.PopupRules != null ? new List<string>(_cfg.PopupRules) : new List<string>(); }
            WrapPanel wp = new WrapPanel();
            for (int i = 0; i < rules.Count; i++)
            {
                string r = rules[i];
                Button chip = MakeButton(r + " ✕", false, (s, e) =>
                {
                    lock (_cfg) { _cfg.PopupRules.RemoveAll(x => string.Equals(x, r, StringComparison.OrdinalIgnoreCase)); ConfigStore.Save(_cfg); }
                    RefreshPopupRulesAndLogs();
                });
                chip.FontSize = 10.2; chip.Padding = new Thickness(7, 2, 7, 2); chip.Margin = new Thickness(0, 0, 4, 4);
                wp.Children.Add(chip);
            }
            _popupRulesPanel.Children.Add(wp);

            _popupLogPanel.Children.Clear();
            List<PopupLogDto> logs = _protection.GetPopupLogs();
            if (logs.Count == 0)
            {
                TextBlock empty = new TextBlock { Text = "暂无拦截记录，环境很纯净。", FontSize = 10.8 };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush"); _popupLogPanel.Children.Add(empty);
            }
            else
            {
                for (int i = 0; i < Math.Min(8, logs.Count); i++)
                {
                    PopupLogDto l = logs[i];
                    TextBlock t = new TextBlock { Text = string.Format("[{0}] {1} · {2} ({3})", l.Time, l.ProcessName, l.WindowTitle, l.MatchedRule), FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 1) };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); _popupLogPanel.Children.Add(t);
                }
            }
        }

        // ---- PAGE 4: 存储 (深度清理 / 大文件 / 重复文件) ----
        private void BuildPageClean()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button senseBtn = MakeButton("存储感知", false, (s, e) => { string m; ToolboxManager.RunBuiltinTool("storage_sense", out m); ShowToast(m); });
            senseBtn.Padding = new Thickness(8, 3, 8, 3); senseBtn.FontSize = 11; DockPanel.SetDock(senseBtn, Dock.Right); hdr.Children.Add(senseBtn);
            TextBlock ht = new TextBlock { Text = "存储空间管理", FontSize = 17.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            ht.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush"); hdr.Children.Add(ht);
            Grid.SetRow(hdr, 0); g.Children.Add(hdr);

            Border segWrap = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 7) };
            segWrap.SetResourceReference(Border.BackgroundProperty, "Surface2Brush"); segWrap.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            UniformGrid segGrid = new UniformGrid { Columns = 4 };
            _segJunkBtn = MakeButton("深度清理", false, (s, e) => SwitchCleanSub("junk")); _segJunkBtn.Padding = new Thickness(3, 4, 3, 4); _segJunkBtn.FontSize = 11.4;
            _segLargeBtn = MakeButton("大文件", false, (s, e) => SwitchCleanSub("large")); _segLargeBtn.Padding = new Thickness(3, 4, 3, 4); _segLargeBtn.FontSize = 11.4;
            _segDupBtn = MakeButton("重复文件", false, (s, e) => SwitchCleanSub("dup")); _segDupBtn.Padding = new Thickness(3, 4, 3, 4); _segDupBtn.FontSize = 11.4;
            _segUsbBtn = MakeButton("移动磁盘", false, (s, e) => SwitchCleanSub("usb")); _segUsbBtn.Padding = new Thickness(3, 4, 3, 4); _segUsbBtn.FontSize = 11.4;
            segGrid.Children.Add(_segJunkBtn); segGrid.Children.Add(_segLargeBtn); segGrid.Children.Add(_segDupBtn); segGrid.Children.Add(_segUsbBtn);
            segWrap.Child = segGrid; Grid.SetRow(segWrap, 1); g.Children.Add(segWrap);

            Grid host = new Grid();
            // Sub 1: Junk
            _junkSubPanel = new Grid();
            Border jCard = MakeCard(); jCard.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush"); jCard.Margin = new Thickness(0);
            StackPanel jOuter = new StackPanel();
            DockPanel jTop = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _junkRing.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(_junkRing, Dock.Left); jTop.Children.Add(_junkRing);
            StackPanel jListWrap = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            jListWrap.Children.Add(_junkListPanel);
            _junkSummaryText.FontSize = 11.2; _junkSummaryText.Margin = new Thickness(0, 4, 0, 0); _junkSummaryText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            jListWrap.Children.Add(_junkSummaryText); jTop.Children.Add(jListWrap); jOuter.Children.Add(jTop);
            UniformGrid jBtns = new UniformGrid { Columns = 2 };
            _btnJunkScan = MakeButton("重新扫描", false, (s, e) => RunJunkScan()); _btnJunkScan.Margin = new Thickness(0, 0, 4, 0);
            _btnJunkClean = MakePrimaryButton("清理勾选项", (s, e) => RunJunkClean()); _btnJunkClean.Margin = new Thickness(4, 0, 0, 0);
            jBtns.Children.Add(_btnJunkScan); jBtns.Children.Add(_btnJunkClean); jOuter.Children.Add(jBtns);
            jCard.Child = jOuter; _junkSubPanel.Children.Add(jCard);

            // Sub 2: Large files
            _largeSubPanel = new Grid();
            Border lCard = MakeCard(); lCard.Margin = new Thickness(0); lCard.Padding = new Thickness(10, 8, 10, 8);
            Grid lg = new Grid();
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            DockPanel lRow1 = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _largeMinBox.Template = _darkComboTpl; _largeMinBox.Width = 86; _largeMinBox.Items.Add("≥ 50MB"); _largeMinBox.Items.Add("≥ 100MB"); _largeMinBox.Items.Add("≥ 500MB"); _largeMinBox.Items.Add("≥ 1GB"); _largeMinBox.SelectedIndex = 1;
            DockPanel.SetDock(_largeMinBox, Dock.Right); lRow1.Children.Add(_largeMinBox);
            _largeDriveBox.Template = _darkComboTpl; _largeDriveBox.Margin = new Thickness(0, 0, 6, 0); lRow1.Children.Add(_largeDriveBox);
            Grid.SetRow(lRow1, 0); lg.Children.Add(lRow1);
            DockPanel lRow2 = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _btnLargeCancel = MakeButton("取消", false, (s, e) => { if (_largeCts != null) _largeCts.Cancel(); }); _btnLargeCancel.IsEnabled = false; _btnLargeCancel.Padding = new Thickness(10, 4, 10, 4); DockPanel.SetDock(_btnLargeCancel, Dock.Right); lRow2.Children.Add(_btnLargeCancel);
            _btnLargeScan = MakePrimaryButton("扫描大文件", (s, e) => RunLargeScan()); _btnLargeScan.Padding = new Thickness(12, 4, 12, 4); _btnLargeScan.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(_btnLargeScan, Dock.Right); lRow2.Children.Add(_btnLargeScan);
            _largeStatText.Text = "大文件定位"; _largeStatText.FontSize = 11.2; _largeStatText.VerticalAlignment = VerticalAlignment.Center; _largeStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); lRow2.Children.Add(_largeStatText);
            Grid.SetRow(lRow2, 1); lg.Children.Add(lRow2);
            ScrollViewer ls = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; ls.Content = _largeListPanel; Grid.SetRow(ls, 2); lg.Children.Add(ls);
            lCard.Child = lg; _largeSubPanel.Children.Add(lCard);

            // Sub 3: Duplicate files
            _dupSubPanel = new Grid();
            Border dCard = MakeCard(); dCard.Margin = new Thickness(0); dCard.Padding = new Thickness(10, 8, 10, 8);
            Grid dg = new Grid();
            dg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            DockPanel dRow1 = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _dupMinBox.Template = _darkComboTpl; _dupMinBox.Width = 86; _dupMinBox.Items.Add("≥ 1MB"); _dupMinBox.Items.Add("≥ 5MB"); _dupMinBox.Items.Add("≥ 20MB"); _dupMinBox.SelectedIndex = 0;
            DockPanel.SetDock(_dupMinBox, Dock.Right); dRow1.Children.Add(_dupMinBox);
            _dupDriveBox.Template = _darkComboTpl; _dupDriveBox.Margin = new Thickness(0, 0, 6, 0); dRow1.Children.Add(_dupDriveBox);
            Grid.SetRow(dRow1, 0); dg.Children.Add(dRow1);
            DockPanel dRow2 = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _btnDupCancel = MakeButton("取消", false, (s, e) => { if (_dupCts != null) _dupCts.Cancel(); }); _btnDupCancel.IsEnabled = false; _btnDupCancel.Padding = new Thickness(10, 4, 10, 4); DockPanel.SetDock(_btnDupCancel, Dock.Right); dRow2.Children.Add(_btnDupCancel);
            _btnDupScan = MakePrimaryButton("扫描重复文件", (s, e) => RunDupScan()); _btnDupScan.Padding = new Thickness(12, 4, 12, 4); _btnDupScan.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(_btnDupScan, Dock.Right); dRow2.Children.Add(_btnDupScan);
            _dupStatText.Text = "SHA-256 精确去重"; _dupStatText.FontSize = 11; _dupStatText.TextTrimming = TextTrimming.CharacterEllipsis; _dupStatText.VerticalAlignment = VerticalAlignment.Center; _dupStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); dRow2.Children.Add(_dupStatText);
            Grid.SetRow(dRow2, 1); dg.Children.Add(dRow2);
            _btnDupDeleteAll = MakePrimaryButton("一键删除所有重复副本", (s, e) => RunDupDeleteAll());
            _btnDupDeleteAll.Height = 29; _btnDupDeleteAll.FontSize = 11.8; _btnDupDeleteAll.Margin = new Thickness(0, 0, 0, 6);
            _btnDupDeleteAll.Visibility = Visibility.Collapsed;
            Grid.SetRow(_btnDupDeleteAll, 2); dg.Children.Add(_btnDupDeleteAll);
            ScrollViewer ds = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; ds.Content = _dupListPanel; Grid.SetRow(ds, 3); dg.Children.Add(ds);
            dCard.Child = dg; _dupSubPanel.Children.Add(dCard);

            // Sub 4: USB 移动硬盘/U盘 弹出停转与免拔线恢复挂载
            _usbSubPanel = new Grid();
            Border uCard = MakeCard(); uCard.Margin = new Thickness(0); uCard.Padding = new Thickness(10, 8, 10, 8);
            Grid ug = new Grid();
            ug.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ug.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ug.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ug.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            DockPanel uRow1 = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            _btnUsbRefresh = MakePrimaryButton("刷新设备", (s, e) => RefreshUsbDisks(true));
            _btnUsbRefresh.Padding = new Thickness(10, 3, 10, 3); _btnUsbRefresh.FontSize = 11.2;
            DockPanel.SetDock(_btnUsbRefresh, Dock.Right); uRow1.Children.Add(_btnUsbRefresh);
            _btnUsbCtxMenu = MakeButton("右键集成", false, (s, e) => ToggleUsbContextMenu());
            _btnUsbCtxMenu.Padding = new Thickness(8, 3, 8, 3); _btnUsbCtxMenu.FontSize = 10.6; _btnUsbCtxMenu.Margin = new Thickness(0, 0, 5, 0);
            DockPanel.SetDock(_btnUsbCtxMenu, Dock.Right); uRow1.Children.Add(_btnUsbCtxMenu);
            SyncUsbContextMenuBtn();
            _usbStatText.Text = "USB 移动硬盘 / U盘弹出停转";
            _usbStatText.FontSize = 11.3; _usbStatText.FontWeight = FontWeights.SemiBold;
            _usbStatText.TextTrimming = TextTrimming.CharacterEllipsis;
            _usbStatText.VerticalAlignment = VerticalAlignment.Center;
            _usbStatText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            uRow1.Children.Add(_usbStatText);
            Grid.SetRow(uRow1, 0); ug.Children.Add(uRow1);

            _usbHideIconCheck.Content = "脱机后临时隐藏此电脑盘符图标（拔线/重插/恢复自动还原）";
            _usbHideIconCheck.IsChecked = false;
            _usbHideIconCheck.FontSize = 10.4;
            _usbHideIconCheck.Margin = new Thickness(0, 0, 0, 3);
            _usbHideIconCheck.SetResourceReference(CheckBox.ForegroundProperty, "MutedBrush");

            _usbWatchEjectCheck.Content = "系统托盘弹出时自动联动卸载 NTFS 并停转马达";
            _usbWatchEjectCheck.IsChecked = _cfg.UsbWatchSystemEject;
            _usbWatchEjectCheck.FontSize = 10.4;
            _usbWatchEjectCheck.SetResourceReference(CheckBox.ForegroundProperty, "MutedBrush");
            _usbWatchEjectCheck.Checked += (s, e) =>
            {
                if (_syncingUi) return;
                lock (_cfg) { _cfg.UsbWatchSystemEject = true; ConfigStore.Save(_cfg); }
                string m = UsbDiskManager.StartEjectMonitor(_cfg);
                _usbLogText.Text = m;
                ShowToast(m);
            };
            _usbWatchEjectCheck.Unchecked += (s, e) =>
            {
                if (_syncingUi) return;
                lock (_cfg) { _cfg.UsbWatchSystemEject = false; ConfigStore.Save(_cfg); }
                UsbDiskManager.StopEjectMonitor();
                _usbLogText.Text = "已关闭系统托盘弹出联动停转监听。";
                ShowToast("已关闭系统托盘弹出联动");
            };

            StackPanel uOptPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };
            uOptPanel.Children.Add(_usbHideIconCheck);
            uOptPanel.Children.Add(_usbWatchEjectCheck);
            Grid.SetRow(uOptPanel, 1); ug.Children.Add(uOptPanel);

            UsbDiskManager.MonitorLog += (mlog) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_usbLogText != null) _usbLogText.Text = mlog;
                }));
            };

            ScrollViewer us = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            us.Content = _usbListPanel;
            Grid.SetRow(us, 2); ug.Children.Add(us);

            StackPanel uFoot = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
            _usbLogText.Text = "支持 USB 机械盘脱机停转、SSD/U盘脱机卸载与免拔线恢复；内置与系统盘已隔离。";
            _usbLogText.FontSize = 10; _usbLogText.TextWrapping = TextWrapping.Wrap;
            _usbLogText.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");
            uFoot.Children.Add(_usbLogText);
            Grid.SetRow(uFoot, 3); ug.Children.Add(uFoot);

            uCard.Child = ug; _usbSubPanel.Children.Add(uCard);

            host.Children.Add(_junkSubPanel); host.Children.Add(_largeSubPanel); host.Children.Add(_dupSubPanel); host.Children.Add(_usbSubPanel);
            Grid.SetRow(host, 2); g.Children.Add(host);

            Border drvCard = MakeCard();
            drvCard.Margin = new Thickness(0, 7, 0, 0);
            drvCard.Padding = new Thickness(10, 7, 10, 5);
            StackPanel drvStack = new StackPanel();
            TextBlock drvTitle = new TextBlock { Text = "磁盘分区占用与剩余", FontSize = 12.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) };
            drvTitle.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            drvStack.Children.Add(drvTitle);
            drvStack.Children.Add(_drivesRingPanel);
            drvCard.Child = drvStack;
            Grid.SetRow(drvCard, 3);
            g.Children.Add(drvCard);

            SwitchCleanSub("junk");
            _pages["clean"] = g;
        }

        private void SwitchCleanSub(string sub)
        {
            _cleanSubMode = sub;
            _junkSubPanel.Visibility = (sub == "junk") ? Visibility.Visible : Visibility.Collapsed;
            _largeSubPanel.Visibility = (sub == "large") ? Visibility.Visible : Visibility.Collapsed;
            _dupSubPanel.Visibility = (sub == "dup") ? Visibility.Visible : Visibility.Collapsed;
            _usbSubPanel.Visibility = (sub == "usb") ? Visibility.Visible : Visibility.Collapsed;
            ApplySegStyle(_segJunkBtn, sub == "junk");
            ApplySegStyle(_segLargeBtn, sub == "large");
            ApplySegStyle(_segDupBtn, sub == "dup");
            ApplySegStyle(_segUsbBtn, sub == "usb");
            if (sub == "large" || sub == "dup") PopulateDrivesCombo();
            if (sub == "usb" && !_usbLoadedOnce) RefreshUsbDisks(false);
        }

        private void SyncUsbContextMenuBtn()
        {
            if (_btnUsbCtxMenu == null) return;
            bool reg, match;
            string cmd;
            UsbDiskManager.GetContextMenuStatus(out reg, out match, out cmd);
            _btnUsbCtxMenu.Content = reg ? (match ? "右键已绑定" : "更新右键") : "绑定右键";
            _btnUsbCtxMenu.ToolTip = reg ? ("当前绑定：" + cmd + "\n点击可刷新或移除此电脑右键菜单") : "一键为「此电脑」右键盘符添加「弹出并停转此盘」「恢复并挂载此盘」";
        }

        private void ToggleUsbContextMenu()
        {
            bool reg, match;
            string cmd;
            UsbDiskManager.GetContextMenuStatus(out reg, out match, out cmd);
            string msg;
            if (!reg || !match)
                UsbDiskManager.InstallContextMenu(out msg);
            else
                UsbDiskManager.UninstallContextMenu(out msg);
            SyncUsbContextMenuBtn();
            if (_usbLogText != null) _usbLogText.Text = msg;
            ShowToast(msg);
        }

        private void RefreshUsbDisks(bool showToastNotice)
        {
            if (_usbBusy) return;
            _usbLoadedOnce = true;
            if (_btnUsbRefresh != null) _btnUsbRefresh.IsEnabled = false;
            _usbStatText.Text = "正在 Win32 原生枚举 USB 磁盘…";
            Task.Factory.StartNew(() =>
            {
                double ms;
                List<UsbDiskDto> list = UsbDiskManager.EnumerateAllUsbEntries(_cfg, out ms);
                return Tuple.Create(list, ms);
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_btnUsbRefresh != null) _btnUsbRefresh.IsEnabled = true;
                    _usbDisksCache = (t.Status == TaskStatus.RanToCompletion && t.Result != null && t.Result.Item1 != null)
                        ? t.Result.Item1
                        : new List<UsbDiskDto>();
                    _usbLastScanMs = (t.Status == TaskStatus.RanToCompletion && t.Result != null) ? t.Result.Item2 : 0.0;
                    int ejectedCnt = 0;
                    for (int i = 0; i < _usbDisksCache.Count; i++) if (_usbDisksCache[i].IsEjectedParent) ejectedCnt++;
                    if (_usbDisksCache.Count > 0)
                    {
                        _usbStatText.Text = ejectedCnt > 0
                            ? string.Format("识别 {0} 个设备 · {1:F1}ms（含 {2} 个系统锁定）", _usbDisksCache.Count, _usbLastScanMs, ejectedCnt)
                            : string.Format("识别 {0} 个 USB 磁盘 · 原生 {1:F1}ms", _usbDisksCache.Count, _usbLastScanMs);
                    }
                    else
                    {
                        _usbStatText.Text = string.Format("未检测到 USB 磁盘 · 原生 {0:F1}ms", _usbLastScanMs);
                    }
                    RenderUsbDisks();
                    if (showToastNotice) ShowToast(string.Format("USB 磁盘已刷新：{0} 个（{1:F1}ms）", _usbDisksCache.Count, _usbLastScanMs));
                }));
            });
        }

        private void RenderUsbDisks()
        {
            _usbListPanel.Children.Clear();
            if (_usbDisksCache == null || _usbDisksCache.Count == 0)
            {
                Border emptyCard = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(10, 11, 10, 11), Margin = new Thickness(0, 4, 0, 4) };
                emptyCard.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                emptyCard.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                StackPanel es = new StackPanel();
                TextBlock e1 = new TextBlock { Text = "未检测到已接入并联机或系统弹出态的 USB 移动硬盘/U盘", FontSize = 11.4, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                e1.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                TextBlock e2 = new TextBlock { Text = "接入 USB 磁盘后点右上角「刷新设备」；若刚从系统托盘误点了弹出且列表仍空，可用历史缓存强制重置 USB 桥免拔线恢复。", FontSize = 10.1, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
                e2.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                es.Children.Add(e1); es.Children.Add(e2);
                if (_cfg.UsbParentCache != null && _cfg.UsbParentCache.Count > 0)
                {
                    UsbParentCacheItem c0 = _cfg.UsbParentCache[0];
                    Button cacheResetBtn = MakePrimaryButton("使用历史桥接缓存重置恢复（" + c0.Model + "）", (s, e) =>
                    {
                        RunUsbDiskAction(new UsbDiskDto
                        {
                            Number = -1,
                            Model = c0.Model,
                            ParentId = c0.ParentId,
                            Letters = c0.Letters != null ? new List<string>(c0.Letters) : new List<string>(),
                            IsEjectedParent = true,
                        }, "reset");
                    });
                    cacheResetBtn.Padding = new Thickness(8, 5, 8, 5); cacheResetBtn.FontSize = 11;
                    cacheResetBtn.IsEnabled = !_usbBusy;
                    es.Children.Add(cacheResetBtn);
                }
                emptyCard.Child = es;
                _usbListPanel.Children.Add(emptyCard);
                return;
            }

            for (int i = 0; i < _usbDisksCache.Count; i++)
            {
                UsbDiskDto d = _usbDisksCache[i];
                Border card = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 0, 0, 6) };
                card.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                StackPanel cs = new StackPanel();

                DockPanel top = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
                Border stBadge = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1, 6, 1), VerticalAlignment = VerticalAlignment.Center };
                stBadge.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
                string badgeTxt = d.IsEjectedParent ? "系统锁定" : (d.IsOffline ? "脱机停转" : "在线");
                TextBlock stTxt = new TextBlock { Text = badgeTxt, FontSize = 10, FontWeight = FontWeights.Bold };
                stTxt.SetResourceReference(TextBlock.ForegroundProperty, d.IsEjectedParent ? "BadBrush" : (d.IsOffline ? "WarnBrush" : "GoodBrush"));
                stBadge.Child = stTxt;
                DockPanel.SetDock(stBadge, Dock.Right); top.Children.Add(stBadge);

                TextBlock title = new TextBlock { Text = string.Format("{0} · {1}", d.DisplayLetters, d.Model), FontSize = 11.6, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                top.Children.Add(title);
                cs.Children.Add(top);

                string diskPrefix = d.Number >= 0 ? ("Disk " + d.Number) : "USB 桥接";
                TextBlock meta = new TextBlock
                {
                    Text = string.Format("{0} · {1} · {2} · {3}", diskPrefix, d.Kind, d.SizeText, d.StatusText),
                    FontSize = 10.2,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 0, 5)
                };
                meta.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                cs.Children.Add(meta);

                if (d.IsEjectedParent)
                {
                    Button forceResetBtn = MakePrimaryButton("禁用再启用重置 USB 桥接（免拔线恢复）", (s, e) => RunUsbDiskAction(d, "reset"));
                    forceResetBtn.Padding = new Thickness(8, 5, 8, 5); forceResetBtn.FontSize = 11;
                    forceResetBtn.IsEnabled = !_usbBusy;
                    cs.Children.Add(forceResetBtn);
                }
                else
                {
                    UniformGrid actRow = new UniformGrid { Columns = 3 };
                    Button ejectBtn = MakePrimaryButton("弹出并停转", (s, e) => RunUsbDiskAction(d, "eject"));
                    ejectBtn.Padding = new Thickness(4, 4, 4, 4); ejectBtn.FontSize = 10.8; ejectBtn.Margin = new Thickness(0, 0, 3, 0);
                    ejectBtn.IsEnabled = !_usbBusy;
                    Button restoreBtn = MakeButton("恢复挂载", false, (s, e) => RunUsbDiskAction(d, "restore"));
                    restoreBtn.Padding = new Thickness(4, 4, 4, 4); restoreBtn.FontSize = 10.8; restoreBtn.Margin = new Thickness(2, 0, 2, 0);
                    restoreBtn.IsEnabled = !_usbBusy;
                    Button resetBtn = MakeButton("重置USB桥", false, (s, e) => RunUsbDiskAction(d, "reset"));
                    resetBtn.Padding = new Thickness(4, 4, 4, 4); resetBtn.FontSize = 10.8; resetBtn.Margin = new Thickness(3, 0, 0, 0);
                    resetBtn.IsEnabled = !_usbBusy;
                    actRow.Children.Add(ejectBtn); actRow.Children.Add(restoreBtn); actRow.Children.Add(resetBtn);
                    cs.Children.Add(actRow);
                }

                card.Child = cs;
                _usbListPanel.Children.Add(card);
            }
        }

        private void RunUsbDiskAction(UsbDiskDto disk, string mode)
        {
            if (_usbBusy || disk == null) return;
            _usbBusy = true;
            if (_btnUsbRefresh != null) _btnUsbRefresh.IsEnabled = false;
            RenderUsbDisks();

            bool hideIcons = _usbHideIconCheck.IsChecked == true;
            if (mode == "eject")
                _usbStatText.Text = "正在锁卷卸载 NTFS 并停转：" + disk.Model + "…";
            else if (mode == "reset")
                _usbStatText.Text = "正在管理员禁用+启用重置 USB 桥（约 15 秒）：" + disk.Model + "…";
            else
                _usbStatText.Text = "正在重新联机挂载：" + disk.Model + "…";

            Task.Factory.StartNew(() =>
            {
                if (mode == "eject") return UsbDiskManager.EjectAndSpinDown(_cfg, disk.Number, hideIcons);
                if (mode == "reset") return UsbDiskManager.AdminResetRestore(_cfg, disk.ParentId, disk.Letters, disk.Model);
                return UsbDiskManager.RestoreAndMount(_cfg, disk.Number, disk.ParentId, false);
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _usbBusy = false;
                    if (_btnUsbRefresh != null) _btnUsbRefresh.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    {
                        UsbOpResultDto r = t.Result;
                        _usbLogText.Text = r.Message + (r.Logs != null && r.Logs.Count > 0 ? ("\n" + string.Join(" | ", r.Logs.ToArray())) : "");
                        string okMsg = mode == "eject" ? "弹出停转完成：" : (mode == "reset" ? "USB 桥接重置成功：" : "恢复挂载成功：");
                        ShowToast(r.Ok ? (okMsg + disk.Model) : "操作提示：请查看下方详情");
                    }
                    else
                    {
                        _usbLogText.Text = "操作执行异常，请重试。";
                        ShowToast("移动磁盘操作异常");
                    }
                    RefreshUsbDisks(false);
                }));
            });
        }

        private void PopulateDrivesCombo()
        {
            if (_largeDriveBox.Items.Count > 0) return;
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string down = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            _largeDriveBox.Items.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            _dupDriveBox.Items.Add(down);
            _dupDriveBox.Items.Add(docs);
            List<DriveInfoDto> drives = _telemetry.Latest.Drives;
            for (int i = 0; i < drives.Count; i++) { _largeDriveBox.Items.Add(drives[i].Name); _dupDriveBox.Items.Add(drives[i].Name); }
            _largeDriveBox.SelectedIndex = 0;
            _dupDriveBox.SelectedIndex = 0;
        }

        private void RunDupScan()
        {
            string root = Convert.ToString(_dupDriveBox.SelectedItem ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            long[] mins = new long[] { 1, 5, 20 };
            long minBytes = mins[Math.Max(0, _dupMinBox.SelectedIndex)] * 1024L * 1024L;
            if (_dupCts != null) _dupCts.Cancel();
            _dupCts = new CancellationTokenSource();
            _btnDupScan.IsEnabled = false; _btnDupCancel.IsEnabled = true;
            _btnDupDeleteAll.Visibility = Visibility.Collapsed;
            _dupGroups.Clear();
            _dupStatText.Text = "正在比对哈希…"; _dupListPanel.Children.Clear();

            _butler.ScanDuplicateFilesAsync(root, minBytes, _dupCts.Token, (seen) =>
            {
                Dispatcher.BeginInvoke(new Action(() => { _dupStatText.Text = string.Format("已检查 {0} 个文件…", seen); }));
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnDupScan.IsEnabled = true; _btnDupCancel.IsEnabled = false;
                    if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return;
                    DuplicateScanResultDto r = t.Result;
                    _dupGroups = r.Groups ?? new List<DuplicateGroupDto>();
                    _dupStatText.Text = string.Format("{0} · {1} 组重复 · 可省 {2}", r.Cancelled ? "已取消" : "完成", _dupGroups.Count, FormatUtil.Bytes(r.TotalWastedBytes));
                    RenderDuplicateGroups();
                }));
            });
        }

        private void RenderDuplicateGroups()
        {
            _dupListPanel.Children.Clear();
            int extraCount = 0;
            long wastedBytes = 0;
            for (int i = 0; i < _dupGroups.Count; i++)
            {
                if (_dupGroups[i].Paths != null && _dupGroups[i].Paths.Count > 1)
                {
                    extraCount += (_dupGroups[i].Paths.Count - 1);
                    wastedBytes += _dupGroups[i].FileSizeBytes * (_dupGroups[i].Paths.Count - 1);
                }
            }

            if (extraCount > 0)
            {
                _btnDupDeleteAll.Content = string.Format("一键删除全部副本 ({0} 份 · 可省 {1})", extraCount, FormatUtil.Bytes(wastedBytes));
                _btnDupDeleteAll.Visibility = Visibility.Visible;
                _btnDupDeleteAll.IsEnabled = true;
            }
            else
            {
                _btnDupDeleteAll.Visibility = Visibility.Collapsed;
            }

            if (_dupGroups.Count == 0)
            {
                TextBlock em = new TextBlock { Text = "未发现精确重复文件。", FontSize = 11.5, Margin = new Thickness(4, 8, 4, 4) };
                em.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush"); _dupListPanel.Children.Add(em); return;
            }
            for (int i = 0; i < _dupGroups.Count; i++)
            {
                DuplicateGroupDto grp = _dupGroups[i];
                if (grp.Paths == null || grp.Paths.Count < 2) continue;
                Border card = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 6, 2, 6) };
                card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                StackPanel gs = new StackPanel();
                TextBlock hd = new TextBlock { Text = string.Format("{0} ({1} 份 · 各 {2})", System.IO.Path.GetFileName(grp.Paths[0]), grp.Paths.Count, FormatUtil.Bytes(grp.FileSizeBytes)), FontSize = 11.8, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
                hd.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); gs.Children.Add(hd);
                for (int j = 0; j < grp.Paths.Count; j++)
                {
                    string fp = grp.Paths[j];
                    DockPanel pRow = new DockPanel { Margin = new Thickness(0, 2, 0, 1) };
                    if (j == 0)
                    {
                        TextBlock keep = new TextBlock { Text = "保留", FontSize = 10, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                        keep.SetResourceReference(TextBlock.ForegroundProperty, "GoodBrush"); DockPanel.SetDock(keep, Dock.Right); pRow.Children.Add(keep);
                    }
                    else
                    {
                        Button del = MakeButton("删副本", false, (s, e) =>
                        {
                            if (MessageBox.Show("将此重复副本移入回收站？\n" + fp, "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                            string msg;
                            if (SystemButler.TrashLargeFile(fp, out msg))
                            {
                                grp.Paths.Remove(fp);
                                if (grp.Paths.Count < 2) _dupGroups.Remove(grp);
                                RenderDuplicateGroups();
                            }
                            ShowToast(msg);
                        });
                        del.Padding = new Thickness(6, 1, 6, 1); del.FontSize = 10; del.Margin = new Thickness(6, 0, 0, 0);
                        DockPanel.SetDock(del, Dock.Right); pRow.Children.Add(del);
                    }
                    TextBlock pt = new TextBlock { Text = fp, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                    pt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); pRow.Children.Add(pt);
                    gs.Children.Add(pRow);
                }
                card.Child = gs; _dupListPanel.Children.Add(card);
            }
        }

        private void RunDupDeleteAll()
        {
            if (_dupGroups == null || _dupGroups.Count == 0) return;
            int copies = 0;
            long wasted = 0;
            for (int i = 0; i < _dupGroups.Count; i++)
            {
                if (_dupGroups[i].Paths != null && _dupGroups[i].Paths.Count > 1)
                {
                    int c = _dupGroups[i].Paths.Count - 1;
                    copies += c;
                    wasted += _dupGroups[i].FileSizeBytes * c;
                }
            }
            if (copies == 0) return;
            string prompt = string.Format("共 {0} 组重复文件，将保留每组 1 份原件，把其余 {1} 份副本（预计释放 {2}）全部移入回收站。\n\n确定继续？", _dupGroups.Count, copies, FormatUtil.Bytes(wasted));
            if (MessageBox.Show(prompt, "确认一键删除副本", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            _btnDupDeleteAll.IsEnabled = false;
            _btnDupScan.IsEnabled = false;
            _dupStatText.Text = "正在移入回收站…";
            List<DuplicateGroupDto> snapshot = new List<DuplicateGroupDto>(_dupGroups);
            Task.Factory.StartNew(() => SystemButler.TrashDuplicateCopies(snapshot)).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnDupScan.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                    {
                        DuplicateDeleteCopiesResultDto dr = t.Result;
                        _dupGroups.Clear();
                        RenderDuplicateGroups();
                        _dupStatText.Text = string.Format("已清理 {0} 份副本 · 释放 {1}", dr.DeletedCount, FormatUtil.Bytes(dr.FreedBytes));
                        ShowToast(string.Format("已将 {0} 份重复副本移入回收站，释放 {1}" + (dr.FailedCount > 0 ? ("（" + dr.FailedCount + " 份跳过）") : ""), dr.DeletedCount, FormatUtil.Bytes(dr.FreedBytes)));
                    }
                    else
                    {
                        _btnDupDeleteAll.IsEnabled = true;
                        ShowToast("批量删除失败，请重试");
                    }
                }));
            });
        }

        // ---- PAGE 5: 实用工具箱 & 悬浮球 ----
        private void BuildPageTools()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("实用工具箱", "聚合高频系统小工具、桌面加速悬浮球与自定义快捷方式"));

            Border gridCard = MakeCard();
            UniformGrid tg = new UniformGrid { Columns = 3 };
            Tuple<string, string, string>[] tools = new Tuple<string, string, string>[]
            {
                Tuple.Create("screenshot", "✂", "截图工具"),
                Tuple.Create("calc", "⊞", "计算器"),
                Tuple.Create("notepad", "▤", "记事本"),
                Tuple.Create("paint", "◈", "画图"),
                Tuple.Create("record", "◉", "屏幕录屏"),
                Tuple.Create("magnifier", "⊕", "放大镜"),
                Tuple.Create("dns_flush", "↻", "刷新 DNS"),
                Tuple.Create("resmon", "∿", "资源监视器"),
                Tuple.Create("devmgmt", "⚙", "设备管理器"),
            };
            for (int i = 0; i < tools.Length; i++)
            {
                string tid = tools[i].Item1;
                string glyph = tools[i].Item2;
                string label = tools[i].Item3;
                Border cell = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 10, 6, 9),
                    Margin = new Thickness(4),
                    Cursor = Cursors.Hand,
                };
                cell.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                cell.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                cell.MouseEnter += (s, e) => cell.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
                cell.MouseLeave += (s, e) => cell.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                cell.MouseLeftButtonUp += (s, e) =>
                {
                    if (tid == "screenshot")
                    {
                        bool wasVis = IsVisible;
                        if (wasVis) Opacity = 0.0;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            string spath, msg;
                            ToolboxManager.CaptureRegionScreenshot(this, out spath, out msg);
                            if (wasVis) Opacity = 1.0;
                            ShowToast(msg);
                        }), DispatcherPriority.Background);
                        return;
                    }
                    if (tid == "record")
                    {
                        if (ScreenRecorder.IsRecording) StopRecorderFromUi();
                        else StartFullRecordFromUi();
                        return;
                    }
                    string m; ToolboxManager.RunBuiltinTool(tid, out m); ShowToast(m);
                };
                StackPanel cs = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                TextBlock gi = new TextBlock { Text = glyph, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center };
                gi.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                TextBlock lb = new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
                lb.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                if (tid == "record") { _recTileLabel = lb; _recTileBorder = cell; }
                cs.Children.Add(gi); cs.Children.Add(lb); cell.Child = cs; tg.Children.Add(cell);
            }
            _recUiTimer.Tick += (s, e) =>
            {
                if (ScreenRecorder.IsRecording)
                {
                    int sec = ScreenRecorder.ElapsedSeconds;
                    string txt = string.Format("停止 {0:D2}:{1:D2}", sec / 60, sec % 60);
                    if (_recTileLabel != null) _recTileLabel.Text = txt;
                    if (_recStatusText != null) _recStatusText.Text = "● 正在录制 · " + txt + "（视频\\yxPcButler）";
                }
                else
                {
                    _recUiTimer.Stop();
                }
            };
            ScreenRecorder.StateChanged += (isRec, info) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (isRec)
                    {
                        if (_recTileLabel != null) { _recTileLabel.Text = "停止 00:00"; _recTileLabel.SetResourceReference(TextBlock.ForegroundProperty, "BadBrush"); }
                        if (_recTileBorder != null) _recTileBorder.SetResourceReference(Border.BorderBrushProperty, "BadBrush");
                        if (_btnRecFull != null) _btnRecFull.IsEnabled = false;
                        if (_btnRecRegion != null) _btnRecRegion.IsEnabled = false;
                        if (_btnRecStop != null) _btnRecStop.IsEnabled = true;
                        if (_recStatusText != null) { _recStatusText.Text = "● 正在录制 · 00:00"; _recStatusText.SetResourceReference(TextBlock.ForegroundProperty, "BadBrush"); }
                        _recUiTimer.Start();
                    }
                    else
                    {
                        _recUiTimer.Stop();
                        if (_recTileLabel != null) { _recTileLabel.Text = "屏幕录屏"; _recTileLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); }
                        if (_recTileBorder != null) _recTileBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                        if (_btnRecFull != null) _btnRecFull.IsEnabled = true;
                        if (_btnRecRegion != null) _btnRecRegion.IsEnabled = true;
                        if (_btnRecStop != null) _btnRecStop.IsEnabled = false;
                        if (_recStatusText != null) { _recStatusText.Text = "保存目录：视频\\yxPcButler\\（AVI/MJPG）"; _recStatusText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); }
                        if (!string.IsNullOrEmpty(info) && File.Exists(info))
                        {
                            ShowToast("录屏已保存：" + System.IO.Path.GetFileName(info));
                            if (IsVisible) SystemButler.RevealInExplorer(info);
                        }
                    }
                }));
            };
            gridCard.Child = tg; sp.Children.Add(gridCard);

            // Screen Recorder Control & Parameters Card
            Border recCard = MakeCard();
            StackPanel rcs = new StackPanel();
            DockPanel recHead = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button fixSnipBtn = MakeButton("修复 Win+Shift+S", false, (s, e) => { string m; ToolboxManager.RunBuiltinTool("fix_snip", out m); ShowToast(m); });
            fixSnipBtn.Padding = new Thickness(8, 2, 8, 2); fixSnipBtn.FontSize = 10.5;
            DockPanel.SetDock(fixSnipBtn, Dock.Right); recHead.Children.Add(fixSnipBtn);
            TextBlock rct = new TextBlock { Text = "录屏区域与参数", FontSize = 13, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            rct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); recHead.Children.Add(rct);
            rcs.Children.Add(recHead);

            UniformGrid recBtns = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 6) };
            _btnRecFull = MakePrimaryButton("全屏录制", (s, e) => StartFullRecordFromUi()); _btnRecFull.Margin = new Thickness(0, 0, 3, 0); _btnRecFull.Padding = new Thickness(6, 5, 6, 5); _btnRecFull.FontSize = 11.5;
            _btnRecRegion = MakeButton("划定区域", false, (s, e) => StartRegionRecordFromWidget()); _btnRecRegion.Margin = new Thickness(2, 0, 2, 0); _btnRecRegion.Padding = new Thickness(6, 5, 6, 5); _btnRecRegion.FontSize = 11.5;
            _btnRecStop = MakeButton("停止保存", false, (s, e) => StopRecorderFromUi()); _btnRecStop.Margin = new Thickness(3, 0, 0, 0); _btnRecStop.Padding = new Thickness(6, 5, 6, 5); _btnRecStop.FontSize = 11.5; _btnRecStop.IsEnabled = false;
            recBtns.Children.Add(_btnRecFull); recBtns.Children.Add(_btnRecRegion); recBtns.Children.Add(_btnRecStop);
            rcs.Children.Add(recBtns);

            UniformGrid recParams = new UniformGrid { Columns = 3 };
            _recFpsBox = new ComboBox { Template = _darkComboTpl, FontSize = 10.8, Margin = new Thickness(0, 0, 3, 0) };
            _recFpsBox.Items.Add("5 fps"); _recFpsBox.Items.Add("10 fps"); _recFpsBox.Items.Add("15 fps"); _recFpsBox.Items.Add("24 fps"); _recFpsBox.SelectedIndex = 1;
            _recFpsBox.SelectionChanged += (s, e) => SyncRecorderOptionsFromUi();
            _recQualityBox = new ComboBox { Template = _darkComboTpl, FontSize = 10.8, Margin = new Thickness(2, 0, 2, 0) };
            _recQualityBox.Items.Add("省流 60"); _recQualityBox.Items.Add("标准 76"); _recQualityBox.Items.Add("高清 90"); _recQualityBox.SelectedIndex = 1;
            _recQualityBox.SelectionChanged += (s, e) => SyncRecorderOptionsFromUi();
            _recScaleBox = new ComboBox { Template = _darkComboTpl, FontSize = 10.8, Margin = new Thickness(3, 0, 0, 0) };
            _recScaleBox.Items.Add("1280p"); _recScaleBox.Items.Add("1600p"); _recScaleBox.Items.Add("原始画幅"); _recScaleBox.SelectedIndex = 0;
            _recScaleBox.SelectionChanged += (s, e) => SyncRecorderOptionsFromUi();
            recParams.Children.Add(_recFpsBox); recParams.Children.Add(_recQualityBox); recParams.Children.Add(_recScaleBox);
            rcs.Children.Add(recParams);
            ScreenRecorder.OptionsChanged += () => Dispatcher.BeginInvoke(new Action(SyncUiCombosFromRecorderOptions));

            _recStatusText = new TextBlock { Text = "保存目录：视频\\yxPcButler\\（AVI/MJPG）", FontSize = 10.5, Margin = new Thickness(0, 5, 0, 0) };
            _recStatusText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            rcs.Children.Add(_recStatusText);
            recCard.Child = rcs; sp.Children.Add(recCard);

            Border wCard = MakeCard();
            wCard.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            _widgetToggleCheck.Content = "显示桌面加速悬浮球（实时显示内存圆环，点击即加速）";
            _widgetToggleCheck.IsChecked = _cfg.ShowFloatingWidget; _widgetToggleCheck.FontSize = 12;
            _widgetToggleCheck.SetResourceReference(CheckBox.ForegroundProperty, "TextStrongBrush");
            _widgetToggleCheck.Checked += (s, e) => { if (!_syncingUi) SetFloatingWidgetVisible(true); };
            _widgetToggleCheck.Unchecked += (s, e) => { if (!_syncingUi) SetFloatingWidgetVisible(false); };
            wCard.Child = _widgetToggleCheck; sp.Children.Add(wCard);

            Border usbToolCard = MakeCard();
            DockPanel usbToolRow = new DockPanel();
            Button openUsbBtn = MakePrimaryButton("打开管理", (s, e) => { SwitchPage("clean"); SwitchCleanSub("usb"); });
            openUsbBtn.Padding = new Thickness(11, 5, 11, 5); openUsbBtn.FontSize = 11.2; openUsbBtn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(openUsbBtn, Dock.Right); usbToolRow.Children.Add(openUsbBtn);
            StackPanel usbToolInfo = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock usbToolT = new TextBlock { Text = "移动硬盘 / U盘弹出停转助手", FontSize = 12.5, FontWeight = FontWeights.Bold };
            usbToolT.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            TextBlock usbToolSub = new TextBlock { Text = "USB 机械盘脱机 + ATA 停转、免拔线一键恢复挂载", FontSize = 10.2, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            usbToolSub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            usbToolInfo.Children.Add(usbToolT); usbToolInfo.Children.Add(usbToolSub);
            usbToolRow.Children.Add(usbToolInfo);
            usbToolCard.Child = usbToolRow; sp.Children.Add(usbToolCard);

            Border scCard = MakeCard();
            StackPanel ss = new StackPanel();
            TextBlock st = new TextBlock { Text = "自定义快捷方式（程序路径或网址）", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
            st.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); ss.Children.Add(st);
            Grid addG = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            addG.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            addG.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            addG.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addG.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            addG.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StyleDarkTextBox(_scNameBox); _scNameBox.ToolTip = "名称，例如：GitHub"; Grid.SetColumn(_scNameBox, 0); addG.Children.Add(_scNameBox);
            StyleDarkTextBox(_scTargetBox); _scTargetBox.ToolTip = "路径或网址，例如：https://github.com"; Grid.SetColumn(_scTargetBox, 2); addG.Children.Add(_scTargetBox);
            Button addBtn = MakePrimaryButton("添加", (s, e) =>
            {
                string nm = (_scNameBox.Text ?? "").Trim(); string tgUrl = (_scTargetBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(nm) || string.IsNullOrEmpty(tgUrl)) { ShowToast("请填写名称与目标路径/网址"); return; }
                lock (_cfg)
                {
                    if (_cfg.CustomShortcuts == null) _cfg.CustomShortcuts = new List<ShortcutItem>();
                    _cfg.CustomShortcuts.Add(new ShortcutItem { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = nm, Target = tgUrl });
                    ConfigStore.Save(_cfg);
                }
                _scNameBox.Text = ""; _scTargetBox.Text = ""; RefreshCustomShortcuts(); ShowToast("已添加快捷方式：" + nm);
            });
            addBtn.Padding = new Thickness(10, 4, 10, 4); addBtn.FontSize = 11.5; Grid.SetColumn(addBtn, 4); addG.Children.Add(addBtn);
            ss.Children.Add(addG); ss.Children.Add(_customShortcutsPanel); scCard.Child = ss; sp.Children.Add(scCard);

            sv.Content = sp; _pages["tools"] = sv;
        }

        private void SyncRecorderOptionsFromUi()
        {
            if (_syncingUi) return;
            ScreenRecordOptions opt = ReadRecorderOptions(ScreenRecorder.Options.Region);
            ScreenRecorder.Options.Fps = opt.Fps;
            ScreenRecorder.Options.Quality = opt.Quality;
            ScreenRecorder.Options.MaxWidth = opt.MaxWidth;
            ScreenRecorder.NotifyOptionsChanged();
        }

        private void SyncUiCombosFromRecorderOptions()
        {
            _syncingUi = true;
            try
            {
                ScreenRecordOptions opt = ScreenRecorder.Options;
                int[] fpsMap = new int[] { 5, 10, 15, 24 };
                long[] qMap = new long[] { 60L, 76L, 90L };
                int[] wMap = new int[] { 1280, 1600, 0 };
                int fi = Array.IndexOf(fpsMap, opt.Fps); if (fi >= 0 && _recFpsBox != null) _recFpsBox.SelectedIndex = fi;
                int qi = Array.IndexOf(qMap, opt.Quality); if (qi >= 0 && _recQualityBox != null) _recQualityBox.SelectedIndex = qi;
                int wi = Array.IndexOf(wMap, opt.MaxWidth); if (wi >= 0 && _recScaleBox != null) _recScaleBox.SelectedIndex = wi;
            }
            finally { _syncingUi = false; }
        }

        private ScreenRecordOptions ReadRecorderOptions(System.Drawing.Rectangle region)
        {
            int[] fpsMap = new int[] { 5, 10, 15, 24 };
            long[] qMap = new long[] { 60L, 76L, 90L };
            int[] wMap = new int[] { 1280, 1600, 0 };
            return new ScreenRecordOptions
            {
                Region = region,
                Fps = fpsMap[_recFpsBox != null ? Math.Max(0, Math.Min(fpsMap.Length - 1, _recFpsBox.SelectedIndex)) : 1],
                Quality = qMap[_recQualityBox != null ? Math.Max(0, Math.Min(qMap.Length - 1, _recQualityBox.SelectedIndex)) : 1],
                MaxWidth = wMap[_recScaleBox != null ? Math.Max(0, Math.Min(wMap.Length - 1, _recScaleBox.SelectedIndex)) : 0],
            };
        }

        private void StartFullRecordFromUi()
        {
            string msg;
            ScreenRecorder.StartRecording(ReadRecorderOptions(System.Drawing.Rectangle.Empty), out msg);
            ShowToast(msg);
        }

        public void StartRegionRecordFromWidget()
        {
            if (ScreenRecorder.IsRecording) { StopRecorderFromUi(); return; }
            bool wasVis = IsVisible;
            if (wasVis) Opacity = 0.0;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RegionSelectOverlayWindow overlay = new RegionSelectOverlayWindow("拖动框选录制区域 · 松开立即开始录屏 · Esc/右键取消");
                bool? ok = overlay.ShowDialog();
                if (wasVis) Opacity = 1.0;
                if (ok == true)
                {
                    _lastRecRegion = overlay.SelectedPixelRect;
                    string msg;
                    ScreenRecorder.StartRecording(ReadRecorderOptions(_lastRecRegion), out msg);
                    ShowToast(msg);
                }
                else
                {
                    ShowToast("已取消区域录屏。");
                }
            }), DispatcherPriority.Background);
        }

        private void StopRecorderFromUi()
        {
            string msg, saved;
            ScreenRecorder.StopRecording(out msg, out saved);
            ShowToast(msg);
        }

        private void RefreshCustomShortcuts()
        {
            _customShortcutsPanel.Children.Clear();
            List<ShortcutItem> list;
            lock (_cfg) { list = _cfg.CustomShortcuts != null ? new List<ShortcutItem>(_cfg.CustomShortcuts) : new List<ShortcutItem>(); }
            if (list.Count == 0)
            {
                TextBlock em = new TextBlock { Text = "可添加常用网址或本地软件，点击即可快速直达。", FontSize = 10.8 };
                em.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush"); _customShortcutsPanel.Children.Add(em); return;
            }
            for (int i = 0; i < list.Count; i++)
            {
                ShortcutItem sc = list[i]; string idCap = sc.Id; string tgCap = sc.Target;
                DockPanel dp = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                Button rm = MakeButton("删", false, (s, e) => { lock (_cfg) { _cfg.CustomShortcuts.RemoveAll(x => x.Id == idCap); ConfigStore.Save(_cfg); } RefreshCustomShortcuts(); });
                rm.Padding = new Thickness(6, 2, 6, 2); rm.FontSize = 10.5; DockPanel.SetDock(rm, Dock.Right); dp.Children.Add(rm);
                Button op = MakeButton("打开", true, (s, e) => { string m; ToolboxManager.OpenCustomShortcut(tgCap, out m); ShowToast(m); });
                op.Padding = new Thickness(8, 2, 8, 2); op.FontSize = 10.5; op.Margin = new Thickness(0, 0, 4, 0); DockPanel.SetDock(op, Dock.Right); dp.Children.Add(op);
                TextBlock t = new TextBlock { Text = sc.Name + " · " + sc.Target, FontSize = 11.2, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); dp.Children.Add(t);
                _customShortcutsPanel.Children.Add(dp);
            }
        }

        // ---- PAGE 6: 互联与快传 (扫码配对 | 快传剪贴) ----
        private void BuildPageConnect()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border segWrap = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 7) };
            segWrap.SetResourceReference(Border.BackgroundProperty, "Surface2Brush"); segWrap.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            UniformGrid segGrid = new UniformGrid { Columns = 2 };
            _segQrBtn = MakeButton("手机扫码配对", false, (s, e) => SwitchConnectSub("qr")); _segQrBtn.Padding = new Thickness(4, 4, 4, 4); _segQrBtn.FontSize = 12;
            _segFilesBtn = MakeButton("快传与剪贴板", false, (s, e) => SwitchConnectSub("files")); _segFilesBtn.Padding = new Thickness(4, 4, 4, 4); _segFilesBtn.FontSize = 12;
            segGrid.Children.Add(_segQrBtn); segGrid.Children.Add(_segFilesBtn);
            segWrap.Child = segGrid; Grid.SetRow(segWrap, 0); g.Children.Add(segWrap);

            // Sub 1: QR
            ScrollViewer qrSv = MakeScrollPage();
            StackPanel qStack = new StackPanel();
            Border qrCard = MakeCard(); qrCard.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush");
            StackPanel qs = new StackPanel();

            // Service switch header row (turn OFF LAN server & port listening when not needed)
            DockPanel lanHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            StackPanel switchRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            switchRight.ToolTip = "不用手机互联时可随时关闭，彻底停止局域网端口监听";
            switchRight.MouseLeftButtonUp += (s, e) => SetLanServiceEnabled(!_cfg.LanServiceEnabled);
            _lanSwitchStateTxt = new TextBlock { FontSize = 11.2, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            _lanSwitchTrack = new Border { Width = 44, Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(2), BorderThickness = new Thickness(1) };
            _lanSwitchThumb = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            _lanSwitchTrack.Child = _lanSwitchThumb;
            switchRight.Children.Add(_lanSwitchStateTxt);
            switchRight.Children.Add(_lanSwitchTrack);
            DockPanel.SetDock(switchRight, Dock.Right);
            lanHdr.Children.Add(switchRight);
            StackPanel lanTitleCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock lanTitle = new TextBlock { Text = "手机扫码配对服务", FontSize = 13, FontWeight = FontWeights.Bold };
            lanTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            TextBlock lanSub = new TextBlock { Text = "不用时关闭开关，不监听局域网端口", FontSize = 10.2 };
            lanSub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            lanTitleCol.Children.Add(lanTitle);
            lanTitleCol.Children.Add(lanSub);
            lanHdr.Children.Add(lanTitleCol);
            qs.Children.Add(lanHdr);

            Border qrFrame = new Border { Background = Brushes.White, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(8), Width = 168, Height = 168, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 7) };
            qrFrame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Grid qrBoxGrid = new Grid();
            RenderOptions.SetBitmapScalingMode(_qrImg, BitmapScalingMode.NearestNeighbor);
            qrBoxGrid.Children.Add(_qrImg);
            _qrDisabledMask = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(236, 245, 250, 252)),
                CornerRadius = new CornerRadius(8),
                Visibility = Visibility.Collapsed,
                Cursor = Cursors.Hand,
            };
            _qrDisabledMask.MouseLeftButtonUp += (s, e) => SetLanServiceEnabled(true);
            StackPanel maskContent = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock maskT1 = new TextBlock { Text = "配对服务已关闭", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(16, 44, 52)), HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock maskT2 = new TextBlock { Text = "点击此处或上方开关开启", FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(0, 143, 160)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            maskContent.Children.Add(maskT1); maskContent.Children.Add(maskT2);
            _qrDisabledMask.Child = maskContent;
            qrBoxGrid.Children.Add(_qrDisabledMask);
            qrFrame.Child = qrBoxGrid; qs.Children.Add(qrFrame);
            _onlineWsText.FontSize = 11.2; _onlineWsText.HorizontalAlignment = HorizontalAlignment.Center; _onlineWsText.Margin = new Thickness(0, 0, 0, 6);
            qs.Children.Add(_onlineWsText);
            _ipCombo.Template = _darkComboTpl; _ipCombo.Margin = new Thickness(0, 0, 0, 5);
            _ipCombo.SelectionChanged += (s, e) => { if (_syncingUi) return; LanIpOption opt = _ipCombo.SelectedItem as LanIpOption; if (opt != null) { _cfg.PreferredLanIp = opt.Ip; ConfigStore.Save(_cfg); UpdateQrDisplayOnly(); } };
            qs.Children.Add(_ipCombo);
            _urlText.FontSize = 11; _urlText.TextWrapping = TextWrapping.Wrap; _urlText.TextAlignment = TextAlignment.Center;
            _urlText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); qs.Children.Add(_urlText);
            StackPanel pinRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 8) };
            TextBlock pl = new TextBlock { Text = "6 位配对码：", FontSize = 12, VerticalAlignment = VerticalAlignment.Center }; pl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            _pinText.FontSize = 21; _pinText.FontWeight = FontWeights.Bold; _pinText.FontFamily = ThemeManager.BuildDisplayEnFont(); _pinText.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            pinRow.Children.Add(pl); pinRow.Children.Add(_pinText); qs.Children.Add(pinRow);
            UniformGrid qBtns = new UniformGrid { Columns = 3 };
            Button cpBtn = MakePrimaryButton("复制链接", (s, e) => { if (!_cfg.LanServiceEnabled) { ShowToast("配对服务已关闭，请先开启上方开关"); return; } try { Clipboard.SetText(_server.GetPairingUrl()); ShowToast("已复制配对链接"); } catch { } });
            cpBtn.Padding = new Thickness(6, 5, 6, 5); cpBtn.FontSize = 11.2; cpBtn.Margin = new Thickness(0, 0, 3, 0);
            Button rfBtn = MakeButton("换配对码", false, (s, e) => { _cfg.PinCode = ConfigStore.GeneratePin(); ConfigStore.Save(_cfg); UpdateQrDisplayOnly(); ShowToast("新配对码：" + _cfg.PinCode); });
            rfBtn.Padding = new Thickness(6, 5, 6, 5); rfBtn.FontSize = 11.2; rfBtn.Margin = new Thickness(2, 0, 2, 0);
            Button fwBtn = MakeButton("防火墙", false, (s, e) => { string msg; LanServer.AddFirewallRuleElevated(_server.Port, out msg); ShowToast(msg); });
            fwBtn.Padding = new Thickness(6, 5, 6, 5); fwBtn.FontSize = 11.2; fwBtn.Margin = new Thickness(3, 0, 0, 0);
            qBtns.Children.Add(cpBtn); qBtns.Children.Add(rfBtn); qBtns.Children.Add(fwBtn); qs.Children.Add(qBtns);
            TextBlock appHint = new TextBlock { Text = "可用微信/相机扫码，或使用配套安卓 App「云霄电脑管家」扫码直连", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            appHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            qs.Children.Add(appHint);
            qrCard.Child = qs; qStack.Children.Add(qrCard);
            Border dCard = MakeCard(); StackPanel ds = new StackPanel();
            TextBlock dt = new TextBlock { Text = "已配对手机", FontSize = 12.8, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) }; dt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ds.Children.Add(dt); ds.Children.Add(_devicesPanel); dCard.Child = ds; qStack.Children.Add(dCard);
            Border aCard = MakeCard(); StackPanel acts = new StackPanel();
            TextBlock at = new TextBlock { Text = "互联动态", FontSize = 12.8, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) }; at.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            acts.Children.Add(at); acts.Children.Add(_activityPanel); aCard.Child = acts; qStack.Children.Add(aCard);
            qrSv.Content = qStack; _qrSubPanel = qrSv;

            // Sub 2: Files & Clipboard
            ScrollViewer fSv = MakeScrollPage();
            StackPanel fStack = new StackPanel();
            Border dropZone = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 9), AllowDrop = true };
            dropZone.SetResourceReference(Border.BackgroundProperty, "HeroBgBrush"); dropZone.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            dropZone.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            dropZone.Drop += (s, e) => { string[] files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files != null) { for (int i = 0; i < files.Length; i++) _remote.AddSharedFileFromPc(files[i]); ShowToast("已共享 " + files.Length + " 个文件"); } };
            StackPanel dz = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock dzTitle = new TextBlock { Text = "拖拽文件至此共享给手机", FontSize = 13.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center }; dzTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            _transferDirText.Text = _remote.TransferDir; _transferDirText.FontSize = 9.8; _transferDirText.TextTrimming = TextTrimming.CharacterEllipsis; _transferDirText.Margin = new Thickness(0, 2, 0, 7); _transferDirText.MaxWidth = 340; _transferDirText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            dz.Children.Add(dzTitle); dz.Children.Add(_transferDirText);
            UniformGrid dzBtns = new UniformGrid { Columns = 2 };
            Button pickBtn = MakePrimaryButton("选择文件", (s, e) => { Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true }; if (dlg.ShowDialog() == true) { for (int i = 0; i < dlg.FileNames.Length; i++) _remote.AddSharedFileFromPc(dlg.FileNames[i]); ShowToast("已添加 " + dlg.FileNames.Length + " 个文件"); } });
            pickBtn.Margin = new Thickness(0, 0, 4, 0);
            Button openDirBtn = MakeButton("接收目录", false, (s, e) => { _remote.EnsureTransferDir(); SystemButler.RevealInExplorer(_remote.TransferDir); });
            openDirBtn.Margin = new Thickness(4, 0, 0, 0);
            dzBtns.Children.Add(pickBtn); dzBtns.Children.Add(openDirBtn); dz.Children.Add(dzBtns); dropZone.Child = dz; fStack.Children.Add(dropZone);
            Border listCard = MakeCard(); StackPanel ls = new StackPanel();
            TextBlock lt = new TextBlock { Text = "共享与接收文件", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) }; lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush");
            ls.Children.Add(lt); ls.Children.Add(_transferListPanel); listCard.Child = ls; fStack.Children.Add(listCard);
            Border clipCard = MakeCard(); StackPanel cs = new StackPanel();
            TextBlock ct = new TextBlock { Text = "双向文字剪贴板", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) }; ct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); cs.Children.Add(ct);
            StyleDarkTextBox(_clipBox); _clipBox.AcceptsReturn = true; _clipBox.Height = 56; _clipBox.TextWrapping = TextWrapping.Wrap; _clipBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; cs.Children.Add(_clipBox);
            UniformGrid cBtns = new UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 4) };
            Button pushBtn = MakePrimaryButton("推到手机", (s, e) => { string txt = _clipBox.Text ?? ""; if (string.IsNullOrEmpty(txt)) return; _remote.SetPcClipboardText(txt, "PC", false); ShowToast("已同步到手机"); }); pushBtn.Margin = new Thickness(0, 0, 4, 0);
            Button readBtn = MakeButton("读取本机", false, (s, e) => { _clipBox.Text = _remote.GetPcClipboardText(); ShowToast("已读取本机剪贴板"); }); readBtn.Margin = new Thickness(4, 0, 0, 0);
            cBtns.Children.Add(pushBtn); cBtns.Children.Add(readBtn); cs.Children.Add(cBtns); cs.Children.Add(_clipHistPanel); clipCard.Child = cs; fStack.Children.Add(clipCard);
            fSv.Content = fStack; _filesSubPanel = fSv;

            Grid host = new Grid(); host.Children.Add(_qrSubPanel); host.Children.Add(_filesSubPanel);
            Grid.SetRow(host, 1); g.Children.Add(host);
            SwitchConnectSub("qr");
            _pages["connect"] = g;
        }

        private void SwitchConnectSub(string sub)
        {
            _connectSubMode = sub;
            _qrSubPanel.Visibility = (sub == "qr") ? Visibility.Visible : Visibility.Collapsed;
            _filesSubPanel.Visibility = (sub == "files") ? Visibility.Visible : Visibility.Collapsed;
            ApplySegStyle(_segQrBtn, sub == "qr");
            ApplySegStyle(_segFilesBtn, sub == "files");
        }

        // ---- PAGE 7: 外观与设置 ----
        private void BuildPageSettings()
        {
            ScrollViewer sv = MakeScrollPage();
            StackPanel sp = new StackPanel();
            sp.Children.Add(MakePageHeader("外观与设置", "默认纯圣白微软蓝绿 + 马善政毛笔字体"));

            Border tCard = MakeCard(); StackPanel ts = new StackPanel();
            TextBlock tt = new TextBlock { Text = "主题配色", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) }; tt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); ts.Children.Add(tt);
            UniformGrid tw = new UniformGrid { Columns = 2 };
            foreach (KeyValuePair<string, ThemeManager.Palette> kv in ThemeManager.Palettes)
            {
                string key = kv.Key;
                Button b = MakeButton(kv.Value.Name, false, (s, e) => { _cfg.Theme = key; ConfigStore.Save(_cfg); ReapplyTheme(); });
                b.Tag = key; b.FontSize = 11.2; b.Padding = new Thickness(6, 5, 6, 5); b.Margin = new Thickness(0, 0, 6, 6);
                _themeBtns.Add(b); tw.Children.Add(b);
            }
            ts.Children.Add(tw); tCard.Child = ts; sp.Children.Add(tCard);

            Border fCard = MakeCard(); StackPanel fs = new StackPanel();
            TextBlock ft = new TextBlock { Text = "应用字体", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) }; ft.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); fs.Children.Add(ft);
            UniformGrid fw = new UniformGrid { Columns = 2 };
            Tuple<string, string>[] fonts = new Tuple<string, string>[] { Tuple.Create("brush", "马善政毛笔"), Tuple.Create("xiaowei", "小魏体"), Tuple.Create("magic", "魔法宋"), Tuple.Create("song", "系统宋体") };
            for (int i = 0; i < fonts.Length; i++)
            {
                string fk = fonts[i].Item1;
                Button b = MakeButton(fonts[i].Item2, false, (s, e) => { _cfg.FontKey = fk; ConfigStore.Save(_cfg); ReapplyTheme(); });
                b.Tag = fk; b.FontSize = 11.5; b.Padding = new Thickness(6, 5, 6, 5); b.Margin = new Thickness(0, 0, 6, 6);
                _fontBtns.Add(b); fw.Children.Add(b);
            }
            fs.Children.Add(fw); fCard.Child = fs; sp.Children.Add(fCard);

            Border cCard = MakeCard(); StackPanel cs = new StackPanel();
            TextBlock ct = new TextBlock { Text = "独立字体颜色", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) }; ct.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); cs.Children.Add(ct);
            WrapPanel cw = new WrapPanel();
            Tuple<string, string>[] colors = new Tuple<string, string>[] { Tuple.Create("", "随主题"), Tuple.Create("#008FA0", "蓝绿"), Tuple.Create("bombarda", "圣银"), Tuple.Create("patronus", "冰蓝"), Tuple.Create("obsidian", "金晕") };
            for (int i = 0; i < colors.Length; i++)
            {
                string ck = colors[i].Item1;
                Button b = MakeButton(colors[i].Item2, false, (s, e) => { _cfg.CustomTextColor = ck; ConfigStore.Save(_cfg); ReapplyTheme(); });
                b.Tag = ck; b.FontSize = 11; b.Padding = new Thickness(8, 4, 8, 4); b.Margin = new Thickness(0, 0, 5, 5); _colorBtns.Add(b); cw.Children.Add(b);
            }
            Button pickColor = MakeButton("拾色…", false, (s, e) => { Forms.ColorDialog dlg = new Forms.ColorDialog { FullOpen = true }; if (dlg.ShowDialog() == Forms.DialogResult.OK) { _cfg.CustomTextColor = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B); ConfigStore.Save(_cfg); ReapplyTheme(); } });
            pickColor.FontSize = 11; pickColor.Padding = new Thickness(8, 4, 8, 4); pickColor.Margin = new Thickness(0, 0, 5, 5); cw.Children.Add(pickColor);
            cs.Children.Add(cw);
            StackPanel swRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            _colorSwatch.Width = 14; _colorSwatch.Height = 14; _colorSwatch.CornerRadius = new CornerRadius(3); _colorSwatch.BorderThickness = new Thickness(1);
            _colorSwatch.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush"); _colorSwatch.Margin = new Thickness(0, 0, 6, 0);
            _colorStatText.FontSize = 11; _colorStatText.VerticalAlignment = VerticalAlignment.Center; _colorStatText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            swRow.Children.Add(_colorSwatch); swRow.Children.Add(_colorStatText); cs.Children.Add(swRow); cCard.Child = cs; sp.Children.Add(cCard);

            Border lCard = MakeCard(); StackPanel ls = new StackPanel();
            TextBlock lt = new TextBlock { Text = "Logo、悬浮球与托盘", FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) }; lt.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); ls.Children.Add(lt);
            StackPanel lr = new StackPanel { Orientation = Orientation.Horizontal };
            _logoPreviewImg.Width = 50; _logoPreviewImg.Height = 50; RenderOptions.SetBitmapScalingMode(_logoPreviewImg, BitmapScalingMode.HighQuality); lr.Children.Add(_logoPreviewImg);
            StackPanel lInfo = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _logoPathText.Text = "微软蓝绿盾徽 (下居中 yx)"; _logoPathText.FontSize = 10.8; _logoPathText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); lInfo.Children.Add(_logoPathText);
            WrapPanel lBtns = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            Button chLogo = MakeButton("更换", false, (s, e) => { Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog { Filter = "图标或图片|*.ico;*.png;*.jpg;*.jpeg;*.bmp" }; if (dlg.ShowDialog() == true) { _cfg.CustomLogoPath = dlg.FileName; ConfigStore.Save(_cfg); ApplyLogo(_cfg.CustomLogoPath); ShowToast("已更新 Logo"); } });
            chLogo.FontSize = 11; chLogo.Padding = new Thickness(8, 3, 8, 3); chLogo.Margin = new Thickness(0, 0, 4, 0);
            Button rsLogo = MakeButton("恢复", false, (s, e) => { _cfg.CustomLogoPath = ""; ConfigStore.Save(_cfg); ApplyLogo(""); ShowToast("已恢复默认 Logo"); });
            rsLogo.FontSize = 11; rsLogo.Padding = new Thickness(8, 3, 8, 3); rsLogo.Margin = new Thickness(0, 0, 4, 0);
            Button hideTray = MakeButton("隐托盘", false, (s, e) => SetTrayHidden(true));
            hideTray.FontSize = 11; hideTray.Padding = new Thickness(8, 3, 8, 3);
            lBtns.Children.Add(chLogo); lBtns.Children.Add(rsLogo); lBtns.Children.Add(hideTray); lInfo.Children.Add(lBtns);
            lr.Children.Add(lInfo); ls.Children.Add(lr);

            _settingsWidgetCheck.Content = "显示桌面加速悬浮球"; _settingsWidgetCheck.IsChecked = _cfg.ShowFloatingWidget; _settingsWidgetCheck.FontSize = 11.5; _settingsWidgetCheck.Margin = new Thickness(0, 8, 0, 0);
            _settingsWidgetCheck.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush");
            _settingsWidgetCheck.Checked += (s, e) => { if (!_syncingUi) SetFloatingWidgetVisible(true); };
            _settingsWidgetCheck.Unchecked += (s, e) => { if (!_syncingUi) SetFloatingWidgetVisible(false); };
            ls.Children.Add(_settingsWidgetCheck);
            lCard.Child = ls; sp.Children.Add(lCard);

            sv.Content = sp; _pages["settings"] = sv;
        }

        // ---------------- Shared Telemetry / Actions ----------------
        private void OnTelemetryUpdated(TelemetrySnapshot snap)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_widget != null && _widget.IsVisible) _widget.UpdateMetrics(snap.RamPercent);
                if (!IsVisible || WindowState == WindowState.Minimized) return;
                ApplyTelemetryToUi(snap);
            }));
        }

        private void ApplyTelemetryToUi(TelemetrySnapshot d)
        {
            if (d == null) return;
            string ramShort = string.Format("{0:F0}%", d.RamPercent);
            string ramDetail = string.Format("{0:F1}G", d.RamUsedBytes / 1073741824.0);
            _pRamRing.SetValue(d.RamPercent, ramShort, ramDetail, false);
            _pCpuRing.SetValue(d.CpuPercent, string.Format("{0:F0}%", d.CpuPercent), d.CpuCores + "核", false);
            string gpuShort = d.GpuAvailable ? string.Format("{0:F0}%", d.GpuPercent) : "--";
            string gpuSub = ShortGpuTag(d.GpuName);
            _pGpuRing.SetValue(d.GpuAvailable ? d.GpuPercent : 0, gpuShort, gpuSub, false);
            _pRamCap.SetValue(d.RamPercent, ramShort, "内存");

            double tempPct = Math.Min(100, (d.TempJunkBytes / (2.0 * 1073741824.0)) * 100.0);
            string tempStr = FormatUtil.Bytes(d.TempJunkBytes);
            _pTempCap.SetValue(tempPct, tempStr, "临时文件");
            _hRamCap.SetValue(d.RamPercent, ramShort, "内存占用");
            _hTempCap.SetValue(tempPct, tempStr, "临时文件");

            _hCpuRing.SetValue(d.CpuPercent, string.Format("{0:F0}%", d.CpuPercent), "", false);
            _hMemRing.SetValue(d.RamPercent, ramShort, "", false);
            _hGpuRing.SetValue(d.GpuAvailable ? d.GpuPercent : 0, gpuShort, "", false);
            _cpuSubText.Text = d.CpuCores + " 核 · " + d.CpuName;
            _ramSubText.Text = FormatUtil.Bytes((long)d.RamUsedBytes) + " / " + FormatUtil.Bytes((long)d.RamTotalBytes);
            _gpuSubText.Text = string.IsNullOrEmpty(d.GpuName) ? "GPU 引擎" : d.GpuName;

            _netDownText.Text = FormatUtil.Speed(d.NetDownBytesPerSec);
            _netUpText.Text = FormatUtil.Speed(d.NetUpBytesPerSec);
            _diskIoText.Text = FormatUtil.Speed(d.DiskReadBytesPerSec);
            string batUp = "";
            if (d.HasBattery)
            {
                batUp = d.BatteryHealthPercent > 0
                    ? string.Format(" · 电池 {0}% (健康 {1:F0}%)", d.BatteryPercent, d.BatteryHealthPercent)
                    : string.Format(" · 电池 {0}%", d.BatteryPercent);
            }
            _uptimeText.Text = "运行时间: " + FormatUtil.Uptime(d.UptimeSeconds) + batUp;
            _selfMemText.Text = (d.SelfMemBytes / 1048576.0).ToString("F0") + "M";

            if (d.HasBattery)
            {
                if (d.BatteryHealthPercent > 0)
                {
                    double hp = d.BatteryHealthPercent;
                    string grade = hp >= 90 ? "极佳" : (hp >= 80 ? "良好" : (hp >= 65 ? "轻度老化" : "建议更换"));
                    double wear = Math.Max(0.0, 100.0 - hp);
                    _batHealthRing.SetValue(hp, string.Format("{0:F0}%", hp), "健康", true);
                    _batTitleText.Text = string.Format("电池健康度 · {0}", grade);
                    _batCapText.Text = string.Format("满充 {0:N0}/{1:N0}mWh · 损耗 {2:F1}%", d.BatteryFullMWh, d.BatteryDesignMWh, wear);
                }
                else
                {
                    _batHealthRing.SetValue(d.BatteryPercent, d.BatteryPercent + "%", "电量", true);
                    _batTitleText.Text = "电池健康度 · 读取中";
                    _batCapText.Text = "正在读取电池设计容量与循环次数…";
                }
                string rateTxt = d.BatteryRateMw != 0 ? string.Format(" · {0}{1:F1}W", d.BatteryRateMw > 0 ? "+" : "", d.BatteryRateMw / 1000.0) : "";
                string cycTxt = d.BatteryCycleCount > 0 ? (" · 循环 " + d.BatteryCycleCount + " 次") : "";
                string hwTag = !string.IsNullOrEmpty(d.BatteryManufacturer) ? (" · " + d.BatteryManufacturer) : "";
                _batMetaText.Text = string.Format("当前 {0}% · {1}{2}{3}{4}", d.BatteryPercent, d.IsCharging ? "充电中" : "电池供电", rateTxt, cycTxt, hwTag);
            }
            else
            {
                _batHealthRing.SetValue(100, "AC", "电源", true);
                _batTitleText.Text = "桌面交流电源（无内置电池）";
                _batCapText.Text = "仅支持带内置电池的笔记本 / 平板设备读取健康度";
                _batMetaText.Text = "外接电源稳定供电中";
            }

            if (_cardAppsNumRun != null && d.RunningAppCount > 0) _cardAppsNumRun.Text = d.RunningAppCount.ToString();
            if (_cardStartNumRun != null && d.TotalStartupCount > 0) _cardStartNumRun.Text = d.EnabledStartupCount.ToString();
            if (_cardInstalledNumRun != null && d.InstalledAppCount > 0) _cardInstalledNumRun.Text = d.InstalledAppCount.ToString();
            if (_cardPopupNumRun != null) _cardPopupNumRun.Text = d.PopupBlockedCount.ToString();

            DriveInfoDto sysDrive = null;
            for (int i = 0; i < d.Drives.Count; i++)
                if (d.Drives[i].Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)) { sysDrive = d.Drives[i]; break; }
            if (sysDrive == null && d.Drives.Count > 0) sysDrive = d.Drives[0];
            if (sysDrive != null)
            {
                _pDiskRing.SetValue(sysDrive.UsedPercent, string.Format("{0:F0}%", sysDrive.UsedPercent), FormatUtil.Bytes(sysDrive.FreeBytes), false);
                if (_cardDiskNumRun != null) _cardDiskNumRun.Text = FormatUtil.Bytes(sysDrive.FreeBytes);
            }

            UpdateAreaChart(_cpuLine, _cpuArea, d.CpuHistory);
            UpdateAreaChart(_ramLine, _ramArea, d.RamHistory);
            UpdateAreaChart(_gpuLine, _gpuArea, d.GpuHistory);

            _drivesRingPanel.Children.Clear();
            for (int i = 0; i < d.Drives.Count; i++)
            {
                DriveInfoDto drv = d.Drives[i];
                double usedPct = Math.Max(0, Math.Min(100, drv.UsedPercent));
                double freePct = Math.Max(0, 100.0 - usedPct);
                Border dc = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 0, 6, 4) };
                dc.SetResourceReference(Border.BackgroundProperty, "Surface2Brush"); dc.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                StackPanel ds = new StackPanel { Orientation = Orientation.Horizontal };
                RingGaugeControl dr = new RingGaugeControl(44, 5, 10.5);
                dr.SetValue(usedPct, string.Format("{0:F0}%", usedPct), "", false);
                ds.Children.Add(dr);
                StackPanel di = new StackPanel { Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                TextBlock dn = new TextBlock { Text = string.Format("{0}  余 {1}", drv.Name.TrimEnd('\\'), FormatUtil.Bytes(drv.FreeBytes)), FontSize = 11.5, FontWeight = FontWeights.Bold };
                dn.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                TextBlock df = new TextBlock { Text = string.Format("占 {0:F0}% · 剩 {1:F0}%", usedPct, freePct), FontSize = 10 };
                df.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                di.Children.Add(dn); di.Children.Add(df); ds.Children.Add(di); dc.Child = ds; _drivesRingPanel.Children.Add(dc);
            }
        }

        private void UpdateAreaChart(Polyline line, Polygon area, double[] data)
        {
            if (data == null || data.Length < 2) return;
            double w = 260;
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
                Point pt = new Point(x, y); pts.Add(pt); apts.Add(pt);
            }
            apts.Add(new Point(w, h)); line.Points = pts; area.Points = apts;
        }

        private void RunHealthScan()
        {
            _btnHealthScan.IsEnabled = false; ShowToast("正在进行全面健康体检…");
            _telemetry.RunHealthCheckAsync(_butler).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnHealthScan.IsEnabled = true;
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null) { RenderHealthReport(t.Result); ShowToast("体检完成：" + t.Result.Score + " 分"); }
                }));
            });
        }

        private static string ShortGpuTag(string gpuName)
        {
            if (string.IsNullOrEmpty(gpuName)) return "3D";
            string g = gpuName.ToLowerInvariant();
            if (g.Contains("radeon")) return "AMD";
            if (g.Contains("nvidia") || g.Contains("geforce") || g.Contains("rtx") || g.Contains("gtx")) return "NV";
            if (g.Contains("intel") || g.Contains("iris") || g.Contains("arc") || g.Contains("uhd")) return "Intel";
            return "3D";
        }

        private UIElement MakeSpinButtonContent(string text)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Brush fg = (Resources["PrimaryFgBrush"] as Brush) ?? Brushes.White;
            SpinIndicatorControl spin = new SpinIndicatorControl(14, 2.2, fg) { Margin = new Thickness(0, 0, 6, 0) };
            sp.Children.Add(spin);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }

        private void SetBoostSpinning(bool spinning)
        {
            _pRamRing.SetSpinning(spinning);
            _pCpuRing.SetSpinning(spinning);
            _pGpuRing.SetSpinning(spinning);
            _pDiskRing.SetSpinning(spinning);
            _scoreRing.SetSpinning(spinning);
            if (_widget != null) _widget.SetSpinning(spinning);

            _pBoostBtn.IsEnabled = !spinning;
            _btnHealthOpt.IsEnabled = !spinning;
            if (spinning)
            {
                _pBoostBtn.Content = MakeSpinButtonContent("加速中…");
                _btnHealthOpt.Content = MakeSpinButtonContent("加速中…");
            }
            else
            {
                _pBoostBtn.Content = "立即加速";
                _btnHealthOpt.Content = "一键加速";
            }
        }

        private void RunQuickOptimize()
        {
            SetBoostSpinning(true);
            ShowToast("正在释放空闲内存并清理过期临时文件…");
            DateTime start = DateTime.UtcNow;
            Task.Factory.StartNew(() =>
            {
                JunkCleanResultDto c = _butler.CleanJunkAsync(new string[] { "temp" }).Result;
                long freed = Win32.OptimizeSystemMemory();
                _telemetry.TriggerMetaRefresh();
                HealthReportDto r = _telemetry.RunHealthCheckAsync(_butler).Result;
                double ms = (DateTime.UtcNow - start).TotalMilliseconds;
                if (ms < 1350) Thread.Sleep((int)(1350 - ms));
                return Tuple.Create(c.FreedBytes, freed, r);
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBoostSpinning(false);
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
                TextBlock txt = new TextBlock { Text = it.Title + "：" + it.Detail, FontSize = 10.6, TextWrapping = TextWrapping.Wrap };
                txt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                row.Children.Add(dot); row.Children.Add(txt); _issuesPanel.Children.Add(row);
            }
        }

        private void RunJunkScan()
        {
            _btnJunkScan.IsEnabled = false; _junkSummaryText.Text = "正在扫描…";
            _butler.ScanJunkAsync().ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnJunkScan.IsEnabled = true;
                    if (t.Status != TaskStatus.RanToCompletion) return;
                    _junkListPanel.Children.Clear(); _junkChecks.Clear(); long total = 0;
                    foreach (JunkCategoryDto c in t.Result)
                    {
                        total += c.TotalBytes;
                        DockPanel row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                        TextBlock sz = new TextBlock { Text = FormatUtil.Bytes(c.TotalBytes), FontSize = 11.2, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                        sz.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); DockPanel.SetDock(sz, Dock.Right); row.Children.Add(sz);
                        CheckBox chk = new CheckBox { Content = c.Name, IsChecked = c.DefaultChecked, FontSize = 11.5, ToolTip = c.Description };
                        chk.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush"); _junkChecks[c.Id] = chk; row.Children.Add(chk);
                        _junkListPanel.Children.Add(row);
                    }
                    _junkRing.SetValue(Math.Min(100, (total / (2.0 * 1073741824.0)) * 100.0), FormatUtil.Bytes(total), "可清理", false);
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
                        _telemetry.TriggerMetaRefresh(); RunJunkScan();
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
            _btnLargeScan.IsEnabled = false; _btnLargeCancel.IsEnabled = true; _largeStatText.Text = "扫描中…"; _largeListPanel.Children.Clear();
            _butler.ScanLargeFilesAsync(root, minBytes, _largeCts.Token, (dirs, files) =>
            {
                Dispatcher.BeginInvoke(new Action(() => { _largeStatText.Text = string.Format("已扫描 {0} 文件…", files); }));
            }).ContinueWith(t =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _btnLargeScan.IsEnabled = true; _btnLargeCancel.IsEnabled = false;
                    if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return;
                    LargeFileScanResultDto r = t.Result;
                    _largeStatText.Text = string.Format("{0} · {1} 个大文件", r.Cancelled ? "已取消" : "完成", r.Files.Count);
                    long maxSz = r.Files.Count > 0 ? Math.Max(1, r.Files[0].SizeBytes) : 1;
                    for (int i = 0; i < r.Files.Count; i++)
                    {
                        LargeFileDto f = r.Files[i]; string fp = f.Path;
                        Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 5, 2, 5) };
                        row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                        DockPanel dp = new DockPanel();
                        Button delBtn = MakeButton("删", false, (s, e) => { if (MessageBox.Show("移入回收站？\n" + fp, "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return; string msg; bool ok = SystemButler.TrashLargeFile(fp, out msg); ShowToast(msg); if (ok) _largeListPanel.Children.Remove(row); });
                        delBtn.Padding = new Thickness(6, 2, 6, 2); delBtn.FontSize = 10.5; DockPanel.SetDock(delBtn, Dock.Right); dp.Children.Add(delBtn);
                        Button openBtn = MakeButton("定位", false, (s, e) => SystemButler.RevealInExplorer(fp));
                        openBtn.Padding = new Thickness(6, 2, 6, 2); openBtn.FontSize = 10.5; openBtn.Margin = new Thickness(0, 0, 3, 0); DockPanel.SetDock(openBtn, Dock.Right); dp.Children.Add(openBtn);
                        StackPanel info = new StackPanel();
                        DockPanel topLine = new DockPanel();
                        TextBlock sz = new TextBlock { Text = FormatUtil.Bytes(f.SizeBytes), FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 6, 0) }; sz.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); DockPanel.SetDock(sz, Dock.Right); topLine.Children.Add(sz);
                        TextBlock nm = new TextBlock { Text = f.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; nm.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); topLine.Children.Add(nm); info.Children.Add(topLine);
                        Border bt = new Border { Height = 3.5, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 6, 1) }; bt.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                        Border bf = new Border { Height = 3.5, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 220.0 * (f.SizeBytes / (double)maxSz)) }; bf.SetResourceReference(Border.BackgroundProperty, "CapsuleFillBrush"); bt.Child = bf; info.Children.Add(bt);
                        dp.Children.Add(info); row.Child = dp; _largeListPanel.Children.Add(row);
                    }
                }));
            });
        }

        private void RefreshQrAndNetwork()
        {
            _syncingUi = true;
            try
            {
                List<LanIpOption> ips = LanServer.GetLanIps(); _ipCombo.Items.Clear();
                string targetIp = _server.GetPreferredLanIp(); int sel = 0;
                for (int i = 0; i < ips.Count; i++) { _ipCombo.Items.Add(ips[i]); if (ips[i].Ip == targetIp) sel = i; }
                _ipCombo.SelectedIndex = sel;
            }
            finally { _syncingUi = false; }
            UpdateQrDisplayOnly(); UpdateLanSwitchUi();
        }

        private void SetLanServiceEnabled(bool enabled)
        {
            _cfg.LanServiceEnabled = enabled;
            ConfigStore.Save(_cfg);
            if (enabled) _server.Start();
            else _server.Stop();
            UpdateLanSwitchUi();
            UpdateQrDisplayOnly();
            ShowToast(enabled
                ? string.Format("已开启手机扫码配对服务（端口 {0}）", _server.Port)
                : "已关闭手机扫码配对服务，局域网端口已停止监听");
        }

        private void UpdateLanSwitchUi()
        {
            bool on = _cfg.LanServiceEnabled;
            if (_lanSwitchStateTxt != null)
            {
                _lanSwitchStateTxt.Text = on ? "已开启" : "已关闭";
                _lanSwitchStateTxt.SetResourceReference(TextBlock.ForegroundProperty, on ? "GoodBrush" : "MutedBrush");
            }
            if (_lanSwitchTrack != null)
            {
                _lanSwitchTrack.SetResourceReference(Border.BackgroundProperty, on ? "PrimaryBgBrush" : "Surface2Brush");
                _lanSwitchTrack.SetResourceReference(Border.BorderBrushProperty, on ? "BorderStrongBrush" : "BorderBrush");
            }
            if (_lanSwitchThumb != null)
                _lanSwitchThumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            if (_qrDisabledMask != null)
                _qrDisabledMask.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            if (_qrImg != null)
                _qrImg.Opacity = on ? 1.0 : 0.14;
            _ipCombo.IsEnabled = on;
            if (_trayLanToggleItem != null)
                _trayLanToggleItem.Text = on ? "关闭手机扫码配对服务" : "开启手机扫码配对服务";
            UpdateWsCountText();
        }

        private void UpdateQrDisplayOnly()
        {
            string url = _server.GetPairingUrl();
            _urlText.Text = _cfg.LanServiceEnabled ? url : ("配对服务已关闭（开启后监听端口 " + _server.Port + "）");
            _pinText.Text = _cfg.PinCode;
            try { _qrImg.Source = QrEncoder.RenderBitmapSource(url, 8, 3); } catch { }
        }

        private void UpdateWsCountText()
        {
            if (!_cfg.LanServiceEnabled)
            {
                _onlineWsText.Text = "服务：已关闭 · 不监听局域网端口";
                _onlineWsText.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
            }
            else if (_server.IsRunning)
            {
                _onlineWsText.Text = string.Format("服务：运行中 (端口 {0}) · 在线 {1} 台", _server.Port, _server.OnlineWsCount);
                _onlineWsText.SetResourceReference(TextBlock.ForegroundProperty, "GoodBrush");
            }
            else
            {
                _onlineWsText.Text = string.Format("服务：待启动 (端口 {0})", _server.Port);
                _onlineWsText.SetResourceReference(TextBlock.ForegroundProperty, "GoodBrush");
            }
        }

        private void RefreshDevicesList()
        {
            _devicesPanel.Children.Clear(); List<PairedDevice> devs;
            lock (_cfg) { devs = new List<PairedDevice>(_cfg.PairedDevices); }
            if (devs.Count == 0) { TextBlock empty = new TextBlock { Text = "暂无已配对手机。", FontSize = 11.2 }; empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush"); _devicesPanel.Children.Add(empty); return; }
            for (int i = devs.Count - 1; i >= 0; i--)
            {
                PairedDevice dev = devs[i]; string tok = dev.Token;
                DockPanel dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                Button rm = MakeButton("移除", false, (s, e) => { lock (_cfg) { _cfg.PairedDevices.RemoveAll(x => x.Token == tok); ConfigStore.Save(_cfg); } RefreshDevicesList(); ShowToast("已移除设备"); });
                rm.Padding = new Thickness(7, 2, 7, 2); rm.FontSize = 10.5; DockPanel.SetDock(rm, Dock.Right); dp.Children.Add(rm);
                TextBlock txt = new TextBlock { Text = string.Format("{0} · {1}", dev.DeviceName, dev.Ip), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }; txt.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); dp.Children.Add(txt);
                _devicesPanel.Children.Add(dp);
            }
        }

        private void OnActivityLogged(string line)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _activityLog.Insert(0, line); if (_activityLog.Count > 10) _activityLog.RemoveRange(10, _activityLog.Count - 10);
                _activityPanel.Children.Clear();
                for (int i = 0; i < _activityLog.Count; i++) { TextBlock t = new TextBlock { Text = _activityLog[i], FontSize = 10.8, Margin = new Thickness(0, 1, 0, 1) }; t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); _activityPanel.Children.Add(t); }
            }));
        }

        private void RefreshTransferList()
        {
            List<TransferFileDto> files = _remote.GetFiles(); _transferListPanel.Children.Clear();
            if (files.Count == 0) { TextBlock empty = new TextBlock { Text = "暂无共享或接收的文件。", FontSize = 11.2 }; empty.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush"); _transferListPanel.Children.Add(empty); return; }
            for (int i = 0; i < files.Count; i++)
            {
                TransferFileDto f = files[i]; string id = f.Id; string full = f.FullPath;
                Border row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(2, 5, 2, 5) }; row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                DockPanel dp = new DockPanel();
                Button del = MakeButton("删", false, (s, e) => { string m; _remote.DeleteTransferFile(id, out m); ShowToast(m); }); del.Padding = new Thickness(6, 2, 6, 2); del.FontSize = 10.5; DockPanel.SetDock(del, Dock.Right); dp.Children.Add(del);
                Button rev = MakeButton("定位", false, (s, e) => SystemButler.RevealInExplorer(full)); rev.Padding = new Thickness(6, 2, 6, 2); rev.FontSize = 10.5; rev.Margin = new Thickness(0, 0, 3, 0); DockPanel.SetDock(rev, Dock.Right); dp.Children.Add(rev);
                StackPanel info = new StackPanel();
                TextBlock nm = new TextBlock { Text = f.Name, FontSize = 11.8, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; nm.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
                TextBlock sb = new TextBlock { Text = string.Format("{0} · {1}", FormatUtil.Bytes(f.SizeBytes), f.Direction == "pc_to_phone" ? "电脑→手机" : "手机→电脑"), FontSize = 10 }; sb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                info.Children.Add(nm); info.Children.Add(sb); dp.Children.Add(info); row.Child = dp; _transferListPanel.Children.Add(row);
            }
        }

        private void RefreshClipboardHistory()
        {
            List<ClipboardItemDto> list = _remote.GetClipboardHistory(); _clipHistPanel.Children.Clear();
            for (int i = 0; i < Math.Min(5, list.Count); i++)
            {
                ClipboardItemDto it = list[i];
                TextBlock t = new TextBlock { Text = string.Format("[{0}] {1}", it.Source, it.Text.Replace("\r", " ").Replace("\n", " ")), FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 1) };
                t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); _clipHistPanel.Children.Add(t);
            }
        }

        private void ReapplyTheme()
        {
            ThemeManager.Apply(Resources, _cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            _yxWatermark.SetThemeAndFont(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            if (_widget != null) _widget.ApplyTheme(_cfg.Theme, _cfg.FontKey, _cfg.CustomTextColor);
            SyncAppearanceButtons(); SwitchPage(_activePage); SwitchProcSub(_procSubMode); SwitchCleanSub(_cleanSubMode); ApplyTelemetryToUi(_telemetry.Latest);
        }

        private void SyncAppearanceButtons()
        {
            for (int i = 0; i < _themeBtns.Count; i++) _themeBtns[i].SetResourceReference(Button.BorderBrushProperty, Convert.ToString(_themeBtns[i].Tag) == _cfg.Theme ? "BorderStrongBrush" : "BorderBrush");
            for (int i = 0; i < _fontBtns.Count; i++) _fontBtns[i].SetResourceReference(Button.BorderBrushProperty, Convert.ToString(_fontBtns[i].Tag) == _cfg.FontKey ? "BorderStrongBrush" : "BorderBrush");
            for (int i = 0; i < _colorBtns.Count; i++) _colorBtns[i].SetResourceReference(Button.BorderBrushProperty, Convert.ToString(_colorBtns[i].Tag) == (_cfg.CustomTextColor ?? "") ? "BorderStrongBrush" : "BorderBrush");
            _colorSwatch.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            _colorStatText.Text = string.IsNullOrEmpty(_cfg.CustomTextColor) ? "当前字色：跟随主题" : ("当前字色：" + _cfg.CustomTextColor);
        }

        // ---------------- Tray & Logo ----------------
        private Forms.NotifyIcon BuildTray()
        {
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开主面板", null, (s, e) => Dispatcher.BeginInvoke(new Action(ShowPanel)));
            menu.Items.Add("手机扫码互联", null, (s, e) => Dispatcher.BeginInvoke(new Action(ShowPairingPage)));
            _trayLanToggleItem = new Forms.ToolStripMenuItem(_cfg.LanServiceEnabled ? "关闭手机扫码配对服务" : "开启手机扫码配对服务");
            _trayLanToggleItem.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => SetLanServiceEnabled(!_cfg.LanServiceEnabled)));
            menu.Items.Add(_trayLanToggleItem);
            menu.Items.Add("显示/隐藏悬浮球", null, (s, e) => Dispatcher.BeginInvoke(new Action(() => SetFloatingWidgetVisible(!_cfg.ShowFloatingWidget))));
            menu.Items.Add("一键释放内存", null, (s, e) => { long freed = Win32.OptimizeSystemMemory(); Dispatcher.BeginInvoke(new Action(() => ShowToast("已释放内存 " + FormatUtil.Bytes(freed)))); });
            menu.Items.Add("立即锁定屏幕", null, (s, e) => Win32.LockWorkStation());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("隐藏托盘图标", null, (s, e) => Dispatcher.BeginInvoke(new Action(() => SetTrayHidden(true))));
            menu.Items.Add("退出云霄管家", null, (s, e) => Dispatcher.BeginInvoke(new Action(QuitApp)));

            Forms.NotifyIcon ni = new Forms.NotifyIcon { Text = "云霄电脑管家 v" + AppVersion, ContextMenuStrip = menu, Visible = !_cfg.TrayHidden };
            ni.Click += (s, e) => { Forms.MouseEventArgs me = e as Forms.MouseEventArgs; if (me != null && me.Button == Forms.MouseButtons.Left) Dispatcher.BeginInvoke(new Action(ShowPanel)); };
            return ni;
        }

        private void SetTrayHidden(bool hidden)
        {
            _cfg.TrayHidden = hidden; ConfigStore.Save(_cfg); _tray.Visible = !hidden;
            if (_restoreTrayBtn != null) _restoreTrayBtn.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
            ShowToast(hidden ? "已隐藏托盘图标，请从桌面或开始菜单重新打开。" : "已恢复托盘图标。");
        }

        private void QuitApp()
        {
            _isQuitting = true;
            try { if (ScreenRecorder.IsRecording) { string m, p; ScreenRecorder.StopRecording(out m, out p); } } catch { }
            try { if (_widget != null) _widget.Close(); } catch { }
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { _protection.Dispose(); } catch { }
            try { _server.Dispose(); } catch { }
            try { _telemetry.Dispose(); } catch { }
            Application.Current.Shutdown();
        }

        private void ApplyLogo(string customPath)
        {
            BitmapSource bmp = null;
            if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath))
            {
                try { BitmapImage bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(customPath); bi.EndInit(); bi.Freeze(); bmp = bi; _logoPathText.Text = customPath; }
                catch { bmp = null; }
            }
            if (bmp == null)
            {
                try
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                    {
                        if (s != null) { BitmapImage bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = s; bi.EndInit(); bi.Freeze(); bmp = bi; }
                    }
                }
                catch { }
                _logoPathText.Text = "微软蓝绿盾徽 (下居中 yx)";
            }
            if (bmp != null) { _titleLogoImg.Source = bmp; _brandImg.Source = bmp; _logoPreviewImg.Source = bmp; _ownLogoImg.Source = bmp; Icon = bmp; }
            try
            {
                if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath) && customPath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                    _tray.Icon = new System.Drawing.Icon(customPath);
                else
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                        if (s != null) _tray.Icon = new System.Drawing.Icon(s);
            }
            catch { }
        }

        private static void CreateLnk(string lnkPath, string exe)
        {
            Type wsType = Type.GetTypeFromProgID("WScript.Shell");
            if (wsType == null) return;
            object ws = Activator.CreateInstance(wsType);
            object sc = wsType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, ws, new object[] { lnkPath });
            sc.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { exe });
            sc.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { System.IO.Path.GetDirectoryName(exe) });
            sc.GetType().InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
            sc.GetType().InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "云霄电脑管家 v" + AppVersion });
            sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        private void EnsureShortcutsOnUpdate()
        {
            if (_cfg.ShortcutVersion == AppVersion) return;
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;

                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrEmpty(desktop))
                {
                    string oldLnk = System.IO.Path.Combine(desktop, "yxPcButler.lnk");
                    if (File.Exists(oldLnk)) { try { File.Delete(oldLnk); } catch { } }
                    CreateLnk(System.IO.Path.Combine(desktop, "云霄电脑管家.lnk"), exe);
                }

                string smPrograms = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                if (!string.IsNullOrEmpty(smPrograms))
                {
                    Directory.CreateDirectory(smPrograms);
                    string smLnk = System.IO.Path.Combine(smPrograms, "云霄电脑管家.lnk");
                    CreateLnk(smLnk, exe);

                    // Best-effort Pin to Start if permitted by Windows Shell
                    try
                    {
                        Type shType = Type.GetTypeFromProgID("Shell.Application");
                        if (shType != null)
                        {
                            object sh = Activator.CreateInstance(shType);
                            object folder = shType.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, sh, new object[] { smPrograms });
                            object item = folder.GetType().InvokeMember("ParseName", BindingFlags.InvokeMethod, null, folder, new object[] { "云霄电脑管家.lnk" });
                            object verbs = item.GetType().InvokeMember("Verbs", BindingFlags.InvokeMethod, null, item, null);
                            foreach (object v in (System.Collections.IEnumerable)verbs)
                            {
                                string vn = Convert.ToString(v.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, v, null) ?? "");
                                if (vn.IndexOf("固定到“开始”", StringComparison.Ordinal) >= 0 || vn.IndexOf("Pin to Start", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    try { v.GetType().InvokeMember("DoIt", BindingFlags.InvokeMethod, null, v, null); } catch { }
                                    break;
                                }
                            }
                        }
                    }
                    catch { }
                }
                if (_butler.GetOwnAutostart() || _cfg.Autostart)
                {
                    _butler.SetOwnAutostart(true);
                    _cfg.Autostart = true;
                }
                _cfg.ShortcutVersion = AppVersion; ConfigStore.Save(_cfg);
            }
            catch { }
        }

        // ---------------- Styling Helpers ----------------
        private ScrollViewer MakeScrollPage() { return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) }; }
        private StackPanel MakePageHeader(string title, string sub)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBlock t = new TextBlock { Text = title, FontSize = 17.5, FontWeight = FontWeights.Bold }; t.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            TextBlock s = new TextBlock { Text = sub, FontSize = 10.6, Margin = new Thickness(0, 1, 0, 0), TextWrapping = TextWrapping.Wrap }; s.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            sp.Children.Add(t); sp.Children.Add(s); return sp;
        }
        private Border MakeCard()
        {
            Border b = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(11, 9, 11, 9), Margin = new Thickness(0, 0, 0, 8) };
            b.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); b.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); return b;
        }
        private Border MakeEntryCard(string iconData, string title, Inline[] subtitleInlines, Action onClick)
        {
            Border card = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(10, 9, 10, 9), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            card.MouseEnter += (s, e) => card.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
            card.MouseLeave += (s, e) => card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            card.MouseLeftButtonUp += (s, e) => { if (onClick != null) onClick(); };
            DockPanel dp = new DockPanel();
            Border iconBox = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            iconBox.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path { Data = Geometry.Parse(iconData), Width = 15, Height = 15, Stretch = Stretch.Uniform, StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            p.SetResourceReference(Shape.StrokeProperty, "AccentBrush"); iconBox.Child = p; DockPanel.SetDock(iconBox, Dock.Left); dp.Children.Add(iconBox);
            TextBlock chev = new TextBlock { Text = "›", FontSize = 19, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, -2, 1, 0) }; chev.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush"); DockPanel.SetDock(chev, Dock.Right); dp.Children.Add(chev);
            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock t = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.Bold }; t.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush"); texts.Children.Add(t);
            TextBlock sub = new TextBlock { FontSize = 10.6, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis }; sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            for (int i = 0; i < subtitleInlines.Length; i++) sub.Inlines.Add(subtitleInlines[i]);
            texts.Children.Add(sub); dp.Children.Add(texts); card.Child = dp; return card;
        }
        private Border MakeRingChartCard(string title, RingGaugeControl ring, TextBlock subTxt, Polyline line, Polygon area)
        {
            Border b = MakeCard(); b.Padding = new Thickness(11, 8, 11, 8); StackPanel sp = new StackPanel();
            TextBlock t = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 5) }; t.SetResourceReference(TextBlock.ForegroundProperty, "H2Brush"); sp.Children.Add(t);
            Grid body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) }); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(ring, 0); body.Children.Add(ring);
            Border box = new Border { Height = 52, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), ClipToBounds = true }; box.SetResourceReference(Border.BackgroundProperty, "Surface2Brush"); box.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            area.Opacity = 0.22; area.SetResourceReference(Shape.FillProperty, "AccentBrush"); line.StrokeThickness = 1.8; line.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            Canvas cv = new Canvas(); cv.Children.Add(area); cv.Children.Add(line); box.Child = cv; Grid.SetColumn(box, 2); body.Children.Add(box); sp.Children.Add(body);
            subTxt.Text = "--"; subTxt.FontSize = 10.2; subTxt.Margin = new Thickness(0, 4, 0, 0); subTxt.TextTrimming = TextTrimming.CharacterEllipsis; subTxt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); sp.Children.Add(subTxt);
            b.Child = sp; return b;
        }
        private StackPanel MakeMiniStat(string label, TextBlock valTxt)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(2, 1, 2, 1) };
            TextBlock l = new TextBlock { Text = label, FontSize = 10.5 }; l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            valTxt.Text = "0 B/s"; valTxt.FontSize = 12.2; valTxt.FontWeight = FontWeights.Bold; valTxt.Margin = new Thickness(0, 2, 0, 0); valTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextStrongBrush");
            sp.Children.Add(l); sp.Children.Add(valTxt); return sp;
        }
        private Button MakeButton(string text, bool highlightBorder, RoutedEventHandler onClick)
        {
            Button b = new Button { Content = text, Template = _cardBtnTpl, Padding = new Thickness(10, 5, 10, 5), FontSize = 12, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, BorderThickness = new Thickness(1) };
            b.SetResourceReference(Button.BackgroundProperty, "BtnBgBrush"); b.SetResourceReference(Button.BorderBrushProperty, highlightBorder ? "BorderStrongBrush" : "BorderBrush"); b.SetResourceReference(Button.ForegroundProperty, "TextStrongBrush"); b.Click += onClick; return b;
        }
        private Button MakePrimaryButton(string text, RoutedEventHandler onClick)
        {
            Button b = new Button { Content = text, Template = _cardBtnTpl, Padding = new Thickness(12, 6, 12, 6), FontSize = 12.5, FontWeight = FontWeights.Bold, Cursor = Cursors.Hand, BorderThickness = new Thickness(0) };
            b.SetResourceReference(Button.BackgroundProperty, "PrimaryBgBrush"); b.SetResourceReference(Button.ForegroundProperty, "PrimaryFgBrush"); b.Click += onClick; return b;
        }
        private void StyleDarkTextBox(TextBox tb)
        {
            tb.Padding = new Thickness(7, 4, 7, 4); tb.FontSize = 11.8; tb.BorderThickness = new Thickness(1);
            tb.SetResourceReference(TextBox.BackgroundProperty, "Surface2Brush"); tb.SetResourceReference(TextBox.ForegroundProperty, "TextStrongBrush"); tb.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush"); tb.SetResourceReference(TextBox.CaretBrushProperty, "AccentBrush");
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
            bd.AppendChild(cp); tpl.VisualTree = bd;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(Border.OpacityProperty, 0.88, "bd")); tpl.Triggers.Add(hover);
            Trigger dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; dis.Setters.Add(new Setter(Border.OpacityProperty, 0.48, "bd")); tpl.Triggers.Add(dis);
            return tpl;
        }

        private ControlTemplate MakeDarkComboTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(ComboBox));
            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory toggle = new FrameworkElementFactory(typeof(ToggleButton), "tb");
            toggle.SetValue(ToggleButton.FocusableProperty, false); toggle.SetValue(ToggleButton.ClickModeProperty, ClickMode.Press);
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding("IsDropDownOpen") { Mode = System.Windows.Data.BindingMode.TwoWay, RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            ControlTemplate toggleTpl = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory tbd = new FrameworkElementFactory(typeof(Border)); tbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7)); tbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            tbd.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("Surface2Brush")); tbd.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush")); tbd.SetValue(Border.PaddingProperty, new Thickness(6, 3, 18, 3));
            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock)); arrow.SetValue(TextBlock.TextProperty, "▾"); arrow.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center); arrow.SetValue(TextBlock.MarginProperty, new Thickness(0, 0, -12, 0)); arrow.SetValue(TextBlock.ForegroundProperty, new DynamicResourceExtension("MutedBrush"));
            tbd.AppendChild(arrow); toggleTpl.VisualTree = tbd; toggle.SetValue(ToggleButton.TemplateProperty, toggleTpl); grid.AppendChild(toggle);
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter)); content.SetValue(ContentPresenter.IsHitTestVisibleProperty, false);
            content.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("SelectionBoxItem") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            content.SetValue(ContentPresenter.MarginProperty, new Thickness(7, 3, 18, 3)); content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(TextBlock.ForegroundProperty, new DynamicResourceExtension("TextStrongBrush")); grid.AppendChild(content);
            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup)); popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetBinding(Popup.IsOpenProperty, new System.Windows.Data.Binding("IsDropDownOpen") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            popup.SetValue(Popup.AllowsTransparencyProperty, true); popup.SetValue(Popup.FocusableProperty, false);
            FrameworkElementFactory pbd = new FrameworkElementFactory(typeof(Border)); pbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7)); pbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            pbd.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush")); pbd.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("BorderStrongBrush"));
            pbd.SetBinding(Border.MinWidthProperty, new System.Windows.Data.Binding("ActualWidth") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory items = new FrameworkElementFactory(typeof(StackPanel)); items.SetValue(StackPanel.IsItemsHostProperty, true); pbd.AppendChild(items); popup.AppendChild(pbd); grid.AppendChild(popup);
            tpl.VisualTree = grid; return tpl;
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
            itemStyle.Triggers.Add(hi); Resources[typeof(ComboBoxItem)] = itemStyle;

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
