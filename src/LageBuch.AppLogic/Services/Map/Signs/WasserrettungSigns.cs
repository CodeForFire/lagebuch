namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>Appendix I.4 of the Empfehlungen, the places of the Wasserrettung, in its order.</summary>
internal static class WasserrettungSigns
{
    private static readonly SignShape Place = FuehrungSigns.Place with { Fill = SignInk.White };

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign(
            "wasserrettungsstation",
            "Wasserrettungsstation",
            "Ortsgebunden",
            "I.4.1",
            FuehrungSigns.Roof,
            FuehrungSigns.RoofedPlace with { Fill = SignInk.White },
            new SignShape("M94,97 q8,-10 17,0 t17,0 t17,0 t17,0 M94,115 q8,-10 17,0 t17,0 t17,0 t17,0", SignInk.Black, Thickness: 7),
            new SignShape("M128,134 L162,168 L128,202 L94,168 Z", SignInk.Black, Thickness: 7)),
        Sign(
            "slip-stelle",
            "Slip-Stelle für Boote",
            null,
            "I.4.2",
            Place,
            new SignShape("M92,106 H201 C201,142 180,159 147,159 S92,142 92,106 Z", SignInk.Black),
            new SignShape("M47,110 L147,209 M73,110 H47 V136 M147,183 V209 H121", SignInk.Black)),
        Sign(
            "anlegestelle",
            "Anlegestelle für Boote",
            null,
            "I.4.3",
            Place,
            new SignShape("M56,106 H200 C200,153 172,177 128,177 S56,153 56,106 Z", SignInk.Black)),
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Wasserrettung, reference, parts);
}
