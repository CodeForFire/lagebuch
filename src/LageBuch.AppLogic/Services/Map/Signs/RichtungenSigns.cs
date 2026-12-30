namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>Chapter 5.2 of the Empfehlungen, Richtungen and Bewegungen, in its order. All of them can be turned.</summary>
internal static class RichtungenSigns
{
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign("richtung-massnahme", "Richtung einer Maßnahme", "Wohin sie vorgetragen wird", "5.2.1", "M20,112 H220 M20,144 H220 M188,80 L236,128 L188,176") with { IsRotatable = true },
        Sign("bewegung-beginn", "Beginn einer Bewegung", null, "5.2.2", "M20,96 V160 M20,128 H236 M204,96 L236,128 L204,160") with { IsRotatable = true },
        Sign("richtung", "Richtung", "Gerichtete Bewegung oder Verbindung", "5.2.3", "M20,128 H236 M204,96 L236,128 L204,160") with { IsRotatable = true },
        Sign(
            "bewegung-zwei-richtungen",
            "Bewegung in zwei Richtungen",
            "Zum Beispiel Sichten, Ordnen, Verteilen",
            "5.2.4",
            "M20,128 H236 M52,96 L20,128 L52,160 M204,96 L236,128 L204,160") with { IsRotatable = true },
        Sign("bewegung-ende", "Ende einer Bewegung", null, "5.2.5", "M20,128 H236 M204,96 L236,128 L204,160 M236,96 V160") with { IsRotatable = true },
        Sign(
            "sammeln",
            "Sammeln",
            "Auch Zusammenführen",
            "5.2.6",
            "M20,128 H172 M140,96 L172,128 L140,160 M172,128 a32,32 0 1 1 64,0 a32,32 0 1 1 -64,0 Z") with { IsRotatable = true },
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, string path) =>
        new(key, name, meaning, SignCategory.Richtungen, reference, [new SignShape(path, SignInk.Black)]);
}
