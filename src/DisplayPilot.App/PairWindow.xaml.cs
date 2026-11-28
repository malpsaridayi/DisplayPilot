using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DisplayPilot.Core;
using DisplayPilot.Remote;
using QRCoder;

namespace DisplayPilot.App;

/// <summary>Telefon eşleştirme penceresi: tek kullanımlık kodu QR olarak gösterir (3 dakika geçerli).</summary>
internal partial class PairWindow : Window
{
    private readonly RemoteService _service;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly IReadOnlyList<string> _urls;
    private string _code = "";

    internal PairWindow(Window owner, RemoteService service)
    {
        InitializeComponent();
        Owner = owner;
        _service = service;
        _urls = service.Urls.OrderBy(u => u.Contains("//192.168.") ? 0 : 1).ToArray();
        if (_urls.Count > 1)
        {
            AddressBox.ItemsSource = _urls;
            AddressBox.SelectedIndex = 0;
            AddressBox.Visibility = Visibility.Visible;
        }
        // Kod kullanılınca (telefon eşleşmeyi başlattığında) pencere kapanır; onay penceresi bilgisayarda açılır.
        _service.Sessions.Ended += OnEnded;
        _timer.Tick += (_, _) => UpdateCountdown();
        SourceInitialized += (_, _) => WindowChromeTheme.Apply(this);
        Closed += (_, _) => { _timer.Stop(); _service.Sessions.Ended -= OnEnded; _service.Sessions.Cancel(); };
        NewCode();
        _timer.Start();
    }

    private void OnEnded() => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_service.Sessions.IsActive) return; // yeni kod başlatıldı
        if (IsVisible && DateTimeOffset.UtcNow < (_expiry ?? DateTimeOffset.MinValue)) Close(); // kod harcandı
        else UpdateCountdown();
    }));

    private DateTimeOffset? _expiry;

    private void NewCode()
    {
        var (code, expires) = _service.Sessions.Start();
        _code = code;
        _expiry = expires;
        CodeText.Text = PairingSessions.Format(code);
        Render();
        UpdateCountdown();
    }

    private void Render()
    {
        if (_urls.Count == 0 || _code.Length == 0) return;
        string baseUrl = AddressBox.SelectedItem as string ?? _urls[0];
        string url = baseUrl + "/#pair=" + _code;
        UrlText.Text = baseUrl;
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        byte[] png = new PngByteQRCode(data).GetGraphic(12);
        var image = new BitmapImage();
        using (var stream = new MemoryStream(png))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
        }
        image.Freeze();
        QrImage.Source = image;
    }

    private void UpdateCountdown()
    {
        var left = (_expiry ?? DateTimeOffset.MinValue) - DateTimeOffset.UtcNow;
        bool expired = left <= TimeSpan.Zero;
        ExpiresText.Text = expired ? Loc.T("remote_pair_expired") : Loc.F("remote_pair_expires", $"{(int)left.TotalMinutes}:{left.Seconds:00}");
        QrImage.Opacity = expired ? 0.25 : 1;
    }

    private void Address_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => Render();
    private void NewCode_Click(object sender, RoutedEventArgs e) => NewCode();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}