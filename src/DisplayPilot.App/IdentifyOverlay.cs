using System.Drawing.Drawing2D;
using Color = System.Drawing.Color;
using Font = System.Drawing.Font;
using FontStyle = System.Drawing.FontStyle;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;
using WinForms = System.Windows.Forms;

namespace DisplayPilot.App;

/// <summary>
/// Windows'taki "Tanımla" gibi: her etkin ekranda birkaç saniyeliğine büyük bir numara ve ekran adı gösterir.
/// Pencereler odak almaz; ekran düzenine veya ses ayarına hiçbir şey yapmaz.
/// </summary>
internal static class IdentifyOverlay
{
    private static readonly List<WinForms.Form> Cards = [];
    private static WinForms.Timer? _timer;

    internal static int Show(IEnumerable<(string Number, string Name, string Uid, string Gdi)> targets)
    {
        CloseAll();
        foreach (var target in targets)
        {
            var screen = WinForms.Screen.AllScreens.FirstOrDefault(s =>
                string.Equals(s.DeviceName, target.Gdi, StringComparison.OrdinalIgnoreCase));
            if (screen is null) continue;
            var card = new Card(target.Number, target.Name, target.Uid, screen.Bounds);
            Cards.Add(card);
            card.Show();
        }
        if (Cards.Count > 0)
        {
            _timer = new WinForms.Timer { Interval = 4000 };
            _timer.Tick += (_, _) => CloseAll();
            _timer.Start();
        }
        return Cards.Count;
    }

    internal static void CloseAll()
    {
        _timer?.Stop();
        _timer?.Dispose();
        _timer = null;
        foreach (var card in Cards.ToArray())
        {
            try { card.Close(); card.Dispose(); } catch { /* Kapanırken oluşan hata önemsiz. */ }
        }
        Cards.Clear();
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class Card : WinForms.Form
    {
        private const int Width0 = 300, Height0 = 240;
        private static Color Accent => ThemeManager.DarkAccentDrawing;
        private readonly string _number;
        private readonly string _name;
        private readonly string _uid;

        internal Card(string number, string name, string uid, Rectangle screenBounds)
        {
            _number = number;
            _name = name;
            _uid = uid;
            FormBorderStyle = WinForms.FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = WinForms.FormStartPosition.Manual;
            Size = new Size(Width0, Height0);
            Location = new Point(screenBounds.Left + (screenBounds.Width - Width0) / 2,
                screenBounds.Top + (screenBounds.Height - Height0) / 2);
            BackColor = Color.FromArgb(20, 31, 48);
            DoubleBuffered = true;
            using var shape = RoundedRect(new Rectangle(0, 0, Width0, Height0), 24);
            Region = new System.Drawing.Region(shape);
            Click += (_, _) => CloseAll();
        }

        protected override bool ShowWithoutActivation => true;

        protected override WinForms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnPaint(WinForms.PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = new System.Drawing.Pen(Accent, 4))
            using (var path = RoundedRect(new Rectangle(2, 2, Width0 - 5, Height0 - 5), 22))
                g.DrawPath(border, path);
            using var numberFont = new Font("Segoe UI", 110, FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel);
            using var nameFont = new Font("Segoe UI Semibold", 22, FontStyle.Regular, System.Drawing.GraphicsUnit.Pixel);
            var flags = WinForms.TextFormatFlags.HorizontalCenter | WinForms.TextFormatFlags.VerticalCenter |
                WinForms.TextFormatFlags.NoPadding | WinForms.TextFormatFlags.SingleLine;
            WinForms.TextRenderer.DrawText(g, _number, numberFont, new Rectangle(0, 10, Width0, 140), Accent, flags);
            WinForms.TextRenderer.DrawText(g, _name, nameFont, new Rectangle(0, 152, Width0, 34),
                Color.FromArgb(243, 247, 252), flags);
            using var uidFont = new Font("Segoe UI Semibold", 20, FontStyle.Regular, System.Drawing.GraphicsUnit.Pixel);
            WinForms.TextRenderer.DrawText(g, _uid, uidFont, new Rectangle(0, 190, Width0, 32),
                Color.FromArgb(189, 202, 221), flags);
        }
    }
}
