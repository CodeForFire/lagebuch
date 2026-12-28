namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// Appendix D of the Empfehlungen, Führung, in its order. Names they print as an example, such as the
/// Abschnitt "Nord", are left out: a sign carries no text of its own.
/// </summary>
internal static class FuehrungSigns
{
    // A Führungsstelle is a box with a black bar on top, yellow unless an organisation's colour replaces it.
    private static readonly SignShape Box = new("M10,49 H246 V207 H10 Z", SignInk.Black, SignInk.Yellow);
    private static readonly SignShape Bar = new("M10,49 H246 V73 H10 Z", Fill: SignInk.Black);

    // Two dots above a sign stand for a Gruppe, two stars beside its tip for the rank of a Verbandsführer.
    private static readonly SignShape TwoDots = new(
        "M79,26 a10,10 0 1 1 20,0 a10,10 0 1 1 -20,0 Z M157,26 a10,10 0 1 1 20,0 a10,10 0 1 1 -20,0 Z", Fill: SignInk.Black);

    private static readonly SignShape TwoStars = new(
        "M85,18 v28 M73,25 l24,14 M73,39 l24,-14 M171,18 v28 M159,25 l24,14 M159,39 l24,-14", SignInk.Black, Thickness: 7);

    internal static readonly SignShape Place = new("M20,128 A108,108 0 1 1 236,128 A108,108 0 1 1 20,128 Z", SignInk.Black, SignInk.Yellow);

    // A place under a roof is there to stay. It stands lower and is a little smaller.
    internal static readonly SignShape Roof = new("M23,93 L128,12 L233,93", SignInk.Black);
    internal static readonly SignShape RoofedPlace = new("M31,150 A97,97 0 1 1 225,150 A97,97 0 1 1 31,150 Z", SignInk.Black, SignInk.Yellow);

    // Someone who leads is a diamond with a black tip, lower and smaller where a rank stands above it.
    private static readonly SignShape Leader = new("M128,20 L236,128 L128,236 L20,128 Z", SignInk.Black, SignInk.Yellow);
    private static readonly SignShape Tip = new("M128,20 L169,61 H87 Z", Fill: SignInk.Black);
    private static readonly SignShape LoweredLeader = new("M128,48 L228,148 L128,248 L28,148 Z", SignInk.Black, SignInk.Yellow);
    private static readonly SignShape LoweredTip = new("M128,48 L166,86 H90 Z", Fill: SignInk.Black);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign("fuehrungsstelle", "Führungsstelle", "Auch Befehlsstelle, aktiv im Einsatz", "D.1.1", Box, Bar),
        Sign(
            "katastrophenschutzleitung",
            "Katastrophenschutzleitung",
            "KatSL",
            "D.1.2",
            Box,
            Bar,
            new SignText("KatSL", 128, 140, 78, SignInk.Black)),
        Sign(
            "technische-einsatzleitung",
            "Technische Einsatzleitung",
            "TEL",
            "D.1.3",
            Box,
            Bar,
            new SignText("TEL", 128, 140, 90, SignInk.Black)),
        Sign(
            "einsatzleitung",
            "Einsatzleitung",
            "EL",
            "D.1.4",
            Box,
            Bar,
            new SignText("EL", 128, 140, 90, SignInk.Black)),
        Sign(
            "einsatzabschnittsleitung",
            "Einsatzabschnittsleitung",
            "EAL",
            "D.1.5",
            Box,
            Bar,
            new SignText("EAL", 128, 140, 90, SignInk.Black)),
        Sign(
            "untereinsatzabschnittsleitung",
            "Untereinsatzabschnittsleitung",
            "UEAL",
            "D.1.6",
            Box,
            Bar,
            new SignText("UEAL", 128, 140, 80, SignInk.Black)),
        Sign(
            "fuehrungsgruppe-tel",
            "Führungsgruppe TEL",
            "Stabsstelle der Technischen Einsatzleitung",
            "D.1.7",
            TwoDots,
            Box,
            Bar,
            new SignText("TEL", 128, 140, 90, SignInk.Black)),
        Sign(
            "fuehrungsgruppe-feuerwehrbereitschaft",
            "Führungsgruppe einer Feuerwehrbereitschaft",
            null,
            "D.1.8",
            TwoDots,
            Box with { Fill = SignInk.Red },
            Bar,
            new SignText("Ber", 128, 140, 90, SignInk.Black)),
        Sign(
            "zugtrupp-sanitaetseinheit",
            "Zugtrupp einer Sanitätseinheit",
            null,
            "D.1.9",
            new SignShape("M118,26 a10,10 0 1 1 20,0 a10,10 0 1 1 -20,0 Z", Fill: SignInk.Black),
            Box with { Fill = SignInk.White },
            Bar,
            new SignShape("M128,73 V207 M10,128 H246", SignInk.Black)),

