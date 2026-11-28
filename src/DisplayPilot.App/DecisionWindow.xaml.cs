using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Border = System.Windows.Controls.Border;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;

namespace DisplayPilot.App;

/// <summary>Karar penceresinde çizilecek bir ekran: etiketi, en-boy oranı, açık olup olmadığı ve konsol (TV) ekranı olup olmadığı.</summary>
internal sealed record DialogScreen(string Label, double Aspect, bool IsOn, bool IsConsole);

internal partial class DecisionWindow : Window
{
    private static readonly string[] Glyphs = ["", "", "", ""];

    /// <param name="message">Her satır ayrı bir maddedir. "!" ile başlayan satır uyarı olarak gösterilir.</param>
    /// <param name="screens">Çizilecek ekranlar (kayıtlı kimliklerden gelir); verilmezse çizim gösterilmez.</param>
    internal DecisionWindow(Window owner, string title, string heading, string message, string action,
        IReadOnlyList<DialogScreen>? screens = null, bool danger = false)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        HeadingText.Text = heading;
        ConfirmButton.Content = action;
        if (danger) ConfirmButton.Style = (Style)FindResource("DangerButton");
        ShowScreens(screens ?? []);

        int normalIndex = 0;
        var items = new List<object>();
        foreach (string raw in message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool warning = raw.StartsWith('!');
            string text = warning ? raw[1..].TrimStart() : raw;
            string glyph = warning ? "" : Glyphs[Math.Min(normalIndex++, Glyphs.Length - 1)];
            items.Add(new { Glyph = glyph, Text = text, GlyphBrush = (Brush)FindResource(warning ? "Warning" : "Accent") });
        }
        MessageList.ItemsSource = items;

        SourceInitialized += (_, _) => WindowChromeTheme.Apply(this);
        Loaded += (_, _) => System.Windows.Input.Keyboard.Focus(CancelButton);
    }

    private void ShowScreens(IReadOnlyList<DialogScreen> screens)
    {
        ScreensRow.Children.Clear();
        if (screens.Count == 0) { ScreensRow.Visibility = Visibility.Collapsed; return; }

        // Yalnız konsol (TV) ekranları açıksa monitörleri çizme; konsol ekranlarını yalnız açıkken göster.
        bool onlyConsoleOn = screens.Any(x => x.IsOn) && screens.Where(x => x.IsOn).All(x => x.IsConsole);
        var visible = screens.Where(x => x.IsConsole ? x.IsOn : !onlyConsoleOn).ToArray();

        var on = (Brush)FindResource("ScreenFill");
        var off = (Brush)FindResource("ScreenOffFill");
        var bezelOn = (Brush)FindResource("BezelBrush");
        var bezelOff = (Brush)FindResource("BezelOffBrush");
        var primary = (Brush)FindResource("TextPrimary");
        var muted = (Brush)FindResource("TextSecondary");

        // Çizimler toplam genişlik pencereye sığacak şekilde ölçeklenir.
        const double height = 74, gap = 6, maxTotal = 480;
        double total = visible.Sum(x => x.Aspect * height) + gap * Math.Max(0, visible.Length - 1);
        double scale = total > maxTotal ? maxTotal / total : 1;

        foreach (var screen in visible)
        {
            double width = Math.Round(screen.Aspect * height * scale);
            double h = Math.Round(height * scale);
            var panel = new StackPanel { Margin = new Thickness(0, 0, gap, 0) };
            panel.Children.Add(new Border
            {
                Width = width,
                Height = h,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(3),
                Background = screen.IsOn ? on : off,
                BorderBrush = screen.IsOn ? bezelOn : bezelOff,
                Effect = screen.IsOn ? new DropShadowEffect
                { Color = Color.FromRgb(0x2F, 0x7C, 0xF6), Opacity = 0.35, BlurRadius = 24, ShadowDepth = 0 } : null
            });
            panel.Children.Add(new System.Windows.Shapes.Rectangle { Width = 10, Height = 9, Fill = bezelOn });
            panel.Children.Add(new System.Windows.Shapes.Rectangle
            { Width = Math.Max(30, width * 0.35), Height = 4, RadiusX = 2, RadiusY = 2, Fill = bezelOn });
            panel.Children.Add(new TextBlock
            {
                Text = screen.Label,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                Foreground = screen.IsOn ? primary : muted,
                Opacity = screen.IsOn ? 1 : 0.6
            });
            ScreensRow.Children.Add(panel);
        }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
