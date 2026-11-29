using DisplayPilot.Windows;
using DisplayPilot.Core;

if (!((args.Length == 1 && args[0] is "--inspect" or "--dump-paths" or "--inspect-database" or "--validate-current" or "--validate-hdmi-candidate" or "--session-check") ||
      (args.Length == 2 && args[0] is "--save-snapshot" or "--check-profiles" or "--preview-console") ||
      (args.Length == 3 && args[0] == "--preview-console-snapshot")))
{
    Console.Error.WriteLine("Usage: DisplayPilot.Windows.DryRun --inspect|--dump-paths|--inspect-database|--validate-current|--validate-hdmi-candidate|--session-check|--save-snapshot <file>|--check-profiles <file>|--preview-console <profiles>|--preview-console-snapshot <profiles> <snapshot>");
    return 1;
}
try
{
    var capture = new DisplayConfigReader().Capture();
    Console.WriteLine($"Active paths: {capture.ActivePathCount}; detected targets: {capture.DomainSnapshot.Displays.Count}");
    foreach (var display in capture.DomainSnapshot.Displays)
        Console.WriteLine($"{display.State}: {display.MonitorDevicePath} | {display.Connection} | {display.AdapterId}/{display.TargetId}");
    if (args[0] == "--dump-paths")
        foreach (var path in capture.PathDiagnostics) Console.WriteLine(path);
    if (args[0] == "--inspect-database")
        foreach (var path in new DisplayConfigReader().ReadSavedDisplayPaths())
            Console.WriteLine("Saved: " + path);
    if (args[0] == "--validate-current")
    {
        new NativeDisplayConfigAdapter().ValidateCurrent(capture);
        Console.WriteLine("SDC_VALIDATE succeeded for the current active topology. No apply was requested.");
    }
    if (args[0] == "--session-check")
    {
        LocalSessionGuard.Check();
        Console.WriteLine("Local interactive console session confirmed.");
    }
    if (args[0] == "--validate-hdmi-candidate")
    {
        var candidates = capture.DomainSnapshot.Displays
            .Where(x => x.State == DisplayPilot.Core.DisplayState.DetectedInactive &&
                        x.Connection == "HDMI" && x.MonitorDevicePath is not null).ToArray();
        if (candidates.Length != 1)
            throw new InvalidOperationException("Expected exactly one detected inactive HDMI candidate.");
        var proposal = new DisplayConfigProposalBuilder()
            .CandidateValidationOnly(capture, candidates[0].MonitorDevicePath!);
        new NativeDisplayConfigAdapter().Validate(proposal);
        Console.WriteLine("SDC_VALIDATE accepted the HDMI candidate. Identity remains unconfirmed; no apply was requested.");
    }
    if (args[0] == "--save-snapshot")
    {
        NativeTopologySnapshotCodec.Write(args[1], SavedNativeTopology.FromCapture(capture));
        Console.WriteLine($"Native snapshot saved and verified: {args[1]}");
        _ = NativeTopologySnapshotCodec.Read(args[1]);
    }
    if (args[0] == "--check-profiles")
    {
        var document = await new JsonProfileStore(args[1]).LoadAsync();
        foreach (var profile in document.Profiles)
        {
            var plan = new ProfilePlanner().Plan(profile, capture.DomainSnapshot, document.Identities);
            Console.WriteLine($"{profile.Name}: {plan.Status}");
            foreach (var reason in plan.Reasons) Console.WriteLine($"  {reason}");
        }
    }
    if (args[0] == "--preview-console")
    {
        var document = await new JsonProfileStore(args[1]).LoadAsync();
        var profile = document.Profiles.Single(x => x.Kind == DisplayProfileKind.Console);
        var preview = new DisplayTransitionCoordinator().Preview(profile, document.Identities);
        Console.WriteLine($"Console preview: {preview.Outcome} — {preview.Message}");
        return preview.Outcome == DisplayTransitionOutcome.PreviewValid ? 0 : 2;
    }
    if (args[0] == "--preview-console-snapshot")
    {
        var document = await new JsonProfileStore(args[1]).LoadAsync();
        var profile = document.Profiles.Single(x => x.Kind == DisplayProfileKind.Console);
        var saved = NativeTopologySnapshotCodec.Read(args[2]);
        var proposal = new DisplayConfigProposalBuilder().RestoreSavedProfile(capture,
            saved, profile, document.Identities);
        new NativeDisplayConfigAdapter().Validate(proposal);
        Console.WriteLine("SDC_VALIDATE accepted the temporary Console snapshot. No apply was requested.");
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    return 2;
}
