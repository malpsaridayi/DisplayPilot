using System.Windows;

namespace DisplayPilot.App;

public partial class MainWindow
{
    /// <summary>Sürüm numarasına tıklanınca güncellemeleri denetler (yalnızca kullanıcı isteğiyle ağa çıkar).</summary>
    private void Version_Click(object sender, RoutedEventArgs e)
    {
        var window = new UpdateWindow(this, () => _busy);
        window.ShowDialog();
        if (window.InstallStarted) ExitApplication();
    }
}