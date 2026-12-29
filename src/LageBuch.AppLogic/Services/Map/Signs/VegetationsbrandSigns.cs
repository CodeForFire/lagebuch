namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>Appendix M of the Empfehlungen, Vegetationsbrandbekämpfung, in its order.</summary>
internal static class VegetationsbrandSigns
{
    private static readonly SignShape Place = FuehrungSigns.Place with { Fill = SignInk.White };

    // A measure of one's own is a blue triangle that stands on its tip.
    private static readonly SignShape Measure = new("M18,44 H238 L128,228 Z", SignInk.Blue, SignInk.White);

    // Two flames, small in the upper left where something stands beside them.
    private static readonly SignShape SmallFlames = new("M91,132 L113,81 V132 L135,81 V132 Z", SignInk.Red, Thickness: 7);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign(
            "ankerpunkt",
            "Ankerpunkt",
            "Ausgangspunkt der Maßnahmen bei einem Vegetationsbrand",
            "M.1",
            Place,
            new SignShape("M20,128 H236 M220,72 L166,128 L220,184", SignInk.Black),
            new SignShape("M74,182 H192 M74,164 V200 M174,164 L192,182 L174,200", SignInk.Black)),
        Sign(
            "lookout",
            "Lookout / Beobachter",
            null,
            "M.2",
            new SignShape("M128,20 L236,128 L128,236 L20,128 Z", SignInk.Black, SignInk.White),
            new SignShape("M74,74 H182 L74,182", SignInk.Black)),
        Sign(
            "sicherheitszone",
            "Safetyzone / Sicherheitszone",
            null,
            "M.3",
            Place with { Stroke = SignInk.Green },
            new SignShape("M74,74 L128,64 L182,74 V164 Q182,172 175,177 L128,208 L81,177 Q74,172 74,164 Z", SignInk.Green)),
        Sign(
            "spotfeuer",
            "Spotfeuer",
            null,
            "M.4",
            Place with { Stroke = SignInk.Red },
            new SignShape("M83,191 L146,48 V191 Z", SignInk.Red)),
        Sign(
            "bodenfeuer",
            "Bodenfeuer",
            null,
            "M.5",
            SignCatalogue.Danger(SignInk.Red),
            new SignShape("M91,161 L121,96 V161 L151,96 V161 Z", SignInk.Red, Thickness: 7),
            new SignShape("M70,180 H186", SignInk.Black)),

        // Printed with the "!" of an akute Situation, which the Lagebuchführer adds to any sign.
        Sign(
            "gefahr-spotfeuer",
            "Gefahr durch Spotfeuer",
            null,
            "M.6",
            SignCatalogue.Danger(SignInk.Red),
            new SignShape("M80,146 a48,48 0 1 1 96,0 a48,48 0 1 1 -96,0 Z M109,174 L138,110 V174 Z", SignInk.Red, Thickness: 7)),
        Sign(
            "moorbrand",
            "Moorbrand / Erdfeuer",
            null,
            "M.7",
            SignCatalogue.Danger(SignInk.Red),
            new SignShape("M91,190 L121,125 V190 L151,125 V190 Z", SignInk.Red, Thickness: 7),
            new SignShape("M84,108 H172", SignInk.Black)),
        Sign(
            "wipfelfeuer",
            "Wipfelfeuer",
            null,
            "M.8",
            SignCatalogue.Danger(SignInk.Red),
            SmallFlames,
            new SignShape("M151,92 V198", SignInk.Black)),
        Sign(
            "brandereignis-bergauf",
            "Brandereignis, bergauf",
            null,
            "M.9",
            SignCatalogue.Danger(SignInk.Red),
            SmallFlames,
            new SignShape("M106,190 L173,124 M152,124 H173 V145", SignInk.Black)),
        Sign(
            "brandereignis-bergab",
            "Brandereignis, bergab",
            null,
            "M.10",
            SignCatalogue.Danger(SignInk.Red),
            SmallFlames,
            new SignShape("M173,124 L106,190 M106,169 V190 H127", SignInk.Black)),
        Sign(
            "wasserentnahmestelle",
            "Wasserentnahmestelle",
            null,
            "M.11",
            Place,
            new SignShape("M47,115 C67,115 67,88 87,88 S108,115 128,115 S149,88 169,88 S189,115 209,115", SignInk.Black),
            new SignShape("M46,155 a14,14 0 1 1 28,0 a14,14 0 1 1 -28,0 Z M74,155 H211 M193,137 L211,155 L193,173", SignInk.Black)),
        Sign(
            "luftgestuetzte-brandbekaempfung",
            "Luftgestützte Brandbekämpfung",
            "Maßnahme, mit Hubschraubern",
            "M.12",
            Measure,
            new SignShape("M62,82 H194 M185,58 L157,82 L185,106", SignInk.Blue, Thickness: 7),
            new SignShape("M90,116 L128,129 L90,142 Z M166,116 L128,129 L166,142 Z", Fill: SignInk.Blue)),
        Sign(
            "loeschwasserfoerderung",
            "Löschwasserförderung",
            "Maßnahme",
            "M.13",
            Measure,
            new SignShape("M62,90 C78,90 78,68 95,68 S111,90 128,90 S145,68 161,68 S178,90 194,90", SignInk.Blue, Thickness: 7),
            new SignShape("M83,126 a12,12 0 1 1 24,0 a12,12 0 1 1 -24,0 Z M107,126 H173 M158,111 L173,126 L158,141", SignInk.Blue, Thickness: 7)),
        Sign(
            "loeschwasserfoerderung-fahrzeuge",
            "Löschwasserförderung mit Fahrzeugen",
            "Maßnahme",
            "M.14",
            Measure,
            new SignShape("M62,76 C78,76 78,61 95,61 S111,76 128,76 S145,61 161,61 S178,76 194,76", SignInk.Blue, Thickness: 7),
            new SignShape("M77,102 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z M99,102 H181 M167,88 L181,102 L167,116", SignInk.Blue, Thickness: 7),
            new SignShape("M100,125 V161 H156 V125 Q128,135 100,125 Z", SignInk.Blue, Thickness: 7)),
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Vegetationsbrand, reference, parts);
}
