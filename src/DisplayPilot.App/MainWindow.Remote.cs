using System.IO;
using System.Windows;
using DisplayPilot.Core;
using DisplayPilot.Remote;
using DisplayPilot.Windows;

namespace DisplayPilot.App;

public partial class MainWindow
{
    private RemoteService? _remote;
    private LayoutMode _layoutMode = LayoutMode.Custom;
    private IReadOnlyList<DisplayCard> _cardsSnapshot = [];
    private bool _consoleAvailable;
    private bool _remoteUiInit;

    internal sealed record RemoteDeviceItem(string Id, string Name, string LastSeen);

    private static string DataDirectory => Environment.GetEnvironmentVariable("DISPLAYPILOT_DATA_DIR") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayPilot");

    /// <summary>Telefona gösterilecek durum: masaüstündeki genel bakışın özeti.</summary>
    internal RemoteState BuildRemoteState(string? language = null)
    {
        using var scope = Loc.Use(language); // düzen adları ve özetler telefonun diliyle üretilir
        var profiles = new List<RemoteProfile>();
        if (!_controller.NeedsSetup && _controller.Profiles.Count > 0)
        {
            foreach (var p in _controller.Profiles)
            {
                string kind = p.Kind switch { DisplayProfileKind.Desktop => "desktop", DisplayProfileKind.Console => "console",
                    DisplayProfileKind.Custom => "custom", _ => "" };
                if (kind.Length == 0) continue;
                string id = kind == "custom" ? "custom:" + p.Name : kind;
                string name = kind switch { "desktop" => Loc.T("mode_multi"), "console" => Loc.T("mode_console"), _ => p.Name };
                bool active = kind switch
                {
                    "desktop" => _layoutMode == LayoutMode.MultiScreen,
                    "console" => _layoutMode == LayoutMode.Console,
                    _ => _lastCapture is not null && SafeMatches(p)
                };
                profiles.Add(new RemoteProfile(id, name, kind, _controller.DescribeProfileScreens(p), active));
            }
        }
        var displays = _cardsSnapshot.Select(c => new RemoteDisplay(c.PositionLabel, c.ModelText, c.PositionLabel,
            c.ConnectionText, c.ResolutionText, c.PositionText, c.IsActive, c.IsPrimary)).ToArray();
        return new RemoteState(
            _controller.NeedsSetup, _layoutMode.ToString().ToLowerInvariant(),
            _controller.NeedsSetup ? Loc.T("st_setup_needed_short") : ModeName(_layoutMode),
            _busy, _consoleAvailable,
            System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "",
            Loc.Current, ThemeManager.IsDark, ThemeManager.CurrentPalette.Code, ThemeManager.CurrentColors,
            displays, profiles,
            new RemoteStatus(_currentStatus.Kind.ToString(), _currentStatus.Heading, _currentStatus.Message), HotkeyText());
    }

