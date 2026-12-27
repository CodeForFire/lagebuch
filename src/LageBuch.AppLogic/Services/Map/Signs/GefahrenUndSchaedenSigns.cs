using System.Globalization;

namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>Chapter 5.8 of the Empfehlungen, Gefahren- und Schadendarstellung, in its order.</summary>
internal static class GefahrenUndSchaedenSigns
{
    // A person is a diamond. Where a line runs below it, it stands higher and is a little smaller.
    private static readonly SignShape Person = new("M128,20 L236,128 L128,236 L20,128 Z", SignInk.Black, SignInk.White);
    private static readonly SignShape RaisedPerson = new("M128,10 L230,112 L128,214 L26,112 Z", SignInk.Black, SignInk.White);

    // The Empfehlungen show rain, hail, thunder and snow together with the cloud they fall from.
    private static readonly SignShape Cloud = new(
        "M61,136 A30,30 0 0 1 61,75 L69,74 A58,58 0 0 1 181,60 A38,38 0 0 1 184,136 Z", SignInk.Black, SignInk.White);

    // Below the shapes above: static members are set in the order they are written.
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign(
            "einsatztaktik-retten",
            "Einsatztaktik: Retten",
            null,
            "5.8.1.1",
            new SignShape("M61,30 L30,51 V205 L61,226", SignInk.Red),
            Thrust(62, SignInk.Blue)) with { IsRotatable = true },
        Sign(
            "einsatztaktik-angreifen",
            "Einsatztaktik: Angreifen",
            null,
            "5.8.1.2",
            Thrust(26, SignInk.Blue),
            new SignShape("M192,30 L223,51 V205 L192,226", SignInk.Red)) with { IsRotatable = true },
        Sign(
            "einsatztaktik-verteidigen",
            "Einsatztaktik: Verteidigen",
            null,
            "5.8.1.3",
            Thrust(16, SignInk.Red),
            new SignShape("M240,30 L209,51 V205 L240,226", SignInk.Blue)) with { IsRotatable = true },
        Sign(
            "einsatztaktik-rueckzug",
            "Einsatztaktik: Rückzug",
            null,
            "5.8.1.4",
            new SignShape("M14,30 L45,51 V205 L14,226", SignInk.Red),
            Thrust(69, SignInk.Blue)) with { IsRotatable = true },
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
                SignCatalogue.Danger(SignInk.Blue),
                new SignShape("M72,162 Q90,134 106,158 Q128,188 150,158 Q166,134 184,162", SignInk.Blue),
                new SignShape("M72,190 Q90,162 106,186 Q128,216 150,186 Q166,162 184,190", SignInk.Blue),
            ]),
        new(
            "gefaehrliche-stoffe",
            "Gefährliche Stoffe",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.7",
            [SignCatalogue.Danger(SignInk.Red), new SignText("GS", 128, 160, 78, SignInk.Red)]),
        new(
            "gefahr-radioaktivitaet",
            "Gefahr durch Radioaktivität",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.8",
            [SignCatalogue.Danger(SignInk.Red), new SignText("A", 128, 154, 98, SignInk.Red)]),
        new(
            "gefahr-elektrische-energie",
            "Gefahr durch elektrische Energie",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.9",
            [SignCatalogue.Danger(SignInk.Red), new SignShape("M128,72 L95,132 L155,120 L118,194 M112,166 L118,194 L144,180", SignInk.Red)]),
        new(
            "gefahr-mineraloel",
            "Gefahr durch Mineralöl",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.10",
            [SignCatalogue.Danger(SignInk.Red), new SignText("Ö", 128, 152, 84, SignInk.Red)]),
        new(
            "gefahr-explosion",
            "Gefahr durch Explosion",
            null,
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.11",
            [SignCatalogue.Danger(SignInk.Red), new SignText("Ex", 128, 156, 84, SignInk.Red)]),
        new(
            "gefahr-kampfmittel",
            "Kampfmittel oder Explosivstoffe",
            "Gefahr durch explosionsfähige Kampfmittel oder Explosivstoffe",
            SignCategory.GefahrenUndSchaeden,
            "5.8.1.12",
            [
                SignCatalogue.Danger(SignInk.Red),
                new SignShape("M90,152 A38,38 0 1 1 166,152 A38,38 0 1 1 90,152 Z M101,125 L86,112 M155,125 L170,112", SignInk.Red),
                new SignShape("M105,152 A23,23 0 1 1 151,152 A23,23 0 1 1 105,152 Z", Fill: SignInk.Red),
            ]),
        new(
            SignCatalogue.VermutungKey,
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
            SignCatalogue.AkuteSituationKey,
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

        Sign(
            "ausfallgrad-1",
            "Geringfügig erhöhte Aktivität",
            "Bis 25 % Ausfall, Einsatzwert bei 75 %",
            "5.8.2.1",
            new SignShape("M14,14 H242 V242 H14 Z", Fill: SignInk.Green),
            new SignShape("M128,14 H242 V128 H128 Z", Fill: SignInk.Red),
            new SignShape("M14,14 H242 V242 H14 Z M128,14 V128 H242", SignInk.Black),
            new SignShape("M80,128 A48,48 0 1 1 176,128 A48,48 0 1 1 80,128 Z", SignInk.Black, SignInk.White),
            new SignText("1", 128, 128, 66, SignInk.Black)),
        Sign(
            "ausfallgrad-2",
            "Moderat erhöhte Aktivität",
            "Bis 50 % Ausfall, Einsatzwert bei 50 %",
            "5.8.2.2",
            new SignShape("M14,14 H242 V242 H14 Z", Fill: SignInk.Green),
            new SignShape("M128,14 H242 V242 H128 Z", Fill: SignInk.Red),
            new SignShape("M14,14 H242 V242 H14 Z M128,14 V242", SignInk.Black),
            new SignShape("M80,128 A48,48 0 1 1 176,128 A48,48 0 1 1 80,128 Z", SignInk.Black, SignInk.White),
            new SignText("2", 128, 128, 66, SignInk.Black)),
        Sign(
            "ausfallgrad-3",
            "Deutlich erhöhte Aktivität",
            "Bis 75 % Ausfall, Einsatzwert bei 25 %",
            "5.8.2.3",
            new SignShape("M14,14 H242 V242 H14 Z", Fill: SignInk.Red),
            new SignShape("M14,14 H128 V128 H14 Z", Fill: SignInk.Green),
            new SignShape("M14,14 H242 V242 H14 Z M128,14 V128 H14", SignInk.Black),
            new SignShape("M80,128 A48,48 0 1 1 176,128 A48,48 0 1 1 80,128 Z", SignInk.Black, SignInk.White),
            new SignText("3", 128, 128, 66, SignInk.Black)),
        Sign(
            "ausfallgrad-4",
            "Stark erhöhte Aktivität",
            "Totalausfall",
            "5.8.2.4",
            new SignShape("M14,14 H242 V242 H14 Z", Fill: SignInk.Red),
            new SignShape("M14,14 H242 V242 H14 Z", SignInk.Black),
            new SignShape("M80,128 A48,48 0 1 1 176,128 A48,48 0 1 1 80,128 Z", SignInk.Black, SignInk.White),
            new SignText("4", 128, 128, 66, SignInk.Black)),

        Sign(
            "tendenz-steigend",
            "Tendenz steigend",
            "Zunehmend, ausdehnend",
            "5.8.3.1",
            new SignShape("M14,14 H242 V242 H14 Z", SignInk.Black, SignInk.White),
            new SignShape("M38,218 L180,76", SignInk.Black),
            new SignShape("M218,38 L200,102 L154,56 Z", Fill: SignInk.Black)),
        Sign(
            "tendenz-gleichbleibend",
            "Tendenz gleichbleibend",
            "Unverändert",
            "5.8.3.2",
            new SignShape("M14,14 H242 V242 H14 Z", SignInk.Black, SignInk.White),
            new SignShape("M38,128 H172", SignInk.Black),
            new SignShape("M220,128 L166,162 V94 Z", Fill: SignInk.Black)),
        Sign(
            "tendenz-fallend",
            "Tendenz fallend",
            "Abnehmend, verkleinernd",
            "5.8.3.3",
            new SignShape("M14,14 H242 V242 H14 Z", SignInk.Black, SignInk.White),
            new SignShape("M38,38 L180,180", SignInk.Black),
            new SignShape("M218,218 L154,200 L200,154 Z", Fill: SignInk.Black)),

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

        Sign(
            "tier-verletzt",
            "Verletztes Tier",
            "Auch erkrankt",
            "5.8.6.1",
            new SignShape("M10,24 H46 L128,234 L210,24 H246", SignInk.Black, SignInk.White),
            new SignShape("M128,24 V150", SignInk.Black)),
        Sign(
            "tier-kontaminiert",
            "Kontaminiertes Tier",
            null,
            "5.8.6.2",
            new SignShape("M10,72 H46 L128,246 L210,72 H246", SignInk.Black, SignInk.White),
            new SignShape("M128,72 V178", SignInk.Black),
            new SignText("K", 222, 32, 60, SignInk.Black)),
        Sign(
            "tier-tot",
            "Totes Tier",
            null,
            "5.8.6.3",
            new SignShape("M10,44 H46 L128,246 L210,44 H246", SignInk.Black, SignInk.White),
            new SignShape("M128,8 V166 M88,54 H168", SignInk.Black)),

        Sign(
            "wetter-sonnig",
            "Sonnig",
            "Wettergefahr",
            "5.8.7.1",
            new SignShape("M68,128 A60,60 0 1 1 188,128 A60,60 0 1 1 68,128 Z", SignInk.Black, SignInk.White),
            new SignShape("M128,46 V10 M128,210 V246 M46,128 H10 M210,128 H246 M70,70 L45,45 M186,70 L211,45 M70,186 L45,211 M186,186 L211,211", SignInk.Black)),
        Sign(
            "wetter-wolkig",
            "Wolkig",
            "Wettergefahr",
            "5.8.7.2",
            new SignShape("M46,207 A38,38 0 0 1 46,131 L56,130 A72,72 0 0 1 196,113 A47,47 0 0 1 200,207 Z", SignInk.Black, SignInk.White)),
        Sign(
            "wetter-bedeckungsgrad",
            "Bedeckungsgrad 4/8",
            "Wettergefahr, Himmel zur Hälfte bewölkt",
            "5.8.7.3",
            new SignShape("M14,128 A114,114 0 1 1 242,128 A114,114 0 1 1 14,128 Z", SignInk.Black, SignInk.White),
            new SignShape("M128,14 A114,114 0 0 0 128,242 Z", Fill: SignInk.Black)),
        Sign(
            "wetter-nebelig",
            "Nebelig",
            "Wettergefahr",
            "5.8.7.4",
            new SignShape("M12,94 H244 M12,128 H244 M12,162 H244", SignInk.Black)),
        Sign(
            "wetter-regnerisch",
            "Regnerisch",
            "Wettergefahr",
            "5.8.7.5",
            Cloud,
            new SignShape("M94,154 l-6,20 M83,190 l-6,20 M72,226 l-6,20 M148,154 l-6,20 M137,190 l-6,20 M126,226 l-6,20 M202,154 l-6,20 M191,190 l-6,20 M180,226 l-6,20", SignInk.Black)),
        Sign(
            "wetter-hagelnd",
            "Hagelnd",
            "Wettergefahr",
            "5.8.7.6",
            Cloud,
            new SignShape("M94,150 l-6,20 M78,204 l-9,30 M148,150 l-6,20 M132,204 l-9,30 M202,150 l-6,20 M186,204 l-9,30", SignInk.Black),
            new SignShape("M72,188 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z M126,188 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z M180,188 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z", SignInk.Black, SignInk.White)),
        Sign(
            "wetter-gewittrig",
            "Gewittrig",
            "Wettergefahr",
            "5.8.7.7",
            Cloud,
            new SignShape("M78,154 l-16,38 l24,-6 l-18,56 m-6,-20 l6,20 l18,-11 M134,154 l-16,38 l24,-6 l-18,56 m-6,-20 l6,20 l18,-11 M190,154 l-16,38 l24,-6 l-18,56 m-6,-20 l6,20 l18,-11", SignInk.Black)),
        Sign(
            "wetter-schneiend",
            "Schneiend",
            "Wettergefahr",
            "5.8.7.8",
            Cloud,
            new SignShape("M66,172 v48 M45,184 l42,24 M45,208 l42,-24 M128,172 v48 M107,184 l42,24 M107,208 l42,-24 M190,172 v48 M169,184 l42,24 M169,208 l42,-24", SignInk.Black)),
        Sign(
            "wetter-temperatur",
            "Temperatur",
            "Wettergefahr durch Frost, Kälte oder Hitze",
            "5.8.7.9",
            new SignShape("M70,152 V32 A24,24 0 0 1 118,32 V152 A50,50 0 1 1 70,152 Z", SignInk.Black, SignInk.White),
            new SignShape("M146,28 H218 M146,64 H218 M146,100 H218 M146,136 H218", SignInk.Black)),
        Sign(
            "wetter-windig",
            "Windig",
            "Wettergefahr",
            "5.8.7.10",
            new SignShape("M34,128 H246 M210,92 L246,128 L210,164 M34,128 l-24,-36 M70,128 l-24,-36 M106,128 l-24,-36 M142,128 l-24,-36", SignInk.Black)) with { IsRotatable = true },

        Sign(
            "person-unverletzt",
            "Unverletzte Person",
            "Exponiert",
            "5.8.8.1",
            Person),
        Sign(
            "person-betroffen",
            "Betroffene Person",
            null,
            "5.8.8.2",
            Person,
            new SignText("B", 220, 34, 54, SignInk.Black)),
        Sign(
            "person-verletzt",
            "Verletzte Person",
            null,
            "5.8.8.3",
            Person,
            new SignShape("M128,20 V236", SignInk.Black)),
        Sign(
            "person-verletzt-sk-1",
            "Verletzte Person, SK I",
            "Sichtungskategorie I: vital bedroht",
            "5.8.8.4",
            Person,
            new SignShape("M128,20 V236", SignInk.Black),
            new SignText("I", 36, 222, 54, SignInk.Black)),
        Sign(
            "person-verletzt-sk-2",
            "Verletzte Person, SK II",
            "Sichtungskategorie II: schwer verletzt oder erkrankt",
            "5.8.8.4",
            Person,
            new SignShape("M128,20 V236", SignInk.Black),
            new SignText("II", 36, 222, 54, SignInk.Black)),
        Sign(
            "person-verletzt-sk-3",
            "Verletzte Person, SK III",
            "Sichtungskategorie III: leicht verletzt oder erkrankt",
            "5.8.8.4",
            Person,
            new SignShape("M128,20 V236", SignInk.Black),
            new SignText("III", 36, 222, 54, SignInk.Black)),
        Sign(
            "person-verletzt-sk-4",
            "Verletzte Person, SK IV",
            "Sichtungskategorie IV: ohne Überlebenschance",
            "5.8.8.4",
            Person,
            new SignShape("M128,20 V236", SignInk.Black),
            new SignText("IV", 36, 222, 54, SignInk.Black)),
        Sign(
            "person-transportprioritaet",
            "Verletzte Person mit Transportpriorität",
            null,
            "5.8.8.5",
            Person,
            new SignShape("M128,20 V236", SignInk.Black),
            new SignText("TP", 212, 32, 54, SignInk.Black)),
        Sign(
            "person-kontaminiert",
            "Kontaminierte Person",
            null,
            "5.8.8.6",
            Person,
            new SignShape("M128,20 V236", SignInk.Black),
            new SignText("K", 220, 34, 54, SignInk.Black)),
        Sign(
            "person-tot",
            "Tote Person",
            null,
            "5.8.8.7",
            Person,
            new SignShape("M128,20 V236 M70,78 H186", SignInk.Black)),
        Sign(
            "person-vermisst",
            "Vermisste Person",
            null,
            "5.8.8.8",
            Person,
            new SignShape("M8,108 L108,8 M148,248 L248,148", SignInk.Black)),
        Sign(
            "person-wassergefahr",
            "Person in Wassergefahr",
            null,
            "5.8.8.9",
            new SignShape("M128,80 L212,164 L128,248 L44,164 Z", SignInk.Black, SignInk.White),
            new SignShape("M38,30 Q62,-8 92,18 Q128,50 164,18 Q194,-8 218,30 M38,56 Q62,18 92,44 Q128,76 164,44 Q194,18 218,56", SignInk.Black)),
        Sign(
            "person-zwangslage",
            "Person in Zwangslage",
            "Verschüttet, eingeklemmt oder eingeschlossen",
            "5.8.8.10",
            Person,
            new SignShape("M10,20 H246", SignInk.Black)),
        Sign(
            "person-gerettet",
            "Gerettete Person",
            "Auch befreit",
            "5.8.8.11",
            Person,
            new SignShape("M10,236 H246", SignInk.Black)),
        Sign(
            "person-zu-transportieren",
            "Person zu transportieren",
            "Transport noch ausstehend",
            "5.8.8.12",
            RaisedPerson,
            new SignShape("M22,214 H238 M206,182 L238,214 L206,246 M22,182 V246", SignInk.Black)),
        Sign(
            "person-im-transport",
            "Person im Transport",
            "Transport läuft gerade",
            "5.8.8.13",
            RaisedPerson,
            new SignShape("M22,214 H238 M206,182 L238,214 L206,246", SignInk.Black)),
        Sign(
            "person-transportiert",
            "Transportierte Person",
            "Ziel erreicht",
            "5.8.8.14",
            RaisedPerson,
            new SignShape("M22,214 H238 M206,182 L238,214 L206,246 M238,182 V246", SignInk.Black)),
        Sign(
            "person-betreuungsbeduerftig",
            "Betreuungsbedürftige Person",
            "Besonders betreuungsbedürftig, unbegleitet oder aufsichtspflichtig",
            "5.8.8.15",
            Person,
            new SignShape("M34,236 L128,20 L222,236", SignInk.Black)),
        Sign(
            "person-pflegebeduerftig",
            "Pflegebedürftige Person",
            null,
            "5.8.8.16",
            Person,
            new SignShape("M20,78 V178", SignInk.Black)),
        Sign(
            "person-mobilitaetseingeschraenkt",
            "Mobilitätseingeschränkte Person",
            null,
            "5.8.8.17",
            Person,
            new SignShape("M35,220 a17,17 0 1 1 34,0 a17,17 0 1 1 -34,0 Z M187,220 a17,17 0 1 1 34,0 a17,17 0 1 1 -34,0 Z", SignInk.Black, SignInk.White)),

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
    ];

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] parts) =>
        new(key, name, meaning, SignCategory.GefahrenUndSchaeden, reference, parts);

    // The broad arrow of the Einsatztaktik, pointing right from its tail at x.
    private static SignShape Thrust(int x, SignInk ink) => new(
        string.Create(
            CultureInfo.InvariantCulture,
            $"M{x},65 Q{x + 52},90 {x + 108},90 V62 L{x + 172},128 L{x + 108},194 V166 Q{x + 52},166 {x},191"),
        ink);

    // A fire's triangles side by side, each 80 wide: one more for each step of its growth.
    private static string Flames(int left, int count) => string.Join(
        ' ',
        Enumerable.Range(0, count).Select(i => string.Create(
            CultureInfo.InvariantCulture, $"M{left + (i * 80)},224 L{left + (i * 80) + 80},32 V224 Z")));
}
