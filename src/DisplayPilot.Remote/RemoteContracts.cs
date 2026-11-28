namespace DisplayPilot.Remote;

/// <summary>Telefonda gösterilen bir ekran satırı.</summary>
public sealed record RemoteDisplay(string Name, string Model, string Position, string Connection,
    string Resolution, string Coordinates, bool IsActive, bool IsPrimary);

/// <summary>Telefondan uygulanabilen düzen. Id: "desktop", "console" veya "custom:&lt;ad&gt;".</summary>
public sealed record RemoteProfile(string Id, string Name, string Kind, string Summary, bool IsActive);

public sealed record RemoteStatus(string Kind, string Heading, string Message);

/// <summary>Telefona verilen anlık durum; masaüstü uygulamasının görünümünü yansıtır.</summary>
public sealed record RemoteState(
    bool NeedsSetup, string Layout, string LayoutName, bool Busy, bool ConsoleAvailable,
    string Version, string Language, bool IsDark, string Palette,
    IReadOnlyDictionary<string, string> Colors,
    IReadOnlyList<RemoteDisplay> Displays, IReadOnlyList<RemoteProfile> Profiles,
    RemoteStatus Status, string RecoveryHotkey);

public sealed record RemoteApplyResult(bool Success, string Kind, string Heading, string Message);

/// <summary>Sunucunun masaüstü uygulamasından beklediği işlemler. Tüm çağrılar UI iş parçacığına yönlendirilir.</summary>
public interface IRemoteHost
{
    /// <param name="language">Telefonun seçtiği dil kodu; boşsa bilgisayarın dili.</param>
    Task<RemoteState> GetStateAsync(string? language);

    /// <summary>Düzeni, yerel arayüzdeki ile aynı güvenli geçiş yoluyla uygular (ön doğrulama, doğrulama, geri alma).</summary>
    Task<RemoteApplyResult> ApplyAsync(string profileId, CancellationToken cancellationToken);

    /// <summary>Geçişten önceki çalışan düzene döner (kurtarma kısayoluyla aynı işlem).</summary>
    Task<RemoteApplyResult> RecoverAsync(CancellationToken cancellationToken);

    /// <summary>Yeni bir cihazın eşleşmesi için bilgisayarda kullanıcıdan onay ister; true = izin verildi.</summary>
    Task<bool> ApprovePairingAsync(string deviceName, string remoteAddress, CancellationToken cancellationToken);

    /// <summary>Uzak işlemleri yerel günlüğe yazar.</summary>
    void Log(string kind, string message);
}