namespace DisplayPilot.Core;

/// <summary>Dil tablolarının toplandığı yer; her dil kendi dosyasında (Strings.xx.cs) tanımlanır.</summary>
public static partial class Strings
{
    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? _tables;

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Tables => _tables ??=
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["tr"] = TrTable(), ["en"] = EnTable(), ["de"] = DeTable(), ["fr"] = FrTable(), ["es"] = EsTable()
        };
}