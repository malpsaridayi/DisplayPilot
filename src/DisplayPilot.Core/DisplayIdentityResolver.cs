namespace DisplayPilot.Core;

public sealed class DisplayIdentityResolver : IDisplayIdentityResolver
{
    public IReadOnlyList<IdentityResolution> Resolve(DisplaySnapshot snapshot, IReadOnlyList<DisplayIdentity> identities)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(identities);
        var results = new IdentityResolution[snapshot.Displays.Count];
        for (int index = 0; index < snapshot.Displays.Count; index++)
        {
            var observation = snapshot.Displays[index];
            var matches = identities.Select(identity =>
                (Identity: identity, Match: Match(identity, observation)))
                .Where(x => x.Match.Score > 0)
                .ToArray();
            if (matches.Length == 0)
            {
                results[index] = new(index, null, IdentityResolutionStatus.Unknown, "No exact device path, PnP ID or unique EDID serial match.");
                continue;
            }
            var confirmed = matches.Where(x => x.Identity.UserConfirmed).ToArray();
            if (confirmed.Length == 0)
            {
                results[index] = new(index, null, IdentityResolutionStatus.NeedsConfirmation, "Matching identity has not been confirmed by the user.");
                continue;
            }
            int bestScore = confirmed.Max(x => x.Match.Score);
            var best = confirmed.Where(x => x.Match.Score == bestScore).ToArray();
            if (matches.Any(x => !x.Identity.UserConfirmed && x.Match.Score >= bestScore))
            {
                results[index] = new(index, null, IdentityResolutionStatus.NeedsConfirmation,
                    "A matching unconfirmed identity conflicts with the confirmed match.");
                continue;
            }
            if (best.Length != 1)
            {
                results[index] = new(index, null, IdentityResolutionStatus.Ambiguous, "Multiple confirmed identities match this observation.");
                continue;
            }
            results[index] = new(index, best[0].Identity.ScreenId, IdentityResolutionStatus.Resolved, best[0].Match.Evidence);
        }

        // One saved identity may not be assigned to two observed targets.
        foreach (var duplicate in results.Where(x => x.Status == IdentityResolutionStatus.Resolved)
            .GroupBy(x => x.ScreenId!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            foreach (var item in duplicate)
                results[item.ObservationIndex] = new(item.ObservationIndex, null, IdentityResolutionStatus.Ambiguous,
                    $"Saved identity '{duplicate.Key}' matches more than one target.");
        }
        return results;
    }

    private static (int Score, string Evidence) Match(DisplayIdentity saved, DisplayObservation observed)
    {
        bool edidConflicts = Different(saved.EdidManufacturerId, observed.EdidManufacturerId) ||
            Different(saved.EdidProductCodeId, observed.EdidProductCodeId) ||
            (ValidSerial(saved.EdidSerialNumber) && ValidSerial(observed.EdidSerialNumber) &&
             DifferentNonEmpty(saved.EdidSerialNumber, observed.EdidSerialNumber));
        if (EqualNonEmpty(saved.MonitorDevicePath, observed.MonitorDevicePath) &&
            !DifferentNonEmpty(saved.PnpInstanceId, observed.PnpInstanceId) && !edidConflicts)
            return (3, "Exact monitor device interface path.");
        if (EqualNonEmpty(saved.PnpInstanceId, observed.PnpInstanceId) && !edidConflicts)
            return (2, "Exact PnP instance ID.");
        if (ValidSerial(saved.EdidSerialNumber) && ValidSerial(observed.EdidSerialNumber) &&
            EqualNonEmpty(saved.EdidSerialNumber, observed.EdidSerialNumber) &&
            saved.EdidManufacturerId is not null && saved.EdidProductCodeId is not null &&
            saved.EdidManufacturerId == observed.EdidManufacturerId &&
            saved.EdidProductCodeId == observed.EdidProductCodeId)
            return (1, "EDID manufacturer, product and serial.");
        return (0, "");
    }

    private static bool Different(ushort? a, ushort? b) => a is not null && b is not null && a != b;
    private static bool DifferentNonEmpty(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) &&
        !a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool EqualNonEmpty(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) &&
        a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool ValidSerial(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Any(c => c is not ('0' or ' ' or '-'));
}
