using System.Globalization;
using LageBuch.Domain.Map;

namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// The taktische Zeichen this build can draw, after the BBK's "Taktische Zeichen im
/// Bevölkerungsschutz – Empfehlungen zur Einführung einer FwDV 102/DV 102" (May 2024,
/// ISBN 978-3-949117-29-9). They are redrawn for Lagebuch by eye: no BBK file, converted or traced,
/// may come in here. See docs/taktische-zeichen.md before adding one.
/// </summary>
public static class SignCatalogue
{
    /// <summary>Leads to a Bereitstellungsraum of the Organisation (#966), never to a sign of its own.</summary>
    public const string BereitstellungsraumKey = MapSign.BereitstellungsraumKey;

    public const string VermutungKey = "vermutung";

    public const string AkuteSituationKey = "akute-situation";

    // The Gefahr's triangle and the "Stelle" circle, which other signs are built on.
    private const string Triangle = "M128,28 L238,212 L18,212 Z";
    private const string Circle = "M20,128 A108,108 0 1 1 236,128 A108,108 0 1 1 20,128 Z";

    private static readonly CompareInfo German = CultureInfo.GetCultureInfo("de-DE").CompareInfo;

    /// <summary>Every sign, in the order the picker lists them.</summary>
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        new("gefahr", "Gefahr", null, SignCategory.Grundzeichen, "1.11", [Danger(SignInk.Red)]),

        new(
            "ueberschwemmtes-gebiet",
            "Überschwemmtes Gebiet",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.5",
            [
                new SignShape("M8,128 A120,95 0 1 1 248,128 A120,95 0 1 1 8,128 Z", SignInk.Blue, SignInk.White),
                new SignShape("M68,66 q10,-16 20,0 t20,0 t20,0 t20,0 t20,0 t20,0", SignInk.Blue),
                new SignShape("M26,130 q10,-16 20,0 t20,0 t20,0 M170,130 q10,-16 20,0 t20,0 t20,0", SignInk.Blue),
                new SignShape("M68,192 q10,-16 20,0 t20,0 t20,0 t20,0 t20,0 t20,0", SignInk.Blue),
                new SignShape("M98,102 L113,154 L128,108 L143,154 L158,102", SignInk.Blue),
            ]),
        new(
            "gefahr-wassereinbruch",
            "Gefahr durch Wassereinbruch",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.6",
            [
                Danger(SignInk.Blue),
                new SignShape("M72,162 Q90,134 106,158 Q128,188 150,158 Q166,134 184,162", SignInk.Blue),
                new SignShape("M72,190 Q90,162 106,186 Q128,216 150,186 Q166,162 184,190", SignInk.Blue),
            ]),
        new(
            "gefaehrliche-stoffe",
            "Gefährliche Stoffe",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.7",
            [Danger(SignInk.Red), new SignText("GS", 128, 160, 78, SignInk.Red)]),
        new(
            "gefahr-radioaktivitaet",
            "Gefahr durch Radioaktivität",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.8",
            [Danger(SignInk.Red), new SignText("A", 128, 154, 98, SignInk.Red)]),
        new(
            "gefahr-elektrische-energie",
            "Gefahr durch elektrische Energie",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.9",
            [Danger(SignInk.Red), new SignShape("M128,72 L95,132 L155,120 L118,194 M112,166 L118,194 L144,180", SignInk.Red)]),
        new(
            "gefahr-mineraloel",
            "Gefahr durch Mineralöl",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.10",
            [Danger(SignInk.Red), new SignText("Ö", 128, 152, 84, SignInk.Red)]),
        new(
            "gefahr-explosion",
            "Gefahr durch Explosion",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.11",
            [Danger(SignInk.Red), new SignText("Ex", 128, 156, 84, SignInk.Red)]),
        new(
            "gefahr-kampfmittel",
            "Kampfmittel oder Explosivstoffe",
            "Gefahr durch explosionsfähige Kampfmittel oder Explosivstoffe",
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.12",
            [
                Danger(SignInk.Red),
                new SignShape("M90,152 A38,38 0 1 1 166,152 A38,38 0 1 1 90,152 Z M101,125 L86,112 M155,125 L170,112", SignInk.Red),
                new SignShape("M105,152 A23,23 0 1 1 151,152 A23,23 0 1 1 105,152 Z", Fill: SignInk.Red),
            ]),
        new(
            VermutungKey,
            "Hinweis auf Vermutung",
            "Unbestätigte Information oder Gefahr",
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.13",
            [
                new SignShape("M82,82 C82,46 100,26 130,26 C160,26 178,48 178,78 C178,128 96,116 96,158 C96,190 138,192 158,168", SignInk.Red, Thickness: 13),
                new SignShape("M120,222 A9,9 0 1 1 138,222 A9,9 0 1 1 120,222 Z", Fill: SignInk.Red),
            ])
        {
            TakesHints = false,
        },
        new(
            AkuteSituationKey,
            "Hinweis auf akute Situation",
            "Aktuell größte Gefahr",
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.14",
            [
                new SignShape("M128,22 V182", SignInk.Red, Thickness: 15),
                new SignShape("M119,222 A9,9 0 1 1 137,222 A9,9 0 1 1 119,222 Z", Fill: SignInk.Red),
            ])
        {
            TakesHints = false,
        },

