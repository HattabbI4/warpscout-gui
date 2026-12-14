using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace WarpscoutGui;

public partial class MainWindow : FluentWindow
{
    internal const string GithubRepoUrl = "https://github.com/HattabbI4/warpscout-gui";

    [GeneratedRegex(@"(\*\*[^*]+\*\*|`[^`]+`)")]
    private static partial Regex InlineMarkdownRegex();

    private static readonly System.Windows.Media.FontFamily FallbackMonoFont = new("Cascadia Mono, Consolas");

    private System.Windows.Media.Brush ThemeBrush(string key) =>
        TryFindResource(key) as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Transparent;

    private System.Windows.Media.FontFamily MonoFont =>
        TryFindResource("AppMonoFont") as System.Windows.Media.FontFamily ?? FallbackMonoFont;

    private readonly AppSettings _settings;
    private readonly ObservableCollection<EndpointItem> _endpoints = [];
    private readonly Dictionary<string, EndpointItem> _endpointMap = new(StringComparer.OrdinalIgnoreCase);

    private string _corePath = "";
    private string _coreVersion = "";
    private string _accountPath = "";
    private AccountData? _account;
    private string _selectedProto = "awg";
    private ScanProfile _profile = new();
    private DateTimeOffset? _lastScanTime;
    private string? _bestEndpoint;
    private string? _selectionAnchor;

    private Process? _scanProcess;
    private CancellationTokenSource? _scanCts;
    private bool _scanStoppedByUser;

    private Process? _socksProcess;
    private string _socksEndpoint = "";
    private string _socksProto = "";

    private bool _isDownloadingCore;
    private bool _isSidebarCollapsed;
    private bool _isAdvancedScanMode;
    private bool _isExiting;
    private bool _isInitializing = true;

    private readonly Version _guiCurrentVersion;
    private readonly string _guiBuildVariant;
    private List<GuiReleaseInfo> _guiReleases = [];
    private GuiReleaseInfo? _latestNewerGuiRelease;
    private StagedGuiUpdate? _stagedGuiUpdate;
    private GuiReleaseInfo? _pendingGuiRelease;
    private CancellationTokenSource? _guiDownloadCts;
    private string? _guiDownloadingTag;
    private bool _isCheckingGuiUpdates;
    private bool _isDownloadingGuiUpdate;
    private bool _guiHasChecked;
    private string? _guiUpdateError;
    private int _guiDownloadPercent;
    private string _guiDownloadProgressText = "";
    private string? _guiBannerDismissedTag;
    private bool _guiUpdateLaunched;
    private readonly HashSet<string> _expandedChangelogTags = new(StringComparer.OrdinalIgnoreCase);

    private WinForms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _trayIconHandle;
    private WinForms.ToolStripMenuItem? _trayShowItem;
    private WinForms.ToolStripMenuItem? _trayStopProxyItem;
    private WinForms.ToolStripMenuItem? _trayMinimizeToTrayItem;
    private WinForms.ToolStripMenuItem? _trayExitItem;

    public MainWindow()
    {
        InitializeComponent();
        _settings = CoreService.LoadSettings();
        _guiCurrentVersion = GuiUpdateService.GetCurrentVersion();
        _guiBuildVariant = GuiUpdateService.GetBuildVariant();

        GridEndpoints.ItemsSource = _endpoints;
        LoadSettingsIntoUI();
        LoadLastScanIntoUI();
        UpdateHeroSubtitle();
        _isInitializing = false;

        SetupTray();
        ApplyLanguageToDynamicControls();

        Loaded += MainWindow_Loaded;
    }

