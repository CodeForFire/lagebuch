namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// Appendix K of the Empfehlungen, Bauwerksschäden, in its order. They show rooms, storeys and
/// ceilings cut through, so none of them turns with the map.
/// </summary>
internal static class BauwerkSigns
{
    // A room without its ceiling, and how high it is filled.
    private static readonly SignShape OpenRoom = new("M16,48 V207 H240 V48", SignInk.Black, SignInk.White);
    private static readonly SignShape Level = new("M16,95 H240", SignInk.Black);

    private static readonly SignShape Layers = new(
        "M16,207 L167,48 M41,207 L192,48 M65,207 L216,48 M89,207 L240,48", SignInk.Black, Thickness: 7);

    // A ceiling seen from the side; what is drawn on it says what it is made of.
    private static readonly SignShape Ceiling = new("M17,128 H239", SignInk.Black);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign("versperrter-raum", "Versperrter Raum", "K.1", new SignShape("M16,48 H240 V207 H16 Z", SignInk.Black, SignInk.White)),
        Sign(
            "angeschlagener-raum",
            "Angeschlagener Raum",
            "K.2",
            new SignShape("M16,48 H240 V207 H16 Z", SignInk.Black, SignInk.White),
            new SignShape("M172,36 L251,115", SignInk.Black)),
        Sign(
            "angeschlagener-raum-halber-raum",
            "Angeschlagener Raum, halber Raum",
            "K.3",
            new SignShape("M16,48 L175,207 H16 Z", Fill: SignInk.White),
            new SignShape("M16,48 V207 H240 M6,38 L175,207", SignInk.Black)),
        Sign(
            "angeschlagener-raum-schwalbennest",
            "Angeschlagener Raum, Schwalbennest",
            "K.4",
            new SignShape("M128,48 H16 V207 H240 V128", SignInk.Black)),
        Sign("ausgefuellter-raum", "Ausgefüllter Raum", "K.5", OpenRoom, Level),
        Sign(
            "ausgefuellter-raum-truemmer",
            "Ausgefüllter Raum, kleinbrockige Trümmer",
            "K.6",
            new SignShape(
                "M16,48 q12,-16 25,0 t25,0 t25,0 t25,0 t25,0 t25,0 t25,0 t25,0 t24,0 V207 H16 Z", SignInk.Black, SignInk.White),
            Level),
        Sign("ausgefuellter-raum-schichtung", "Ausgefüllter Raum, Schichtung", "K.7", OpenRoom, Level, Layers),
        Sign(
            "ausgefuellter-raum-wasser",
            "Ausgefüllter Raum mit Wasser",
            "K.8",
            OpenRoom,
            Level,
            new SignShape("M95,56 H161 L128,95 Z", SignInk.Black, SignInk.White)),
        Sign("rutschflaeche", "Rutschfläche", "K.9", new SignShape("M52,207 L204,48", SignInk.Black)),
        Sign("schichtung", "Schichtung", "K.10", Layers),
        Sign(
            "randtruemmer",
            "Randtrümmer",
            "K.11",
            new SignShape(
                "M16,54 C30,60 40,60 44,69 S55,82 70,79 S92,92 93,104 S103,120 117,118 S126,140 138,139 S160,124 164,142 S176,157 190,152 S200,170 205,178 S214,198 240,207 H16 Z",
                SignInk.Black,
                SignInk.White),
            new SignShape("M4,43 L16,54", SignInk.Black)),
        Sign("obere-geschosse", "Obere Geschosse", "K.12", new SignShape("M48,17 H208 M128,17 V239", SignInk.Black)),
        Sign("mittlere-geschosse", "Mittlere Geschosse", "K.13", new SignShape("M48,118 H208 M48,138 H208 M128,17 V239", SignInk.Black)),
        Sign("untere-geschosse", "Untere Geschosse", "K.14", new SignShape("M48,239 H208 M128,17 V239", SignInk.Black)),
        Sign(
            "holzbalkendecke",
            "Holzbalkendecke",
            "K.15",
            new SignShape("M88,88 H168 V168 H88 Z", SignInk.Black, SignInk.White),
            Ceiling),
        Sign("traegerdecke", "Trägerdecke", "K.16", new SignShape("M88,88 H168 M88,168 H168 M128,88 V168", SignInk.Black), Ceiling),
        Sign("vollplattendecke", "Vollplattendecke", "K.17", new SignShape("M128,88 H239", SignInk.Black), Ceiling),
        Sign("gewoelbedecke", "Gewölbedecke", "K.18", new SignShape("M32,207 C34,110 72,64 128,64 S222,110 224,207", SignInk.Black), Ceiling),
    ];

    private static SignDefinition Sign(string key, string name, string reference, params SignPart[] parts) =>
        new(key, name, null, SignCategory.Bauwerksschaeden, reference, parts);
}