        new(
            "angeschlagen",
            "Angeschlagen",
            "Beschädigt",
            SignCategory.GefahrenUndSchaeden,
            "5.8.4.1",
            [new SignShape("M54,54 L202,202 M54,202 L202,54", SignInk.Red)]),
        new(
            "teilzerstoert",
            "Teilzerstört",
            "Teilweise zusammengebrochen",
            SignCategory.GefahrenUndSchaeden,
            "5.8.4.2",
            [new SignShape("M34,74 L182,222 M74,34 L222,182 M34,182 L182,34 M74,222 L222,74", SignInk.Red)]),
        new(
            "total-zerstoert",
            "Total zerstört",
            "Zusammengebrochen",
            SignCategory.GefahrenUndSchaeden,
            "5.8.4.3",
            [new SignShape("M16,94 L162,240 M54,54 L202,202 M94,16 L240,162 M16,162 L162,16 M54,202 L202,54 M94,240 L240,94", SignInk.Red)]),

        new(
            "entstehungsbrand",
            "Entstehungsbrand",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.5.1",
            [new SignShape(Flames(88, 1), SignInk.Red, SignInk.White)]),
        new(
            "fortentwickelter-brand",
            "Fortentwickelter Brand",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.5.2",
            [new SignShape(Flames(48, 2), SignInk.Red, SignInk.White)]),
        new(
            "vollbrand",
            "Vollbrand",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.5.3",
            [new SignShape(Flames(8, 3), SignInk.Red, SignInk.White)]),

        new(
            "gesperrt",
            "Gesperrt",
            "Für Einsatzkräfte befahrbar",
            SignCategory.GefahrenUndSchaeden,
            "5.8.9.1",
            [new SignShape("M128,16 V240 M80,88 L176,168 M80,168 L176,88", SignInk.Black)])
        {
            IsRotatable = true,
        },
        new(
            "einbahnstrasse",
            "Einbahnstraßenregelung",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.9.2",
            [new SignShape("M112,16 V240 M144,216 V40 L176,104", SignInk.Black)])
        {
            IsRotatable = true,
        },
        new(
            "schwierig-befahrbar",
            "Schwierig befahrbar / teilblockiert",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.9.3",
            [new SignShape("M112,16 V240 M144,16 V240", SignInk.Black)])
        {
            IsRotatable = true,
        },
        new(
            "nicht-befahrbar",
            "Nicht befahrbar / blockiert",
            "Auch für Einsatzkräfte nicht befahrbar",
            SignCategory.GefahrenUndSchaeden,
            "5.8.9.4",
            [new SignShape("M80,16 V240 M112,16 V240 M144,16 V240 M176,16 V240", SignInk.Black)])
        {
            IsRotatable = true,
        },

        new(
            BereitstellungsraumKey,
            "Bereitstellungsraum",
            "Aus der Organisation, mit Namen und Angaben",
            SignCategory.Fuehrung,
            "D.2.1",
            [
                new SignShape(Circle, SignInk.Black, SignInk.Yellow),
                new SignShape("M56,90 V166 H200 V90 Q128,128 56,90 Z", SignInk.Black),
            ]),
        new(
            "hubschrauberlandezone",
            "Hubschrauberlandezone",
            "Übergabepunkt Luft-Boden",
            SignCategory.Fuehrung,
            "D.2.6",
            [
                new SignShape(Circle, SignInk.Black, SignInk.Yellow),
                new SignShape("M48,100 L128,128 L48,156 Z M208,100 L128,128 L208,156 Z", Fill: SignInk.Black),
            ]),
    ];

    /// <summary>What a device without favourites of its own starts with, in the panel's order.</summary>
    public static IReadOnlyList<string> DefaultFavourites { get; } =
    [
        BereitstellungsraumKey,
        "ueberschwemmtes-gebiet",
        "hubschrauberlandezone",
        "gefahr",
        "gefahr-wassereinbruch",
        "gefaehrliche-stoffe",
        "gefahr-radioaktivitaet",
        "gefahr-elektrische-energie",
        "gefahr-mineraloel",
        "gefahr-explosion",
        "gefahr-kampfmittel",
        VermutungKey,
        AkuteSituationKey,
        "angeschlagen",
        "teilzerstoert",
        "total-zerstoert",
        "entstehungsbrand",
        "fortentwickelter-brand",
        "vollbrand",
        "gesperrt",
        "einbahnstrasse",
        "schwierig-befahrbar",
        "nicht-befahrbar",
    ];

    private static readonly Dictionary<string, SignDefinition> ByKey = All.ToDictionary(s => s.Key, StringComparer.Ordinal);

    /// <summary>The sign with this key, or null for one only another release draws.</summary>
    public static SignDefinition? Find(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ByKey.GetValueOrDefault(key);
    }

    /// <summary>
    /// The signs whose name, meaning, group or number in the Empfehlungen contains every word of the
    /// query, whatever its case or umlauts: "ol" finds Mineralöl. A blank query finds them all.
    /// </summary>
    public static IReadOnlyList<SignDefinition> Search(string? query)
    {
        var words = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0 ? All : All.Where(s => words.All(w => Contains(s, w))).ToList();
    }

    public static string Label(SignCategory category) => category switch
    {
        SignCategory.Grundzeichen => "Grundzeichen",
        SignCategory.GefahrenUndSchaeden => "Gefahren und Schäden",
        SignCategory.Fuehrung => "Führung",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown category."),
    };

    private static bool Contains(SignDefinition sign, string word) =>
        new[] { sign.Name, sign.Meaning, Label(sign.Category), sign.Reference }
            .OfType<string>()
            .Any(text => German.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    private static SignShape Danger(SignInk ink) => new(Triangle, ink, SignInk.White);

    // A fire's triangles side by side, each 80 wide: one more for each step of its growth.
    private static string Flames(int left, int count) => string.Join(
        ' ',
        Enumerable.Range(0, count).Select(i => string.Create(
            CultureInfo.InvariantCulture, $"M{left + (i * 80)},224 L{left + (i * 80) + 80},32 V224 Z")));
}
