using DisplayPilot.Core;
using DisplayPilot.Windows;

if (args.Length != 3 || args[0] is not ("--roundtrip" or "--return-desktop"))
{
    Console.Error.WriteLine("Usage: DisplayPilot.TransitionTest --roundtrip|--return-desktop <confirmed-profiles.json> <DisplayPilot.Recovery.exe>");
    return 1;
}

try
{
    string profilePath = Path.GetFullPath(args[1]);
    string recoveryExe = Path.GetFullPath(args[2]);
    if (!File.Exists(recoveryExe)) throw new FileNotFoundException("Recovery executable is required.", recoveryExe);
    var document = await new JsonProfileStore(profilePath).LoadAsync();
    var console = document.Profiles.Single(x => x.Kind == DisplayProfileKind.Console);
    var desktop = document.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop);
    var coordinator = new DisplayTransitionCoordinator();
    string pointerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DisplayPilot", "last-desktop-snapshot.txt");

    async Task<bool> RunDesktop(SavedNativeTopology saved)
    {
        var preview = coordinator.Preview(desktop, document.Identities, saved);
        Console.WriteLine($"Masaüstü ön doğrulama: {preview.Outcome} — {preview.Message}");
        if (preview.Outcome != DisplayTransitionOutcome.PreviewValid) return false;
        var result = await coordinator.ApplyVerifiedAsync(desktop, document.Identities,
            saved, recoveryExe);
        Console.WriteLine($"Masaüstü sonucu: {result.Outcome} — {result.Message}");
        return result.Outcome == DisplayTransitionOutcome.AppliedConfirmed;
    }

    LocalSessionGuard.Check();
    if (args[0] == "--return-desktop")
    {
        if (!File.Exists(pointerPath))
            throw new FileNotFoundException("Saved Desktop snapshot pointer is missing.", pointerPath);
        var saved = NativeTopologySnapshotCodec.Read(File.ReadAllText(pointerPath).Trim());
        Console.WriteLine("Masaüstü geri dönüş testi ekran yapılandırmasını değiştirecek. Başlamak için BASLAT yazın:");
        if (Console.ReadLine()?.Trim() != "BASLAT") return 1;
        return await RunDesktop(saved) ? 0 : 2;
    }

    var consolePreview = coordinator.Preview(console, document.Identities);
    Console.WriteLine($"Konsol ön doğrulama: {consolePreview.Outcome} — {consolePreview.Message}");
    if (consolePreview.Outcome != DisplayTransitionOutcome.PreviewValid) return 2;
    Console.WriteLine("Bu kontrollü test monitörlerin görüntü yollarını kapatıp yalnız konsol (TV) ekranını etkinleştirecek.");
    Console.WriteLine("Ekran yapılandırmasını değiştirmek için BASLAT yazın:");
    if (Console.ReadLine()?.Trim() != "BASLAT") return 1;
    var consoleResult = await coordinator.ApplyVerifiedAsync(console, document.Identities,
        null, recoveryExe, onSnapshotReady: path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pointerPath)!);
            File.WriteAllText(pointerPath, path);
        });
    Console.WriteLine($"Konsol sonucu: {consoleResult.Outcome} — {consoleResult.Message}");
    if (consoleResult.Outcome != DisplayTransitionOutcome.AppliedConfirmed ||
        consoleResult.RecoverySnapshotPath is null) return 2;
    var desktopSnapshot = NativeTopologySnapshotCodec.Read(consoleResult.RecoverySnapshotPath);
    Console.WriteLine("TV üzerinde Enter'a basınca üç monitöre dönüş testi başlayacak. Daha sonra dönmek için");
    Console.WriteLine("--return-desktop komutunu kullanabilirsiniz.");
    Console.ReadLine();
    return await RunDesktop(desktopSnapshot) ? 0 : 2;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    return 3;
}
