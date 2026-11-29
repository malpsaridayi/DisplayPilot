using DisplayPilot.Core;
using DisplayPilot.Windows;

namespace DisplayPilot.App;

internal enum UiStatusKind
{
    Info,
    Working,
    Success,
    Warning,
    Partial,
    Recovery,
    Error
}

internal sealed record UiStatus(UiStatusKind Kind, string Heading, string Message)
{
    internal bool IsBusy => Kind == UiStatusKind.Working;
}

internal static class UiStatusCatalog
{
    internal static UiStatus Reading => new(UiStatusKind.Working, Loc.T("st_initial_h"), Loc.T("st_reading_m"));
    internal static UiStatus Ready(string mode, DateTime readAt) =>
        new(UiStatusKind.Info, Loc.T("st_ready_h"), Loc.F("st_ready_m", mode));
    internal static UiStatus Previewing(string name) =>
        new(UiStatusKind.Working, Loc.T("st_preview_h"), Loc.F("st_preview_m", name));
    internal static UiStatus Applying(string name) =>
        new(UiStatusKind.Working, Loc.T("st_applying_h"), Loc.F("st_applying_m", name));
    internal static UiStatus PreviewRejected(string reason) =>
        new(UiStatusKind.Warning, Loc.T("st_rejected_h"), reason);
    internal static UiStatus TransitionResult(string name, DisplayTransitionExecutionResult result,
        bool persistedToWindows = true) =>
        result.Outcome switch
        {
            DisplayTransitionOutcome.AppliedConfirmed => new(UiStatusKind.Success, Loc.T("st_confirmed_h"),
                Loc.F(persistedToWindows ? "st_confirmed_m" : "st_confirmed_restart_m", name)),
            DisplayTransitionOutcome.RolledBack => new(UiStatusKind.Recovery, Loc.T("st_rolledback_h"),
                Loc.T("st_rolledback_m")),
            DisplayTransitionOutcome.RecoveryFailed => new(UiStatusKind.Error, Loc.T("st_rollfail_h"),
                result.Message),
            _ => new(UiStatusKind.Warning, Loc.T("st_notapplied_h"), result.Message)
        };
    internal static UiStatus WithAudio(UiStatus displayStatus, bool audioSuccess, string audioMessage) =>
        audioSuccess
            ? displayStatus with { Message = displayStatus.Message + " " + audioMessage }
            : new(UiStatusKind.Partial, Loc.T("st_audiowarn_h"),
                displayStatus.Message + " " + audioMessage);
    internal static UiStatus Recovering => new(UiStatusKind.Working, Loc.T("st_recovering_h"),
        Loc.T("st_recovering_m"));
    internal static UiStatus RecoveryResult(DisplayTransitionExecutionResult result) => result.Outcome switch
    {
        DisplayTransitionOutcome.AppliedConfirmed => new(UiStatusKind.Recovery, Loc.T("st_restored_h"),
            Loc.T("st_restored_m")),
        DisplayTransitionOutcome.RolledBack => new(UiStatusKind.Warning, Loc.T("st_recincomplete_h"),
            Loc.T("st_recincomplete_m")),
        DisplayTransitionOutcome.RecoveryFailed => new(UiStatusKind.Error, Loc.T("st_rollfail_h"), result.Message),
        _ => new(UiStatusKind.Warning, Loc.T("st_recnotapplied_h"), result.Message)
    };
    internal static UiStatus BootSaving => new(UiStatusKind.Working, Loc.T("st_bootsaving_h"),
        Loc.T("st_bootsaving_m"));
    internal static UiStatus BootResult(DisplayTransitionExecutionResult result, string layout = "") => result.Outcome switch
    {
        DisplayTransitionOutcome.AppliedConfirmed => new(UiStatusKind.Success, Loc.T("st_bootsaved_h"),
            layout.Length == 0 ? Loc.T("st_bootsaved_m") :
                Loc.F("st_bootsaved_m2", layout)),
        DisplayTransitionOutcome.RolledBack => new(UiStatusKind.Warning, Loc.T("st_rolledback_h"),
            Loc.T("st_bootrolled_m")),
        DisplayTransitionOutcome.RecoveryFailed => new(UiStatusKind.Error, Loc.T("st_rollfail_h"), result.Message),
        _ => new(UiStatusKind.Warning, Loc.T("st_bootnotsaved_h"), result.Message)
    };
    internal static UiStatus Error(string heading, string message) => new(UiStatusKind.Error, heading, message);
    internal static UiStatus Warning(string heading, string message) => new(UiStatusKind.Warning, heading, message);
    internal static UiStatus Success(string heading, string message) => new(UiStatusKind.Success, heading, message);
    internal static UiStatus Info(string heading, string message) => new(UiStatusKind.Info, heading, message);
}
