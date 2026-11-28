using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DisplayPilot.App;

internal static class WindowChromeTheme
{
    private const int DarkModeAttribute = 20;
    private const int CaptionColorAttribute = 35;
    private const int TextColorAttribute = 36;

    internal static void Apply(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;

        int enabled = ThemeManager.IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DarkModeAttribute, ref enabled, sizeof(int));
        ApplyColor(handle, CaptionColorAttribute, (SolidColorBrush)System.Windows.Application.Current.Resources["AppBackground"]);
        ApplyColor(handle, TextColorAttribute, (SolidColorBrush)System.Windows.Application.Current.Resources["TextPrimary"]);
    }

    /// <summary>Tema değişince açık olan tüm pencerelerin başlık çubuğunu günceller.</summary>
    internal static void ApplyToAll()
    {
        foreach (Window window in System.Windows.Application.Current.Windows) Apply(window);
    }

    private static void ApplyColor(nint handle, int attribute, SolidColorBrush brush)
    {
        System.Windows.Media.Color color = brush.Color;
        int colorRef = color.R | color.G << 8 | color.B << 16;
        _ = DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(int));
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
