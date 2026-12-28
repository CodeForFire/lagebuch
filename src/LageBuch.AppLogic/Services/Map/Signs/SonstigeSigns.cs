namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>Appendix N.2 of the Empfehlungen, the places for Spontanhelfer, in its order.</summary>
internal static class SonstigeSigns
{
    // Zivile Einheiten and ungebundene Helfer are a clover leaf, and grey.
    private static readonly SignShape Helfer = new(
        "M101,74 A27,27 0 0 1 155,74 A27,27 0 0 1 155,128 A27,27 0 0 1 101,128 A27,27 0 0 1 101,74 Z", SignInk.Black);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign(
            "sammelraum-spontanhelfer",
            "Sammelraum für Spontanhelfer",
            "Auch ungebundene Helfer",
            "N.2.1",
            FuehrungSigns.Place with { Fill = SignInk.Grey },
            Helfer,
            new SignShape("M66,182 a13,13 0 1 1 26,0 a13,13 0 1 1 -26,0 Z M92,182 H192 M173,163 L192,182 L173,201", SignInk.Black)),
        Sign(
            "kontaktstelle-spontanhelfer",
            "Kontaktstelle für Spontanhelfer",
            "Auch ungebundene Helfer, betrieben durch eine Feuerwehr",
            "N.2.2",
            FuehrungSigns.Place with { Fill = SignInk.Red },
            Helfer,
            new SignShape("M64,182 H192 M83,163 L64,182 L83,201 M173,163 L192,182 L173,201", SignInk.Black)),
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Sonstige, reference, parts);
}
