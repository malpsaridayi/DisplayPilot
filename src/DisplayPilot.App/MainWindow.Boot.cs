using System.Windows;
using DisplayPilot.Core;
using DisplayPilot.Windows;

namespace DisplayPilot.App;

public partial class MainWindow
{
    private bool _bootUiInit;

    /// <summary>Windows kaydı başarılı olduktan sonra oturum açılışı için aynı seçimi hatırlar.</summary>
    private void RememberBootChoice(DisplayProfile? profile, string layout)
    {
        if (profile is null)
        {
            _settings.BootProfileId = null;
            _settings.BootMonitorIds = [];
            _settings.BootPrimaryId = null;
            _settings.BootLayoutText = layout;
        }
        else BootProfileReference.Record(_settings, profile, layout);
        try { _settingsStore.Save(_settings); }
        catch (Exception ex) { LocalEventLog.Write("boot-choice-save-error", ex.GetType().Name + ": " + ex.Message); }
        RefreshBootSaved();
    }

    private DisplayProfile? ProfileForCurrentBootLayout(TopologyCapture capture)
    {
        var saved = _controller.Profiles.FirstOrDefault(p => SafeMatchesCapture(capture, p));
        if (saved is not null) return saved;
        var active = _controller.Cards(capture).Where(x => x.IsActive).ToArray();
        if (active.Length == 0 || active.Any(x => x.Role != DisplayRole.Monitor ||
            x.Resolution != IdentityResolutionStatus.Resolved)) return null;
        string primary = active.FirstOrDefault(x => x.IsPrimary)?.ScreenId ?? active[0].ScreenId;
        return new DisplayProfile(Loc.T("msel_profile_name"), DisplayProfileKind.MonitorSelection,
            active.Select(x => x.ScreenId).ToArray(), primary);
    }

    private void RememberCurrentBootLayout()
    {
        if (_lastCapture is null || _bootLayoutText.Length == 0) return;
        RememberBootChoice(ProfileForCurrentBootLayout(_lastCapture), _bootLayoutText);
    }

    /// <summary>Kayıtlı açılış düzenini kart başlığının yanında gösterir ve "açılışta uygula" anahtarını eşler.</summary>
    private void RefreshBootSaved()
    {
        bool has = !string.IsNullOrEmpty(_settings.BootLayoutText);
        BootSavedText.Text = has
            ? Loc.F(_settings.DesktopOnPowerOn ? "boot_restart_label" : "boot_saved_label", _settings.BootLayoutText)
            : Loc.T("boot_saved_none");
        BootSavedText.ToolTip = BootSavedText.Text;
        _bootUiInit = true;
        BootAutoCheck.IsChecked = _settings.BootAutoApply;
        BootPowerOnCheck.IsChecked = _settings.DesktopOnPowerOn;
        BootAutoDescription.Text = Loc.T(_settings.DesktopOnPowerOn ? "boot_restart_auto_desc" : "boot_auto_desc");
        _bootUiInit = false;
        BootAutoCheck.IsEnabled = !_busy && !_settings.DesktopOnPowerOn &&
            has && !string.IsNullOrEmpty(_settings.BootProfileId);
        BootPowerOnCheck.IsEnabled = !_busy;
        StartupCheck.IsEnabled = !_settings.DesktopOnPowerOn;
    }

    private void BootAuto_Changed(object sender, RoutedEventArgs e)
    {
        if (_bootUiInit || !_settingsReady) return;
        _settings.BootAutoApply = BootAutoCheck.IsChecked == true;
        try { _settingsStore.Save(_settings); }
        catch (Exception ex) { LocalEventLog.Write("boot-auto-save-error", ex.GetType().Name + ": " + ex.Message); }
    }

