using System.Windows;
using DisplayPilot.Core;
using Brush = System.Windows.Media.Brush;

namespace DisplayPilot.App;

/// <summary>Algılanan ekranları adlandırıp role atayan kurulum penceresi (ilk açılış ve yeniden eşleştirme).</summary>
internal partial class SetupWindow : Window
{
    private readonly IReadOnlyList<SetupRow> _rows;
    private readonly IReadOnlyList<SetupDisplay> _displays;

    internal SetupWindow(Window owner, IReadOnlyList<SetupDisplay> displays, IReadOnlyList<SetupRow> rows, bool firstRun)
    {
        InitializeComponent();
        Owner = owner;
        _displays = displays;
        _rows = rows;
        TitleText.Text = firstRun ? Loc.T("setup_title_first") : Loc.T("pair_again");
        Rows.ItemsSource = rows;
        foreach (var row in rows) row.PropertyChanged += (_, _) => Revalidate();
        Revalidate();
        SourceInitialized += (_, _) => WindowChromeTheme.Apply(this);
    }

    /// <summary>Kullanıcının onayladığı kararlar; yalnızca "Kaydet" ile kapanınca anlamlıdır.</summary>
    internal IReadOnlyList<SetupChoice> Choices => _rows.Select(x => x.ToChoice()).ToArray();

    private void Revalidate()
    {
        var issues = SetupBuilder.Validate(_displays, Choices);
        Issues.ItemsSource = issues.Select(x => new
        {
            Glyph = x.IsBlocking ? "" : "",
            Brush = (Brush)FindResource(x.IsBlocking ? "Danger" : "Warning"),
            Text = Describe(x)
        }).ToArray();
        SaveButton.IsEnabled = !issues.Any(x => x.IsBlocking);
    }

    private static string Describe(SetupIssue issue) => issue.Kind switch
    {
        SetupIssueKind.NothingIncluded => Loc.T("setup_issue_nothing"),
        SetupIssueKind.NoMonitor => Loc.T("setup_issue_nomonitor"),
        SetupIssueKind.TooManyConsole => Loc.T("setup_issue_console"),
        SetupIssueKind.EmptyName => Loc.T("setup_issue_emptyname"),
        SetupIssueKind.DuplicateName => Loc.F("setup_issue_dupname", issue.Subject),
        SetupIssueKind.MonitorNotActive =>
            Loc.F("setup_issue_notactive", issue.Subject),
        SetupIssueKind.ConsoleActiveWithMonitors =>
            Loc.F("setup_issue_consoleon", issue.Subject),
        _ => ""
    };

    private void Identify_Click(object sender, RoutedEventArgs e)
    {
        var targets = _rows.Where(x => x.GdiName is not null).Select(x =>
            (x.Number, string.IsNullOrWhiteSpace(x.Name) ? x.Model : x.Name, $"UID{x.Display.Observation.TargetId}", x.GdiName!));
        IdentifyOverlay.Show(targets);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        IdentifyOverlay.CloseAll();
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        IdentifyOverlay.CloseAll();
        DialogResult = false;
        Close();
    }
}
