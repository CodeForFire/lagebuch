namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// Appendix L of the Empfehlungen, Deichverteidigung, in its order. They show the Deich cut through,
/// the water on its left, so none of them turns with the map.
/// </summary>
internal static class DeichSigns
{
    private static readonly SignShape Deich = new("M10,222 H76 L132,59 H182 L198,117 H246", SignInk.Black);

    // The head of the arrow that runs over the Deich.
    private static readonly SignShape OverHead = new("M249,60 L210,69 L222,31 Z", Fill: SignInk.Red);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign(
            "drohende-ueberspuelung",
            "Drohende Überspülung",
            null,
            "L.1",
            new SignShape("M10,67 Q23,60 36,55 M57,47 Q70,43 82,40 M103,37 Q116,35 128,35 M148,35 Q160,36 172,38 M192,42 Q204,45 216,50", SignInk.Red),
            OverHead),
        Sign("ueberspuelung", "Überspülung", null, "L.2", new SignShape("M10,67 Q118,12 216,50", SignInk.Red), OverHead),
        Sign(
            "punktuelle-durchspuelung",
            "Punktuelle Durchspülung",
            null,
            "L.3",
            new SignShape("M157,100 H193 L210,80", SignInk.Red),
            new SignShape("M232,53 L225,92 L195,67 Z", Fill: SignInk.Red)),
        Sign(
            "durchspuelung",
            "Durchspülung",
            null,
            "L.4",
            new SignShape("M10,92 H216", SignInk.Red),
            new SignShape("M250,92 L214,72 V112 Z", Fill: SignInk.Red)),
        Sign(
            "punktuelle-unterspuelung",
            "Punktuelle Unterspülung",
            null,
            "L.5",
            new SignShape("M205,165 C200,138 226,132 223,106", SignInk.Red),
            new SignShape("M214,72 L243,101 L204,111 Z", Fill: SignInk.Red)),
        Sign(
            "unterspuelung",
            "Unterspülung",
            null,
            "L.6",
            new SignShape("M10,165 Q118,224 216,184", SignInk.Red),
            new SignShape("M249,172 L210,164 L222,203 Z", Fill: SignInk.Red)),
        Sign(
            "boeschungsabrutschung",
            "Böschungsabrutschung",
            null,
            "L.7",
            new SignShape("M165,35 C154,72 160,114 208,96", SignInk.Red),
            new SignShape("M238,77 L198,78 L219,113 Z", Fill: SignInk.Red)),
        Sign(
            "schaden-aussendeich",
            "Schaden am Außendeich",
            "Auf der Wasserseite",
            "L.8",
            new SignShape("M70,107 L138,175 M138,107 L70,175", SignInk.Red)),
        Sign(
            "deichbruch",
            "Deichbruch",
            null,
            "L.9",
            new SignShape("M69,46 L220,196 M29,86 L179,236 M179,46 L29,196 M220,86 L69,236", SignInk.Red)),
        Sign("sickerlinie", "Sickerlinie", null, "L.10", new SignShape("M10,92 H246", SignInk.Red)),
    ];

    // Each is the Deich with what happens to it drawn over it.
    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Deichverteidigung, reference, [Deich, .. parts]);
}
