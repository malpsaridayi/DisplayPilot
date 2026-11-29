using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using DisplayPilot.Core;
using DisplayPilot.Integrations;
using DisplayPilot.Windows;
using WinForms = System.Windows.Forms;
using WpfMessageBox = System.Windows.MessageBox;

namespace DisplayPilot.App;

public partial class MainWindow : Window
{
    private readonly DisplayPilotController _controller = new();
    private readonly UiSettingsStore _settingsStore = new();
    private readonly AudioProfileManager _audio = new(new WindowsAudioEndpoints(), new FileAudioDefaultsStore());
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private UiSettings _settings = new();
    private WinForms.NotifyIcon? _tray;
    private System.Drawing.Icon? _brandIcon;
    private HwndSource? _source;
    private bool _hotkeyRegistered;
    private bool _settingsReady;
    private string _bootLayoutText = "";
    private string _lastLoggedProblem = "";
    private IReadOnlyList<string> _bootActiveIds = [];
    private bool _busy;
    private int _page;
    private bool _themeInit;
    private bool _paletteInit;
    private bool _languageInit;
    private bool _exitRequested;
    private bool _selectionDirty;
    private bool _recoveryPending;
    private bool _profileTransitionInFlight;
    private bool _updatingMonitorChecks;
    private readonly System.Collections.ObjectModel.ObservableCollection<MonitorTile> _monitorTiles = new();
    private string _lastAudioMessage = "";
    private UiStatus _currentStatus = UiStatusCatalog.Reading;
    private bool _trayDesktopActive, _trayConsoleActive, _trayConsoleAvailable;
    private TrayPopup? _trayPopup;
    private DateTimeOffset _statusHoldUntil;
    private TopologyCapture? _lastCapture;
    private const int HotkeyId = 0x4450;
    private const int WmHotkey = 0x0312;

    public MainWindow()
    {
        InitializeComponent();
        MonitorTiles.ItemsSource = _monitorTiles;
        // Küçük veya yüksek ölçekli ekranlarda pencere çalışma alanından taşmasın (alt kısım kesilmesin).
        var work = SystemParameters.WorkArea;
        if (Height > work.Height - 16) Height = Math.Max(MinHeight, work.Height - 16);
        if (Width > work.Width - 16) Width = Math.Max(MinWidth, work.Width - 16);
        InitLanguageBox();
        InitThemeRadios();
        InitPaletteBox();
        ThemeManager.Changed += () => Dispatcher.BeginInvoke(new Action(OnThemeChanged));
        SetStatus(UiStatusCatalog.Reading);
        NavigateTo(0);
        Loc.Changed += () => Dispatcher.Invoke(OnLanguageChanged);
        Loaded += LoadedAsync;
        Closing += ClosingToTray;
        Closed += Cleanup;
        _refreshTimer.Tick += (_, _) => { if (!_busy) RefreshDisplays(); };
    }