    private void LoadSettingsIntoUI()
    {
        var lang = string.Equals(_settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
        Strings.Instance.SetLanguage(lang);
        CmbLanguage.SelectedIndex = lang == "en" ? 1 : 0;

        TxtCorePath.Text = _settings.CorePath;
        TxtCustomFlags.Text = _settings.CustomScanFlags;
        ChkDme.IsChecked = _settings.ExcludeNodeEnabled;
        TxtExcludeNode.Text = _settings.ExcludedNode;
        TglMinimizeToTray.IsChecked = _settings.MinimizeToTray;
        TglMinimizeToTrayWithProxy.IsChecked = _settings.MinimizeToTrayWithProxy;
        TglWarnOnExit.IsChecked = _settings.WarnOnCloseWithProxy;
        TglAutoUpdateGui.IsChecked = _settings.AutoUpdateGui;

        var awg31 = _settings.Awg31 ??= new Awg31Options();
        TxtAwg31Padding.Text = awg31.Padding;
        TxtAwg31RekeyAfter.Text = awg31.RekeyAfter;
        TxtAwg31RekeyTimeout.Text = awg31.RekeyTimeout;
        TxtAwg31RejectAfter.Text = awg31.RejectAfter;
        TxtAwg31KeepaliveTimeout.Text = awg31.KeepaliveTimeout;
        TxtAwg31MaxHandshakes.Text = awg31.MaxHandshakes;
        ChkAwg31DisableCookies.IsChecked = awg31.DisableCookies;
        ChkAwg31RandomTrailers.IsChecked = awg31.RandomTrailers;
    }

    private void LoadLastScanIntoUI()
    {
        var saved = CoreService.LoadLastScan();
        if (saved == null) return;
        _profile = saved.RestoreProfile(_settings.Awg31);

        if (!string.IsNullOrWhiteSpace(saved.Proto))
        {
            _selectedProto = saved.Proto;
            foreach (var item in CmbProto.Items.OfType<ComboBoxItem>())
            {
                if (item.Tag is string tag && string.Equals(tag, saved.Proto, StringComparison.OrdinalIgnoreCase))
                {
                    CmbProto.SelectedItem = item;
                    break;
                }
            }
        }

        foreach (var ep in saved.Endpoints)
        {
            if (_endpointMap.ContainsKey(ep.Endpoint))
                continue;
            var item = new EndpointItem
            {
                Endpoint = ep.Endpoint,
                Node = ep.Node,
                Country = ep.Country,
                City = ep.City,
                Location = ep.Location,
                PingMs = ep.PingMs,
                TunPingMs = ep.TunPingMs,
                Loss = ep.Loss,
                SpeedMbps = ep.SpeedMbps,
            };
            _endpointMap[ep.Endpoint] = item;
            _endpoints.Add(item);
        }

        _bestEndpoint = string.IsNullOrWhiteSpace(saved.BestEndpoint) ? null : saved.BestEndpoint;
        _lastScanTime = saved.ScannedAt != default ? saved.ScannedAt.ToLocalTime() : null;
    }

    private void SaveCurrentScan()
    {
        if (_endpoints.Count == 0 || _lastScanTime == null) return;
        var scan = new SavedScan
        {
            ScannedAt = _lastScanTime.Value,
            Proto = _profile.Proto,
            Profile = _profile,
            BestEndpoint = _endpoints.FirstOrDefault(x => x.IsBest)?.Endpoint ?? "",
            Endpoints = _endpoints.Select(ep => new SavedEndpoint
            {
                Endpoint = ep.Endpoint,
                Node = ep.Node,
                Country = ep.Country,
                City = ep.City,
                Location = ep.Location,
                PingMs = ep.PingMs,
                TunPingMs = ep.TunPingMs,
                Loss = ep.Loss,
                SpeedMbps = ep.SpeedMbps,
            }).ToList(),
        };
        CoreService.SaveLastScan(scan);
    }

    private void UpdateLastScanTimeUI()
    {
        if (_lastScanTime.HasValue && _endpoints.Count > 0)
        {
            TxtLastScanTime.Text = Strings.Instance.LastScanTime(_lastScanTime.Value);
            LastScanBadge.Visibility = Visibility.Visible;
        }
        else
        {
            TxtLastScanTime.Text = "";
            LastScanBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void SetupTray()
    {
        var s = Strings.Instance;
        _trayIconHandle = LoadAppTrayIcon();
        var menu = new WinForms.ContextMenuStrip();
        _trayShowItem = new WinForms.ToolStripMenuItem(s.TrayShow, null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
        _trayStopProxyItem = new WinForms.ToolStripMenuItem(s.TrayStopProxy, null, (_, _) => Dispatcher.Invoke(StopSocksProcess));
        _trayMinimizeToTrayItem = new WinForms.ToolStripMenuItem(s.TrayMinimizeOption)
        {
            CheckOnClick = true,
            Checked = _settings.MinimizeToTray,
        };
        _trayMinimizeToTrayItem.Click += (_, _) => Dispatcher.Invoke(OnTrayMinimizeOptionClicked);
        _trayExitItem = new WinForms.ToolStripMenuItem(s.TrayExit, null, (_, _) => Dispatcher.Invoke(ForceShutdown));
        menu.Items.Add(_trayShowItem);
        menu.Items.Add(_trayStopProxyItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_trayMinimizeToTrayItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_trayExitItem);

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = _trayIconHandle,
            Text = s.TrayTooltip,
            Visible = true,
            ContextMenuStrip = menu,
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        _trayIcon.BalloonTipClicked += (_, _) => Dispatcher.Invoke(RestoreFromTray);
    }

    private void OnTrayMinimizeOptionClicked()
    {
        if (_trayMinimizeToTrayItem == null) return;
        _settings.MinimizeToTray = _trayMinimizeToTrayItem.Checked;
        _settings.DefaultExitAction = "";
        SyncTraySettingsUI();
        CoreService.SaveSettings(_settings);
    }

    private void SyncTraySettingsUI()
    {
        _isInitializing = true;
        try
        {
            TglMinimizeToTray.IsChecked = _settings.MinimizeToTray;
            TglMinimizeToTrayWithProxy.IsChecked = _settings.MinimizeToTrayWithProxy;
            TglWarnOnExit.IsChecked = _settings.WarnOnCloseWithProxy;
        }
        finally
        {
            _isInitializing = false;
        }
        if (_trayMinimizeToTrayItem != null)
            _trayMinimizeToTrayItem.Checked = _settings.MinimizeToTray;
    }

    private static Drawing.Icon LoadAppTrayIcon()
    {
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (res?.Stream != null)
                return new Drawing.Icon(res.Stream);
        }
        catch { }
        return Drawing.SystemIcons.Application;
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var (staged, cached) = await Task.Run(() =>
        {
            StagedGuiUpdate? s = null;
            try { s = GuiUpdateService.CleanupUpdatesDir(_guiCurrentVersion); } catch { }
            var c = GuiUpdateService.LoadCachedReleases(_guiBuildVariant);
            return (s, c);
        });

        if (cached != null)
        {
            _guiReleases = cached.Releases;
            _latestNewerGuiRelease = _guiReleases.FirstOrDefault(r => r.Version > _guiCurrentVersion);
            if (_latestNewerGuiRelease != null)
                _expandedChangelogTags.Add(_latestNewerGuiRelease.TagName);
        }
        if (_stagedGuiUpdate == null)
            _stagedGuiUpdate = staged;
        UpdateGuiUpdateUI();
        RebuildGuiReleasesList();

        if (_settings.AutoUpdateGui)
            _ = CheckGuiUpdatesAsync(isAutoStartup: true);

        await RefreshCoreAndAccountAsync();

        // Only upgrade the managed core. Leave custom executables untouched.
        if (CoreService.ShouldAutoUpgradeCore(_corePath, _settings, _coreVersion))
            await DownloadOrUpdateCoreAsync();
    }

    private void SelectPage(string page)
    {
        if (page == "scanner" || page == "advanced")
        {
            _isAdvancedScanMode = page == "advanced";
            TxtScannerPageTitle.Text = _isAdvancedScanMode ? Strings.Instance.AdvancedTitle : Strings.Instance.ScannerTitle;
            ScanOptionsCards.Visibility = _isAdvancedScanMode ? Visibility.Collapsed : Visibility.Visible;
            AdvancedOptionsCard.Visibility = _isAdvancedScanMode ? Visibility.Visible : Visibility.Collapsed;
            if (!_isAdvancedScanMode && CmbProto.SelectedItem is ComboBoxItem item && item.Tag is string proto)
                _selectedProto = proto;
            UpdateHeroSubtitle();
        }

        PageScanner.Visibility = (page == "scanner" || page == "advanced") ? Visibility.Visible : Visibility.Collapsed;
        PageServers.Visibility = page == "servers" ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;

        var activeBg = ThemeBrush("SubtleFillColorSecondaryBrush");
        var clear = System.Windows.Media.Brushes.Transparent;
        var accent = ThemeBrush("SystemAccentBrush");

        ApplyNavItemState(NavScanner, IndScanner, page == "scanner", activeBg, clear, accent);
        ApplyNavItemState(NavAdvanced, IndAdvanced, page == "advanced", activeBg, clear, accent);
        ApplyNavItemState(NavServers, IndServers, page == "servers", activeBg, clear, accent);
        ApplyNavItemState(NavSettings, IndSettings, page == "settings", activeBg, clear, accent);
    }

    private static void ApplyNavItemState(
        System.Windows.Controls.Button btn, Border ind, bool active,
        System.Windows.Media.Brush activeBg, System.Windows.Media.Brush clear, System.Windows.Media.Brush accent)
    {
        btn.Background = active ? activeBg : clear;
        ind.Background = active ? accent : clear;
    }

    private void SetSidebarCollapsed(bool collapsed)
    {
        _isSidebarCollapsed = collapsed;
        SidebarCol.Width = new GridLength(collapsed ? 56 : 244);
        var labelVis = collapsed ? Visibility.Collapsed : Visibility.Visible;
        SidebarBrandText.Visibility = labelVis;
        TxtNavScanner.Visibility = labelVis;
        TxtNavAdvanced.Visibility = labelVis;
        TxtNavServers.Visibility = labelVis;
        TxtNavSettings.Visibility = labelVis;
        SidebarGithubText.Visibility = labelVis;
        SidebarGithubExternalIcon.Visibility = labelVis;
        SidebarGithubCollapsedStar.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
        NavServersBadge.Visibility = !collapsed && _endpoints.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NavSettingsUpdateDot.Visibility = !collapsed && _latestNewerGuiRelease != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e) => SetSidebarCollapsed(!_isSidebarCollapsed);

    private void BtnVersionStatus_Click(object sender, RoutedEventArgs e) => SelectPage("settings");

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string page)
            SelectPage(page);
    }

    private void BtnGoToServers_Click(object sender, RoutedEventArgs e) => SelectPage("servers");
    private void BtnGoToScanner_Click(object sender, RoutedEventArgs e) => SelectPage(_isAdvancedScanMode ? "advanced" : "scanner");

    private void BtnGithubStar_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(GithubRepoUrl) { UseShellExecute = true });
        }
        catch { }
    }

    private async Task RefreshCoreAndAccountAsync()
    {
        _corePath = CoreService.ResolveCorePath(_settings);
        _accountPath = CoreService.ResolveAccountPath();

        if (!string.IsNullOrEmpty(_corePath))
        {
            TxtCorePath.Text = _corePath;
            _coreVersion = await CoreService.GetCoreVersionAsync(_corePath);
        }
        else
        {
            _coreVersion = "";
        }

        _account = CoreService.ReadAccount(_accountPath);
        UpdateCoreAndAccountLabels();
        SetWorkspaceEnabled(!_isDownloadingCore && !string.IsNullOrEmpty(_corePath));
    }

    private void UpdateCoreAndAccountLabels()
    {
        var s = Strings.Instance;
        if (!string.IsNullOrEmpty(_corePath))
        {
            StatusDot.Fill = ThemeBrush(_account != null ? "SystemFillColorSuccessBrush" : "SystemFillColorCautionBrush");

            var verShown = string.IsNullOrEmpty(_coreVersion) ? s.CoreFoundFallback : _coreVersion;
            TxtStatusPill.Text = _account != null ? s.StatusPillReady(verShown) : s.StatusPillNoKey(verShown);
            TxtCoreVersionCard.Text = s.CoreVersionInstalled(verShown, _corePath);
            TxtAccountDetails.Text = _account != null
                ? s.AccountDetailsReady(_account.ID, _account.IPv4)
                : s.AccountWillAutoRegister;
        }
        else
        {
            StatusDot.Fill = ThemeBrush("SystemFillColorCriticalBrush");
            TxtStatusPill.Text = s.StatusPillMissing;
            TxtCoreVersionCard.Text = s.CoreVersionMissing;
            TxtAccountDetails.Text = _account != null ? $"ID: {_account.ID}" : s.AccountRequiresCore;
        }
    }

    private void SetWorkspaceEnabled(bool enabled)
    {
        MainWorkspace.IsHitTestVisible = enabled;
        MainWorkspace.Opacity = enabled ? 1.0 : 0.45;
        BtnScan.IsEnabled = enabled;
        BtnRefreshServers.IsEnabled = enabled;
        ScanOptionsCards.IsEnabled = enabled;
        AdvancedOptionsCard.IsEnabled = enabled;
        BestServerCard.IsEnabled = enabled;
        BtnStopSocks.IsEnabled = enabled;
        GridEndpoints.IsHitTestVisible = enabled;
    }

    private void SetCoreDownloadingUI(bool downloading, string? statusText = null, double percent = 0)
    {
        _isDownloadingCore = downloading;
        CoreDownloadPanel.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        if (downloading)
        {
            CoreNoticePanel.Visibility = Visibility.Collapsed;
            TxtCoreDownloadStatus.Text = statusText ?? Strings.Instance.ScanPreparing;
            PbCoreDownload.Value = percent;
        }

        SidebarNavPanel.IsEnabled = !downloading;
        BtnCheckDownloadCore.IsEnabled = !downloading;
        BtnBrowseCore.IsEnabled = !downloading;
        TxtCorePath.IsEnabled = !downloading;
        BtnRegisterAccount.IsEnabled = !downloading;
        bool coreReady = !string.IsNullOrEmpty(_corePath) && File.Exists(_corePath);
        SetWorkspaceEnabled(!downloading && coreReady);
    }

    private void ShowCoreNotice(bool isError, string title, string message)
    {
        CoreNoticePanel.Visibility = Visibility.Visible;
        CoreNoticePanel.Background = ThemeBrush(isError ? "SystemFillColorCriticalBackgroundBrush" : "SystemFillColorSuccessBackgroundBrush");
        CoreNoticePanel.BorderBrush = ThemeBrush("CardBorderBrush");
        TxtCoreNoticeTitle.Text = title;
        TxtCoreNoticeMessage.Text = message;
        BtnRetryDownload.Visibility = isError ? Visibility.Visible : Visibility.Collapsed;
        BtnPickCoreFromError.Visibility = isError ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task DownloadOrUpdateCoreAsync()
    {
        if (_isDownloadingCore) return;
        var s = Strings.Instance;

        SetCoreDownloadingUI(true, s.CheckingGithubRelease, 5);
        try
        {
            var progress = new Progress<(double percent, string status)>(p =>
            {
                PbCoreDownload.Value = p.percent;
                TxtCoreDownloadStatus.Text = p.status;
            });

            bool forceUpdate = !string.Equals(_settings.CoreRepo, CoreService.CoreGithubRepo, StringComparison.OrdinalIgnoreCase);
            var (savedPath, ver, updated) = await CoreService.DownloadOrUpdateCoreAsync(
                CoreService.DefaultDownloadedCorePath,
                _corePath,
                () => Dispatcher.Invoke(() =>
                {
                    StopScanProcess();
                    StopSocksProcess();
                }),
                progress,
                CancellationToken.None,
                forceUpdate);

            if (updated)
            {
                _settings.CorePath = savedPath;
                _settings.CoreRepo = CoreService.CoreGithubRepo;
                CoreService.SaveSettings(_settings);
            }
            SetCoreDownloadingUI(false);
            await RefreshCoreAndAccountAsync();
            if (updated)
                ShowCoreNotice(false, s.CoreReadyTitle, s.CoreReadyMsg(savedPath, ver));
            else
                ShowCoreNotice(false, s.CoreUpToDateTitle, s.CoreUpToDateMsg(ver));
        }
        catch (Exception ex)
        {
            SetCoreDownloadingUI(false);
            await RefreshCoreAndAccountAsync();
            ShowCoreNotice(true, s.CoreDownloadErrorTitle, s.CoreDownloadErrorMsg(ex.Message));
        }
    }

    private async void BtnUpdateCore_Click(object sender, RoutedEventArgs e) => await DownloadOrUpdateCoreAsync();

    private void BtnDismissCoreNotice_Click(object sender, RoutedEventArgs e) =>
        CoreNoticePanel.Visibility = Visibility.Collapsed;

    private async void BtnBrowseCore_Click(object sender, RoutedEventArgs e)
    {
        var s = Strings.Instance;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = s.BrowseCoreTitle,
            Filter = s.BrowseCoreFilter,
            CheckFileExists = true,
        };
        if (!string.IsNullOrEmpty(_settings.CorePath))
        {
            var dir = Path.GetDirectoryName(_settings.CorePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                dlg.InitialDirectory = dir;
        }

        if (dlg.ShowDialog() == true)
            await ApplyManualCorePathAsync(dlg.FileName);
    }

    private async void TxtCorePath_LostFocus(object sender, RoutedEventArgs e)
    {
        if (BtnBrowseCore.IsMouseOver || BtnPickCoreFromError.IsMouseOver) return;
        var entered = TxtCorePath.Text.Trim();
        if (!string.Equals(entered, _settings.CorePath, StringComparison.OrdinalIgnoreCase))
            await ApplyManualCorePathAsync(entered);
    }

    private async void TxtCorePath_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await ApplyManualCorePathAsync(TxtCorePath.Text.Trim());
        }
    }

    private async Task ApplyManualCorePathAsync(string path)
    {
        var s = Strings.Instance;
        if (string.IsNullOrWhiteSpace(path))
        {
            _settings.CorePath = "";
            CoreService.SaveSettings(_settings);
            CoreNoticePanel.Visibility = Visibility.Collapsed;
            await RefreshCoreAndAccountAsync();
            return;
        }

        if (!File.Exists(path))
        {
            ShowCoreNotice(true, s.CorePathMissingTitle, s.CorePathMissingMsg(path));
            return;
        }

        var fullPath = Path.GetFullPath(path);
        _settings.CorePath = fullPath;
        if (!string.Equals(fullPath, Path.GetFullPath(CoreService.DefaultDownloadedCorePath), StringComparison.OrdinalIgnoreCase))
            _settings.CoreRepo = "";
        CoreService.SaveSettings(_settings);
        CoreNoticePanel.Visibility = Visibility.Collapsed;
        await RefreshCoreAndAccountAsync();
    }

    private async void BtnRegisterAccount_Click(object sender, RoutedEventArgs e)
    {
        var s = Strings.Instance;
        if (string.IsNullOrEmpty(_corePath) || !File.Exists(_corePath))
        {
            ShowCoreNotice(true, s.CoreNotSelectedTitle, s.CoreNotSelectedMsg);
            return;
        }

        BtnRegisterAccount.IsEnabled = false;
        TxtAccountDetails.Text = s.RegisteringAccount;
        try
        {
            var acc = await CoreService.RegisterAccountAsync(_corePath, _accountPath, CancellationToken.None);
            _account = acc;
            await RefreshCoreAndAccountAsync();
            ShowCoreNotice(false, s.AccountRegisteredTitle, s.AccountRegisteredMsg(acc.ID));
        }
        catch (Exception ex)
        {
            ShowCoreNotice(true, s.RegisterErrorTitle, ex.Message);
            await RefreshCoreAndAccountAsync();
        }
        finally
        {
            BtnRegisterAccount.IsEnabled = true;
        }
    }

    private void SettingsToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.MinimizeToTray = TglMinimizeToTray.IsChecked == true;
        _settings.MinimizeToTrayWithProxy = TglMinimizeToTrayWithProxy.IsChecked == true;
        _settings.WarnOnCloseWithProxy = TglWarnOnExit.IsChecked == true;
        _settings.AutoUpdateGui = TglAutoUpdateGui.IsChecked == true;
        _settings.DefaultExitAction = "";
        if (_trayMinimizeToTrayItem != null)
            _trayMinimizeToTrayItem.Checked = _settings.MinimizeToTray;
        CoreService.SaveSettings(_settings);
        UpdateGuiUpdateUI();
    }

    private void GuiUpdateBanner_Click(object sender, MouseButtonEventArgs e)
    {
        SelectPage("settings");
        CardGuiVersions.IsExpanded = true;
        PageSettings.ScrollToTop();
    }

    private void BtnDismissGuiBanner_Click(object sender, RoutedEventArgs e)
    {
        _guiBannerDismissedTag = _latestNewerGuiRelease?.TagName;
        UpdateGuiUpdateUI();
    }

    private async void BtnCheckGuiUpdates_Click(object sender, RoutedEventArgs e) =>
        await CheckGuiUpdatesAsync(isAutoStartup: false);

    private void BtnPrimaryGuiUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_latestNewerGuiRelease != null)
            PromptGuiReleaseInstall(_latestNewerGuiRelease);
    }

    private void BtnCancelGuiDownload_Click(object sender, RoutedEventArgs e) =>
        _guiDownloadCts?.Cancel();

    private void BtnGuiConfirmCancel_Click(object sender, RoutedEventArgs e)
    {
        _pendingGuiRelease = null;
        GuiUpdateConfirmOverlay.Visibility = Visibility.Collapsed;
    }

    private async void BtnGuiConfirmOk_Click(object sender, RoutedEventArgs e)
    {
        var release = _pendingGuiRelease;
        _pendingGuiRelease = null;
        GuiUpdateConfirmOverlay.Visibility = Visibility.Collapsed;
        if (release == null) return;

        if (IsReleaseStaged(release) && _stagedGuiUpdate != null)
            ApplyGuiUpdateAndRestart(_stagedGuiUpdate.FilePath);
        else
            await DownloadGuiReleaseAsync(release, applyImmediately: true);
    }

    private bool IsReleaseStaged(GuiReleaseInfo rel) =>
        _stagedGuiUpdate != null &&
        string.Equals(_stagedGuiUpdate.TagName, rel.TagName, StringComparison.OrdinalIgnoreCase) &&
        File.Exists(_stagedGuiUpdate.FilePath);

    private async Task CheckGuiUpdatesAsync(bool isAutoStartup)
    {
        if (_isCheckingGuiUpdates) return;
        _isCheckingGuiUpdates = true;
        if (!isAutoStartup)
            _guiUpdateError = null;
        UpdateGuiUpdateUI();

        try
        {
            var releases = await GuiUpdateService.FetchReleasesAsync(_guiBuildVariant, CancellationToken.None);
            _guiReleases = releases;
            _guiHasChecked = true;
            _guiUpdateError = null;
            _latestNewerGuiRelease = _guiReleases.FirstOrDefault(r => r.Version > _guiCurrentVersion);
            if (_latestNewerGuiRelease != null)
                _expandedChangelogTags.Add(_latestNewerGuiRelease.TagName);
            if (_stagedGuiUpdate != null && !File.Exists(_stagedGuiUpdate.FilePath))
                _stagedGuiUpdate = null;
        }
        catch (Exception ex)
        {
            if (!isAutoStartup)
                _guiUpdateError = ex.Message;
        }
        finally
        {
            _isCheckingGuiUpdates = false;
            UpdateGuiUpdateUI();
            RebuildGuiReleasesList();
        }

        if (isAutoStartup &&
            _settings.AutoUpdateGui &&
            _latestNewerGuiRelease != null &&
            !IsReleaseStaged(_latestNewerGuiRelease) &&
            !_isDownloadingGuiUpdate &&
            GuiUpdateService.IsSelfUpdateSupported())
        {
            await DownloadGuiReleaseAsync(_latestNewerGuiRelease, applyImmediately: false);
        }
    }

    private async Task DownloadGuiReleaseAsync(GuiReleaseInfo release, bool applyImmediately)
    {
        _guiDownloadCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _guiDownloadCts = cts;
        var ct = cts.Token;

        bool stageForExit = release.Version > _guiCurrentVersion;
        _isDownloadingGuiUpdate = true;
        _guiDownloadingTag = release.TagName;
        _guiDownloadPercent = 0;
        _guiDownloadProgressText = Strings.Instance.CoreDownloadConnecting;
        _guiUpdateError = null;
        UpdateGuiUpdateUI();
        RebuildGuiReleasesList();

        try
        {
            var progress = new Progress<(double percent, long read, long total)>(p =>
            {
                if (!ReferenceEquals(_guiDownloadCts, cts)) return;
                _guiDownloadPercent = (int)Math.Round(p.percent);
                _guiDownloadProgressText = p.total > 0
                    ? Strings.Instance.GuiDownloadProgressWithTotal(p.read, p.total)
                    : Strings.Instance.GuiDownloadProgressNoTotal(p.read);
                UpdateGuiUpdateUI();
            });

            var staged = await GuiUpdateService.DownloadAndStageAsync(release, progress, ct, stageForExit: stageForExit);
            if (!ReferenceEquals(_guiDownloadCts, cts))
                return;

            if (stageForExit)
                _stagedGuiUpdate = staged;
            _guiDownloadCts = null;
            _isDownloadingGuiUpdate = false;
            _guiDownloadingTag = null;
            UpdateGuiUpdateUI();
            RebuildGuiReleasesList();

            if (applyImmediately)
                ApplyGuiUpdateAndRestart(staged.FilePath, deleteOnFailure: !stageForExit);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (ReferenceEquals(_guiDownloadCts, cts))
            {
                _guiDownloadCts = null;
                _isDownloadingGuiUpdate = false;
                _guiDownloadingTag = null;
                UpdateGuiUpdateUI();
                RebuildGuiReleasesList();
            }
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_guiDownloadCts, cts))
            {
                _guiDownloadCts = null;
                _isDownloadingGuiUpdate = false;
                _guiDownloadingTag = null;
                _guiUpdateError = ex.Message;
                UpdateGuiUpdateUI();
                RebuildGuiReleasesList();
            }
        }
    }

    private void PromptGuiReleaseInstall(GuiReleaseInfo release)
    {
        var s = Strings.Instance;
        if (!GuiUpdateService.IsSelfUpdateSupported())
        {
            _guiUpdateError = s.GuiDevModeNotSupported;
            UpdateGuiUpdateUI();
            return;
        }

        _pendingGuiRelease = release;
        bool isUpgrade = release.Version > _guiCurrentVersion;
        TxtGuiConfirmTitle.Text = isUpgrade
            ? s.GuiConfirmUpdateTitle(release.TagName)
            : s.GuiConfirmRollbackTitle(release.TagName);
        TxtGuiConfirmBody.Text = s.GuiConfirmBody($"v{_guiCurrentVersion.ToString(3)}", release.TagName);

        bool busy = _scanCts != null || (_socksProcess != null && !_socksProcess.HasExited);
        GuiConfirmWarningBox.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        GuiUpdateConfirmOverlay.Visibility = Visibility.Visible;
    }

    private void ApplyGuiUpdateAndRestart(string stagedExePath, bool deleteOnFailure = false)
    {
        try
        {
            StopScanProcess();
            StopSocksProcess();
            SyncAwg31FromUI();
            CoreService.SaveSettings(_settings);

            _guiUpdateLaunched = true;
            var launched = GuiUpdateService.LaunchApplyUpdate(
                Environment.ProcessPath!,
                stagedExePath,
                relaunch: true,
                allowElevation: true);
            if (!launched)
            {
                _guiUpdateLaunched = false;
                if (deleteOnFailure)
                    try { if (File.Exists(stagedExePath)) File.Delete(stagedExePath); } catch { }
                return;
            }
            ForceShutdown();
        }
        catch (Exception ex)
        {
            _guiUpdateLaunched = false;
            if (deleteOnFailure)
                try { if (File.Exists(stagedExePath)) File.Delete(stagedExePath); } catch { }
            _guiUpdateError = ex.Message;
            UpdateGuiUpdateUI();
        }
    }

    private void UpdateGuiUpdateUI()
    {
        if (TxtGuiCurrentVersion == null) return;
        var s = Strings.Instance;
        TxtGuiCurrentVersion.Text = s.GuiUpdateCurrentTitle(_guiCurrentVersion.ToString(3), _guiBuildVariant);
        TxtGuiVersionsDesc.Text = s.GuiVersionsSubtitle(_guiReleases.Count);
        NavSettingsUpdateDot.Visibility = !_isSidebarCollapsed && _latestNewerGuiRelease != null
            ? Visibility.Visible
            : Visibility.Collapsed;

        bool showBanner = _latestNewerGuiRelease != null &&
            !string.Equals(_guiBannerDismissedTag, _latestNewerGuiRelease.TagName, StringComparison.OrdinalIgnoreCase);
        GuiUpdateBanner.Visibility = showBanner ? Visibility.Visible : Visibility.Collapsed;
        if (showBanner && _latestNewerGuiRelease != null)
        {
            if (_isDownloadingGuiUpdate && string.Equals(_guiDownloadingTag, _latestNewerGuiRelease.TagName, StringComparison.OrdinalIgnoreCase))
            {
                TxtGuiBannerTitle.Text = s.GuiBannerDownloading(_latestNewerGuiRelease.TagName, _guiDownloadPercent);
                TxtGuiBannerSub.Text = s.GuiBannerActionHint;
            }
            else if (IsReleaseStaged(_latestNewerGuiRelease))
            {
                TxtGuiBannerTitle.Text = s.GuiBannerReady(_latestNewerGuiRelease.TagName);
                TxtGuiBannerSub.Text = _settings.AutoUpdateGui ? s.GuiBannerReadyHint : s.GuiBannerActionHint;
            }
            else
            {
                TxtGuiBannerTitle.Text = s.GuiBannerAvailable(_latestNewerGuiRelease.TagName);
                TxtGuiBannerSub.Text = s.GuiBannerActionHint;
            }
        }

        BtnCheckGuiUpdates.IsEnabled = !_isCheckingGuiUpdates && !_isDownloadingGuiUpdate;
        GuiDownloadProgressCard.Visibility = _isDownloadingGuiUpdate ? Visibility.Visible : Visibility.Collapsed;
        BtnCancelGuiDownload.Visibility = _isDownloadingGuiUpdate ? Visibility.Visible : Visibility.Collapsed;

        if (_isDownloadingGuiUpdate)
        {
            PbGuiDownload.Value = _guiDownloadPercent;
            TxtGuiDownloadStatus.Text = s.GuiUpdateStatusDownloading(_guiDownloadingTag ?? "", _guiDownloadProgressText);
            TxtGuiUpdateStatus.Text = TxtGuiDownloadStatus.Text;
            BtnPrimaryGuiUpdate.Visibility = Visibility.Collapsed;
        }
        else if (_isCheckingGuiUpdates)
        {
            TxtGuiUpdateStatus.Text = s.GuiUpdateStatusChecking;
            BtnPrimaryGuiUpdate.Visibility = Visibility.Collapsed;
        }
        else if (!string.IsNullOrEmpty(_guiUpdateError))
        {
            TxtGuiUpdateStatus.Text = s.GuiUpdateStatusError(_guiUpdateError);
            UpdatePrimaryGuiUpdateButton(s);
        }
        else if (_latestNewerGuiRelease != null)
        {
            TxtGuiUpdateStatus.Text = IsReleaseStaged(_latestNewerGuiRelease)
                ? s.GuiUpdateStatusReady(_latestNewerGuiRelease.TagName, _settings.AutoUpdateGui)
                : s.GuiUpdateStatusAvailable(_latestNewerGuiRelease.TagName);
            UpdatePrimaryGuiUpdateButton(s);
        }
        else
        {
            TxtGuiUpdateStatus.Text = _guiHasChecked ? s.GuiUpdateStatusUpToDate : s.GuiUpdateStatusIdle;
            BtnPrimaryGuiUpdate.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdatePrimaryGuiUpdateButton(Strings s)
    {
        if (_latestNewerGuiRelease == null)
        {
            BtnPrimaryGuiUpdate.Visibility = Visibility.Collapsed;
            return;
        }
        BtnPrimaryGuiUpdate.Visibility = Visibility.Visible;
        BtnPrimaryGuiUpdate.Content = IsReleaseStaged(_latestNewerGuiRelease)
            ? s.BtnRestartAndUpdate
            : s.BtnUpdateTo(_latestNewerGuiRelease.TagName);
    }

    private void RebuildGuiReleasesList()
    {
        if (GuiReleasesHost == null) return;
        GuiReleasesHost.Children.Clear();
        TxtGuiReleasesEmpty.Visibility = _guiReleases.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var s = Strings.Instance;
        var lang = s.IsEnglish ? "en" : "ru";
        var latestTag = _guiReleases.FirstOrDefault()?.TagName;
        var textPrimary = ThemeBrush("TextFillColorPrimaryBrush");
        var textSecondary = ThemeBrush("TextFillColorSecondaryBrush");
        var divider = ThemeBrush("DividerStrokeColorDefaultBrush");

        for (int idx = 0; idx < _guiReleases.Count; idx++)
        {
            var rel = _guiReleases[idx];
            bool isCurrent = rel.Version == _guiCurrentVersion;
            bool isLatest = string.Equals(rel.TagName, latestTag, StringComparison.OrdinalIgnoreCase);
            bool isStaged = IsReleaseStaged(rel);
            bool canAction = GuiUpdateService.CanInstallOrRollback(rel.Version, _guiCurrentVersion);
            bool isExpanded = _expandedChangelogTags.Contains(rel.TagName);

            var rowHost = new Border
            {
                BorderBrush = divider,
                BorderThickness = new Thickness(0, idx > 0 ? 1 : 0, 0, 0),
                Padding = new Thickness(48, 12, 16, 12),
            };

            var root = new StackPanel();
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = rel.TagName,
                FontFamily = MonoFont,
                FontSize = 14,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = textPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });

            if (isCurrent)
                titleRow.Children.Add(CreateVersionBadge(s.GuiBadgeCurrent, "SystemFillColorSuccessBackgroundBrush", "SystemFillColorSuccessBrush"));
            if (isLatest)
                titleRow.Children.Add(CreateVersionBadge(s.GuiBadgeLatest, "SystemFillColorAttentionBackgroundBrush", "AccentTextFillColorPrimaryBrush"));
            if (isStaged)
                titleRow.Children.Add(CreateVersionBadge(s.GuiBadgeReady, "SystemFillColorAttentionBackgroundBrush", "AccentTextFillColorPrimaryBrush"));

            var metaParts = new List<string>();
            if (rel.PublishedAt != DateTimeOffset.MinValue)
                metaParts.Add(s.GuiReleaseDate(rel.PublishedAt));
            if (rel.AssetSize > 0)
                metaParts.Add(s.GuiAssetSizeMb(rel.AssetSize));

            left.Children.Add(titleRow);
            if (metaParts.Count > 0)
            {
                left.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = string.Join(" · ", metaParts),
                    FontSize = 12,
                    Foreground = textSecondary,
                    Margin = new Thickness(0, 2, 0, 0),
                });
            }
            Grid.SetColumn(left, 0);
            header.Children.Add(left);

            var right = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (canAction)
            {
                var actionBtn = new Wpf.Ui.Controls.Button
                {
                    Content = isStaged
                        ? s.BtnRestartAndUpdate
                        : (rel.Version > _guiCurrentVersion ? s.BtnInstallVersion : s.BtnRollback),
                    Appearance = isStaged || rel.Version > _guiCurrentVersion
                        ? ControlAppearance.Primary
                        : ControlAppearance.Secondary,
                    Height = 28,
                    Padding = new Thickness(10, 0, 10, 0),
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 6, 0),
                    IsEnabled = !_isDownloadingGuiUpdate,
                };
                var captured = rel;
                actionBtn.Click += (_, _) => PromptGuiReleaseInstall(captured);
                right.Children.Add(actionBtn);
            }
            else if (!isCurrent)
            {
                right.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = s.GuiViewOnly,
                    ToolTip = s.GuiViewOnlyTooltip,
                    FontSize = 12,
                    Foreground = textSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0),
                });
            }

            var toggleBtn = new Wpf.Ui.Controls.Button
            {
                Content = isExpanded ? s.BtnHideChanges : s.BtnShowChanges,
                Appearance = ControlAppearance.Transparent,
                Height = 28,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 12,
            };
            var tagKey = rel.TagName;
            toggleBtn.Click += (_, _) =>
            {
                if (!_expandedChangelogTags.Add(tagKey))
                    _expandedChangelogTags.Remove(tagKey);
                RebuildGuiReleasesList();
            };
            right.Children.Add(toggleBtn);
            Grid.SetColumn(right, 1);
            header.Children.Add(right);
            root.Children.Add(header);

            if (isExpanded)
            {
                var notes = GuiUpdateService.ExtractChangelog(rel.Body, lang);
                var bodyPanel = string.IsNullOrWhiteSpace(notes)
                    ? (UIElement)new System.Windows.Controls.TextBlock
                    {
                        Text = s.GuiNoChangelog,
                        FontSize = 12,
                        Foreground = textSecondary,
                    }
                    : BuildChangelogPanel(notes);

                root.Children.Add(new Border
                {
                    Margin = new Thickness(0, 8, 0, 0),
                    Padding = new Thickness(0, 4, 0, 0),
                    Child = bodyPanel,
                });
            }

            rowHost.Child = root;
            GuiReleasesHost.Children.Add(rowHost);
        }
    }

    private Border CreateVersionBadge(string text, string bgKey, string fgKey) => new()
    {
        Background = ThemeBrush(bgKey),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(7, 2, 7, 2),
        Margin = new Thickness(0, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new System.Windows.Controls.TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeights.Normal,
            Foreground = ThemeBrush(fgKey),
        },
    };

    private StackPanel BuildChangelogPanel(string markdown)
    {
        var panel = new StackPanel();
        var textPrimary = ThemeBrush("TextFillColorPrimaryBrush");
        var textSecondary = ThemeBrush("TextFillColorSecondaryBrush");
        var accent = ThemeBrush("AccentTextFillColorPrimaryBrush");

        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line)) continue;

            if (line.StartsWith("### ", StringComparison.Ordinal) || line.StartsWith("## ", StringComparison.Ordinal))
            {
                var heading = line.TrimStart('#', ' ');
                var tb = new System.Windows.Controls.TextBlock
                {
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = textPrimary,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, panel.Children.Count > 0 ? 6 : 0, 0, 2),
                };
                AppendInlineMarkdownRuns(tb.Inlines, heading, textPrimary, accent);
                panel.Children.Add(tb);
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var bullet = new System.Windows.Controls.TextBlock
                {
                    Text = "•",
                    FontSize = 12,
                    Foreground = accent,
                    Margin = new Thickness(2, 0, 8, 0),
                };
                Grid.SetColumn(bullet, 0);
                row.Children.Add(bullet);

                var tb = new System.Windows.Controls.TextBlock
                {
                    FontSize = 12,
                    Foreground = textSecondary,
                    TextWrapping = TextWrapping.Wrap,
                };
                AppendInlineMarkdownRuns(tb.Inlines, line[2..].Trim(), textPrimary, accent);
                Grid.SetColumn(tb, 1);
                row.Children.Add(tb);
                panel.Children.Add(row);
            }
            else
            {
                var tb = new System.Windows.Controls.TextBlock
                {
                    FontSize = 12,
                    Foreground = textSecondary,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 2),
                };
                AppendInlineMarkdownRuns(tb.Inlines, line, textPrimary, accent);
                panel.Children.Add(tb);
            }
        }
        return panel;
    }

    private void AppendInlineMarkdownRuns(
        InlineCollection inlines,
        string text,
        System.Windows.Media.Brush boldBrush,
        System.Windows.Media.Brush codeBrush)
    {
        int pos = 0;
        foreach (Match m in InlineMarkdownRegex().Matches(text))
        {
            if (m.Index > pos)
                inlines.Add(new Run(text[pos..m.Index]));

            var tok = m.Value;
            if (tok.StartsWith("**", StringComparison.Ordinal))
            {
                inlines.Add(new Run(tok[2..^2])
                {
                    FontWeight = FontWeights.SemiBold,
                    Foreground = boldBrush,
                });
            }
            else
            {
                inlines.Add(new Run(tok[1..^1])
                {
                    FontFamily = MonoFont,
                    Foreground = codeBrush,
                });
            }
            pos = m.Index + m.Length;
        }
        if (pos < text.Length)
            inlines.Add(new Run(text[pos..]));
    }

    private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (CmbLanguage.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            _settings.Language = lang;
            CoreService.SaveSettings(_settings);
            Strings.Instance.SetLanguage(lang);
            ApplyLanguageToDynamicControls();
        }
    }

    private void ApplyLanguageToDynamicControls()
    {
        var s = Strings.Instance;
        if (_trayShowItem != null) _trayShowItem.Text = s.TrayShow;
        if (_trayStopProxyItem != null) _trayStopProxyItem.Text = s.TrayStopProxy;
        if (_trayMinimizeToTrayItem != null) _trayMinimizeToTrayItem.Text = s.TrayMinimizeOption;
        if (_trayExitItem != null) _trayExitItem.Text = s.TrayExit;
        if (_trayIcon != null) _trayIcon.Text = s.TrayTooltip;

        TxtScannerPageTitle.Text = _isAdvancedScanMode ? s.AdvancedTitle : s.ScannerTitle;
        UpdateHeroSubtitle();
        SetScanControlsEnabled(_scanCts == null);
        BtnToggleScanLogs.Content = ScanLogsPanel.Visibility == Visibility.Visible ? s.BtnHideLog : s.BtnShowLog;
        UpdateCoreAndAccountLabels();
        RefreshBestFlags();
        foreach (var item in _endpoints)
            item.RefreshLocale();
        UpdateSocksUI(_socksProcess != null && !_socksProcess.HasExited);
        TxtServersSubtitle.Text = _profile.Legacy ? s.LegacyProfile : s.ServersSubtitle;
        UpdateLastScanTimeUI();
        if (_endpoints.Count == 0 && ScanProgressCard.Visibility != Visibility.Visible)
            TxtEmptyTable.Text = s.EmptyTableInitial;
        if (_scanCts == null && ScanProgressCard.Visibility != Visibility.Visible)
            TxtScanPhase.Text = s.ScanPreparing;
        UpdateGuiUpdateUI();
        RebuildGuiReleasesList();
    }

    private void CmbProto_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbProto.SelectedItem is ComboBoxItem item && item.Tag is string proto)
        {
            _selectedProto = proto;
            UpdateHeroSubtitle();
        }
    }

    private void SyncAwg31FromUI()
    {
        var a = _settings.Awg31;
        a.Padding = TxtAwg31Padding.Text.Trim();
        a.RekeyAfter = TxtAwg31RekeyAfter.Text.Trim();
        a.RekeyTimeout = TxtAwg31RekeyTimeout.Text.Trim();
        a.RejectAfter = TxtAwg31RejectAfter.Text.Trim();
        a.KeepaliveTimeout = TxtAwg31KeepaliveTimeout.Text.Trim();
        a.MaxHandshakes = TxtAwg31MaxHandshakes.Text.Trim();
        a.DisableCookies = ChkAwg31DisableCookies.IsChecked == true;
        a.RandomTrailers = ChkAwg31RandomTrailers.IsChecked == true;
    }

    private void Awg31Option_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        SyncAwg31FromUI();
        UpdateHeroSubtitle();
    }

    private void Awg31Option_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        SyncAwg31FromUI();
        CoreService.SaveSettings(_settings);
    }

    private void Awg31Option_ToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        SyncAwg31FromUI();
        UpdateHeroSubtitle();
        CoreService.SaveSettings(_settings);
    }

    private void ScanOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitializing)
        {
            bool ex = ChkDme.IsChecked == true;
            if (_settings.ExcludeNodeEnabled != ex)
            {
                _settings.ExcludeNodeEnabled = ex;
                CoreService.SaveSettings(_settings);
            }
        }
        UpdateHeroSubtitle();
    }

    private void TxtExcludeNode_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.ExcludedNode = TxtExcludeNode.Text.Trim();
        UpdateHeroSubtitle();
    }

    private void TxtExcludeNode_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.ExcludedNode = TxtExcludeNode.Text.Trim();
        CoreService.SaveSettings(_settings);
    }

    private void TxtCustomFlags_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.CustomScanFlags = TxtCustomFlags.Text.Trim();
        UpdateHeroSubtitle();
    }

    private void TxtCustomFlags_LostFocus(object sender, RoutedEventArgs e) =>
        CoreService.SaveSettings(_settings);

    internal static List<string> ParseExcludedNodes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        return raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void UpdateHeroSubtitle()
    {
        if (TxtHeroSubtitle == null) return;
        var s = Strings.Instance;
        if (_isAdvancedScanMode)
        {
            var custom = TxtCustomFlags?.Text.Trim();
            TxtHeroSubtitle.Text = string.IsNullOrEmpty(custom)
                ? s.HeroDefaultFlags
                : s.HeroCustomFlags(custom);
            return;
        }

        if (_settings == null || ChkDme == null || ChkPing == null || ChkFull == null || ChkSpeed == null)
            return;

        var isMasque = _selectedProto.StartsWith("masque", StringComparison.OrdinalIgnoreCase);
        var isAwg31 = string.Equals(_selectedProto, "awg31", StringComparison.OrdinalIgnoreCase);
        if (CardAwg31 != null)
            CardAwg31.Visibility = isAwg31 ? Visibility.Visible : Visibility.Collapsed;

        var awg31Parts = _settings.Awg31.FormatSummaryParts();
        if (TxtAwg31CardDesc != null)
            TxtAwg31CardDesc.Text = awg31Parts.Count > 0
                ? s.Awg31CardActiveDesc(string.Join(", ", awg31Parts))
                : s.Awg31CardDefaultDesc;

        if (CardExcludeNode != null)
        {
            CardExcludeNode.IsEnabled = !isMasque;
            CardExcludeNode.Opacity = isMasque ? 0.55 : 1.0;
            CardExcludeNode.ToolTip = isMasque ? s.ExcludeNodeMasqueTooltip : null;
        }

        var protoLabel = _selectedProto switch
        {
            "awg31" => "AmneziaWG 3.1",
            "wg" => "WireGuard",
            "masque" => "MASQUE (QUIC)",
            "masque-h2" => "MASQUE H2 (TCP)",
            _ => "AmneziaWG"
        };
        var flags = new List<string> { s.HeroProto(protoLabel) };
        if (isAwg31 && awg31Parts.Count > 0)
            flags.Add(s.HeroAwg31Configured(awg31Parts.Count));
        if (!isMasque && ChkDme.IsChecked == true)
        {
            var nodes = ParseExcludedNodes(TxtExcludeNode?.Text);
            if (nodes.Count > 0)
                flags.Add(s.HeroExcludeNode(string.Join(", ", nodes)));
        }
        if (ChkPing.IsChecked == true) flags.Add(s.HeroPing);
        if (ChkFull.IsChecked == true) flags.Add(s.HeroFullScan);
        if (ChkSpeed.IsChecked == true) flags.Add(s.HeroSpeed);
        TxtHeroSubtitle.Text = string.Join(" · ", flags);
    }

    private void SetScanControlsEnabled(bool enabled)
    {
        var s = Strings.Instance;
        BtnScan.Content = enabled ? s.BtnFindServers : s.BtnStopScan;
        BtnScan.Icon = new SymbolIcon(enabled ? SymbolRegular.Play16 : SymbolRegular.Stop16);
        BtnScan.Appearance = enabled ? ControlAppearance.Primary : ControlAppearance.Danger;

        BtnRefreshServers.Content = enabled ? s.BtnFindServers : s.BtnStopScan;
        BtnRefreshServers.Icon = new SymbolIcon(enabled ? SymbolRegular.ArrowSync16 : SymbolRegular.Stop16);
        BtnRefreshServers.Appearance = enabled ? ControlAppearance.Primary : ControlAppearance.Danger;

        TxtHeroTitle.Text = enabled ? s.HeroReady : s.HeroScanning;
        ScanOptionsCards.IsEnabled = enabled;
        AdvancedOptionsCard.IsEnabled = enabled;
        NavScanner.IsEnabled = enabled || !_isAdvancedScanMode;
        NavAdvanced.IsEnabled = enabled || _isAdvancedScanMode;
    }

    private void BtnToggleScanLogs_Click(object sender, RoutedEventArgs e)
    {
        bool show = ScanLogsPanel.Visibility != Visibility.Visible;
        ScanLogsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        BtnToggleScanLogs.Content = show ? Strings.Instance.BtnHideLog : Strings.Instance.BtnShowLog;
        if (show)
            TxtScanLogs.ScrollToEnd();
    }

    private void AppendScanLog(string line)
    {
        TxtScanLogs.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
        if (ScanLogsPanel.Visibility == Visibility.Visible)
            TxtScanLogs.ScrollToEnd();
    }

    private async void BtnScan_Click(object sender, RoutedEventArgs e)
    {
        var s = Strings.Instance;
        if (_scanCts != null)
        {
            _scanStoppedByUser = true;
            StopScanProcess();
            SetScanControlsEnabled(true);
            TxtScanPhase.Text = s.StoppedByUserPhase(_endpoints.Count);
            AppendScanLog(s.StoppedByUserLog);
            return;
        }

        await StartScanAsync();
    }

    private async Task StartScanAsync()
    {
        if (_scanCts != null) return;
        var s = Strings.Instance;
        if (string.IsNullOrEmpty(_corePath) || !File.Exists(_corePath))
        {
            ShowCoreNotice(true, s.StatusPillMissing, s.CoreMissingScanMsg);
            return;
        }

        if (!_isAdvancedScanMode &&
            string.Equals(_selectedProto, "awg31", StringComparison.OrdinalIgnoreCase))
        {
            SyncAwg31FromUI();
            if (_settings.Awg31.FindFirstInvalidRange() is { } badRange)
            {
                ScanProgressCard.Visibility = Visibility.Visible;
                PbScan.Value = 0;
                ShowScanError(s.Awg31InvalidRangeErr(badRange.Flag, badRange.Value));
                return;
            }
        }

        var psi = new ProcessStartInfo(_corePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        try
        {
            var args = _isAdvancedScanMode ? SplitCliArgs(TxtCustomFlags.Text) : new List<string>();
            if (!_isAdvancedScanMode)
            {
                args.AddRange(["-p", _selectedProto]);
                if (_selectedProto == "awg31") _settings.Awg31.AppendCliArgs(args);
                if (ChkPing.IsChecked == true) args.Add("-P");
                if (!_selectedProto.StartsWith("masque") && ChkDme.IsChecked == true)
                {
                    var nodes = ParseExcludedNodes(TxtExcludeNode.Text);
                    if (nodes.Count > 0) args.AddRange(["-exclude-node", string.Join(",", nodes)]);
                }
                if (ChkFull.IsChecked == true) args.Add("-f");
                if (ChkSpeed.IsChecked == true) args.Add("-speed");
            }
            var profile = ScanProfile.FromArguments("wg", args.ToArray(), _coreVersion, psi.ArgumentList);
            CoreService.ValidatePaths(profile.AccountPath, profile.ConfigPath, profile.ReportPath);
            _profile = profile;
        }
        catch (Exception ex)
        {
            ScanProgressCard.Visibility = Visibility.Visible;
            ShowScanError(ex.Message);
            return;
        }

        TxtServersSubtitle.Text = s.ServersSubtitle;
        _selectionAnchor = null;
        _endpoints.Clear();
        _endpointMap.Clear();
        _bestEndpoint = null;
        _lastScanTime = null;
        UpdateLastScanTimeUI();
        RefreshBestFlags();
        TxtEmptyTable.Text = s.TableScanning;

        ScanProgressCard.Visibility = Visibility.Visible;
        ScanErrorBox.Visibility = Visibility.Collapsed;
        TxtScanPhase.Text = s.ScanPreparing;
        TxtScanCount.Text = s.ScanFoundCount(0);
        PbScan.Value = 5;
        TxtScanLogs.Clear();

        _scanStoppedByUser = false;
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;
        SetScanControlsEnabled(false);

        bool gotDone = false;
        bool hasError = false;
        bool saveResults = false;
        string? temporaryProfile = null;

        try
        {
            var accountPath = _profile.AccountPath;
            var registering = !File.Exists(accountPath);
            if (registering)
            {
                TxtScanPhase.Text = s.RegisteringAccount;
                AppendScanLog(s.RegisteringNewAccount);
            }
            await CoreService.EnsureAccountAsync(_corePath, accountPath, ct);
            if (registering)
            {
                await RefreshCoreAndAccountAsync();
                AppendScanLog(s.AccountSavedLog(accountPath));
            }
            ct.ThrowIfCancellationRequested();
            CoreService.SaveSettings(_settings);
            var excludedNodes = ParseExcludedNodes(_profile.ExcludedNodes).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var profilePath = _profile.NeedsCapture ? _profile.NativePath : null;
            if (_profile.NeedsCapture && string.IsNullOrEmpty(_profile.ConfigPath))
            {
                profilePath = temporaryProfile = Path.Combine(CoreService.AppDataDir, $"{Guid.NewGuid():N}.conf");
                psi.ArgumentList.Add("-conf");
                psi.ArgumentList.Add(profilePath);
                psi.ArgumentList.Add("-conf-type");
                psi.ArgumentList.Add("native");
            }
            AppendScanLog($"$ warpscout {string.Join(' ', psi.ArgumentList)}");

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException(s.ScanStartErr);
            _scanProcess = proc;

            var stderrLines = new List<string>();
            var errTask = Task.Run(async () =>
            {
                while (await proc.StandardError.ReadLineAsync() is { } line)
                {
                    var t = line.Trim();
                    if (!string.IsNullOrEmpty(t))
                    {
                        stderrLines.Add(t);
                        _ = Dispatcher.BeginInvoke(() => AppendScanLog(t));
                    }
                }
            }, CancellationToken.None);

            while (await proc.StandardOutput.ReadLineAsync(ct) is { } line)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                if (!trimmed.StartsWith('{'))
                {
                    AppendScanLog(trimmed);
                    continue;
                }

                ScanStreamEvent? ev;
                try { ev = JsonSerializer.Deserialize<ScanStreamEvent>(trimmed); }
                catch { AppendScanLog(trimmed); continue; }
                if (ev == null) continue;

                if (ev.Event == "progress")
                {
                    var pct = ev.Total > 0 ? Math.Min(100.0, 100.0 * ev.Done / ev.Total) : 10.0;
                    PbScan.Value = pct;
                    var phase = ev.Phase ?? "";
                    var phaseName = phase switch
                    {
                        "ports" => s.PhasePorts,
                        "speed" => s.PhaseSpeed,
                        _ => s.PhaseTunnels,
                    };
                    TxtScanPhase.Text = ev.Total > 0 ? s.PhaseProgress(phaseName, ev.Done, ev.Total) : phaseName;
                    if (ev.Done == 0)
                        AppendScanLog(s.LogPhaseStart(phase, ev.Total));
                    else if (ev.Total <= 0 || ev.Done == ev.Total || ev.Done % Math.Max(1, ev.Total / 20) == 0)
                        AppendScanLog(s.LogPhaseProgress(phase, ev.Done, ev.Total));
                }
                else if (ev.Event == "endpoint" && ev.Endpoint is { } ep)
                {
                    var nodeLabel = string.IsNullOrWhiteSpace(ep.Node) ? "—" : ep.Node;
                    if (ep.Torn)
                    {
                        AppendScanLog(s.LogEndpointTorn(ep.Endpoint, nodeLabel));
                        continue;
                    }
                    if (excludedNodes.Count > 0 && !string.IsNullOrEmpty(ep.Node) && excludedNodes.Contains(ep.Node))
                        continue;
                    UpsertEndpoint(ep);
                    var speedPart = ep.SpeedMbps is > 0 ? $" speed={ep.SpeedMbps.Value:0.1}Mbps" : "";
                    AppendScanLog(s.LogEndpointFound(ep.Endpoint, ep.NodeCountry ?? "", ep.NodeCity ?? ep.SeenAs ?? "", nodeLabel, ep.PingMs, ep.TunPingMs, ep.LossPct, speedPart));
                }
                else if (ev.Event == "done" && ev.Result is { } res)
                {
                    gotDone = true;
                    if (!string.IsNullOrWhiteSpace(res.Proto)) _profile.Proto = res.Proto;
                    ApplyDoneEndpoints(res);
                    AppendScanLog(s.LogScanDone(res.Working?.Count ?? res.WorkingCount, string.IsNullOrEmpty(res.Best) ? "—" : res.Best, res.Torn?.Count ?? 0));
                }
                else if (ev.Event == "error")
                {
                    hasError = true;
                    ShowScanError(string.IsNullOrWhiteSpace(ev.Error) ? s.ScanErrorDefault : ev.Error);
                }
            }

            await Task.WhenAll(proc.WaitForExitAsync(CancellationToken.None), errTask);
            var completion = CoreService.ScanCompletion(gotDone, _scanStoppedByUser, proc.ExitCode,
                string.Join(" | ", stderrLines));
            saveResults = completion.Save;
            if (!_scanStoppedByUser && !hasError)
            {
                if (completion.Error != null) throw new InvalidOperationException(completion.Error);
                if (_endpoints.Count > 0 && profilePath != null)
                    _profile.ReadNative(File.ReadAllText(profilePath));
                PbScan.Value = 100;
                TxtScanPhase.Text = s.ScanDonePhase(_endpoints.Count);
            }
        }
        catch (OperationCanceledException) when (_scanStoppedByUser)
        {
            saveResults = true;
        }
        catch (Exception ex)
        {
            if (!_scanStoppedByUser)
            {
                ShowScanError(ex.Message);
                if (gotDone && _endpoints.Count > 0) TxtScanPhase.Text = s.ScanOutputError;
            }
        }
        finally
        {
            if (temporaryProfile != null)
            {
                try { File.Delete(temporaryProfile); }
                catch (Exception ex) { AppendScanLog(ex.Message); }
            }
            _scanProcess = null;
            _scanCts?.Dispose();
            _scanCts = null;
            SetScanControlsEnabled(true);
            if (_endpoints.Count > 0 && saveResults)
            {
                _lastScanTime = DateTimeOffset.Now;
                UpdateLastScanTimeUI();
                SaveCurrentScan();
            }
            else if (_endpoints.Count == 0 && ScanErrorBox.Visibility != Visibility.Visible)
            {
                TxtEmptyTable.Text = s.EmptyTableAfterScan;
            }
        }
    }

    private void UpsertEndpoint(ScanEndpoint ep)
    {
        if (string.IsNullOrWhiteSpace(ep.Endpoint)) return;
        if (_endpointMap.TryGetValue(ep.Endpoint, out var item))
        {
            _endpoints.Remove(item);
            item.UpdateMeasurements(ep);
        }
        else
        {
            item = EndpointItem.FromScanEndpoint(ep, _socksProcess != null && ep.Endpoint == _socksEndpoint);
            _endpointMap[ep.Endpoint] = item;
        }
        InsertSorted(item);
        RefreshBestFlags();
    }

    private void ApplyDoneEndpoints(ScanResult res)
    {
        if (res.Working == null) return;
        ReplaceResults(_endpoints, _endpointMap, res.Working, _socksProcess == null ? null : _socksEndpoint);
        RefreshBestFlags(res.Best ?? "");
    }

    internal static void ReplaceResults(IList<EndpointItem> rows, Dictionary<string, EndpointItem> index,
        IEnumerable<ScanEndpoint> working, string? proxy)
    {
        var marked = rows.Where(row => row.IsMarked).Select(row => row.Endpoint).ToHashSet(index.Comparer);
        rows.Clear();
        index.Clear();
        foreach (var ep in working)
        {
            if (string.IsNullOrWhiteSpace(ep.Endpoint)) continue;
            if (index.TryGetValue(ep.Endpoint, out var existing))
            {
                existing.UpdateMeasurements(ep);
                continue;
            }
            var item = EndpointItem.FromScanEndpoint(ep, ep.Endpoint == proxy);
            item.IsMarked = marked.Contains(ep.Endpoint);
            index.Add(ep.Endpoint, item);
            rows.Add(item);
        }
    }

    internal static int CompareEndpoints(EndpointItem a, EndpointItem b)
    {
        var lossCmp = (a.Loss ?? 0).CompareTo(b.Loss ?? 0);
        if (lossCmp != 0) return lossCmp;
        var pingCmp = a.ShownPing.CompareTo(b.ShownPing);
        if (pingCmp != 0) return pingCmp;
        if (a.TunPingMs > 0 && b.TunPingMs > 0)
        {
            var raw = (a.PingMs > 0 ? a.PingMs : double.PositiveInfinity)
                .CompareTo(b.PingMs > 0 ? b.PingMs : double.PositiveInfinity);
            if (raw != 0) return raw;
        }
        return string.CompareOrdinal(a.Endpoint, b.Endpoint);
    }

    private void InsertSorted(EndpointItem item)
    {
        int idx = 0;
        while (idx < _endpoints.Count && CompareEndpoints(_endpoints[idx], item) <= 0)
            idx++;
        _endpoints.Insert(idx, item);
    }

    private void RefreshBestFlags(string? explicitBest = null)
    {
        var s = Strings.Instance;
        if (explicitBest != null)
            _bestEndpoint = string.IsNullOrWhiteSpace(explicitBest) ? null : explicitBest;
        var hasExplicitBest = !string.IsNullOrEmpty(_bestEndpoint) && _endpoints.Any(x => x.Endpoint == _bestEndpoint);
        int marked = 0;
        for (int i = 0; i < _endpoints.Count; i++)
        {
            _endpoints[i].IsBest = hasExplicitBest ? _endpoints[i].Endpoint == _bestEndpoint : i == 0;
            if (_endpoints[i].IsMarked) marked++;
        }

        UpdateSelection(marked);
        bool hasEndpoints = _endpoints.Count > 0;
        GridEndpoints.Visibility = hasEndpoints ? Visibility.Visible : Visibility.Collapsed;
        EmptyTablePanel.Visibility = hasEndpoints ? Visibility.Collapsed : Visibility.Visible;
        NavServersBadge.Visibility = !_isSidebarCollapsed && hasEndpoints ? Visibility.Visible : Visibility.Collapsed;
        TxtNavServersBadge.Text = _endpoints.Count.ToString();
        TxtScanCount.Text = s.ScanFoundCount(_endpoints.Count);

        var best = _endpoints.FirstOrDefault(x => x.IsBest) ?? _endpoints.FirstOrDefault();
        if (best != null)
        {
            BestServerCard.Visibility = Visibility.Visible;
            TxtBestTitle.Text = s.BestServerTitle(best.CountryBadge, best.DisplayLocation, best.DisplayNode);
            TxtBestSubtitle.Text = s.BestServerSubtitle(best.Endpoint, best.DisplayPing, best.DisplayLoss);
            BtnBestProxy.Content = best.IsProxied ? s.BtnProxyStop : s.BtnProxyStart;
        }
        else
        {
            BestServerCard.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowScanError(string message)
    {
        var s = Strings.Instance;
        ScanErrorBox.Visibility = Visibility.Visible;
        TxtScanError.Text = message;
        TxtScanPhase.Text = s.ScanStoppedErrorPhase;
        AppendScanLog($"[{s.LogErrorPrefix}] {message}");
    }

    private void StopScanProcess()
    {
        try { _scanCts?.Cancel(); } catch { }
        try
        {
            if (_scanProcess != null && !_scanProcess.HasExited)
                _scanProcess.Kill(entireProcessTree: true);
        }
        catch { }
        _scanProcess = null;
    }

    private void BtnCopyEndpoint_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Content is string ep)
        {
            try { System.Windows.Clipboard.SetText(ep); } catch { }
            TxtServersSubtitle.Text = Strings.Instance.CopiedEndpoint(ep);
        }
    }

    private void BtnBestDownload_Click(object sender, RoutedEventArgs e)
    {
        var best = _endpoints.FirstOrDefault(x => x.IsBest) ?? _endpoints.FirstOrDefault();
        if (best != null) ShowExportMenu((FrameworkElement)sender, best);
    }

    private async void BtnBestProxy_Click(object sender, RoutedEventArgs e)
    {
        var best = _endpoints.FirstOrDefault(x => x.IsBest) ?? _endpoints.FirstOrDefault();
        if (best != null) await ToggleSocksForAsync(best);
    }

    private void BtnDownloadConf_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is EndpointItem ep)
            ShowExportMenu(btn, ep);
    }

    private void GridEndpoints_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        ListSortDirection? direction = e.Column.SortDirection switch
        {
            null => ListSortDirection.Ascending,
            ListSortDirection.Ascending => ListSortDirection.Descending,
            _ => null
        };
        var column = e.Column.SortMemberPath;
        var view = (System.Windows.Data.ListCollectionView)System.Windows.Data.CollectionViewSource.GetDefaultView(_endpoints);
        view.CustomSort = direction == null ? null : Comparer<EndpointItem>.Create((a, b) =>
            EndpointItem.CompareColumn(a, b, column, direction == ListSortDirection.Descending));
        foreach (var other in GridEndpoints.Columns)
            other.SortDirection = other == e.Column ? direction : null;
    }

    private void UpdateSelection(int count)
    {
        ChkAllServers.IsChecked = count == 0 ? false : count == _endpoints.Count ? true : null;
        SelectionBar.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (count > 0) TxtSelectedCount.Text = Strings.Instance.SelectedCount(count);
    }

    private void MarkServer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: EndpointItem row }) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && _selectionAnchor != null &&
            _endpointMap.TryGetValue(_selectionAnchor, out var anchor))
        {
            MarkRange(GridEndpoints.Items, anchor, row);
        }
        else _selectionAnchor = row.Endpoint;
        UpdateSelection(_endpoints.Count(item => item.IsMarked));
    }

    internal static void MarkRange(System.Windows.Data.CollectionView view, EndpointItem anchor, EndpointItem row)
    {
        int from = view.IndexOf(anchor), to = view.IndexOf(row);
        if (from < 0 || to < 0) return;
        for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
            ((EndpointItem)view.GetItemAt(i)).IsMarked = row.IsMarked;
    }

    private void MarkAll(bool marked)
    {
        foreach (var row in _endpoints) row.IsMarked = marked;
        _selectionAnchor = null;
        UpdateSelection(marked ? _endpoints.Count : 0);
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e) =>
        MarkAll(sender != ChkAllServers || _endpoints.Any(row => !row.IsMarked));

    private void ClearSelection_Click(object sender, RoutedEventArgs e) => MarkAll(false);

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || !PageServers.IsVisible || !MainWorkspace.IsHitTestVisible) return;
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) MarkAll(true);
        else if (e.Key == Key.Escape && SelectionBar.IsVisible) MarkAll(false);
        else return;
        e.Handled = true;
    }

    private void ExportSelected_Click(object sender, RoutedEventArgs e) => ShowExportMenu((FrameworkElement)sender);

    private void ShowExportMenu(FrameworkElement button, EndpointItem? single = null)
    {
        EndpointItem[] rows = single == null ? GridEndpoints.Items.Cast<EndpointItem>().Where(row => row.IsMarked).ToArray() : [single];
        if (rows.Length == 0) return;
        var profile = _profile;
        var s = Strings.Instance;
        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = button,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        };
        foreach (var format in profile.Formats(single == null))
        {
            var label = format switch
            {
                ConfigFormat.Native => s.NativeProfile + (profile.IsMasque ? " (.json)" : " (.conf)"),
                ConfigFormat.Mihomo => profile.YamlLabel,
                ConfigFormat.SingBox => "sing-box",
                _ when profile.OuterProto.StartsWith("awg") => "Xray (3x-ui)",
                _ when profile.IsMasque => "Xray (26.10.21+)",
                _ => "Xray"
            };
            var item = new System.Windows.Controls.MenuItem { Header = label };
            item.Click += (_, _) => ExportConfigFor(profile, format, label, single, rows);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0)
        {
            var pending = _scanCts != null && !_scanStoppedByUser &&
                (string.IsNullOrEmpty(profile.ConfigPath) || profile.NativePath != null);
            menu.Items.Add(new System.Windows.Controls.MenuItem
            {
                IsEnabled = false,
                Header = !profile.AwaitingProfile ? s.ExportTableOff : pending ? s.ProfilePending : s.ProfileNeeded
            });
        }
        if (single == null || profile.AwaitingProfile)
        {
            menu.Items.Add(new System.Windows.Controls.Separator());
            var copy = new System.Windows.Controls.MenuItem { Header = s.CopyAddresses };
            copy.Click += (_, _) =>
            {
                try
                {
                    System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, rows.Select(row => row.Endpoint)));
                    TxtServersSubtitle.Text = s.AddressesCopied(rows.Length);
                }
                catch (ExternalException ex) { ShowCoreNotice(true, s.CopyError, ex.Message); }
            };
            menu.Items.Add(copy);
        }
        menu.IsOpen = true;
    }

    private void ExportConfigFor(ScanProfile profile, ConfigFormat format, string label, EndpointItem? single, EndpointItem[] rows)
    {
        var s = Strings.Instance;
        try
        {
            var ext = format == ConfigFormat.Mihomo ? ".yaml" :
                profile.IsMasque || format != ConfigFormat.Native ? ".json" : ".conf";
            var suffix = format switch { ConfigFormat.Xray => "-xray", ConfigFormat.SingBox => "-sing-box", _ => "" };
            var baseName = single == null ? $"warpscout-{profile.Proto}-{rows.Length}-servers" :
                Regex.Replace($"warp-{single.Node}-{profile.Proto}-{single.Endpoint}", @"[^\w.]+", "-");
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = $"{label} · {s.ExportPrivateKeys}",
                FileName = baseName + suffix + ext,
                DefaultExt = ext,
                Filter = $"{label}|*{ext}",
            };
            if (dlg.ShowDialog(this) == true)
            {
                CoreService.ValidatePaths(profile.AccountPath, dlg.FileName, profile.ReportPath);
                var confText = single == null ? profile.Export(rows, format) : profile.Export(single.Endpoint, format);
                CoreService.SaveConfig(dlg.FileName, confText);
                ShowCoreNotice(false, s.ConfigSavedTitle, dlg.FileName);
            }
        }
        catch (Exception ex)
        {
            ShowCoreNotice(true, s.ConfigExportErrTitle, ex.Message);
        }
    }

    private async void BtnToggleSocks_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is EndpointItem ep)
            await ToggleSocksForAsync(ep);
    }

    private async Task ToggleSocksForAsync(EndpointItem ep)
    {
        if (_socksProcess != null && _socksEndpoint == ep.Endpoint)
        {
            StopSocksProcess();
            return;
        }
        await StartSocksAsync(ep.Endpoint, _profile);
    }

    private async Task StartSocksAsync(string endpoint, ScanProfile profile)
    {
        var s = Strings.Instance;
        if (string.IsNullOrEmpty(_corePath) || !File.Exists(_corePath))
        {
            ShowCoreNotice(true, s.StatusPillMissing, s.CoreMissingSocksMsg);
            return;
        }

        try
        {
            var psi = new ProcessStartInfo(_corePath)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            profile.AppendSocksArgs(psi.ArgumentList, endpoint);
            CoreService.ValidatePaths(profile.AccountPath);
            await CoreService.EnsureAccountAsync(_corePath, profile.AccountPath, CancellationToken.None);
            StopSocksProcess();

            var proc = Process.Start(psi) ?? throw new InvalidOperationException(s.SocksStartErr);
            var errTask = proc.StandardError.ReadToEndAsync();
            await Task.Delay(350);
            if (proc.HasExited)
            {
                var err = (await errTask).Trim();
                int exitCode = proc.ExitCode;
                proc.Dispose();
                throw new InvalidOperationException(string.IsNullOrEmpty(err) ? s.SocksExitedCode(exitCode) : err);
            }

            _socksProcess = proc;
            _socksEndpoint = endpoint;
            _socksProto = profile.Chain ? $"{profile.OuterProto} → {profile.Proto}" : profile.Proto;
            UpdateSocksUI(true);

            _ = Task.Run(async () =>
            {
                try { await proc.WaitForExitAsync(); } catch { }
                try
                {
                    if (!Dispatcher.HasShutdownStarted)
                    {
                        Dispatcher.Invoke(() =>
                        {
                            if (_socksProcess == proc)
                            {
                                _socksProcess = null;
                                _socksEndpoint = "";
                                UpdateSocksUI(false);
                            }
                        });
                    }
                }
                catch { }
                proc.Dispose();
            });
        }
        catch (Exception ex)
        {
            ShowCoreNotice(true, s.SocksStartErr, ex.Message);
            UpdateSocksUI(false);
        }
    }

    private void BtnStopSocks_Click(object sender, RoutedEventArgs e) => StopSocksProcess();

    private void StopSocksProcess()
    {
        try
        {
            if (_socksProcess != null && !_socksProcess.HasExited)
                _socksProcess.Kill(entireProcessTree: true);
        }
        catch { }
        _socksProcess = null;
        _socksEndpoint = "";
        UpdateSocksUI(false);
    }

    private void UpdateSocksUI(bool running)
    {
        var s = Strings.Instance;
        SocksBanner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        TxtSocksBanner.Text = s.SocksBannerText(_socksEndpoint, _socksProto);
        foreach (var item in _endpoints)
            item.IsProxied = running && item.Endpoint == _socksEndpoint;

        var best = _endpoints.FirstOrDefault(x => x.IsBest) ?? _endpoints.FirstOrDefault();
        if (best != null)
            BtnBestProxy.Content = best.IsProxied ? s.BtnProxyStop : s.BtnProxyStart;
    }

    internal static CloseAction ResolveCloseAction(AppSettings settings, bool proxyActive)
    {
        if (proxyActive)
        {
            if (settings.WarnOnCloseWithProxy)
                return CloseAction.Prompt;
            if (settings.MinimizeToTray || settings.MinimizeToTrayWithProxy)
                return CloseAction.MinimizeToTray;
            return CloseAction.Exit;
        }

        return settings.MinimizeToTray ? CloseAction.MinimizeToTray : CloseAction.Exit;
    }

    private void MinimizeToTrayWithNotice(bool proxyActive)
    {
        Hide();
        if (_trayIcon == null) return;
        var s = Strings.Instance;
        var body = proxyActive ? s.TrayMinimizedProxyBody : s.TrayMinimizedBody;
        try
        {
            if (TryShowSilentBalloonTip(_trayIcon, s.TrayMinimizedTitle, body, 4000))
                return;

            _trayIcon.BalloonTipTitle = s.TrayMinimizedTitle;
            _trayIcon.BalloonTipText = body;
            _trayIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
            _trayIcon.ShowBalloonTip(4000);
        }
        catch { }
    }

    private const uint NimModify = 0x00000001;
    private const uint NifInfo = 0x00000010;
    private const uint NiifInfo = 0x00000001;
    private const uint NiifNoSound = 0x00000010;

    internal static int NotifyIconDataSize => Marshal.SizeOf<NotifyIconData>();

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NotifyIconData lpData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    private static bool TryShowSilentBalloonTip(WinForms.NotifyIcon trayIcon, string title, string text, uint timeoutMs = 4000)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(WinForms.NotifyIcon);
        var windowObj = (type.GetField("_window", flags) ?? type.GetField("window", flags))?.GetValue(trayIcon);
        var idObj = (type.GetField("_id", flags) ?? type.GetField("id", flags))?.GetValue(trayIcon);
        if (windowObj is not WinForms.NativeWindow nativeWindow || nativeWindow.Handle == IntPtr.Zero || idObj == null)
            return false;

        var safeTitle = title ?? "";
        var safeText = text ?? "";
        var nid = new NotifyIconData
        {
            cbSize = NotifyIconDataSize,
            hWnd = nativeWindow.Handle,
            uID = Convert.ToUInt32(idObj),
            uFlags = NifInfo,
            szTip = "",
            szInfoTitle = safeTitle.Length > 63 ? safeTitle[..63] : safeTitle,
            szInfo = safeText.Length > 255 ? safeText[..255] : safeText,
            uTimeoutOrVersion = timeoutMs,
            dwInfoFlags = NiifInfo | NiifNoSound,
        };
        return Shell_NotifyIcon(NimModify, ref nid);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isExiting)
        {
            CleanupAll();
            base.OnClosing(e);
            return;
        }

        bool proxyActive = _socksProcess != null && !_socksProcess.HasExited;
        switch (ResolveCloseAction(_settings, proxyActive))
        {
            case CloseAction.Prompt:
                e.Cancel = true;
                ChkRememberExitChoice.IsChecked = false;
                ExitWarningOverlay.Visibility = Visibility.Visible;
                return;

            case CloseAction.MinimizeToTray:
                e.Cancel = true;
                MinimizeToTrayWithNotice(proxyActive);
                return;
        }

        CleanupAll();
        base.OnClosing(e);
    }

    private void BtnExitCancel_Click(object sender, RoutedEventArgs e) =>
        ExitWarningOverlay.Visibility = Visibility.Collapsed;

    private void BtnExitMinimize_Click(object sender, RoutedEventArgs e)
    {
        if (ChkRememberExitChoice.IsChecked == true)
        {
            _settings.WarnOnCloseWithProxy = false;
            _settings.MinimizeToTrayWithProxy = true;
            _settings.DefaultExitAction = "minimize";
            SyncTraySettingsUI();
            CoreService.SaveSettings(_settings);
        }
        ExitWarningOverlay.Visibility = Visibility.Collapsed;
        MinimizeToTrayWithNotice(_socksProcess != null && !_socksProcess.HasExited);
    }

    private void BtnExitConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (ChkRememberExitChoice.IsChecked == true)
        {
            _settings.WarnOnCloseWithProxy = false;
            _settings.MinimizeToTrayWithProxy = false;
            _settings.MinimizeToTray = false;
            _settings.DefaultExitAction = "exit";
            SyncTraySettingsUI();
            CoreService.SaveSettings(_settings);
        }
        ExitWarningOverlay.Visibility = Visibility.Collapsed;
        ForceShutdown();
    }

    private void ForceShutdown()
    {
        _isExiting = true;
        CleanupAll();
        System.Windows.Application.Current.Shutdown();
    }

    private void CleanupAll()
    {
        try { _guiDownloadCts?.Cancel(); } catch { }
        if (!_isInitializing)
        {
            SyncAwg31FromUI();
            CoreService.SaveSettings(_settings);
        }
        StopScanProcess();
        StopSocksProcess();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _trayIconHandle?.Dispose();
        _trayIconHandle = null;

        if (!_guiUpdateLaunched &&
            _settings.AutoUpdateGui &&
            _stagedGuiUpdate != null &&
            GuiUpdateService.TryParseVersion(_stagedGuiUpdate.VersionString, out var stagedVer) &&
            stagedVer > _guiCurrentVersion &&
            File.Exists(_stagedGuiUpdate.FilePath) &&
            GuiUpdateService.IsSelfUpdateSupported())
        {
            _guiUpdateLaunched = true;
            try
            {
                GuiUpdateService.LaunchApplyUpdate(
                    Environment.ProcessPath!,
                    _stagedGuiUpdate.FilePath,
                    relaunch: false,
                    allowElevation: false);
            }
            catch { }
        }
    }

    internal static List<string> SplitCliArgs(string? input)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(input)) return result;

        var current = new System.Text.StringBuilder();
        char? quote = null;
        foreach (var ch in input)
        {
            if (quote != null)
            {
                if (ch == quote)
                    quote = null;
                else
                    current.Append(ch);
            }
            else if (ch is '"' or '\'')
            {
                quote = ch;
            }
            else if (char.IsWhiteSpace(ch))
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(ch);
            }
        }
        if (current.Length > 0)
            result.Add(current.ToString());
        return result;
    }
}