    /// <summary>"desktop", "console" veya "custom:ad" kimliğinden profili bulur.</summary>
    private DisplayProfile? FindProfile(string id) => id switch
    {
        "desktop" => _controller.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Desktop),
        "console" => _controller.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Console),
        _ when id.StartsWith("custom:", StringComparison.Ordinal) => _controller.Profiles.FirstOrDefault(x =>
            x.Kind == DisplayProfileKind.Custom && x.Name.Equals(id[7..], StringComparison.OrdinalIgnoreCase)),
        _ => null
    };

    private bool SafeMatchesCapture(TopologyCapture capture, DisplayProfile profile)
    {
        try { return _controller.MatchesActive(capture, profile); } catch { return false; }
    }

    private bool SafeMatches(DisplayProfile profile)
    {
        try { return _controller.MatchesActive(_lastCapture!, profile); } catch { return false; }
    }

    private static RemoteApplyResult ToRemoteResult(UiStatus s) => new(
        s.Kind is UiStatusKind.Success or UiStatusKind.Info or UiStatusKind.Partial, s.Kind.ToString(), s.Heading, s.Message);

    /// <summary>Telefondan gelen düzen isteği: yerel arayüzdeki ile aynı güvenli geçiş yolunu kullanır.</summary>
    internal async Task<RemoteApplyResult> RemoteApplyAsync(string id)
    {
        if (_controller.NeedsSetup)
            return new(false, "Warning", Loc.T("st_setup_needed_h"), Loc.T("remote_not_ready"));
        if (_busy)
            return new(false, "Warning", Loc.T("st_rejected_h"), Loc.T("remote_busy"));
        DisplayProfile? profile = FindProfile(id);
        if (profile is null)
            return new(false, "Warning", Loc.T("st_rejected_h"), Loc.T("remote_unknown"));
        await RunProfileAsync(profile);
        return ToRemoteResult(_currentStatus);
    }

    internal async Task<RemoteApplyResult> RemoteRecoverAsync()
    {
        if (_busy)
            return new(false, "Warning", Loc.T("st_rejected_h"), Loc.T("remote_busy"));
        await RestorePreviousAsync();
        return ToRemoteResult(_currentStatus);
    }

    /// <summary>Yeni telefon için bilgisayarda açık onay ister (varsayılan seçenek "Vazgeç").</summary>
    internal async Task<bool> RemoteApproveAsync(string name, string address, CancellationToken cancellationToken)
    {
        Open();
        string message = Loc.F("remote_approve_l1", name, address) + "\n" + Loc.T("remote_approve_l2") + "\n!" + Loc.T("remote_approve_warn");
        var dialog = new DecisionWindow(this, Loc.T("remote_approve_title"), Loc.T("remote_approve_title"), message, Loc.T("remote_approve_yes"));
        using var registration = cancellationToken.Register(() => Dispatcher.BeginInvoke(new Action(() => { try { dialog.Close(); } catch (InvalidOperationException) { } })));
        return dialog.ShowDialog() == true;
    }

    /// <summary>Ayarlardaki "uzaktan kontrol" seçimine göre sunucuyu başlatır veya durdurur.</summary>
    private async Task ApplyRemoteSettingAsync()
    {
        try
        {
            // DISPLAYPILOT_REMOTE=1 ayarı kaydetmeden geçici olarak açar (test ve destek için).
            if (_settings.RemoteEnabled || Environment.GetEnvironmentVariable("DISPLAYPILOT_REMOTE") == "1")
            {
                _remote ??= CreateRemote();
                await _remote.StartAsync();
                if (_remote.Error is not null)
                    SetStatus(UiStatusCatalog.Warning(Loc.T("aut_remote").ToUpperInvariant(), Loc.T("remote_error") + _remote.Error), true);
            }
            else if (_remote is not null)
            {
                await _remote.StopAsync();
            }
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("remote-error", ex.GetType().Name + ": " + ex.Message);
        }
        RefreshRemoteUi();
    }

    private RemoteService CreateRemote()
    {
        var service = new RemoteService(new RemoteHostAdapter(this), DataDirectory, _settings.RemotePort);
        service.StateChanged += () => Dispatcher.BeginInvoke(new Action(RefreshRemoteUi));
        return service;
    }

    private void RefreshRemoteUi()
    {
        _remoteUiInit = true;
        RemoteCheck.IsChecked = _settings.RemoteEnabled;
        _remoteUiInit = false;
        bool running = _remote?.IsRunning == true;
        RemoteStatusText.Text = !_settings.RemoteEnabled && _remote?.IsRunning != true ? "" :
            _remote?.Error is { } error ? Loc.T("remote_error") + error :
            !running ? "" :
            _remote!.Urls.Count == 0 ? Loc.T("remote_noaddress") : Loc.F("remote_listening", string.Join("  ·  ", _remote.Urls));
        RemotePanel.Visibility = (_settings.RemoteEnabled || running) ? Visibility.Visible : Visibility.Collapsed;
        RemotePairButton.IsEnabled = running && _remote!.Urls.Count > 0;
        var devices = (_remote?.Store ?? new PairingStore(Path.Combine(DataDirectory, "remote-devices.json"))).List()
            .Select(x => new RemoteDeviceItem(x.Id, x.Name, Loc.F("remote_last_seen",
                x.LastSeenUtc <= x.CreatedUtc.AddSeconds(5) ? Loc.T("remote_never") : x.LastSeenUtc.ToLocalTime().ToString("g"))))
            .ToArray();
        RemoteDevicesList.ItemsSource = devices;
        RemoteNoDevices.Visibility = devices.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void RemoteCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_remoteUiInit || !_settingsReady) return;
        bool enabled = RemoteCheck.IsChecked == true;
        if (enabled == _settings.RemoteEnabled) return;
        _settings.RemoteEnabled = enabled;
        try { _settingsStore.Save(_settings); }
        catch (Exception ex) { LocalEventLog.Write("remote-save-error", ex.GetType().Name + ": " + ex.Message); }
        LocalEventLog.Write("remote-setting", enabled ? "açıldı" : "kapatıldı");
        await ApplyRemoteSettingAsync();
    }

    private void RemotePair_Click(object sender, RoutedEventArgs e)
    {
        if (_remote is null || !_remote.IsRunning) return;
        new PairWindow(this, _remote).ShowDialog();
        RefreshRemoteUi();
    }

    private void RemoteRevoke_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string id } || _remote is null) return;
        if (_remote.Store.Revoke(id)) LocalEventLog.Write("remote-revoked", id);
        RefreshRemoteUi();
    }
}