    public void Open()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        if (!_busy) RefreshDisplays();
    }

    private async void LoadedAsync(object sender, RoutedEventArgs e)
    {
        Loaded -= LoadedAsync;
        try
        {
            await _controller.InitializeAsync();
            // İlk açılışta (kayıtlı ekran yokken) önce ekranlar eşleştirilir.
            if (_controller.NeedsSetup && !await RunSetupAsync(firstRun: true))
            {
                SetStatus(UiStatusCatalog.Warning(Loc.T("st_setup_needed_h"),
                    Loc.T("st_setup_needed_m")), true);
                NavigateTo(2);
            }
            _settings = _settingsStore.Load();
            StartupCheck.IsChecked = _settings.StartWithWindows;
            if (_settings.StartWithWindows)
            {
                // Güncelleme veya taşıma sonrası "Windows ile başlat" kısayolu kaybolmuş/bozulmuş olabilir; sessizce onarılır.
                try { if (UiSettingsStore.EnsureStartup(UpdateService.IsInstalledCopy())) LocalEventLog.Write("startup-repaired", "shortcut recreated"); }
                catch (Exception ex) { LocalEventLog.Write("startup-repair-error", ex.GetType().Name + ": " + ex.Message); }
            }
            RefreshBootSaved();
            HotkeyBox.Text = HotkeyText();
            HomeHotkeyText.Text = HotkeyBox.Text;
            UpdateHotkeyCaps();
            VersionText.Text = Loc.F("version", System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "");
            _settingsReady = true;
            var custom = _controller.Profiles.Where(x => x.Kind == DisplayProfileKind.Custom).ToArray();
            CustomProfiles.ItemsSource = QuickCustomProfiles.ItemsSource = custom;
            if (CustomProfiles.Items.Count > 0) CustomProfiles.SelectedIndex = 0;
            if (QuickCustomProfiles.Items.Count > 0) QuickCustomProfiles.SelectedIndex = 0;
            CreateTray();
            RegisterRecoveryHotkey();
            RefreshDisplays();
            _refreshTimer.Start();
            _ = ApplyRemoteSettingAsync();
            _ = ApplyBootLayoutAtLoginAsync();
            if (UpdateService.TakeCompletedUpdate() is { } updated)
            {
                LocalEventLog.Write("update-complete", updated.ToString(3));
                SetStatus(UiStatusCatalog.Success(Loc.T("update_done_h"), Loc.F("update_done_m", updated)), true);
                if (!IsVisible) Open();
                new UpdateWindow(this, updated).ShowDialog();
            }
        }
        catch (Exception ex)
        {
            SetStatus(UiStatusCatalog.Error(Loc.T("st_serious_h"), Loc.T("err_startup") + ex.Message), true);
            WpfMessageBox.Show(this, ex.Message, Loc.T("err_startup_title"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Ekran eşleştirme penceresini açar; kaydedilirse kimlik ve profilleri günceller ve ekranı yeniler.</summary>
    private async Task<bool> RunSetupAsync(bool firstRun)
    {
        if (_busy) return false;
        try
        {
            if (!IsVisible) Open();
            var capture = _controller.CaptureForSetup();
            var (displays, rows) = _controller.SetupRows(capture);
            if (rows.Count == 0)
            {
                SetStatus(UiStatusCatalog.Warning(Loc.T("st_nodisplay_h"), Loc.T("st_nodisplay_m")), true);
                return false;
            }
            var window = new SetupWindow(this, displays, rows, firstRun);
            if (window.ShowDialog() != true) return false;
            await _controller.CompleteSetupAsync(displays, window.Choices);
            LocalEventLog.Write("setup-saved", $"{window.Choices.Count(x => x.Include)} ekran eşleştirildi.");

            var custom = _controller.Profiles.Where(x => x.Kind == DisplayProfileKind.Custom).ToArray();
            CustomProfiles.ItemsSource = QuickCustomProfiles.ItemsSource = custom;
            if (custom.Length > 0) { CustomProfiles.SelectedIndex = 0; QuickCustomProfiles.SelectedIndex = 0; }
            _selectionDirty = false;
            SetStatus(UiStatusCatalog.Success(Loc.T("st_pairsaved_h"), Loc.T("st_pairsaved_m")), true);
            RefreshDisplays();
            return true;
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("setup-error", ex.GetType().Name + ": " + ex.Message);
            SetStatus(UiStatusCatalog.Error(Loc.T("st_pairerr_h"), Loc.T("err_pair") + ex.Message), true);
            return false;
        }
    }

    private async void Setup_Click(object sender, RoutedEventArgs e) => await RunSetupAsync(firstRun: false);

    private void RefreshDisplays()
    {
        try
        {
            if (_controller.NeedsSetup)
            {
                // Ekranlar eşleştirilmeden hiçbir geçiş yapılamaz.
                DesktopButton.IsEnabled = ConsoleButton.IsEnabled = QuickCustomApplyButton.IsEnabled =
                    MonitorApplyButton.IsEnabled = BootDesktopButton.IsEnabled = SaveCustomButton.IsEnabled = false;
                ModeText.Text = Loc.T("st_setup_needed_short");
                return;
            }
            if (_controller.Profiles.Count == 0) return;
            _lastCapture = _controller.Capture();
            var cards = _controller.Cards(_lastCapture);
            OverviewCardsList.ItemsSource = cards;
            var topology = _controller.TopologyItems(_lastCapture);
            TopologyView.Render(TopologyCanvas, topology);
            TopologyHost.Visibility = topology.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            int active = cards.Count(x => x.IsActive);
            CountText.Text = Loc.F("sum_counts", active, cards.Count);
            var desktop = _controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop);
            // Konsol (TV) ekranı tanımlı değilse Konsol kartı hiç gösterilmez.
            var console = _controller.Profiles.SingleOrDefault(x => x.Kind == DisplayProfileKind.Console);
            ConsoleButton.Visibility = console is null ? Visibility.Collapsed : Visibility.Visible;
            UpdateModeColumns();
            DesktopSubtitle.Text = _controller.DescribeProfileScreens(desktop);
            ConsoleSubtitle.Text = console is null ? "" : _controller.DescribeProfileScreens(console);
            var layout = _controller.MatchesActive(_lastCapture, desktop) ? LayoutMode.MultiScreen :
                console is not null && _controller.MatchesActive(_lastCapture, console) ? LayoutMode.Console : LayoutMode.Custom;
            _layoutMode = layout; _cardsSnapshot = cards; _consoleAvailable = console is not null;
            string mode = ModeName(layout);
            ModeText.Text = mode;
            DesktopButton.Tag = layout == LayoutMode.MultiScreen ? "Active" : null;
            ConsoleButton.Tag = layout == LayoutMode.Console ? "Active" : null;
            QuickCustomApplyButton.Tag = layout == LayoutMode.Custom ? "Active" : null;
            if (DateTimeOffset.UtcNow >= _statusHoldUntil && !_busy)
            {
                if (cards.Any(x => x.Resolution != IdentityResolutionStatus.Resolved))
                    SetStatus(UiStatusCatalog.Warning(Loc.T("st_identity_h"), Loc.T("st_identity_m")));
                else if (console is not null && !cards.Any(x => x.Role == DisplayRole.Console))
                    SetStatus(UiStatusCatalog.Warning(Loc.T("st_target_h"), Loc.T("st_target_m")));
                else
                    SetStatus(UiStatusCatalog.Ready(mode, DateTime.Now));
            }
            DesktopButton.IsEnabled = !_busy && !_controller.MatchesActive(_lastCapture, desktop);
            var boot = _controller.DescribeBootLayout(_lastCapture, cards);
            _bootLayoutText = boot.CanSave ? boot.Text : "";
            _bootActiveIds = boot.ActiveIds;
            BootDesktopButton.IsEnabled = !_busy && boot.CanSave &&
                (!_settings.DesktopOnPowerOn || _controller.MatchesActive(_lastCapture, desktop));
            BootPowerOnCheck.IsEnabled = !_busy;
            BootAvailabilityText.Text = boot.CanSave ? Loc.T("boot_to_save") + boot.Text : boot.Text;
            ConsoleButton.IsEnabled = !_busy && console is not null && !_controller.MatchesActive(_lastCapture, console);
            CustomRenameButton.IsEnabled = CustomDeleteButton.IsEnabled =
                !_busy && CustomProfiles.SelectedItem is DisplayProfile;
            CustomRenameSaveButton.IsEnabled = CustomRenameCancelButton.IsEnabled = CustomRenameBox.IsEnabled = !_busy;
            QuickCustomApplyButton.IsEnabled = !_busy && QuickCustomProfiles.Items.Count > 0;
            SaveCustomButton.IsEnabled = !_busy;
            CustomName.IsEnabled = !_busy;
            CustomProfiles.IsEnabled = QuickCustomProfiles.IsEnabled = !_busy;
            _trayDesktopActive = layout == LayoutMode.MultiScreen;
            _trayConsoleActive = layout == LayoutMode.Console; _trayConsoleAvailable = console is not null;
            CustomEmptyText.Visibility = CustomProfiles.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            QuickCustomEmptyText.Visibility = QuickCustomProfiles.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            SyncMonitorTiles(_controller.MonitorOptions(_lastCapture));
            UpdateMonitorApply();
            RefreshAudioStatus();
            RefreshBootSaved();
        }
        catch (Exception ex)
        {
            SetStatus(UiStatusCatalog.Error(Loc.T("st_serious_h"), Loc.T("err_read") + ex.Message), true);
            DesktopButton.IsEnabled = false;
            ConsoleButton.IsEnabled = false;
            QuickCustomApplyButton.IsEnabled = false;
            MonitorApplyButton.IsEnabled = false;
            BootDesktopButton.IsEnabled = false;
            SaveCustomButton.IsEnabled = false;
        }
    }

    private async Task RunProfileAsync(DisplayProfile profile, bool rememberChoice = true)
    {
        if (_busy) return;
        try
        {
            if (_controller.MatchesActive(_controller.Capture(), profile))
            {
                SetStatus(UiStatusCatalog.Info(Loc.T("st_already_h"), Loc.F("st_already_m", profile.Name)), true);
                return;
            }
        }
        catch { /* The normal preview reports identity and capture errors. */ }
        _busy = true;
        _profileTransitionInFlight = true;
        bool applied = false;
        DisableActions();
        SetStatus(UiStatusCatalog.Previewing(profile.Name));
        await Task.Yield();
        try
        {
            var preview = _controller.Preview(profile);
            LocalEventLog.Write("profile-preview", profile.Kind + ": " + preview.Outcome);
            if (preview.Outcome != DisplayTransitionOutcome.PreviewValid)
            {
                SetStatus(UiStatusCatalog.PreviewRejected(preview.Message), true);
                return;
            }
            SetStatus(UiStatusCatalog.Applying(profile.Name));
            await Task.Yield();
            AudioDefaults? previousAudio = null;
            if (profile.Kind == DisplayProfileKind.Console)
            {
                try { previousAudio = _audio.CaptureBeforeConsole(); }
                catch { /* Display transition remains available when audio discovery fails. */ }
            }
            var result = await _controller.SwitchAsync(profile);
            applied = result.Outcome == DisplayTransitionOutcome.AppliedConfirmed;
            LocalEventLog.Write("profile-result", profile.Kind + ": " + result.Outcome + ": " + result.Message);
            if (result.Outcome == DisplayTransitionOutcome.AppliedConfirmed) _selectionDirty = false;
            UiStatus outcomeStatus = UiStatusCatalog.TransitionResult(profile.Name, result);
            if (result.Outcome == DisplayTransitionOutcome.AppliedConfirmed &&
                profile.Kind is DisplayProfileKind.Console or DisplayProfileKind.Desktop)
            {
                try
                {
                    AudioActionResult audio = profile.Kind == DisplayProfileKind.Console
                        ? _audio.ApplyConsole(previousAudio, _controller.ConsoleFriendlyName()) : _audio.ApplyDesktop();
                    _lastAudioMessage = audio.Message;
                    LocalEventLog.Write("audio-result", profile.Kind + ": " + (audio.Success ? "ok" : "failed") + ": " + audio.Message);
                    outcomeStatus = UiStatusCatalog.WithAudio(outcomeStatus, audio.Success, audio.Message);
                }
                catch (Exception ex)
                {
                    LocalEventLog.Write("audio-error", ex.GetType().Name + ": " + ex.Message);
                    _lastAudioMessage = Loc.T("err_audio_op") + ex.Message;
                    outcomeStatus = UiStatusCatalog.WithAudio(outcomeStatus, false, _lastAudioMessage);
                }
            }
            SetStatus(outcomeStatus, true);
            ShowTrayNotification(result.Outcome == DisplayTransitionOutcome.AppliedConfirmed
                ? outcomeStatus.Kind == UiStatusKind.Partial ? Loc.T("tray_audio_warn") : Loc.T("tray_activated") : result.Outcome == DisplayTransitionOutcome.RolledBack
                    ? Loc.T("tray_restored") : Loc.T("tray_notdone"),
                result.Outcome == DisplayTransitionOutcome.RecoveryFailed
                    ? WinForms.ToolTipIcon.Error : result.Outcome == DisplayTransitionOutcome.AppliedConfirmed
                        ? WinForms.ToolTipIcon.Info : WinForms.ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("profile-error", ex.GetType().Name + ": " + ex.Message);
            SetStatus(UiStatusCatalog.Error(Loc.T("st_serious_h"), Loc.T("err_switch") + ex.Message), true);
            ShowTrayNotification(Loc.T("tray_switch_err"), WinForms.ToolTipIcon.Error);
        }
        finally
        {
            _busy = false;
            _profileTransitionInFlight = false;
            RefreshDisplays();
            if (applied && rememberChoice)
            {
                if (_lastCapture is not null && SafeMatchesCapture(_lastCapture, profile) && _bootLayoutText.Length > 0)
                    RememberBootChoice(profile, _bootLayoutText);
                else LocalEventLog.Write("boot-choice-skip", "Confirmed profile could not be read back for startup settings.");
            }
            bool restore = _recoveryPending && applied;
            _recoveryPending = false;
            if (restore)
            {
                _ = RestorePreviousAsync();
            }
        }
    }

    private async Task RestorePreviousAsync()
    {
        if (_busy) return;
        _busy = true;
        bool restored = false;
        DisableActions();
        SetStatus(UiStatusCatalog.Recovering);
        try
        {
            var before = _controller.Capture();
            bool tvWasActive = _controller.IsConsoleActive(before);
            var result = await _controller.RestorePreviousAsync();
            restored = result.Outcome == DisplayTransitionOutcome.AppliedConfirmed;
            LocalEventLog.Write("hotkey-recovery", result.Outcome + ": " + result.Message);
            UiStatus recoveryStatus = UiStatusCatalog.RecoveryResult(result);
            if (result.Outcome == DisplayTransitionOutcome.AppliedConfirmed)
            {
                try
                {
                    var after = _controller.Capture();
                    bool tvIsActive = _controller.IsConsoleActive(after);
                    if (tvWasActive && !tvIsActive)
                        _lastAudioMessage = _audio.ApplyDesktop().Message;
                    else if (!tvWasActive && tvIsActive)
                        _lastAudioMessage = _audio.ApplyConsole(_audio.CaptureBeforeConsole(), _controller.ConsoleFriendlyName()).Message;
                }
                catch (Exception ex)
                {
                    LocalEventLog.Write("hotkey-audio-error", ex.GetType().Name + ": " + ex.Message);
                    _lastAudioMessage = Loc.T("err_audio_set") + ex.Message;
                    recoveryStatus = UiStatusCatalog.WithAudio(recoveryStatus, false, _lastAudioMessage);
                }
            }
            SetStatus(recoveryStatus, true);
            ShowTrayNotification(result.Outcome == DisplayTransitionOutcome.AppliedConfirmed
                ? Loc.T("tray_restored") : Loc.T("tray_rec_notdone"),
                result.Outcome == DisplayTransitionOutcome.RecoveryFailed
                    ? WinForms.ToolTipIcon.Error : WinForms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("hotkey-recovery-error", ex.GetType().Name + ": " + ex.Message);
            SetStatus(UiStatusCatalog.Error(Loc.T("st_serious_h"), Loc.T("err_recovery") + ex.Message), true);
            ShowTrayNotification(Loc.T("tray_rec_err"), WinForms.ToolTipIcon.Error);
        }
        finally
        {
            _busy = false;
            RefreshDisplays();
            if (restored) RememberCurrentBootLayout();
        }
    }

    private async void BootDesktop_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_bootLayoutText.Length == 0) return;
        bool currentIsDesktop;
        try
        {
            currentIsDesktop = _controller.MatchesActive(_controller.Capture(),
                _controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop));
        }
        catch (Exception ex)
        {
            SetStatus(UiStatusCatalog.Error(Loc.T("st_serious_h"), ex.Message), true);
            return;
        }
        if (_settings.DesktopOnPowerOn && !currentIsDesktop)
        {
            SetStatus(UiStatusCatalog.Warning(Loc.T("boot_poweron"),
                Loc.T("boot_poweron_need_desktop")), true);
            return;
        }
        string layout = _bootLayoutText;
        var activeIds = _bootActiveIds;
        string message = Loc.F("boot_dlg_l1", layout) + "\n" +
            Loc.T("boot_dlg_l2") + "\n" +
            Loc.T("boot_dlg_l3") + "\n" +
            Loc.T("boot_dlg_l4");
        if (_controller.ContainsRole(activeIds, DisplayRole.Console))
            message += "\n!" + Loc.T("boot_dlg_warn");
        if (new DecisionWindow(this, Loc.T("boot_dlg_title"),
            Loc.T("boot_dlg_heading"), message, Loc.T("boot_dlg_action"),
            _lastCapture is null ? null : _controller.DialogScreens(_lastCapture, activeIds)).ShowDialog() != true)
            return;
        DisplayProfile? bootProfile = _lastCapture is null ? null : ProfileForCurrentBootLayout(_lastCapture);
        _busy = true;
        DisableActions();
        SetStatus(UiStatusCatalog.BootSaving);
        try
        {
            var result = await _controller.SaveCurrentBootLayoutAsync();
            LocalEventLog.Write("boot-layout-result", result.Outcome + ": " + result.Message);
            if (result.Outcome == DisplayTransitionOutcome.AppliedConfirmed)
                RememberBootChoice(bootProfile, layout);
            SetStatus(UiStatusCatalog.BootResult(result, layout), true);
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("boot-layout-error", ex.GetType().Name + ": " + ex.Message);
            SetStatus(UiStatusCatalog.Error(Loc.T("st_serious_h"), Loc.T("err_boot") + ex.Message), true);
        }
        finally
        {
            _busy = false;
            RefreshDisplays();
        }
    }

    // Dar pencerede ekran tablosu bağlantı ve koordinat sütunlarını bırakıp sığan kısa bir yerleşime geçer.
    private void OverviewList_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < 640;
        var template = (DataTemplate)FindResource(compact ? "OverviewScreenCompactTemplate" : "OverviewScreenTemplate");
        if (!ReferenceEquals(OverviewCardsList.ItemTemplate, template)) OverviewCardsList.ItemTemplate = template;
        OverviewHeaderWide.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        OverviewHeaderCompact.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
    }

    // Geniş pencerede üç sütun, dar pencerede tek sütun: içerik her zaman çerçevenin sağ kenarına kadar dolar.
    private void ResponsiveGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.UniformGrid grid) return;
        bool isModes = ReferenceEquals(grid, ModeGrid);
        double threshold = isModes ? 700 : 620;
        bool wide = e.NewSize.Width >= threshold;
        if (isModes) { UpdateModeColumns(); return; }
        grid.Columns = wide ? 3 : 1;
        // Bilgi şeridi: geniş pencerede çerçeve üç eşit parçadır, parçaların içeriği ortalanır ve aralarında kısa
        // ayırıcı görünür; dar pencerede tek sütun, ayırıcısız, sola yaslı ve kenarlardan içeride.
        SummaryCard.Padding = wide ? new Thickness(0, 14, 0, 14) : new Thickness(18, 10, 18, 10);
        grid.Margin = wide ? new Thickness(-1, 0, -11, 0) : new Thickness(0);
        for (int i = 0; i < grid.Children.Count; i++)
        {
            if (grid.Children[i] is not System.Windows.Controls.Grid cell) continue;
            cell.Margin = wide ? new Thickness(0, 0, 10, 0) : new Thickness(0, 6, 0, 6);
            foreach (var part in cell.Children)
            {
                if (part is System.Windows.Shapes.Rectangle divider)
                    divider.Visibility = wide && i < 2 ? Visibility.Visible : Visibility.Collapsed;
                else if (part is System.Windows.Controls.Viewbox box)
                    box.HorizontalAlignment = wide ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;
            }
        }
    }
    private void Identify_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var targets = _controller.IdentifyTargets(_controller.Capture());
            int shown = IdentifyOverlay.Show(targets);
            if (shown == 0)
                SetStatus(UiStatusCatalog.Warning(Loc.T("st_identify_fail_h"), Loc.T("st_identify_fail_m")), true);
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("identify-error", ex.GetType().Name + ": " + ex.Message);
            SetStatus(UiStatusCatalog.Error(Loc.T("st_identify_err_h"), Loc.T("err_identify") + ex.Message), true);
        }
    }

    private void RefreshAudioStatus()
    {
        try
        {
            var endpoints = new WindowsAudioEndpoints();
            string? id = endpoints.GetDefault(AudioRole.Multimedia);
            string name = endpoints.ActiveOutputs().FirstOrDefault(x => x.Id == id)?.Name ?? Loc.T("audio_unknown");
            AudioStatusText.Text = name;
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("audio-status-error", ex.GetType().Name + ": " + ex.Message);
            AudioStatusText.Text = Loc.T("audio_unreadable");
        }
    }

    private enum LayoutMode { MultiScreen, Console, Custom }

    private static string ModeName(LayoutMode mode) => mode switch
    {
        LayoutMode.MultiScreen => Loc.T("mode_multi"),
        LayoutMode.Console => Loc.T("mode_console"),
        _ => Loc.T("mode_custom_other")
    };

    /// <summary>Monitör Seçimi kartlarını kayıtlı monitör kimliklerinden kurar ve etkin ekranlarla eşitler.</summary>
    private void SyncMonitorTiles(IReadOnlyList<MonitorOption> options)
    {
        bool sameShape = _monitorTiles.Count == options.Count &&
            _monitorTiles.Select(x => x.ScreenId).SequenceEqual(options.Select(x => x.ScreenId));
        _updatingMonitorChecks = true;
        try
        {
            if (!sameShape)
            {
                foreach (var old in _monitorTiles) old.SelectionChanged -= OnTileSelectionChanged;
                _monitorTiles.Clear();
                foreach (var option in options)
                {
                    var tile = new MonitorTile(option.ScreenId, option.Name);
                    tile.SelectionChanged += OnTileSelectionChanged;
                    _monitorTiles.Add(tile);
                }
                _selectionDirty = false;
            }
            for (int i = 0; i < options.Count; i++)
            {
                var tile = _monitorTiles[i];
                tile.Model = options[i].Model;
                tile.Uid = options[i].Uid;
                tile.ScreenWidth = Math.Round(options[i].Aspect * 74);
                // Kullanıcı seçimi henüz değiştirmediyse kartlar gerçekte açık olan ekranları gösterir.
                if (!_selectionDirty || !sameShape) tile.IsSelected = options[i].IsActive;
            }
        }
        finally { _updatingMonitorChecks = false; }
    }

    private void OnTileSelectionChanged(MonitorTile tile)
    {
        if (!_settingsReady || _updatingMonitorChecks) return;
        _selectionDirty = true;
        UpdateMonitorApply();
    }

    // Geniş pencerede görünen kart sayısı kadar sütun, dar pencerede tek sütun.
    private void UpdateModeColumns()
    {
        int visible = ModeGrid.Children.OfType<UIElement>().Count(c => c.Visibility != Visibility.Collapsed);
        ModeGrid.Columns = ModeGrid.ActualWidth >= 700 ? Math.Max(1, visible) : 1;
    }

    private void UpdateMonitorApply()
    {
        if (MonitorApplyButton is null) return;
        bool hasSelection = _monitorTiles.Any(x => x.IsSelected);
        bool monitorMode = _lastCapture is not null &&
            _controller.IsMonitorActive(_lastCapture) && !_controller.IsConsoleActive(_lastCapture);
        MonitorApplyButton.IsEnabled = !_busy && monitorMode && hasSelection;
        MonitorSelectionMessage.Tag = !monitorMode ? "Warning" : !hasSelection ? "Error" : "Info";
        MonitorSelectionMessage.Text = !monitorMode ? Loc.T("msel_console") :
            !hasSelection ? Loc.T("msel_atleast") : "";
    }

    private async void MonitorApply_Click(object sender, RoutedEventArgs e)
    {
        if (!MonitorApplyButton.IsEnabled) return;
        var ids = _monitorTiles.Where(x => x.IsSelected).Select(x => x.ScreenId).ToList();
        if (ids.Count == 0) { SetStatus(UiStatusCatalog.Warning(Loc.T("st_nomonitor_h"), Loc.T("msel_atleast")), true); return; }
        // Mevcut birincil ekran seçiliyse korunur; değilse seçilenlerden ilki birincil olur.
        string? currentPrimary = _lastCapture is null ? null
            : _controller.Cards(_lastCapture).FirstOrDefault(x => x.IsPrimary)?.ScreenId;
        string primary = currentPrimary is not null && ids.Contains(currentPrimary) ? currentPrimary : ids[0];
        await RunProfileAsync(new DisplayProfile(Loc.T("msel_profile_name"), DisplayProfileKind.MonitorSelection,
            ids, primary));
    }

    private async void Desktop_Click(object sender, RoutedEventArgs e) =>
        await RunProfileAsync(_controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop));
    private async void Console_Click(object sender, RoutedEventArgs e) =>
        await RunProfileAsync(_controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Console));
    private void CustomSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        CustomRenameButton.IsEnabled = CustomDeleteButton.IsEnabled =
            !_busy && CustomProfiles.SelectedItem is DisplayProfile;

    private void ReloadCustomProfiles(DisplayProfile? select = null)
    {
        var custom = _controller.Profiles.Where(x => x.Kind == DisplayProfileKind.Custom).ToArray();
        CustomProfiles.ItemsSource = QuickCustomProfiles.ItemsSource = custom;
        var pick = select is null ? null : custom.FirstOrDefault(x => x.Name == select.Name);
        if (custom.Length > 0)
        {
            CustomProfiles.SelectedItem = pick ?? custom[0];
            QuickCustomProfiles.SelectedItem = pick ?? custom[0];
        }
    }

    private async void CustomDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || CustomProfiles.SelectedItem is not DisplayProfile profile) return;
        string message = Loc.F("del_l1", profile.Name) + "\n" +
            Loc.T("del_l2") + "\n" +
            "!" + Loc.T("del_warn");
        if (new DecisionWindow(this, Loc.T("del_title"), Loc.T("del_heading"), message, Loc.T("del_title"),
                _lastCapture is null ? null : _controller.DialogScreens(_lastCapture, profile.ActiveScreenIds),
                danger: true).ShowDialog() != true) return;
        _busy = true; DisableActions();
        try
        {
            await _controller.DeleteCustomAsync(profile);
            if (_settings.BootProfileId?.Equals("custom:" + profile.Name, StringComparison.OrdinalIgnoreCase) == true)
            {
                _settings.BootProfileId = null;
                try { _settingsStore.Save(_settings); }
                catch (Exception ex) { LocalEventLog.Write("boot-choice-delete-error", ex.GetType().Name + ": " + ex.Message); }
                RefreshBootSaved();
            }
            ReloadCustomProfiles();
            CustomNameMessage.Tag = "Success"; CustomNameMessage.Text = Loc.T("prof_deleted_msg");
            SetStatus(UiStatusCatalog.Success(Loc.T("st_deleted_h"), Loc.F("st_deleted_m", profile.Name)), true);
        }
        catch (Exception ex)
        {
            CustomNameMessage.Tag = "Error"; CustomNameMessage.Text = ex.Message;
            SetStatus(UiStatusCatalog.Error(Loc.T("st_delete_fail_h"), ex.Message), true);
        }
        finally { _busy = false; RefreshDisplays(); }
    }

    private void SetRenameMode(bool on)
    {
        CustomProfiles.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        CustomRenameBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        CustomRenameButton.Visibility = CustomDeleteButton.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        CustomRenameSaveButton.Visibility = CustomRenameCancelButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on)
        {
            CustomRenameBox.Text = (CustomProfiles.SelectedItem as DisplayProfile)?.Name ?? "";
            CustomRenameBox.Focus();
            CustomRenameBox.SelectAll();
        }
    }

    private void CustomRename_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || CustomProfiles.SelectedItem is not DisplayProfile) return;
        SetRenameMode(true);
    }

    private void CustomRenameCancel_Click(object sender, RoutedEventArgs e) => SetRenameMode(false);

    private void CustomRenameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; CustomRenameSave_Click(sender, e); }
        else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; SetRenameMode(false); }
    }

    private async void CustomRenameSave_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || CustomProfiles.SelectedItem is not DisplayProfile profile) return;
        string newName = CustomRenameBox.Text.Trim();
        if (newName.Equals(profile.Name, StringComparison.Ordinal)) { SetRenameMode(false); return; }
        _busy = true; DisableActions();
        try
        {
            var renamed = await _controller.RenameCustomAsync(profile, newName);
            if (_settings.BootProfileId?.Equals("custom:" + profile.Name, StringComparison.OrdinalIgnoreCase) == true)
            {
                _settings.BootProfileId = "custom:" + renamed.Name;
                _settings.BootLayoutText = _settings.BootLayoutText?.Replace(profile.Name, renamed.Name,
                    StringComparison.OrdinalIgnoreCase);
                try { _settingsStore.Save(_settings); }
                catch (Exception ex) { LocalEventLog.Write("boot-choice-rename-error", ex.GetType().Name + ": " + ex.Message); }
                RefreshBootSaved();
            }
            ReloadCustomProfiles(renamed);
            SetRenameMode(false);
            SetStatus(UiStatusCatalog.Success(Loc.T("st_renamed_h"), $"'{profile.Name}' → '{renamed.Name}'"), true);
        }
        catch (Exception ex)
        {
            SetStatus(UiStatusCatalog.Warning(Loc.T("st_rename_fail_h"), ex.Message), true);
            CustomRenameBox.Focus();
        }
        finally { _busy = false; RefreshDisplays(); }
    }
    private void QuickCustomSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        QuickCustomApplyButton.IsEnabled = !_busy && QuickCustomProfiles.Items.Count > 0;

    private async void QuickCustomApply_Click(object sender, RoutedEventArgs e)
    {
        if (QuickCustomProfiles.SelectedItem is DisplayProfile profile) await RunProfileAsync(profile);
    }

    private async void SaveCustom_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        string proposedName = CustomName.Text.Trim();
        if (proposedName.Length == 0)
        {
            CustomNameMessage.Tag = "Error";
            CustomNameMessage.Text = Loc.T("prof_empty_name");
            SetStatus(UiStatusCatalog.Warning(Loc.T("st_badname_h"), CustomNameMessage.Text), true);
            CustomName.Focus();
            return;
        }
        if (_controller.Profiles.Any(x => x.Name.Equals(proposedName, StringComparison.CurrentCultureIgnoreCase)))
        {
            CustomNameMessage.Tag = "Error";
            CustomNameMessage.Text = Loc.T("prof_dup_name");
            SetStatus(UiStatusCatalog.Warning(Loc.T("st_dupname_h"), CustomNameMessage.Text), true);
            CustomName.Focus();
            return;
        }
        _busy = true;
        DisableActions();
        try
        {
            var profile = await _controller.SaveCustomAsync(proposedName);
            var custom = _controller.Profiles.Where(x => x.Kind == DisplayProfileKind.Custom).ToArray();
            CustomProfiles.ItemsSource = QuickCustomProfiles.ItemsSource = custom;
            CustomProfiles.SelectedItem = profile;
            QuickCustomProfiles.SelectedItem = profile;
            CustomNameMessage.Tag = "Success";
            CustomNameMessage.Text = Loc.T("prof_saved_msg");
            SetStatus(UiStatusCatalog.Success(Loc.T("st_profsaved_h"), Loc.F("st_profsaved_m", profile.Name)), true);
        }
        catch (Exception ex)
        {
            CustomNameMessage.Tag = "Error";
            CustomNameMessage.Text = ex.Message;
            SetStatus(UiStatusCatalog.Error(Loc.T("st_profsave_fail_h"), ex.Message), true);
        }
        finally { _busy = false; RefreshDisplays(); }
    }

    /// <summary>Hata, uyarı, kısmi sonuç ve geri alma durumlarını otomatik olarak yerel günlüğe yazar.</summary>
    private void LogProblem(UiStatus status)
    {
        if (status.Kind is not (UiStatusKind.Error or UiStatusKind.Warning or UiStatusKind.Partial or UiStatusKind.Recovery))
            return;
        string entry = status.Heading + ": " + status.Message;
        if (entry == _lastLoggedProblem) return; // 5 sn'lik okuma aynı uyarıyı tekrar tekrar yazmasın.
        _lastLoggedProblem = entry;
        LocalEventLog.Write("status-" + status.Kind.ToString().ToLowerInvariant(), entry);
    }

    private void SetStatus(UiStatus status, bool hold = false)
    {
        _currentStatus = status;
        LogProblem(status);
        string colorKey = status.Kind switch
        {
            UiStatusKind.Error => "Danger",
            UiStatusKind.Warning or UiStatusKind.Partial or UiStatusKind.Recovery => "Warning",
            _ => "Accent"
        };
        var color = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources[colorKey];
        StatusAccent.Background = color;
        StatusKindText.Foreground = color;
        StatusKindText.Text = status.Heading;
        StatusText.Text = status.Message;
        BusyBar.Visibility = status.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        // Boştayken (yalnızca bilgi) çubuk gizlenir; sonuçlar, uyarılar ve hatalar görünür kalır.
        StatusPanel.Visibility = status.Kind == UiStatusKind.Info ? Visibility.Collapsed : Visibility.Visible;
        StatusTimeText.Text = DateTime.Now.ToString("HH:mm");
        if (hold) _statusHoldUntil = DateTimeOffset.UtcNow.AddSeconds(15);
    }

    private void DisableActions()
    {
        DesktopButton.IsEnabled = ConsoleButton.IsEnabled =
            QuickCustomApplyButton.IsEnabled = MonitorApplyButton.IsEnabled = BootDesktopButton.IsEnabled =
            SaveCustomButton.IsEnabled = CustomRenameButton.IsEnabled = CustomDeleteButton.IsEnabled =
            CustomRenameSaveButton.IsEnabled = CustomRenameCancelButton.IsEnabled = false;
        BootPowerOnCheck.IsEnabled = BootAutoCheck.IsEnabled = false;
        CustomName.IsEnabled = CustomProfiles.IsEnabled = QuickCustomProfiles.IsEnabled = false;
    }

    private void NavigateTo(int page)
    {
        _page = page;
        HomePage.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
        ProfilesPage.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
        HomeNavButton.Tag = page == 0 ? "Active" : null;
        ProfilesNavButton.Tag = page == 1 ? "Active" : null;
        SettingsNavButton.Tag = page == 2 ? "Active" : null;
        PageTitleText.Text = page switch { 1 => Loc.T("nav_profiles"), 2 => Loc.T("nav_settings"), _ => Loc.T("nav_home") };
        PageSubtitleText.Text = page switch { 1 => Loc.T("sub_profiles"), 2 => Loc.T("sub_settings"), _ => Loc.T("sub_home") };
    }

    private sealed record LanguageItem(string Code, string Name)
    {
        public override string ToString() => Name; // erişilebilirlik: liste öğesinin adı dilin kendi adı olsun
    }

    private void InitLanguageBox()
    {
        _languageInit = true;
        var items = Loc.Languages.Select(x => new LanguageItem(x.Code, x.NativeName)).ToArray();
        LanguageBox.ItemsSource = items;
        LanguageBox.SelectedItem = items.FirstOrDefault(x => x.Code == Loc.Current);
        _languageInit = false;
    }

    private void Language_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_languageInit || LanguageBox.SelectedItem is not LanguageItem item || item.Code == Loc.Current) return;
        if (!_settingsReady)
        {
            // Ayarlar henüz yüklenmedi; kaydedilmemiş ayarları ezmemek için seçimi geri al.
            _languageInit = true; InitLanguageBox(); return;
        }
        try
        {
            _settings.Language = item.Code;
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) { LocalEventLog.Write("language-save-error", ex.GetType().Name + ": " + ex.Message); }
        Loc.Set(item.Code);
    }

    /// <summary>Dil değişince kodla kurulan metinleri (başlıklar, sürüm, tepsi menüsü, ekran listesi) yeniler.</summary>
    private void OnLanguageChanged()
    {
        LocSource.Instance.Refresh();
        InitPaletteBox();
        if (_settingsReady)
        {
            VersionText.Text = Loc.F("version", System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "");
            RefreshBootSaved();
        }
        NavigateTo(_page);
        _statusHoldUntil = default;
        _currentStatus = UiStatusCatalog.Reading;
        SetStatus(_currentStatus);
        if (!_busy && _settingsReady) RefreshDisplays();
    }

    private void InitThemeRadios()
    {
        _themeInit = true;
        ThemeSystemRadio.IsChecked = ThemeManager.Mode == AppTheme.System;
        ThemeLightRadio.IsChecked = ThemeManager.Mode == AppTheme.Light;
        ThemeDarkRadio.IsChecked = ThemeManager.Mode == AppTheme.Dark;
        _themeInit = false;
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_themeInit || sender is not System.Windows.Controls.RadioButton { Tag: string tag }) return;
        var mode = ThemeManager.Parse(tag);
        if (mode == ThemeManager.Mode) return;
        if (!_settingsReady) { InitThemeRadios(); return; } // ayarlar yüklenmeden kaydetmek mevcut ayarları ezerdi
        try
        {
            _settings.Theme = ThemeManager.ToText(mode);
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) { LocalEventLog.Write("theme-save-error", ex.GetType().Name + ": " + ex.Message); }
        ThemeManager.Apply(mode);
    }

    /// <summary>Tema değişince pencere başlık çubuklarını ve tepsi menüsünü yeni renklere uyarlar.</summary>
    private sealed record PaletteItem(string Code, string Name, System.Windows.Media.Brush Swatch)
    {
        public override string ToString() => Name;
    }

    private void InitPaletteBox()
    {
        _paletteInit = true;
        var items = ThemeManager.Palettes.Select(p =>
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(
                ThemeManager.IsDark ? p.DarkAccent : p.LightAccent);
            return new PaletteItem(p.Code, Loc.T(p.NameKey), new System.Windows.Media.SolidColorBrush(color));
        }).ToArray();
        PaletteBox.ItemsSource = items;
        PaletteBox.SelectedItem = items.First(x => x.Code == ThemeManager.CurrentPalette.Code);
        _paletteInit = false;
    }

    private void Palette_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_paletteInit || PaletteBox.SelectedItem is not PaletteItem item || item.Code == ThemeManager.CurrentPalette.Code) return;
        if (!_settingsReady) { InitPaletteBox(); return; }
        try
        {
            _settings.Palette = item.Code;
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) { LocalEventLog.Write("palette-save-error", ex.GetType().Name + ": " + ex.Message); }
        ThemeManager.SetPalette(item.Code);
    }

    private void OnThemeChanged()
    {
        WindowChromeTheme.ApplyToAll();
        InitPaletteBox();
    }

    private void HomeNav_Click(object sender, RoutedEventArgs e) => NavigateTo(0);
    private void ProfilesNav_Click(object sender, RoutedEventArgs e) => NavigateTo(1);
    private void SettingsNav_Click(object sender, RoutedEventArgs e) => NavigateTo(2);

    private void ShowTrayNotification(string title, WinForms.ToolTipIcon kind)
    {
        if (_tray is null) return;
        string message = _currentStatus.Message;
        if (message.Length > 220) message = message[..217] + "…";
        _tray.ShowBalloonTip(4000, title, message, kind);
    }

    private System.Drawing.Icon LoadBrandIcon()
    {
        using var stream = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/DisplayPilot.App;component/Assets/DisplayPilot.ico"))?.Stream;
        _brandIcon = stream is null ? null : new System.Drawing.Icon(stream);
        return _brandIcon ?? System.Drawing.SystemIcons.Application;
    }

    private void CreateTray()
    {
        _tray = new WinForms.NotifyIcon
        {
            Icon = LoadBrandIcon(),
            Text = "DisplayPilot",
            Visible = true
        };
        _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(Open));
        _tray.MouseUp += (_, e) =>
        {
            if (e.Button != WinForms.MouseButtons.Right) return;
            var position = WinForms.Cursor.Position;
            Dispatcher.BeginInvoke(new Action(() => ShowTrayPopup(position)));
        };
    }

    /// <summary>Tepsi simgesine sağ tıklanınca uygulamanın kendi temalı açılır kartını gösterir.</summary>
    private void ShowTrayPopup(System.Drawing.Point position)
    {
        _trayPopup?.Close();
        var popup = new TrayPopup(_trayDesktopActive, _trayConsoleActive, _trayConsoleAvailable, _busy,
            _settings.DesktopOnPowerOn,
            show: Open,
            desktop: () => _ = RunProfileAsync(_controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop)),
            console: () => { Open(); _ = RunProfileAsync(_controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Console)); },
            shutdownDesktop: () => _ = ShutdownWithDesktopAsync(),
            exit: ExitApplication);
        popup.Closed += (_, _) => { if (ReferenceEquals(_trayPopup, popup)) _trayPopup = null; };
        _trayPopup = popup;
        popup.ShowNear(position);
    }
    private void ClosingToTray(object? sender, CancelEventArgs e)
    {
        if (_exitRequested) return;
        e.Cancel = true;
        Hide();
    }

    private void ExitApplication()
    {
        _exitRequested = true;
        System.Windows.Application.Current.Shutdown();
    }

    private void Cleanup(object? sender, EventArgs e)
    {
        _refreshTimer.Stop();
        if (_hotkeyRegistered && _source is not null)
            UnregisterHotKey(_source.Handle, HotkeyId);
        _source?.RemoveHook(HotkeyHook);
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        _brandIcon?.Dispose();
        try { _remote?.DisposeAsync().AsTask().Wait(2000); } catch { /* kapanışta önemsiz */ }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowChromeTheme.Apply(this);
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source?.AddHook(HotkeyHook);
        if (_settingsReady) RegisterRecoveryHotkey();
    }

    private IntPtr HotkeyHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            if (_busy)
            {
                if (_profileTransitionInFlight) _recoveryPending = true;
            }
            else _ = RestorePreviousAsync();
        }
        return IntPtr.Zero;
    }

    private bool RegisterRecoveryHotkey()
    {
        if (_source is null) return false;
        if (_hotkeyRegistered) UnregisterHotKey(_source.Handle, HotkeyId);
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey((Key)_settings.HotkeyKey);
        _hotkeyRegistered = RegisterHotKey(_source.Handle, HotkeyId,
            (uint)_settings.HotkeyModifiers | 0x4000, virtualKey);
        if (!_hotkeyRegistered) SetStatus(UiStatusCatalog.Warning(Loc.T("st_hotkey_conflict_h"), Loc.T("st_hotkey_conflict_m")), true);
        return _hotkeyRegistered;
    }

    private string HotkeyText()
    {
        var modifiers = (ModifierKeys)_settings.HotkeyModifiers;
        return $"{(modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "")}" +
               $"{(modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "")}" +
               $"{(modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "")}" +
               $"{(Key)_settings.HotkeyKey}";
    }

    private void Hotkey_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (key < Key.F1 || key > Key.F12 ||
            !modifiers.HasFlag(ModifierKeys.Control) || !modifiers.HasFlag(ModifierKeys.Alt))
        {
            SetStatus(UiStatusCatalog.Warning(Loc.T("st_hotkey_bad_h"), Loc.T("st_hotkey_bad_m")), true);
            return;
        }
        int oldKey = _settings.HotkeyKey, oldModifiers = _settings.HotkeyModifiers;
        _settings.HotkeyKey = (int)key;
        _settings.HotkeyModifiers = (int)modifiers;
        if (!RegisterRecoveryHotkey())
        {
            _settings.HotkeyKey = oldKey;
            _settings.HotkeyModifiers = oldModifiers;
            RegisterRecoveryHotkey();
            return;
        }
        _settingsStore.Save(_settings);
        HotkeyBox.Text = HotkeyText();
        HomeHotkeyText.Text = HotkeyBox.Text;
        SetStatus(UiStatusCatalog.Success(Loc.T("st_hotkey_saved_h"), Loc.T("st_hotkey_saved_m") + HotkeyBox.Text), true);
        UpdateHotkeyCaps();
        HotkeyBox.Visibility = Visibility.Collapsed;
        ChangeHotkeyButton.Focus();
    }

    private void UpdateHotkeyCaps() => HotkeyKeyCaps.ItemsSource = HotkeyText().Split('+');

    private void ChangeHotkey_Click(object sender, RoutedEventArgs e)
    {
        HotkeyBox.Text = Loc.T("rec_press_new");
        HotkeyBox.Visibility = Visibility.Visible;
        HotkeyBox.Focus();
    }

    private void HotkeyBox_LostFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        HotkeyBox.Text = HotkeyText();
        HotkeyBox.Visibility = Visibility.Collapsed;
    }

    private void StartupChanged(object sender, RoutedEventArgs e)
    {
        if (!_settingsReady) return;
        try
        {
            bool enabled = StartupCheck.IsChecked == true;
            UiSettingsStore.SetStartup(enabled);
            _settings.StartWithWindows = enabled;
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) { SetStatus(UiStatusCatalog.Error(Loc.T("st_setting_fail_h"), Loc.T("err_startup_setting") + ex.Message), true); }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}

