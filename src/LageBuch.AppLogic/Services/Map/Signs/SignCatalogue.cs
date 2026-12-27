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

        .. GefahrenUndSchaedenSigns.All,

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

    internal static SignShape Danger(SignInk ink) => new(Triangle, ink, SignInk.White);
}
