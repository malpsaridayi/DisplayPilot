namespace DisplayPilot.Core;

public sealed class ProfilePlanner
{
    private readonly IDisplayIdentityResolver _resolver;

    public ProfilePlanner(IDisplayIdentityResolver? resolver = null) =>
        _resolver = resolver ?? new DisplayIdentityResolver();

    public ProfileTransitionResult Plan(DisplayProfile profile, DisplaySnapshot snapshot,
        IReadOnlyList<DisplayIdentity> identities)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(identities);
        var reasons = new List<string>();
        if (string.IsNullOrWhiteSpace(profile.Name)) reasons.Add("Profile name is empty.");
        if (profile.ActiveScreenIds.Count == 0) reasons.Add("A profile must keep at least one screen active.");
        if (profile.ActiveScreenIds.Any(string.IsNullOrWhiteSpace) ||
            profile.ActiveScreenIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != profile.ActiveScreenIds.Count)
            reasons.Add("Active screen IDs must be nonempty and unique.");
        if (profile.PrimaryScreenId is not null &&
            !profile.ActiveScreenIds.Contains(profile.PrimaryScreenId, StringComparer.OrdinalIgnoreCase))
            reasons.Add("Primary screen must be an active profile member.");
        if (identities.GroupBy(x => x.ScreenId, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            reasons.Add("Saved screen IDs are not unique.");
        if (snapshot.Displays.Any(x => x.State == DisplayState.Transitioning))
            reasons.Add("A display transition is already in progress.");

        var resolutions = _resolver.Resolve(snapshot, identities);
        foreach (var resolution in resolutions)
        {
            if (snapshot.Displays[resolution.ObservationIndex].State == DisplayState.Active &&
                resolution.Status != IdentityResolutionStatus.Resolved)
                reasons.Add($"Active target {resolution.ObservationIndex} has no uniquely confirmed screen ID.");
        }
        foreach (var screenId in profile.ActiveScreenIds)
        {
            var matches = resolutions.Where(r => r.Status == IdentityResolutionStatus.Resolved &&
                string.Equals(r.ScreenId, screenId, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
            {
                reasons.Add($"Requested screen '{screenId}' is not uniquely resolved.");
                continue;
            }
            var observation = snapshot.Displays[matches[0].ObservationIndex];
            if (!observation.TargetAvailable || observation.State is DisplayState.Disconnected or DisplayState.Unknown or DisplayState.Transitioning)
                reasons.Add($"Requested screen '{screenId}' is not currently available.");
        }
        var desired = identities.Where(x => x.UserConfirmed)
            .Select(x => x.ScreenId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x, x => profile.ActiveScreenIds.Contains(x, StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
        return new(reasons.Count == 0 ? ProfileTransitionStatus.Ready : ProfileTransitionStatus.Rejected,
            profile.Name, desired, profile.PrimaryScreenId, reasons);
    }
}