    private async void BootPowerOn_Changed(object sender, RoutedEventArgs e)
    {
        if (_bootUiInit || !_settingsReady || _busy) return;
        bool enable = BootPowerOnCheck.IsChecked == true;
        if (enable && !_settings.StartWithWindows)
        {
            RejectPowerOnChoice(Loc.T("boot_poweron_need_startup"));
            return;
        }
        if (!enable)
        {
            _settings.DesktopOnPowerOn = false;
            try { _settingsStore.Save(_settings); }
            catch (Exception ex)
            {
                _settings.DesktopOnPowerOn = true;
                SetStatus(UiStatusCatalog.Error(Loc.T("st_setting_fail_h"), ex.Message), true);
                LocalEventLog.Write("boot-policy-save-error", ex.GetType().Name + ": " + ex.Message);
            }
            RefreshBootSaved();
            return;
        }

        try
        {
            var desktop = _controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop);
            if (!_controller.MatchesActive(_controller.Capture(), desktop))
            {
                RejectPowerOnChoice(Loc.T("boot_poweron_need_desktop"));
                return;
            }
            _busy = true;
            DisableActions();
            SetStatus(UiStatusCatalog.BootSaving);
            var result = await _controller.SaveCurrentBootLayoutAsync();
            if (result.Outcome != DisplayTransitionOutcome.AppliedConfirmed)
            {
                RejectPowerOnChoice(result.Message);
                return;
            }
            _settings.DesktopOnPowerOn = true;
            _settings.BootAutoApply = true;
            _settingsStore.Save(_settings);
            RefreshBootSaved();
            SetStatus(UiStatusCatalog.BootResult(result, Loc.T("mode_multi")), true);
            LocalEventLog.Write("boot-policy-enabled", "Desktop saved as Windows startup layout.");
        }
        catch (Exception ex)
        {
            RejectPowerOnChoice(ex.Message);
        }
        finally
        {
            _busy = false;
            RefreshDisplays();
        }
    }

    private void RejectPowerOnChoice(string reason)
    {
        _settings.DesktopOnPowerOn = false;
        _bootUiInit = true;
        BootPowerOnCheck.IsChecked = false;
        _bootUiInit = false;
        SetStatus(UiStatusCatalog.Warning(Loc.T("boot_poweron"), reason), true);
    }

    /// <summary>
    /// Windows oturumu açılırken başlatıldıysa ve son seçilen düzen farklıysa onu güvenli geçişle
    /// (önizleme, doğrulama, geri alma gözcüsü) geri yükler.
    /// Oturum açılırken Windows ekran ayarına ilk saniyelerde "Erişim engellendi" diyebilir; bu yüzden geçiş, sessiz bir önizleme
    /// kabul edilene kadar 2 saniyede bir (en çok ~3 dakika) beklenir ve ancak o zaman uygulanır.
    /// </summary>
    private async Task ApplyBootLayoutAtLoginAsync()
    {
        try
        {
            if (!App.LaunchedAtLogin || !_settings.BootAutoApply || _controller.NeedsSetup) return;
            WindowsStartKind start = _settings.DesktopOnPowerOn
                ? WindowsStartDetector.Detect() : WindowsStartKind.Restart;
            LocalEventLog.Write("boot-kind", start.ToString());
            string? lastReason = null;
            for (int attempt = 0; attempt < 90; attempt++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                if (_busy) continue;
                var profile = _settings.DesktopOnPowerOn && start != WindowsStartKind.Restart
                    ? _controller.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Desktop)
                    : BootProfileReference.Resolve(_settings, _controller.Profiles, _controller.Identities);
                if (profile is null)
                {
                    LocalEventLog.Write("boot-autoapply-skip", "saved profile not found");
                    return;
                }
                if (SafeMatchesCapture(_controller.Capture(), profile))
                {
                    LocalEventLog.Write("boot-autoapply-skip", "already in saved layout");
                    if (_settings.DesktopOnPowerOn && start != WindowsStartKind.Restart)
                        RememberBootChoice(profile, Loc.T("mode_multi"));
                    return;
                }
                var preview = _controller.Preview(profile);
                if (preview.Outcome != DisplayTransitionOutcome.PreviewValid)
                {
                    if (preview.Message != lastReason)
                        LocalEventLog.Write("boot-autoapply-wait", $"attempt {attempt + 1}: {preview.Message}");
                    lastReason = preview.Message;
                    continue;
                }
                LocalEventLog.Write("boot-autoapply", $"{profile.Kind} (attempt {attempt + 1})");
                await RunProfileAsync(profile, rememberChoice: false);
                if (SafeMatchesCapture(_controller.Capture(), profile))
                {
                    if (_settings.DesktopOnPowerOn && start != WindowsStartKind.Restart)
                        RememberBootChoice(profile, Loc.T("mode_multi"));
                    return;
                }
            }
            LocalEventLog.Write("boot-autoapply-giveup", lastReason ?? "");
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("boot-autoapply-error", ex.GetType().Name + ": " + ex.Message);
        }
    }
}
