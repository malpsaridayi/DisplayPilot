using N = DisplayPilot.Windows.DisplayConfigNative;

namespace DisplayPilot.Windows;

internal static class NativeTopologyComparer
{
    internal static bool MatchesSaved(N.PathInfo[] actualPaths, N.ModeInfo[] actualModes,
        N.PathInfo[] savedPaths, N.ModeInfo[] savedModes)
    {
        if (actualPaths.Length != savedPaths.Length || actualPaths.Any(p => p.TargetInfo.TargetAvailable == 0))
            return false;
        var actual = actualPaths.ToDictionary(p => TargetKey.From(p.TargetInfo));
        foreach (var expected in savedPaths)
        {
            if (!actual.TryGetValue(TargetKey.From(expected.TargetInfo), out var observed))
                return false;
            if (observed.SourceInfo.Id != expected.SourceInfo.Id ||
                observed.SourceInfo.AdapterId.LowPart != expected.SourceInfo.AdapterId.LowPart ||
                observed.SourceInfo.AdapterId.HighPart != expected.SourceInfo.AdapterId.HighPart)
                return false;
            var actualSource = Mode(actualModes, observed, source: true);
            var savedSource = Mode(savedModes, expected, source: true);
            var actualTarget = Mode(actualModes, observed, source: false);
            var savedTarget = Mode(savedModes, expected, source: false);
            if (actualSource is null || savedSource is null || actualTarget is null || savedTarget is null)
                return false;
            if (actualSource.Value.SourceWidth != savedSource.Value.SourceWidth ||
                actualSource.Value.SourceHeight != savedSource.Value.SourceHeight ||
                actualSource.Value.SourceX != savedSource.Value.SourceX ||
                actualSource.Value.SourceY != savedSource.Value.SourceY ||
                actualTarget.Value.TargetActiveWidth != savedTarget.Value.TargetActiveWidth ||
                actualTarget.Value.TargetActiveHeight != savedTarget.Value.TargetActiveHeight ||
                actualTarget.Value.VerticalSync.Numerator != savedTarget.Value.VerticalSync.Numerator ||
                actualTarget.Value.VerticalSync.Denominator != savedTarget.Value.VerticalSync.Denominator)
                return false;
        }
        return true;
    }

    private static N.ModeInfo? Mode(N.ModeInfo[] modes, N.PathInfo path, bool source)
    {
        bool virtualMode = (path.Flags & N.PATH_SUPPORT_VIRTUAL_MODE) != 0;
        uint rawIndex = source ? path.SourceInfo.ModeIndex : path.TargetInfo.ModeIndex;
        uint index = virtualMode ? rawIndex >> 16 : rawIndex;
        uint type = source ? 1u : 2u;
        if (index == uint.MaxValue || index == ushort.MaxValue || index >= modes.Length) return null;
        var value = modes[index];
        return value.InfoType == type ? value : null;
    }
}
