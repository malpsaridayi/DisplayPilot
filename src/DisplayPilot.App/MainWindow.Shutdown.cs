using System.Diagnostics;
using System.IO;
using DisplayPilot.Core;
using DisplayPilot.Windows;
using WinForms = System.Windows.Forms;

namespace DisplayPilot.App;

public partial class MainWindow
{
    /// <summary>
    /// Explicit shutdown path: save Desktop in the Windows display database before requesting
    /// shutdown. Keep BootProfileId as the user's last manual selection for a later Restart.
    /// </summary>
    private async Task ShutdownWithDesktopAsync()
    {
        if (_busy || !_settings.DesktopOnPowerOn) return;
        Open();
        var desktop = _controller.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop);
        string message = Loc.T("shutdown_step_1") + "\n" +
            Loc.T("shutdown_step_2") + "\n!" + Loc.T("shutdown_step_3");
        if (new DecisionWindow(this, Loc.T("shutdown_title"), Loc.T("shutdown_heading"),
            message, Loc.T("shutdown_action"), danger: true).ShowDialog() != true)
            return;

        _busy = true;
        DisableActions();
        SetStatus(new UiStatus(UiStatusKind.Working, Loc.T("shutdown_prepare_h"),
            Loc.T("shutdown_prepare_m")));
        try
        {
            var before = _controller.Capture();
            DisplayTransitionExecutionResult result;
            if (_controller.MatchesActive(before, desktop))
            {
                result = await _controller.SaveCurrentBootLayoutAsync();
            }
            else
            {
                var preview = _controller.Preview(desktop);
                if (preview.Outcome != DisplayTransitionOutcome.PreviewValid)
                {
                    SetStatus(UiStatusCatalog.Warning(Loc.T("shutdown_failed_h"), preview.Message), true);
                    return;
                }
                result = await _controller.SwitchAsync(desktop);
            }
            LocalEventLog.Write("desktop-shutdown-preparation", result.Outcome + ": " + result.Message);
            if (result.Outcome != DisplayTransitionOutcome.AppliedConfirmed ||
                !_controller.MatchesActive(_controller.Capture(), desktop))
            {
                SetStatus(UiStatusCatalog.Warning(Loc.T("shutdown_failed_h"), result.Message), true);
                ShowTrayNotification(Loc.T("shutdown_failed_h"), WinForms.ToolTipIcon.Warning);
                return;
            }

            try { _lastAudioMessage = _audio.ApplyDesktop().Message; }
            catch (Exception ex) { LocalEventLog.Write("desktop-shutdown-audio", ex.GetType().Name + ": " + ex.Message); }

            // /t 0 requests a normal shutdown and does not force-close unsaved applications.
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                }
            };
            process.StartInfo.ArgumentList.Add("/s");
            process.StartInfo.ArgumentList.Add("/t");
            process.StartInfo.ArgumentList.Add("0");
            if (!process.Start()) throw new InvalidOperationException(Loc.T("shutdown_launch_failed"));
            string error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
                    ? Loc.T("shutdown_launch_failed") : error.Trim());
            LocalEventLog.Write("desktop-shutdown-requested", "Desktop display layout confirmed and shutdown requested.");
        }
        catch (Exception ex)
        {
            LocalEventLog.Write("desktop-shutdown-error", ex.GetType().Name + ": " + ex.Message);
            SetStatus(UiStatusCatalog.Error(Loc.T("shutdown_failed_h"), ex.Message), true);
            ShowTrayNotification(Loc.T("shutdown_failed_h"), WinForms.ToolTipIcon.Error);
        }
        finally
        {
            _busy = false;
            RefreshDisplays();
        }
    }
}
