using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DisplayPilot.Core;
using DisplayPilot.Windows;

internal static class Program
{
[STAThread]
private static int Main(string[] args)
{
Application.EnableVisualStyles();
Application.SetCompatibleTextRenderingDefault(false);
string profilePath = args.Length switch
{
    0 => Path.Combine(AppContext.BaseDirectory, "displaypilot-profiles-draft.json"),
    1 => Path.GetFullPath(args[0]),
    _ => throw new ArgumentException("Usage: DisplayPilot.Identify.exe [profiles-draft.json]")
};

try
{
    var profiles = new JsonProfileStore(profilePath).LoadAsync().GetAwaiter().GetResult();
    var capture = new DisplayConfigReader().Capture();
    if (capture.ActiveScreenAnchors.Count != capture.ActivePathCount ||
        capture.ActiveScreenAnchors.Select(x => x.GdiDeviceName)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != capture.ActivePathCount)
        throw new InvalidOperationException("Clone or ambiguous GDI paths prevent visual identification.");

    var forms = new List<Form>();
    foreach (var anchor in capture.ActiveScreenAnchors)
    {
        var screen = Screen.AllScreens.SingleOrDefault(s =>
            string.Equals(s.DeviceName, anchor.GdiDeviceName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Windows screen {anchor.GdiDeviceName} is unavailable.");
        var identity = profiles.Identities.SingleOrDefault(x =>
            string.Equals(x.MonitorDevicePath, anchor.MonitorDevicePath, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No exact device-path match for {anchor.GdiDeviceName}; regenerate the draft.");
        string uid = Regex.Match(identity.PnpInstanceId ?? "", @"UID\d+$", RegexOptions.IgnoreCase).Value;
        if (uid.Length == 0) throw new InvalidOperationException($"No UID in PnP identity for {anchor.GdiDeviceName}.");
        forms.Add(CreateCard(screen, uid, identity.ScreenId, anchor.GdiDeviceName));
    }

    using var timer = new System.Windows.Forms.Timer { Interval = 45000 };
    timer.Tick += (_, _) => Application.Exit();
    foreach (var form in forms) form.Show();
    Console.WriteLine($"DISPLAYPILOT_IDENTIFY_READY {forms.Count}");
    timer.Start();
    Application.Run();
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    MessageBox.Show(ex.Message, "DisplayPilot — Tanımlama hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
    return 2;
}
}

private static Form CreateCard(Screen screen, string uid, string screenId, string gdi)
{
    int width = Math.Min(620, screen.Bounds.Width - 80);
    int height = Math.Min(290, screen.Bounds.Height - 80);
    var form = new Form
    {
        Text = "DisplayPilot — Ekran Tanımla",
        FormBorderStyle = FormBorderStyle.FixedDialog,
        MaximizeBox = false,
        MinimizeBox = false,
        ShowInTaskbar = false,
        TopMost = true,
        StartPosition = FormStartPosition.Manual,
        Size = new Size(width, height),
        Location = new Point(screen.Bounds.Left + (screen.Bounds.Width - width) / 2,
            screen.Bounds.Top + (screen.Bounds.Height - height) / 2),
        BackColor = Color.FromArgb(22, 29, 42),
        ForeColor = Color.White,
        KeyPreview = true
    };
    var title = new Label
    {
        Text = "Bu fiziksel ekranın kimliği",
        Font = new Font("Segoe UI", 16, FontStyle.Regular),
        ForeColor = Color.White,
        TextAlign = ContentAlignment.MiddleCenter,
        Dock = DockStyle.Top,
        Height = 62
    };
    var code = new Label
    {
        Text = uid,
        Font = new Font("Segoe UI", 44, FontStyle.Bold),
        ForeColor = Color.FromArgb(78, 212, 255),
        TextAlign = ContentAlignment.MiddleCenter,
        Dock = DockStyle.Top,
        Height = 110
    };
    var details = new Label
    {
        Text = $"{screenId}   •   {gdi}\n45 saniye sonra otomatik kapanır. Esc ile hemen kapatabilirsiniz.",
        Font = new Font("Segoe UI", 11, FontStyle.Regular),
        ForeColor = Color.Gainsboro,
        TextAlign = ContentAlignment.MiddleCenter,
        Dock = DockStyle.Fill
    };
    form.Controls.Add(details);
    form.Controls.Add(code);
    form.Controls.Add(title);
    form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Application.Exit(); };
    return form;
}
}
