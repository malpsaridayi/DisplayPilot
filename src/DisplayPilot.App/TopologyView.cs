using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Application = System.Windows.Application;
using Border = System.Windows.Controls.Border;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Brush = System.Windows.Media.Brush;
using Canvas = System.Windows.Controls.Canvas;
using Color = System.Windows.Media.Color;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;

namespace DisplayPilot.App;

/// <summary>Etkin ekranları, Windows'taki gerçek konum ve oranlarıyla küçük bir harita olarak çizer.</summary>
internal static class TopologyView
{
    private const double Scale = 0.05;   // piksel -> çizim birimi; Viewbox ayrıca ölçekler
    private const double Gap = 4;

    internal static void Render(Canvas canvas, IReadOnlyList<TopologyItem> items)
    {
        canvas.Children.Clear();
        if (items.Count == 0) return;

        int minX = items.Min(i => i.X), minY = items.Min(i => i.Y);
        double width = (items.Max(i => i.X + i.Width) - minX) * Scale;
        double height = (items.Max(i => i.Y + i.Height) - minY) * Scale;
        canvas.Width = width;
        canvas.Height = height;

        var fill = (Brush)Application.Current.FindResource("ScreenFill");
        var bezel = (Brush)Application.Current.FindResource("BezelBrush");
        var warning = (Brush)Application.Current.FindResource("Warning");

        foreach (var item in items)
        {
            var label = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (item.IsPrimary)
                label.Children.Add(new TextBlock
                {
                    Text = "", // dolu yıldız: birincil ekran
                    FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
                    FontSize = 9,
                    Foreground = warning,
                    Margin = new Thickness(0, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            label.Children.Add(new TextBlock
            {
                Text = item.Label,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = System.Windows.Media.Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });

            var screen = new Border
            {
                Width = Math.Max(1, item.Width * Scale - Gap),
                Height = Math.Max(1, item.Height * Scale - Gap),
                Background = fill,
                BorderBrush = bezel,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(3),
                Child = label,
                Effect = new DropShadowEffect
                { Color = Color.FromRgb(0x2F, 0x7C, 0xF6), Opacity = 0.35, BlurRadius = 10, ShadowDepth = 0 }
            };
            Canvas.SetLeft(screen, (item.X - minX) * Scale + Gap / 2);
            Canvas.SetTop(screen, (item.Y - minY) * Scale + Gap / 2);
            canvas.Children.Add(screen);
        }
    }
}
