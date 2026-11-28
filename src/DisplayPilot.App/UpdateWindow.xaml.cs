using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using DisplayPilot.Core;

namespace DisplayPilot.App;

/// <summary>Güncelleme penceresi: denetler, yeni sürüm varsa sorar, indirir, doğrular ve kurulumu başlatır.</summary>
internal partial class UpdateWindow : Window
{
    private readonly Func<bool> _appBusy;
    private CancellationTokenSource _cts = new();
    private UpdateInfo? _info;
    private Action _primary = () => { };
    private Action _secondary = () => { };

    internal UpdateWindow(Window owner, Func<bool> appBusy)
    {
        InitializeComponent();
        Owner = owner;
        _appBusy = appBusy;
        SourceInitialized += (_, _) => WindowChromeTheme.Apply(this);
        Loaded += async (_, _) => await CheckAsync();
        Closing += (_, _) => _cts.Cancel();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; _secondary(); } };
    }

    /// <summary>Güncelleme sonrası ilk açılışta "tamamlandı" bildirimini gösterir (ağa çıkmaz).</summary>
    internal UpdateWindow(Window owner, Version completed) : this(owner, () => false)
    {
        _completed = completed;
    }

    private readonly Version? _completed;

    /// <summary>Kurulum başlatıldıysa true; çağıran uygulamayı kapatmalıdır.</summary>
    internal bool InstallStarted { get; private set; }

    private void Show(string heading, string message, string? primaryText, Action primary, string? secondaryText, Action secondary,
        bool bar = false, bool indeterminate = false)
    {
        HeadingText.Text = heading;
        MessageText.Text = message;
        Progress.Visibility = ProgressText.Visibility = bar ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = indeterminate;
        PrimaryButton.Visibility = primaryText is null ? Visibility.Collapsed : Visibility.Visible;
        PrimaryButton.Content = primaryText;
        SecondaryButton.Visibility = secondaryText is null ? Visibility.Collapsed : Visibility.Visible;
        SecondaryButton.Content = secondaryText;
        _primary = primary;
        _secondary = secondary;
        if (primaryText is not null) PrimaryButton.Focus();
    }

    private void Primary_Click(object sender, RoutedEventArgs e) => _primary();
    private void Secondary_Click(object sender, RoutedEventArgs e) => _secondary();

    private async Task CheckAsync()
    {
        if (_completed is not null)
        {
            Show(Loc.T("update_done_h"), Loc.F("update_done_m", _completed), Loc.T("remote_pair_close"), Close, null, Close);
            return;
        }
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        Show(Loc.T("update_title"), Loc.T("update_checking"), null, () => { }, Loc.T("cancel"), Close, bar: true, indeterminate: true);
        ProgressText.Text = "";
        UpdateCheckResult result;
        try { result = await UpdateService.CheckAsync(_cts.Token); }
        catch (OperationCanceledException) { return; }
        switch (result.Kind)
        {
            case UpdateCheckKind.UpToDate:
                Show(Loc.T("update_uptodate_h"), Loc.F("update_uptodate_m", UpdateService.CurrentVersion()), Loc.T("remote_pair_close"), Close, null, Close);
                break;
            case UpdateCheckKind.Available:
                ShowAvailable(result.Info!);
                break;
            default:
                LocalEventLog.Write("update-check-error", (result.ErrorKey ?? "") + ": " + result.Detail);
                ShowError(result.ErrorKey ?? "update_err_response", null);
                break;
        }
    }

    private void ShowError(string key, string? detail)
    {
        string message = Loc.T(key);
        if (detail is not null) message = Loc.F(key, detail);
        Show(Loc.T("update_error_h"), message, Loc.T("update_retry"), () => _ = CheckAsync(), Loc.T("remote_pair_close"), Close);
    }

    private void ShowAvailable(UpdateInfo info)
    {
        _info = info;
        double mb = Math.Round(info.Size / 1048576.0);
        string message = Loc.F("update_available_l1", info.Current, mb.ToString("0")) + "\n\n";
        if (!UpdateService.IsInstalledCopy()) message += Loc.T("update_portable_warn") + "\n\n";
        message += Loc.T("update_available_l2");
        bool busy = _appBusy();
        if (busy) message += "\n\n" + Loc.T("update_busy");
        Show(Loc.F("update_available_h", info.Latest), message, Loc.T("update_now"), () => _ = InstallAsync(), Loc.T("update_later"), Close);
        PrimaryButton.IsEnabled = !busy;
    }

    private async Task InstallAsync()
    {
        if (_info is null || _appBusy()) return;
        var info = _info;
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        Show(Loc.F("update_available_h", info.Latest), "", null, () => { }, Loc.T("cancel"), () => { _cts.Cancel(); ShowAvailable(info); }, bar: true);
        Progress.Value = 0;
        ProgressText.Text = Loc.F("update_downloading", 0);
        var progress = new Progress<double>(p =>
        {
            Progress.Value = p;
            ProgressText.Text = Loc.F("update_downloading", (int)(p * 100));
        });
        try
        {
            string path = await UpdateService.DownloadAsync(info, progress, _cts.Token);
            ProgressText.Text = Loc.T("update_installing");
            Progress.IsIndeterminate = true;
            SecondaryButton.Visibility = Visibility.Collapsed;
            LocalEventLog.Write("update-install", $"{info.Current} → {info.Latest}");
            UpdateService.LaunchInstaller(path, info.Latest);
            InstallStarted = true;
            await Task.Delay(400);
            Close();
        }
        catch (OperationCanceledException) { /* kullanıcı vazgeçti */ }
        catch (InvalidDataException ex) when (ex.Message == "hash")
        {
            LocalEventLog.Write("update-hash-mismatch", info.AssetName);
            ShowError("update_err_hash", null);
        }
        catch (InvalidDataException) { ShowError("update_err_untrusted", null); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            LocalEventLog.Write("update-download-error", ex.GetType().Name + ": " + ex.Message);
            ShowError("update_err_download", ex.Message);
        }
    }
}