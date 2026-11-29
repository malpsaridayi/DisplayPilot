using DisplayPilot.Core;

namespace DisplayPilot.App;

/// <summary>Son başarılı ekran seçimini oturum açılışında yeniden kurulabilecek biçimde saklar.</summary>
internal static class BootProfileReference
{
    private const string MonitorSelection = "monitor-selection";

    internal static void Record(UiSettings settings, DisplayProfile profile, string layout)
    {
        settings.BootProfileId = profile.Kind switch
        {
            DisplayProfileKind.Desktop => "desktop",
            DisplayProfileKind.Console => "console",
            DisplayProfileKind.Custom => "custom:" + profile.Name,
            DisplayProfileKind.MonitorSelection => MonitorSelection,
            _ => null
        };
        settings.BootMonitorIds = profile.Kind == DisplayProfileKind.MonitorSelection
            ? profile.ActiveScreenIds.ToList() : [];
        settings.BootPrimaryId = profile.Kind == DisplayProfileKind.MonitorSelection
            ? profile.PrimaryScreenId : null;
        settings.BootLayoutText = layout;
    }

    internal static DisplayProfile? Resolve(UiSettings settings, IReadOnlyList<DisplayProfile> profiles,
        IReadOnlyList<DisplayIdentity> identities)
    {
        string? id = settings.BootProfileId;
        if (id is null) return null;
        if (id == "desktop") return profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Desktop);
        if (id == "console") return profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Console);
        if (id.StartsWith("custom:", StringComparison.Ordinal))
            return profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Custom &&
                x.Name.Equals(id[7..], StringComparison.OrdinalIgnoreCase));
        if (id != MonitorSelection || settings.BootMonitorIds is not { Count: > 0 } ids) return null;
        var primary = settings.BootPrimaryId;
        if (primary is null || !ids.Contains(primary, StringComparer.OrdinalIgnoreCase)) return null;
        var selection = new DisplayProfile(Loc.T("msel_profile_name"), DisplayProfileKind.MonitorSelection,
            ids.ToArray(), primary);
        try { MonitorSelectionRules.ResolveMonitorIds(selection, identities); }
        catch (InvalidOperationException) { return null; }
        return selection;
    }
}
