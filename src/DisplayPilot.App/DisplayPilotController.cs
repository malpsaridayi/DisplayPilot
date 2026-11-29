using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DisplayPilot.Core;
using DisplayPilot.Windows;

namespace DisplayPilot.App;

internal sealed class DisplayPilotController
{
    // Veri klasörü DISPLAYPILOT_DATA_DIR ile değiştirilebilir (taşınabilir kullanım veya ilk açılışı denemek için).
    private readonly string _directory =
        Environment.GetEnvironmentVariable("DISPLAYPILOT_DATA_DIR") is { Length: > 0 } custom ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayPilot");
    private readonly DisplayConfigReader _reader = new();
    private readonly DisplayTransitionCoordinator _transitions = new();
    private JsonProfileStore? _store;
    private ProfileStoreDocument _document = ProfileStoreDocument.Empty;

    internal IReadOnlyList<DisplayProfile> Profiles => _document.Profiles;
    internal IReadOnlyList<DisplayIdentity> Identities => _document.Identities;
    internal string RecoveryExecutable => Path.Combine(AppContext.BaseDirectory, "DisplayPilot.Recovery.exe");
    internal string PreviousWorkingSnapshot => Path.Combine(_directory, "last-working.bin");
    private string ConsoleSnapshot => Path.Combine(_directory, "last-console.bin");

