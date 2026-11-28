using System.ComponentModel;
using DisplayPilot.Core;

namespace DisplayPilot.App;

/// <summary>Kurulum penceresindeki bir ekran satırı: Windows'un algıladığı bilgi (salt okunur) ve kullanıcının kararı.</summary>
internal sealed class SetupRow : INotifyPropertyChanged
{
    private bool _isIncluded = true;
    private string _name = "";
    private int _roleIndex;

    internal SetupRow(SetupDisplay display, string number, string? gdiName)
    {
        Display = display;
        Number = number;
        GdiName = gdiName;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal SetupDisplay Display { get; }
    internal string? GdiName { get; }

    public string Number { get; }
    public string Model => string.IsNullOrWhiteSpace(Display.Observation.FriendlyName) ? Loc.T("setup_unknown_display") : Display.Observation.FriendlyName!;
    public string Detail => $"UID{Display.Observation.TargetId} · {Display.Observation.Connection.Replace(" external", "", StringComparison.OrdinalIgnoreCase)}";
    public string StateText => Display.IsActive ? Loc.T("setup_on") : Loc.T("setup_off");
    public bool IsActive => Display.IsActive;
    public string[] RoleNames => SetupRoleNames.Items;
    public string AutoUse => Loc.F("aut_setup_use", Model);
    public string AutoName => Loc.F("aut_setup_name", Model);
    public string AutoRole => Loc.F("aut_setup_role", Model);

    public bool IsIncluded
    {
        get => _isIncluded;
        set { if (_isIncluded != value) { _isIncluded = value; Raise(nameof(IsIncluded)); } }
    }

    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; Raise(nameof(Name)); } }
    }

    /// <summary>0 = Monitör, 1 = Konsol (TV).</summary>
    public int RoleIndex
    {
        get => _roleIndex;
        set { if (_roleIndex != value) { _roleIndex = value; Raise(nameof(RoleIndex)); } }
    }

    internal DisplayRole Role => RoleIndex == 1 ? DisplayRole.Console : DisplayRole.Monitor;

    internal SetupChoice ToChoice() => new(Display.Observation.MonitorDevicePath!, IsIncluded, Name, Role);

    private void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>Kurulum penceresindeki rol listesinin (Monitör / Konsol) seçili dildeki adları.</summary>
internal static class SetupRoleNames
{
    internal static string[] Items => [Loc.T("role_monitor"), Loc.T("role_console")];
}