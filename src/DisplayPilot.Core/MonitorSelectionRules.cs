namespace DisplayPilot.Core;

/// <summary>
/// Monitör alt kümesi seçiminin donanımdan bağımsız kuralları. Kaç monitör olduğu veya hangi bağlantıyla
/// bağlandıkları fark etmez; yalnızca kullanıcının doğruladığı ve rolü "Monitör" olan ekranlar seçilebilir.
/// </summary>
public static class MonitorSelectionRules
{
    /// <summary>
    /// Seçimi doğrular ve kayıtlı tüm monitörlerin kimliklerini kayıtlı sıraya göre döndürür
    /// (tam Çoklu Ekran düzeni bu kümedir). Geçersizse <see cref="InvalidOperationException"/> fırlatır.
    /// </summary>
    public static IReadOnlyList<string> ResolveMonitorIds(DisplayProfile selection,
        IReadOnlyList<DisplayIdentity> identities)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(identities);
        if (selection.Kind != DisplayProfileKind.MonitorSelection || selection.ActiveScreenIds.Count < 1)
            throw new InvalidOperationException("Select at least one monitor.");
        var monitors = identities
            .Where(x => x.UserConfirmed && x.EffectiveRole() == DisplayRole.Monitor)
            .OrderBy(x => x.Order ?? int.MaxValue)
            .Select(x => x.ScreenId)
            .ToArray();
        if (monitors.Length == 0)
            throw new InvalidOperationException("No confirmed monitor screens are configured.");
        if (selection.ActiveScreenIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != selection.ActiveScreenIds.Count ||
            selection.ActiveScreenIds.Any(id => !monitors.Contains(id, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Monitor selection must contain only distinct, confirmed monitor screens.");
        return monitors;
    }
}