    internal async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, "profiles.json");
        _store = new JsonProfileStore(path);
        // Dosya yoksa (ilk açılış) hiçbir ekran tanımlı değildir; kullanıcı kurulum penceresinde eşleştirir.
        _document = File.Exists(path) ? await _store.LoadAsync() : ProfileStoreDocument.Empty;
        // Ad, rol ve sıra alanı olmayan eski kayıtları tamamlar. Önce özgün dosyanın yedeğini alır.
        var (upgraded, changed) = LegacyIdentityUpgrader.Upgrade(_document);
        if (changed)
        {
            string backup = path + ".before-upgrade.bak";
            if (!File.Exists(backup)) File.Copy(path, backup);
            await _store.SaveAsync(upgraded);
            _document = upgraded;
        }
    }

    /// <summary>Onaylı ekran kimliği veya Çoklu Ekran profili yoksa kurulum gerekir.</summary>
    internal bool NeedsSetup =>
        _document.Identities.Count == 0 || !_document.Profiles.Any(x => x.Kind == DisplayProfileKind.Desktop);

    /// <summary>Profil gerektirmeden Windows'un ekran durumunu okur (kurulum için).</summary>
    internal TopologyCapture CaptureForSetup() => _reader.Capture();

    /// <summary>
    /// Kurulum penceresi için algılanan ekranları ve her biri için önerilen ad, rol ve dahil etme durumunu verir.
    /// Daha önce eşleştirilmiş ekranlar kayıtlı bilgileriyle gelir.
    /// </summary>
    internal (IReadOnlyList<SetupDisplay> Displays, IReadOnlyList<SetupRow> Rows) SetupRows(TopologyCapture capture)
    {
        var displays = capture.DomainSnapshot.Displays
            .Where(d => d.TargetAvailable && !string.IsNullOrWhiteSpace(d.MonitorDevicePath))
            .Select(d =>
            {
                var detail = capture.ActiveDisplayDetails.FirstOrDefault(x =>
                    string.Equals(x.MonitorDevicePath, d.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
                return new SetupDisplay(d, d.State == DisplayState.Active, detail?.X);
            })
            .OrderBy(x => x.IsActive ? 0 : 1).ThenBy(x => x.X ?? int.MaxValue).ThenBy(x => x.Observation.TargetId)
            .ToArray();

        // Önerilen adlar: açık monitörler soldan sağa konumlarına göre, diğerleri sıra numarasıyla.
        var suggestedMonitors = displays.Where(x => x.IsActive && SetupBuilder.SuggestRole(x.Observation) == DisplayRole.Monitor)
            .Select(x => x.Observation.MonitorDevicePath!).ToList();
        string SuggestName(SetupDisplay d, int index)
        {
            if (SetupBuilder.SuggestRole(d.Observation) == DisplayRole.Console) return "TV";
            int pos = suggestedMonitors.IndexOf(d.Observation.MonitorDevicePath!);
            if (pos < 0) return Loc.F("display_n", index + 1);
            return suggestedMonitors.Count switch
            {
                2 => pos == 0 ? Loc.T("pos_left") : Loc.T("pos_right"),
                3 => pos switch { 0 => Loc.T("pos_left"), 1 => Loc.T("pos_middle"), _ => Loc.T("pos_right") },
                _ => Loc.F("display_n", pos + 1)
            };
        }

        var rows = new List<SetupRow>();
        for (int i = 0; i < displays.Length; i++)
        {
            var display = displays[i];
            var anchor = capture.ActiveScreenAnchors.FirstOrDefault(x =>
                string.Equals(x.MonitorDevicePath, display.Observation.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            var saved = _document.Identities.FirstOrDefault(x =>
                string.Equals(x.MonitorDevicePath, display.Observation.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            var row = new SetupRow(display, (i + 1).ToString(), anchor?.GdiDeviceName)
            {
                Name = !string.IsNullOrWhiteSpace(saved?.DisplayName) ? saved!.DisplayName! : SuggestName(display, i),
                RoleIndex = (saved?.EffectiveRole() ?? SetupBuilder.SuggestRole(display.Observation)) == DisplayRole.Console ? 1 : 0
            };
            rows.Add(row);
        }
        return (displays, rows);
    }

    /// <summary>Kurulum kararlarını doğrulayıp kimlik ve profilleri kaydeder. Özgün dosyanın yedeğini alır.</summary>
    internal async Task CompleteSetupAsync(IReadOnlyList<SetupDisplay> displays, IReadOnlyList<SetupChoice> choices)
    {
        var updated = SetupBuilder.Build(displays, choices, _document);
        string path = Path.Combine(_directory, "profiles.json");
        if (File.Exists(path))
            File.Copy(path, path + ".before-setup.bak", overwrite: true);
        var oldMonitors = _document.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Desktop)?.ActiveScreenIds
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        await _store!.SaveAsync(updated);
        _document = updated;
        // Çoklu Ekran referans düzeni değiştiyse eski, artık uyumsuz kaydı sil; yeni düzen açıkken kendiliğinden yeniden yazılır.
        var newMonitors = updated.Profiles.First(x => x.Kind == DisplayProfileKind.Desktop).ActiveScreenIds;
        if (oldMonitors is null || !oldMonitors.SetEquals(newMonitors))
        {
            foreach (string stale in new[] { "last-desktop.bin", "last-desktop-snapshot.txt" })
            {
                string file = Path.Combine(_directory, stale);
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }

    internal TopologyCapture Capture()
    {
        var capture = _reader.Capture();
        var desktop = _document.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop);
        if (MatchesActive(capture, desktop))
        {
            string snapshot = Path.Combine(_directory, "last-desktop.bin");
            NativeTopologySnapshotCodec.Write(snapshot, SavedNativeTopology.FromCapture(capture));
            File.WriteAllText(Path.Combine(_directory, "last-desktop-snapshot.txt"), snapshot);
        }
        else if (_document.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Console) is { } console &&
            MatchesActive(capture, console))
            NativeTopologySnapshotCodec.Write(ConsoleSnapshot, SavedNativeTopology.FromCapture(capture));
        return capture;
    }

    internal IReadOnlyList<DisplayCard> Cards(TopologyCapture capture)
    {
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        var cards = capture.DomainSnapshot.Displays.Select((display, index) =>
        {
            var resolution = resolved[index];
            var identity = resolution.Status == IdentityResolutionStatus.Resolved
                ? _document.Identities.FirstOrDefault(x => x.ScreenId == resolution.ScreenId) : null;
            string screenId = identity?.ScreenId ?? "unknown";
            var detail = capture.ActiveDisplayDetails.FirstOrDefault(x =>
                string.Equals(x.MonitorDevicePath, display.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            var role = identity?.EffectiveRole();
            string model = !string.IsNullOrWhiteSpace(display.FriendlyName) ? display.FriendlyName!
                : role == DisplayRole.Console ? "TV" : Loc.T("role_monitor");
            string position = string.IsNullOrWhiteSpace(identity?.DisplayName) ? "—" : identity!.DisplayName!;
            string name = identity is null ? Loc.T("card_unknown")
                : position == "—" ? model : $"{model} · {position}";
            bool isActive = display.State == DisplayState.Active;
            string mode = detail is null ? Loc.T("state_nopath") :
                $"{detail.Width} × {detail.Height} · {detail.RefreshHz:0.##} Hz · ({detail.X}, {detail.Y})";
            // Önce monitörler (kayıtlı sıraya göre), sonra konsol ekranları, en sonda kimliği belirsizler.
            int sortKey = identity is null ? 20000
                : (role == DisplayRole.Console ? 10000 : 0) + (identity.Order ?? 5000);
            return new DisplayCard(name, screenId, display.TargetId, display.Connection, isActive, mode,
                detail?.IsPrimary == true, resolution.Status, model, position, role, "?", sortKey);
        }).OrderBy(x => x.SortKey).ToArray();
        return cards.Select((card, i) => card with { Number = (i + 1).ToString() }).ToArray();
    }

    /// <summary>Kayıtlı rolü Monitör olan ekranları, kayıtlı sıraya göre verir (monitör seçimi kartları için).</summary>
    internal IReadOnlyList<MonitorOption> MonitorOptions(TopologyCapture capture)
    {
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        return _document.Identities.Where(x => x.UserConfirmed && x.EffectiveRole() == DisplayRole.Monitor)
            .OrderBy(x => x.Order ?? 5000)
            .Select(identity =>
            {
                var match = resolved.FirstOrDefault(r => r.Status == IdentityResolutionStatus.Resolved && r.ScreenId == identity.ScreenId);
                var display = match is null ? null : capture.DomainSnapshot.Displays[match.ObservationIndex];
                var detail = display is null ? null : capture.ActiveDisplayDetails.FirstOrDefault(x =>
                    string.Equals(x.MonitorDevicePath, display.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
                string model = !string.IsNullOrWhiteSpace(display?.FriendlyName) ? display!.FriendlyName! : Loc.T("role_monitor");
                uint? target = display?.TargetId ?? identity.LastTargetId;
                double aspect = detail is { Height: > 0 } ? (double)detail.Width / detail.Height : 16.0 / 9.0;
                return new MonitorOption(identity.ScreenId,
                    string.IsNullOrWhiteSpace(identity.DisplayName) ? identity.ScreenId : identity.DisplayName!,
                    model, target is null ? "" : $"UID{target}", Math.Clamp(aspect, 1.2, 2.6),
                    display?.State == DisplayState.Active);
            }).ToArray();
    }

    /// <summary>Konsol (TV) ekranının Windows'taki adı; ses çıkışını bu adla eşleştirmek için kullanılır.</summary>
    internal string? ConsoleFriendlyName()
    {
        var capture = _reader.Capture();
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        foreach (var r in resolved.Where(x => x.Status == IdentityResolutionStatus.Resolved))
            if (_document.Identities.Any(x => x.ScreenId == r.ScreenId && x.EffectiveRole() == DisplayRole.Console))
                return capture.DomainSnapshot.Displays[r.ObservationIndex].FriendlyName;
        return null;
    }

    /// <summary>Kimliği doğrulanmış etkin bir konsol (TV) ekranı var mı?</summary>
    internal bool IsConsoleActive(TopologyCapture capture) => AnyActive(capture, DisplayRole.Console);

    /// <summary>Etkin ekranlar arasında kimliği doğrulanmış bir monitör var mı?</summary>
    internal bool IsMonitorActive(TopologyCapture capture) => AnyActive(capture, DisplayRole.Monitor);

    private bool AnyActive(TopologyCapture capture, DisplayRole role)
    {
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        return resolved.Any(r => r.Status == IdentityResolutionStatus.Resolved &&
            capture.DomainSnapshot.Displays[r.ObservationIndex].State == DisplayState.Active &&
            _document.Identities.Any(x => x.ScreenId == r.ScreenId && x.EffectiveRole() == role));
    }

    /// <summary>Karar penceresinin çizimi için tüm kayıtlı ekranları, açık olanlar işaretli olarak verir.</summary>
    internal IReadOnlyList<DialogScreen> DialogScreens(TopologyCapture capture, IReadOnlyCollection<string> activeIds)
    {
        var aspects = MonitorOptions(capture).ToDictionary(x => x.ScreenId, x => x.Aspect);
        return _document.Identities.Where(x => x.UserConfirmed)
            .OrderBy(x => x.EffectiveRole() == DisplayRole.Console ? 1 : 0).ThenBy(x => x.Order ?? 5000)
            .Select(x => new DialogScreen(
                string.IsNullOrWhiteSpace(x.DisplayName) ? x.ScreenId : x.DisplayName!,
                aspects.TryGetValue(x.ScreenId, out double aspect) ? aspect : 16.0 / 9.0,
                activeIds.Contains(x.ScreenId, StringComparer.OrdinalIgnoreCase),
                x.EffectiveRole() == DisplayRole.Console)).ToArray();
    }

    /// <summary>Verilen ekran kimliklerinden en az biri belirtilen role sahip mi?</summary>
    internal bool ContainsRole(IEnumerable<string> screenIds, DisplayRole role) =>
        screenIds.Any(id => _document.Identities.Any(x =>
            string.Equals(x.ScreenId, id, StringComparison.OrdinalIgnoreCase) && x.EffectiveRole() == role));

    /// <summary>Kayıtlı bir konsol (TV) ekranı tanımlı mı?</summary>
    internal bool HasConsoleIdentity => _document.Identities.Any(x => x.UserConfirmed && x.EffectiveRole() == DisplayRole.Console);
    internal bool MatchesActive(TopologyCapture capture, DisplayProfile profile)
    {
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        var active = resolved.Where(x => capture.DomainSnapshot.Displays[x.ObservationIndex].State == DisplayState.Active)
            .ToArray();
        return active.Length == profile.ActiveScreenIds.Count &&
            active.All(x => x.Status == IdentityResolutionStatus.Resolved &&
                profile.ActiveScreenIds.Contains(x.ScreenId!, StringComparer.OrdinalIgnoreCase));
    }

    internal bool HasConsoleSnapshot
    {
        get
        {
            try { return File.Exists(ConsoleSnapshot) && NativeTopologySnapshotCodec.Read(ConsoleSnapshot) is not null; }
            catch (Exception ex) when (ex is IOException or InvalidDataException) { return false; }
        }
    }

    internal DisplayTransitionExecutionResult Preview(DisplayProfile profile, bool temporaryConsole = false)
    {
        SavedNativeTopology? saved = profile.Kind == DisplayProfileKind.Console
            ? temporaryConsole ? LoadConsole() : null : LoadSaved(profile);
        if (profile.Kind == DisplayProfileKind.Console && temporaryConsole && saved is null)
            return new(DisplayTransitionOutcome.Rejected, Loc.T("ctl_no_console_snapshot"));
        return _transitions.Preview(profile, _document.Identities, saved);
    }

    internal async Task<DisplayTransitionExecutionResult> SwitchAsync(DisplayProfile profile,
        bool persistToDatabase = true)
    {
        var current = _reader.Capture();
        if (MatchesActive(current, profile))
            return new(DisplayTransitionOutcome.Rejected, Loc.T("ctl_already_active"));
        SavedNativeTopology? saved = profile.Kind == DisplayProfileKind.Console
            ? persistToDatabase ? null : LoadConsole() : LoadSaved(profile);
        if (profile.Kind == DisplayProfileKind.Console && !persistToDatabase && saved is null)
            return new(DisplayTransitionOutcome.Rejected, Loc.T("ctl_no_console_snapshot"));
        if (profile.Kind != DisplayProfileKind.Console && saved is null)
            return new(DisplayTransitionOutcome.Rejected, Loc.T("ctl_no_snapshot"));
        return await _transitions.ApplyVerifiedAsync(profile, _document.Identities,
            saved, RecoveryExecutable,
            onSnapshotReady: path => NativeTopologySnapshotCodec.Write(
                PreviousWorkingSnapshot, NativeTopologySnapshotCodec.Read(path)),
            persistToDatabase: persistToDatabase);
    }

    internal Task<DisplayTransitionExecutionResult> RestorePreviousAsync(bool persistToDatabase = true)
    {
        // Kurtarma her zaman son çalışan Çoklu Ekran düzenine döner (önceki düzene değil): TV açıkken "önceki" yine TV olabilir.
        // Kayıtlı Çoklu Ekran düzeni yoksa son çalışan düzene düşülür.
        SavedNativeTopology? previous = LoadSaved(_document.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop))
            ?? (File.Exists(PreviousWorkingSnapshot) ? NativeTopologySnapshotCodec.Read(PreviousWorkingSnapshot) : null);
        if (previous is null)
            return Task.FromResult(new DisplayTransitionExecutionResult(DisplayTransitionOutcome.Rejected,
                Loc.T("ctl_no_prev")));
        return _transitions.RestorePreviousAsync(previous,
            _document.Identities, RecoveryExecutable, persistToDatabase);
    }

    /// <summary>Etkin ekranların gerçek Windows koordinatlarını, mini harita çizimi için verir.</summary>
    internal IReadOnlyList<TopologyItem> TopologyItems(TopologyCapture capture)
    {
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        var items = new List<TopologyItem>();
        foreach (var item in resolved)
        {
            var display = capture.DomainSnapshot.Displays[item.ObservationIndex];
            if (display.State != DisplayState.Active) continue;
            var detail = capture.ActiveDisplayDetails.FirstOrDefault(x =>
                string.Equals(x.MonitorDevicePath, display.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            if (detail is null) continue;
            string label = item.Status == IdentityResolutionStatus.Resolved
                ? _document.Identities.FirstOrDefault(x => x.ScreenId == item.ScreenId)?.DisplayName ?? "?" : "?";
            items.Add(new TopologyItem(label, detail.X, detail.Y, (int)detail.Width, (int)detail.Height, detail.IsPrimary));
        }
        return items;
    }

    /// <summary>Etkin ve kimliği doğrulanmış her ekran için tablo numarasını, adını ve GDI adını verir.</summary>
    internal IReadOnlyList<(string Number, string Name, string Uid, string Gdi)> IdentifyTargets(TopologyCapture capture)
    {
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        var cards = Cards(capture);
        var result = new List<(string, string, string, string)>();
        foreach (var item in resolved)
        {
            var display = capture.DomainSnapshot.Displays[item.ObservationIndex];
            if (display.State != DisplayState.Active || item.Status != IdentityResolutionStatus.Resolved) continue;
            var anchor = capture.ActiveScreenAnchors.FirstOrDefault(x =>
                string.Equals(x.MonitorDevicePath, display.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            var card = cards.FirstOrDefault(x => x.ScreenId == item.ScreenId);
            if (anchor is null || card is null) continue;
            result.Add((card.Number, card.Name, card.Uid, anchor.GdiDeviceName));
        }
        return result;
    }

    /// <summary>Bir profilin ekran kümesini markasız, kısa bir metinle özetler (ör. "3 monitör", "Yalnız TV").</summary>
    internal string DescribeProfileScreens(DisplayProfile profile)
    {
        int monitors = 0, consoles = 0;
        foreach (string id in profile.ActiveScreenIds)
        {
            var identity = _document.Identities.FirstOrDefault(x => string.Equals(x.ScreenId, id, StringComparison.OrdinalIgnoreCase));
            if (identity?.EffectiveRole() == DisplayRole.Console) consoles++; else monitors++;
        }
        return (monitors, consoles) switch
        {
            (0, > 0) => Loc.T("ctl_tv_only"),
            (> 0, > 0) => monitors == 1 ? Loc.T("ctl_monitors_tv_1") : Loc.F("ctl_monitors_tv", monitors),
            (> 0, 0) => monitors == 1 ? Loc.T("ctl_monitors_1") : Loc.F("ctl_monitors", monitors),
            _ => ""
        };
    }
    internal Task<DisplayTransitionExecutionResult> SaveCurrentBootLayoutAsync() =>
        _transitions.SaveCurrentBootLayoutAsync(_document.Identities, RecoveryExecutable);

    /// <summary>Açılış için kaydedilecek düzeni kısaca anlatır; kaydedilemiyorsa nedenini döndürür.</summary>
    internal (bool CanSave, string Text, IReadOnlyList<string> ActiveIds) DescribeBootLayout(
        TopologyCapture capture, IReadOnlyList<DisplayCard> cards)
    {
        var active = cards.Where(x => x.IsActive).ToArray();
        if (active.Length == 0) return (false, Loc.T("ctl_boot_noactive"), []);
        if (active.Any(x => x.Resolution != IdentityResolutionStatus.Resolved))
            return (false, Loc.T("ctl_boot_unconfirmed"), []);
        string layout = string.Join(", ", active.Select(x => x.Position != "—" ? x.Position : x.Name));
        string? label = null;
        foreach (var profile in _document.Profiles)
            if (MatchesActive(capture, profile))
            {
                label = profile.Kind switch
                {
                    DisplayProfileKind.Desktop => Loc.T("mode_multi"),
                    DisplayProfileKind.Console => Loc.T("mode_console"),
                    _ => Loc.F("ctl_profile_named", profile.Name)
                };
                break;
            }
        return (true, label is null ? layout : $"{label} ({layout})", active.Select(x => x.ScreenId).ToArray());
    }

    internal async Task<DisplayProfile> SaveCustomAsync(string name)
    {
        name = name.Trim();
        if (name.Length is < 2 or > 40 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            _document.Profiles.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Loc.T("ctl_name_invalid"));
        var capture = _reader.Capture();
        var resolved = new DisplayIdentityResolver().Resolve(capture.DomainSnapshot, _document.Identities);
        var active = resolved.Where(x => capture.DomainSnapshot.Displays[x.ObservationIndex].State == DisplayState.Active)
            .ToArray();
        if (active.Length == 0 || active.Any(x => x.Status != IdentityResolutionStatus.Resolved))
            throw new InvalidOperationException(Loc.T("ctl_save_unresolved"));
        string? primaryPath = capture.ActiveDisplayDetails.FirstOrDefault(x => x.IsPrimary)?.MonitorDevicePath;
        var primary = active.FirstOrDefault(x => string.Equals(
            capture.DomainSnapshot.Displays[x.ObservationIndex].MonitorDevicePath,
            primaryPath, StringComparison.OrdinalIgnoreCase))?.ScreenId;
        var profile = new DisplayProfile(name, DisplayProfileKind.Custom,
            active.Select(x => x.ScreenId!).ToArray(), primary);
        string snapshot = CustomSnapshotPath(name);
        NativeTopologySnapshotCodec.Write(snapshot, SavedNativeTopology.FromCapture(capture));
        var updated = _document with { Profiles = _document.Profiles.Append(profile).ToArray() };
        await _store!.SaveAsync(updated);
        _document = updated;
        return profile;
    }

    /// <summary>Özel profili ve ekran düzeni anlık görüntüsünü siler. Masaüstü/Konsol profilleri silinemez.</summary>
    internal async Task DeleteCustomAsync(DisplayProfile profile)
    {
        var target = _document.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Custom &&
            x.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(Loc.T("ctl_delete_missing"));
        var updated = _document with { Profiles = _document.Profiles.Where(x => !ReferenceEquals(x, target)).ToArray() };
        await _store!.SaveAsync(updated);
        _document = updated;
        try { File.Delete(CustomSnapshotPath(target.Name)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Özel profili yeniden adlandırır; anlık görüntü dosyası yeni ada taşınır.</summary>
    internal async Task<DisplayProfile> RenameCustomAsync(DisplayProfile profile, string newName)
    {
        newName = newName.Trim();
        var target = _document.Profiles.FirstOrDefault(x => x.Kind == DisplayProfileKind.Custom &&
            x.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(Loc.T("ctl_rename_missing"));
        if (newName.Length is < 2 or > 40 || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            _document.Profiles.Any(x => !ReferenceEquals(x, target) && x.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Loc.T("ctl_name_invalid"));
        var renamed = target with { Name = newName };
        string from = CustomSnapshotPath(target.Name), to = CustomSnapshotPath(newName);
        if (File.Exists(from) && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) File.Copy(from, to, true);
        var updated = _document with { Profiles = _document.Profiles.Select(x => ReferenceEquals(x, target) ? renamed : x).ToArray() };
        await _store!.SaveAsync(updated);
        _document = updated;
        if (File.Exists(from) && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            try { File.Delete(from); } catch (IOException) { }
        return renamed;
    }

    private SavedNativeTopology? LoadSaved(DisplayProfile profile)
    {
        if (profile.Kind == DisplayProfileKind.Custom)
        {
            string custom = CustomSnapshotPath(profile.Name);
            return File.Exists(custom) ? NativeTopologySnapshotCodec.Read(custom) : null;
        }
        string pointer = Path.Combine(_directory, "last-desktop-snapshot.txt");
        string durable = Path.Combine(_directory, "last-desktop.bin");
        if (File.Exists(pointer))
        {
            string referenced = File.ReadAllText(pointer).Trim();
            if (File.Exists(referenced))
            {
                try { return NativeTopologySnapshotCodec.Read(referenced); }
                catch (InvalidDataException) { /* use the independent durable copy below */ }
            }
        }
        return File.Exists(durable) ? NativeTopologySnapshotCodec.Read(durable) : null;
    }

    private SavedNativeTopology? LoadConsole()
    {
        if (!File.Exists(ConsoleSnapshot)) return null;
        try { return NativeTopologySnapshotCodec.Read(ConsoleSnapshot); }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { return null; }
    }

    private string CustomSnapshotPath(string name)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.ToUpperInvariant())));
        return Path.Combine(_directory, "custom-" + hash + ".bin");
    }
}

internal sealed record TopologyItem(string Label, int X, int Y, int Width, int Height, bool IsPrimary);

internal sealed record MonitorOption(string ScreenId, string Name, string Model, string Uid, double Aspect, bool IsActive);

internal sealed record DisplayCard(string Name, string ScreenId, uint TargetId,
    string Connection, bool IsActive, string Mode, bool IsPrimary, IdentityResolutionStatus Resolution,
    string Model = "", string Position = "—", DisplayRole? Role = null, string Number = "?", int SortKey = int.MaxValue)
{
    public string Uid => $"UID{TargetId}";
    public string State => IsActive ? Loc.T("state_active") : Loc.T("state_detected");
    public string PrimaryText => IsPrimary ? Loc.T("state_primary") : "";
    // Tablo sütunları için Mode metnini ("W × H · Hz · (x, y)") yalnızca görüntü amacıyla ayırır.
    private string[] ModeParts => Mode.Split(" · ");
    public string ResolutionText => ModeParts.Length >= 3 ? $"{ModeParts[0]} / {ModeParts[1]}" : Mode;
    // Konum adı ve model, kayıtlı kimlikten ve Windows'un bildirdiği monitör adından gelir; koda gömülü değildir.
    public string PositionLabel => Position;
    public string ModelText => Model.Length > 0 ? Model : Name;
    public string ConnectionText => Connection.Replace(" external", "", StringComparison.OrdinalIgnoreCase);
    public string PositionText => ModeParts.Length >= 3 ? ModeParts[2] : "—";
    public string IdentityText => Resolution == IdentityResolutionStatus.Resolved ? Loc.T("state_identity_ok") :
        Loc.F("state_identity_bad", Resolution);
}
