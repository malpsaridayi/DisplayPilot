namespace DisplayPilot.Core;

public static class DisplayIdentityExtensions
{
    /// <summary>
    /// Kayıtlı rol varsa onu kullanır. Eski dosyalarda rol yoksa HDMI bağlantısı Konsol, diğerleri Monitör sayılır.
    /// Bu çıkarım yalnızca rol alanı olmayan eski kayıtlar içindir; yeni kayıtlarda rol açıkça yazılır.
    /// </summary>
    public static DisplayRole EffectiveRole(this DisplayIdentity identity) =>
        identity.Role ?? (string.Equals(identity.LastConnection, "HDMI", StringComparison.OrdinalIgnoreCase)
            ? DisplayRole.Console : DisplayRole.Monitor);
}

/// <summary>
/// DisplayName/Role/Order alanları olmayan eski kimlik kayıtlarını tamamlar. Mevcut bilgiyi asla ezmez.
/// Yalnızca bir kez, eski dosya açılırken çalışır; sonuç kaydedilir.
/// </summary>
public static class LegacyIdentityUpgrader
{
    public static (ProfileStoreDocument Document, bool Changed) Upgrade(ProfileStoreDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        bool changed = false;
        var identities = new List<DisplayIdentity>();
        int fallbackOrder = 100;
        foreach (var identity in document.Identities)
        {
            var upgraded = identity;
            var role = identity.EffectiveRole();
            if (identity.Role is null) { upgraded = upgraded with { Role = role }; changed = true; }
            if (string.IsNullOrWhiteSpace(identity.DisplayName) || identity.Order is null)
            {
                var (name, order) = LegacyNameAndOrder(identity.ScreenId, role);
                if (string.IsNullOrWhiteSpace(upgraded.DisplayName) && name is not null)
                { upgraded = upgraded with { DisplayName = name }; changed = true; }
                if (upgraded.Order is null)
                { upgraded = upgraded with { Order = order ?? fallbackOrder++ }; changed = true; }
            }
            identities.Add(upgraded);
        }
        return changed ? (document with { Identities = identities }, true) : (document, false);
    }

    // Eski kayıtlar için ad/sıra çıkarımı yapılmaz: ad boş kalır (kullanıcı eşleştirme ekranında verir), sıra dosya sırasına göre atanır.
    private static (string? Name, int? Order) LegacyNameAndOrder(string screenId, DisplayRole role) => (null, null);
}
