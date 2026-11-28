using System.IO;
using DisplayPilot.Remote;

namespace DisplayPilot.App;

/// <summary>Uzaktan kontrol sunucusunun ömrünü yönetir: eşleşmiş cihaz deposu, eşleştirme kodları ve sunucu.</summary>
internal sealed class RemoteService : IAsyncDisposable
{
    private readonly IRemoteHost _host;
    private readonly int _port;
    private RemoteServer? _server;

    internal RemoteService(IRemoteHost host, string dataDirectory, int port)
    {
        _host = host;
        _port = port;
        DataDirectory = dataDirectory;
        Store = new PairingStore(Path.Combine(dataDirectory, "remote-devices.json"));
        Sessions = new PairingSessions();
        Store.Changed += () => StateChanged?.Invoke();
    }

    internal string DataDirectory { get; }
    internal PairingStore Store { get; }
    internal PairingSessions Sessions { get; }
    internal bool IsRunning => _server?.IsRunning == true;
    internal string? Error { get; private set; }
    internal IReadOnlyList<string> Urls => _server?.Urls() ?? [];

    /// <summary>Çalışma durumu veya cihaz listesi değişince tetiklenir (herhangi bir iş parçacığında).</summary>
    internal event Action? StateChanged;

    internal async Task StartAsync()
    {
        if (IsRunning) return;
        Error = null;
        try
        {
            _server = new RemoteServer(_host, Store, Sessions, new RemoteServerOptions { DataDirectory = DataDirectory, Port = _port });
            await _server.StartAsync();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            if (_server is not null) { await _server.DisposeAsync(); _server = null; }
        }
        StateChanged?.Invoke();
    }

    internal async Task StopAsync()
    {
        Sessions.Cancel();
        if (_server is not null) { await _server.DisposeAsync(); _server = null; }
        StateChanged?.Invoke();
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}

/// <summary>Sunucunun masaüstü uygulamasından istediği işlemleri ana pencereye (UI iş parçacığında) yönlendirir.</summary>
internal sealed class RemoteHostAdapter(MainWindow window) : IRemoteHost
{
    public Task<RemoteState> GetStateAsync(string? language) => window.Dispatcher.InvokeAsync(() => window.BuildRemoteState(language)).Task;

    public async Task<RemoteApplyResult> ApplyAsync(string profileId, CancellationToken cancellationToken) =>
        await await window.Dispatcher.InvokeAsync(() => window.RemoteApplyAsync(profileId));

    public async Task<RemoteApplyResult> RecoverAsync(CancellationToken cancellationToken) =>
        await await window.Dispatcher.InvokeAsync(window.RemoteRecoverAsync);

    public async Task<bool> ApprovePairingAsync(string deviceName, string remoteAddress, CancellationToken cancellationToken) =>
        await await window.Dispatcher.InvokeAsync(() => window.RemoteApproveAsync(deviceName, remoteAddress, cancellationToken));

    public void Log(string kind, string message) => LocalEventLog.Write(kind, message);
}