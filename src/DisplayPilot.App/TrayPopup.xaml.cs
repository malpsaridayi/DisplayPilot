using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinForms = System.Windows.Forms;

namespace DisplayPilot.App;

/// <summary>
/// Sistem tepsisi simgesinin sağ tık menüsü: uygulamanın temasına uyan, yuvarlak köşeli ve oklu açılır kart.
/// Tepsi simgesinin yanında açılır; başka yere tıklanınca veya Esc ile kapanır.
/// </summary>
internal partial class TrayPopup : Window
{
    private readonly Action _show, _desktop, _console, _shutdownDesktop, _exit;
    private bool _closing;

    internal TrayPopup(bool desktopActive, bool consoleActive, bool consoleAvailable, bool busy,
        bool shutdownDesktopAvailable, Action show, Action desktop, Action console,
        Action shutdownDesktop, Action exit)
    {
        InitializeComponent();
        _show = show; _desktop = desktop; _console = console; _shutdownDesktop = shutdownDesktop; _exit = exit;
        MultiItem.Tag = desktopActive ? "Active" : null;
        MultiCheck.Visibility = desktopActive ? Visibility.Visible : Visibility.Collapsed;
        ConsoleItem.Visibility = consoleAvailable ? Visibility.Visible : Visibility.Collapsed;
        ConsoleItem.Tag = consoleActive ? "Active" : null;
        ConsoleCheck.Visibility = consoleActive ? Visibility.Visible : Visibility.Collapsed;
        MultiItem.IsEnabled = !busy;
        ConsoleItem.IsEnabled = !busy;
        ShutdownDesktopItem.Visibility = shutdownDesktopAvailable ? Visibility.Visible : Visibility.Collapsed;
        ShutdownDesktopItem.IsEnabled = !busy;
        Deactivated += (_, _) => CloseOnce();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; CloseOnce(); } };
    }

    private void CloseOnce()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    /// <summary>
    /// Windows bağlam menüleri gibi konumlar: sol alt köşe imleçte, yukarı ve sağa doğru açılır;
    /// sağa sığmazsa sola, yukarı sığmazsa aşağı döner. Çalışma alanının dışına taşmaz.
    /// </summary>
    internal void ShowNear(System.Drawing.Point cursorPx)
    {
        Opacity = 0;
        Show();
        UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;
        double w = ActualWidth * sx, h = ActualHeight * sy;
        double shadow = 12 * sx; // dış boşluk (gölge payı): kartın kendisi imlece yaslansın
        var area = WinForms.Screen.FromPoint(cursorPx).WorkingArea;

        double x = cursorPx.X - shadow;
        if (x + w > area.Right - 4) x = cursorPx.X - w + shadow;
        x = Math.Clamp(x, area.Left + 4, Math.Max(area.Left + 4, area.Right - w - 4));

        double y = cursorPx.Y - h + 16 * sy;
        if (y < area.Top + 4) y = cursorPx.Y - 8 * sy;
        y = Math.Clamp(y, area.Top + 4, Math.Max(area.Top + 4, area.Bottom - h - 4));

        Left = x / sx; Top = y / sy;
        Opacity = 1;
        Activate();
        SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }
    private void Run(Action action) { CloseOnce(); Dispatcher.BeginInvoke(action); }
    private void Show_Click(object sender, RoutedEventArgs e) => Run(_show);
    private void Multi_Click(object sender, RoutedEventArgs e) { if (MultiItem.Tag is not "Active") Run(_desktop); else CloseOnce(); }
    private void Console_Click(object sender, RoutedEventArgs e) { if (ConsoleItem.Tag is not "Active") Run(_console); else CloseOnce(); }
    private void ShutdownDesktop_Click(object sender, RoutedEventArgs e) => Run(_shutdownDesktop);
    private void Exit_Click(object sender, RoutedEventArgs e) => Run(_exit);

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
}
