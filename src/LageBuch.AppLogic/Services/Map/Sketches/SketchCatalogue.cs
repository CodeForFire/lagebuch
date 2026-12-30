namespace LageBuch.AppLogic.Services.Map.Sketches;

/// <summary>
/// The lines and areas of the Lagekarte (#1102), after the colours 2.9 to 2.13 of the Empfehlungen
/// and their examples; docs/taktische-zeichen.md says how one is added. A key, once released, is
/// never renamed: the Einsätze store it.
/// </summary>
public static class SketchCatalogue
{
    // Those of the taktische Zeichen. Their yellow is too pale for a line, so Kontamination is darker.
    private const uint Black = 0xFF000000;
    private const uint Blue = 0xFF1F55E6;
    private const uint Red = 0xFFF01010;
    private const uint Green = 0xFF18A020;
    private const uint Yellow = 0xFFE0B000;

    public static IReadOnlyList<SketchDefinition> All { get; } =
    [
        Line("rettungsweg", "Rettungsweg / Evakuierungsstrecke", null, Green, SketchMark.Dots),
        Line("riegelstellung", "Riegelstellung", "Die Striche zeigen zur Gefahr", Blue, SketchMark.Ticks),
        Line("brandausbreitung", "Brandausbreitung", "Die Striche zeigen, wohin sich das Feuer ausbreitet", Red, SketchMark.Ticks),
        Line("grenze-einsatzabschnitt", "Grenze eines Einsatzabschnittes", null, Black, SketchMark.Text, "EA"),
        Line("grenze-untereinsatzabschnitt", "Grenze eines Untereinsatzabschnittes", null, Black, SketchMark.Text, "UEA"),
        Line("grenze-einsatzraum-tel", "Grenze des Einsatzraumes einer TEL", null, Black, SketchMark.Text, "TEL"),
        Area("ueberschwemmtes-gebiet-flaeche", "Überschwemmtes Gebiet", Blue),
        Area("gefahrenbereich", "Gefahrenbereich", Red),
        Area("kontamination", "Kontamination", Yellow, SketchMark.Hatch),
        Area("sicherer-bereich", "Sicherer Bereich", Green),
    ];

    public static SketchDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);

    /// <summary>The colour an area is filled with: its line's, with the map showing through.</summary>
    internal static uint Tint(uint argb) => 0x40000000 | (argb & 0x00FFFFFF);

    private static SketchDefinition Line(string key, string name, string? meaning, uint colour, SketchMark mark, string? text = null) =>
        new(key, name, meaning, IsArea: false, colour, 0, mark, text);

    private static SketchDefinition Area(string key, string name, uint colour, SketchMark mark = SketchMark.None) =>
        new(key, name, null, IsArea: true, colour, Tint(colour), mark);
}