        Sign(
            SignCatalogue.BereitstellungsraumKey,
            "Bereitstellungsraum",
            "Aus der Organisation, mit Namen und Angaben",
            "D.2.1",
            Place,
            new SignShape("M56,90 V166 H200 V90 Q128,128 56,90 Z", SignInk.Black)),
        Sign(
            "meldekopf",
            "Meldekopf",
            null,
            "D.2.3",
            Place,
            new SignText("M", 128, 128, 104, SignInk.Black)),
        Sign(
            "lotsenstelle",
            "Lotsenstelle",
            "Auch Abholpunkt",
            "D.2.4",
            Place,
            new SignText("L", 128, 128, 104, SignInk.Black)),
        Sign(
            "leitstelle",
            "Leitstelle",
            "LtS",
            "D.2.5",
            Roof,
            RoofedPlace,
            new SignShape("M55.1,86 A97,97 0 0 1 200.9,86 Z", Fill: SignInk.Black),
            new SignText("LtS", 128, 156, 86, SignInk.Black)),
        Sign(
            "hubschrauberlandezone",
            "Hubschrauberlandezone",
            "Übergabepunkt Luft-Boden",
            "D.2.6",
            Place,
            new SignShape("M48,100 L128,128 L48,156 Z M208,100 L128,128 L208,156 Z", Fill: SignInk.Black)),
        Sign(
            "hubschrauberlandeplatz",
            "Hubschrauberlandeplatz",
            "Gesicherte Infrastruktur oder für Notfälle vorbereitet, auch temporär",
            "D.2.7",
            Roof,
            RoofedPlace,
            new SignShape("M56,125 L128,150 L56,175 Z M200,125 L128,150 L200,175 Z", Fill: SignInk.Black)),

        Sign(
            "leiter-technische-einsatzleitung",
            "Leiter der Technischen Einsatzleitung",
            "TEL",
            "D.3.1",
            TwoStars,
            LoweredLeader,
            LoweredTip,
            new SignText("TEL", 128, 148, 52, SignInk.Black)),
        Sign(
            "einsatzleiter",
            "Einsatzleiter",
            "EL",
            "D.3.2",
            Leader,
            Tip,
            new SignText("EL", 128, 128, 56, SignInk.Black)),
        Sign(
            "leitender-notarzt",
            "Leitender Notarzt",
            "LNA",
            "D.3.3",
            TwoStars,
            LoweredLeader,
            LoweredTip,
            new SignText("LNA", 128, 148, 52, SignInk.Black)),
        Sign(
            "organisatorischer-leiter",
            "Organisatorischer Leiter",
            "OrgL",
            "D.3.4",
            TwoStars,
            LoweredLeader,
            LoweredTip,
            new SignText("OrgL", 128, 148, 52, SignInk.Black)),
        Sign(
            "einsatzabschnittsleiter",
            "Einsatzabschnittsleiter",
            "EAL",
            "D.3.5",
            Leader,
            Tip,
            new SignText("EAL", 128, 128, 56, SignInk.Black)),
        Sign(
            "untereinsatzabschnittsleiter",
            "Untereinsatzabschnittsleiter",
            "UEAL",
            "D.3.6",
            Leader,
            Tip,
            new SignText("UEAL", 128, 128, 56, SignInk.Black)),
        Sign(
            "zugfuehrer-loeschzug",
            "Zugführer eines Löschzuges",
            null,
            "D.3.7",
            new SignShape(
                "M79,22 a10,10 0 1 1 20,0 a10,10 0 1 1 -20,0 Z M118,22 a10,10 0 1 1 20,0 a10,10 0 1 1 -20,0 Z M157,22 a10,10 0 1 1 20,0 a10,10 0 1 1 -20,0 Z",
                Fill: SignInk.Black),
            LoweredLeader with { Fill = SignInk.Red },
            LoweredTip,
            new SignShape("M28,148 H228 M197,117 L166,148 L197,179", SignInk.Black)),
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.Fuehrung, reference, parts);
}
