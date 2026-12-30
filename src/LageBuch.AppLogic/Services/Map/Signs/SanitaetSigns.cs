namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// Appendix F.3 of the Empfehlungen, the places of the Sanitäts-, Rettungs- und Betreuungswesen, in its
/// order. The capacity they print beside two of them is left out: a sign carries no number of its own.
/// </summary>
internal static class SanitaetSigns
{
    private static readonly SignShape Place = FuehrungSigns.Place with { Fill = SignInk.White };
    private static readonly SignShape RoofedPlace = FuehrungSigns.RoofedPlace with { Fill = SignInk.White };

    // The cross stands for the Sanitätswesen, the bar across its foot for a doctor on site.
    private static readonly SignShape Cross = new("M128,20 V236 M20,128 H236", SignInk.Black);
    private static readonly SignShape Doctor = new("M92,182 H164", SignInk.Black);
    private static readonly SignShape BothWays = new("M73,74 H183 M95,52 L73,74 L95,96 M161,52 L183,74 L161,96", SignInk.Black);

    // Lower and smaller than the other places, to leave room for the letters.
    private static readonly SignShape RoofedCross = new("M128,53 V247 M31,150 H225", SignInk.Black);
    private static readonly SignShape RoofedDoctor = new("M96,198 H160", SignInk.Black);
    private static readonly SignText Uhs = new("UHS", 52, 28, 48, SignInk.Black);

    private static readonly SignShape Vehicle = new("M56,69 V155 H200 V69 Q128,97 56,69 Z", SignInk.Black);
    private static readonly SignShape Patient = new("M128,37 L187,96 L128,155 L69,96 Z", SignInk.Black);
    private static readonly SignShape Departure = new("M65,182 H201 M65,164 V200 M183,164 L201,182 L183,200", SignInk.Black);

    internal static readonly SignShape House = new("M10,86 H246 V220 H10 Z M10,86 L128,36 L246,86", SignInk.Black, SignInk.White);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign("patientenablage", "Patientenablage", null, "F.3.1", Place, Cross, BothWays),
        Sign("patientenablage-arztbesetzt", "Patientenablage, arztbesetzt", null, "F.3.2", Place, Cross, BothWays, Doctor),
        Sign("unfallhilfsstelle", "Unfallhilfsstelle", "UHS, auch Sanitätsstation", "F.3.3", RoofedPlace, RoofedCross, Uhs),
        Sign(
            "unfallhilfsstelle-arztbesetzt",
            "Unfallhilfsstelle, arztbesetzt",
            "UHS, auch Sanitätsstation",
            "F.3.4",
            RoofedPlace,
            RoofedCross,
            RoofedDoctor,
            Uhs),
        Sign(
            "behandlungsplatz",
            "Behandlungsplatz",
            "BHP, ortsgebunden",
            "F.3.5",
            FuehrungSigns.Roof,
            RoofedPlace,
            RoofedCross,
            RoofedDoctor),
        Sign(
            "sammelstelle",
            "Sammelstelle",
            "Auch Sammelpunkt, allgemein",
            "F.3.6",
            Place,
            new SignShape("M38,128 H173 M146,101 L173,128 L146,155 M173,128 a18,18 0 1 1 36,0 a18,18 0 1 1 -36,0 Z", SignInk.Black)),
        Sign(
            "sammelraum-einsatzfahrzeuge",
            "Sammelraum für Einsatzfahrzeuge",
            null,
            "F.3.7",
            Place,
            Vehicle,
            new SignShape("M56,182 H163 M145,164 L163,182 L145,200 M163,182 a14,14 0 1 1 28,0 a14,14 0 1 1 -28,0 Z", SignInk.Black)),
        Sign(
            "pufferzone",
            "Pufferzone",
            "Verfügungsraum für Rettungsdienst und Rettungsmittel",
            "F.3.9",
            Place,
            Vehicle,
            new SignShape("M128,83 V155 M56,115 H200", SignInk.Black),
            new SignShape("M56,182 H200 M74,164 L56,182 L74,200 M182,164 L200,182 L182,200", SignInk.Black)),
        Sign("ladezone", "Ladezone", null, "F.3.10", Place, Patient, new SignShape("M128,37 V155", SignInk.Black), Departure),
        Sign(
            "rettungsmittelhalteplatz",
            "Rettungsmittelhalteplatz",
            "RMHP",
            "F.3.11",
            Place,
            Cross,
            new SignShape("M78,128 a50,50 0 1 1 100,0 a50,50 0 1 1 -100,0 Z M93,93 L163,163 M163,93 L93,163", SignInk.Black)),
        Sign(
            "anlaufstelle-betroffene",
            "Anlaufstelle für Betroffene",
            null,
            "F.3.12",
            Place,
            new SignShape("M128,20 V182 M66,216 L128,182 L190,216", SignInk.Black),
            new SignShape("M64,83 H192 M86,61 L64,83 L86,105 M170,61 L192,83 L170,105", SignInk.Black)),
        Sign("betreuungsstelle", "Betreuungsstelle", null, "F.3.13", Place, new SignShape("M57,209 L128,20 L199,209", SignInk.Black)),
        Sign(
            "betreuungsplatz",
            "Betreuungsplatz",
            "BTP, ortsgebunden",
            "F.3.14",
            FuehrungSigns.Roof,
            RoofedPlace,
            new SignShape("M64,223 L128,53 L192,223", SignInk.Black)),
        Sign(
            "notunterkunft",
            "Notunterkunft",
            "Auch Unterkunft",
            "F.3.15",
            House,
            new SignShape("M44,103 V203 M212,103 V203 M44,170 H212 M44,163 C44,105 212,105 212,163", SignInk.Black)),
        Sign(
            "krankenhaus",
            "Krankenhaus",
            null,
            "F.3.16",
            House,
            new SignShape("M128,86 V220 M10,154 H246 M69,120 V188 M187,120 V188", SignInk.Black)),
        Sign(
            "notfallinformationspunkt",
            "Notfallinformationspunkt",
            "Anlaufstelle für die Bevölkerung, „KatS-Leuchtturm“",
            "F.3.17",
            Place,
            new SignShape("M114,79 a14,14 0 1 1 28,0 a14,14 0 1 1 -28,0 Z M118,110 H138 V182 H118 Z", Fill: SignInk.Black)),
        Sign(
            "ladezone-betreuungspflichtige",
            "Ladezone für betreuungspflichtige Personen",
            "Zum Transport",
            "F.3.18",
            Place,
            Patient,
            new SignShape("M93,155 L128,37 L163,155", SignInk.Black),
            Departure),
        Sign(
            "ladezone-mobilitaetseingeschraenkte",
            "Ladezone für mobilitätseingeschränkte Personen",
            "Zum Beispiel immobilisiert oder im Rollstuhl",
            "F.3.19",
            Place,
            Patient,
            new SignShape("M65,141 a14,14 0 1 1 28,0 a14,14 0 1 1 -28,0 Z M163,141 a14,14 0 1 1 28,0 a14,14 0 1 1 -28,0 Z", SignInk.Black),
            Departure),
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.SanitaetUndBetreuung, reference, parts);
}
