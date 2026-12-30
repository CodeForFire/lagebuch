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

    // The Gefahr's triangle, which other signs are built on.
    private const string Triangle = "M128,28 L238,212 L18,212 Z";

    private static readonly CompareInfo German = CultureInfo.GetCultureInfo("de-DE").CompareInfo;

    /// <summary>Every sign, in the order the picker lists them.</summary>
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        .. GrundzeichenSigns.All,

        .. MassnahmenSigns.All,

        .. RichtungenSigns.All,

        .. GefahrenUndSchaedenSigns.All,

        .. FuehrungSigns.All,

        .. SanitaetSigns.All,

        .. VersorgungSigns.All,

        .. WasserrettungSigns.All,

        .. BauwerkSigns.All,

        .. DeichSigns.All,

        .. VegetationsbrandSigns.All,

        .. SonstigeSigns.All,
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
        SignCategory.Massnahmen => "Maßnahmen",
        SignCategory.Richtungen => "Richtungen und Bewegungen",
        SignCategory.GefahrenUndSchaeden => "Gefahren und Schäden",
        SignCategory.Fuehrung => "Führung",
        SignCategory.SanitaetUndBetreuung => "Sanität und Betreuung",
        SignCategory.Versorgung => "Versorgung",
        SignCategory.Wasserrettung => "Wasserrettung",
        SignCategory.Bauwerksschaeden => "Bauwerksschäden",
        SignCategory.Deichverteidigung => "Deichverteidigung",
        SignCategory.Vegetationsbrand => "Vegetationsbrand",
        SignCategory.Sonstige => "Sonstige",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown category."),
    };

    private static bool Contains(SignDefinition sign, string word) =>
        new[] { sign.Name, sign.Meaning, Label(sign.Category), sign.Reference }
            .OfType<string>()
            .Any(text => German.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    /// <summary>A measure of one's own: a blue triangle that stands on its tip.</summary>
    internal static SignShape Measure() => new("M18,44 H238 L128,228 Z", SignInk.Blue, SignInk.White);

    internal static SignShape Danger(SignInk ink) => new(Triangle, ink, SignInk.White);
}
