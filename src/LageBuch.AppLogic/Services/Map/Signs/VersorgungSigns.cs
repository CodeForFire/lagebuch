namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// Appendix G of the Empfehlungen, Versorgung, Logistik, Infrastruktur, in its order: the general
/// signs and those of its places that are no example of the Polizei or the Bundeswehr.
/// </summary>
internal static class VersorgungSigns
{
    // What supplies stands in an open box with a black floor.
    private static readonly SignShape Box = new("M10,49 V207 H246 V49", SignInk.Black, SignInk.White);
    private static readonly SignShape Floor = new("M10,182 H246 V207 H10 Z", Fill: SignInk.Black);

    // As a place it is a circle with the same floor, in the colour of who runs it.
    private static readonly SignShape PlaceFloor = new("M47,200 A108,108 0 0 0 209,200 Z", Fill: SignInk.Black);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Supply(
            "versorgung-verbrauchsgueter",
            "Versorgung mit Verbrauchsgütern",
            null,
            "G.1",
            new SignShape("M116,166 V114 Q116,111 114,108 L87,72 H169 L142,108 Q140,111 140,114 V166", SignInk.Black)),
        Supply(
            "versorgung-trinkwasser",
            "Versorgung mit Trinkwasser",
            null,
            "G.2",
            new SignShape("M57,111 H184 Q207,111 207,142 M160,85 V126 M143,85 H177", SignInk.Black)),
        Supply(
            "versorgung-brauchwasser",
            "Versorgung mit Brauchwasser",
            null,
            "G.3",
            new SignShape("M42,127 C64,127 64,95 85,95 S106,127 128,127 S150,95 171,95 S192,127 214,127", SignInk.Black)),
        Supply(
            "versorgung-elektrizitaet",
            "Versorgung mit Elektrizität",
            null,
            "G.4",
            new SignShape("M128,64 L104,111 L140,103 L113,159 M104,139 L113,159 L132,150", SignInk.Black)),
        Supply(
            "versorgung-verpflegung",
            "Versorgung mit Verpflegung",
            null,
            "G.5",
            new SignShape("M128,119 L164,102 A40,40 0 1 0 164,136 Z", SignInk.Black)),
        Supply(
            "verpflegung-zubereiten",
            "Zubereiten von Verpflegung",
            null,
            "G.6",
            new SignShape("M77,92 a12,15 0 1 1 24,0 a12,15 0 1 1 -24,0 Z", Fill: SignInk.Black),
            new SignShape("M89,100 V155", SignInk.Black),
            new SignShape("M156,119 L192,102 A40,40 0 1 0 192,136 Z", SignInk.Black)),
        Supply(
            "instandhaltung",
            "Instandhaltung / Instandsetzung",
            "Auch materielle Vorhaltung",
            "G.7",
            new SignShape("M57,91 A24,24 0 0 1 57,139 M81,115 H175 M199,91 A24,24 0 0 0 199,139", SignInk.Black)),
        Supply(
            "entsorgung",
            "Entsorgung",
            null,
            "G.8",
            new SignShape(
                "M112,54 H144 M81,68 H175 M93,68 V153 Q93,160 100,160 H156 Q163,160 163,153 V68 M110,86 V142 M128,86 V142 M146,86 V142",
                SignInk.Black,
                Thickness: 7)),

        Sign(
            "verpflegungsstelle",
            "Verpflegungsstelle",
            "Betrieben durch eine Feuerwehr",
            "G.3.1",
            FuehrungSigns.Place with { Fill = SignInk.Red },
            PlaceFloor,
            new SignShape("M128,119 L170,99 A46.5,46.5 0 1 0 170,139 Z", SignInk.Black)),
        Sign(
            "versorgungsstelle",
            "Versorgungsstelle",
            "Betrieben durch eine Hilfsorganisation",
            "G.3.3",
            FuehrungSigns.Place with { Fill = SignInk.White },
            PlaceFloor,
            new SignShape("M114,172 V112 Q114,108 112,105 L81,65 H175 L144,105 Q142,108 142,112 V172", SignInk.Black)),
        Sign(
            "feldwerkstatt",
            "Feldwerkstatt",
            "Zentrale Stelle für Notversorgung und Notinstandsetzung",
            "G.3.4",
            FuehrungSigns.Place,
            PlaceFloor,
            new SignShape("M48,96 A27,27 0 0 1 48,150 M75,123 H181 M208,96 A27,27 0 0 0 208,150", SignInk.Black)),
    ];

    private static SignDefinition Supply(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        Sign(key, name, meaning, reference, [Box, Floor, .. parts]);

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Versorgung, reference, parts);
}
