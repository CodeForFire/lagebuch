namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// Chapter 1 of the Empfehlungen, the Grundzeichen, in its order: those that say something on their
/// own. See docs/taktische-zeichen.md for the ones left out.
/// </summary>
internal static class GrundzeichenSigns
{
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign("stelle", "Stelle / Platz", "Auch Einrichtung, meist nur vorübergehend", "1.6", FuehrungSigns.Place with { Fill = SignInk.White }),
        Sign("gebaeude", "Gebäude", null, "1.7", SanitaetSigns.House),
        Sign("massnahme", "Maßnahme", "Zur Abwehr oder Vorbeugung von Gefahren", "1.10", SignCatalogue.Measure()),
        Sign("gefahr", "Gefahr", null, "1.11", SignCatalogue.Danger(SignInk.Red)),
        Sign(
            "markanter-punkt",
            "Markanter Punkt",
            "Zur Information, zum Beispiel Messpunkt oder Ablaufpunkt",
            "1.12",
            new SignShape("M70,20 H186 V172 L128,236 L70,172 Z", SignInk.Black, SignInk.White)),
        Sign(
            "spontanhelfer",
            "Spontanhelfer",
            "Auch ungebundene Helfer",
            "1.14",
            new SignShape("M70,70 A59,59 0 0 1 186,70 A59,59 0 0 1 186,186 A59,59 0 0 1 70,186 A59,59 0 0 1 70,70 Z", SignInk.Black, SignInk.White)),
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Grundzeichen, reference, parts);
}
