namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// The symbols of chapter 4 of the Empfehlungen inside the Grundzeichen Maßnahme, in its order: those
/// that name something one does. See docs/taktische-zeichen.md for the ones left out.
/// </summary>
internal static class MassnahmenSigns
{
    public static IReadOnlyList<SignDefinition> All { get; } =
    [
        Sign(
            "gefahrstoffabwehr",
            "Gefahrstoffabwehr",
            "Abwehr gefährlicher Stoffe und Güter, ABC- / CBRN-Schutz",
            "4.1.1",
            Solid("M85,72 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z M149,72 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z"),
            Line("M104,66 L154,138 M152,66 L102,138")),
        Sign(
            "messen",
            "Messen",
            "Auch Spüren und Detektieren",
            "4.1.2",
            Solid("M85,72 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z M149,72 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z"),
            Line("M104,66 L154,138 M152,66 L102,138 M78,112 L178,90")),
        Sign(
            "dekontaminieren",
            "Dekontaminieren",
            null,
            "4.1.3",
            Solid("M85,72 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z M149,72 a11,11 0 1 1 22,0 a11,11 0 1 1 -22,0 Z"),
            Line("M104,66 L154,138 M152,66 L102,138 M102,122 V138 H118 M154,122 V138 H138")),
        Sign(
            "umweltschaeden-gewaesser",
            "Umweltschäden auf Gewässern beseitigen",
            "Auch Ölschäden auf und an Gewässern",
            "4.1.4",
            Solid("M91,68 a9,9 0 1 1 18,0 a9,9 0 1 1 -18,0 Z M147,68 a9,9 0 1 1 18,0 a9,9 0 1 1 -18,0 Z"),
            Line("M106,64 L148,104 M150,64 L108,104 M108,92 V104 H120 M148,92 V104 H136", 6),
            Line("M98,124 C105.5,124 105.5,115 113,115 S120.5,124 128,124 S135.5,115 143,115 S150.5,124 158,124 M104,140 C110,140 110,131 116,131 S122,140 128,140 S134,131 140,131 S146,140 152,140", 6)),
        Sign(
            "trinkwasseraufbereitung",
            "Trinkwasseraufbereitung",
            null,
            "4.1.5",
            Line("M84,62 Q66,92 100,132 M100,118 V132 H86 M172,62 Q190,92 156,132 M156,118 V132 H170", 6),
            Line("M100,84 C107,84 107,74 114,74 S121,84 128,84 S135,74 142,74 S149,84 156,84 M104,108 H140 Q150,108 150,120 M130,98 V108 M122,98 H138", 6)),
        Sign("betreuung", "Betreuung", null, "4.2.1", Line("M90,126 L128,62 L166,126")),
        Sign(
            "psychosoziale-notfallversorgung",
            "Psychosoziale Notfallversorgung",
            "PSNV, auch Notfallbegleitung und Krisenintervention",
            "4.2.2",
            Line("M76,106 L128,56 L180,106"),
            new SignText("PSNV", 128, 113, 32, SignInk.Blue)),
        Sign("seelsorge", "Seelsorge", "Religiös oder interkonfessionell", "4.2.3", Line("M120,58 V148 M136,58 V148 M92,84 H164 M92,100 H164", 6)),
        Sign(
            "ruhemoeglichkeit",
            "Ruhemöglichkeit schaffen",
            "Vorübergehende Unterbringung zum Liegen",
            "4.2.4",
            Line("M76,66 V112 M180,66 V112 M76,100 H180 M76,98 C76,70 180,70 180,98")),
        Sign(
            "sitzgelegenheit",
            "Sitzgelegenheit schaffen",
            "Vorübergehende Unterbringung zum Sitzen",
            "4.2.5",
            Line("M108,60 V140 M108,100 H150 V140")),
        Sign(
            "brandbekaempfung",
            "Brandbekämpfung",
            "Löscheinsatz einschließlich Retten",
            "4.3.1",
            Line("M70,92 H186 M128,92 L170,62 M128,92 L170,122")),
        Sign("schaumeinsatz", "Schaumeinsatz", "Schaummittel", "4.3.3", Solid("M96,66 H160 L128,118 Z")),
        Sign("sonderloeschmittel-fest", "Einsatz von Sonderlöschmittel, fest", null, "4.3.4", Solid("M102,64 H154 V116 H102 Z")),
        Sign(
            "sonderloeschmittel-gasfoermig",
            "Einsatz von Sonderlöschmittel, gasförmig",
            null,
            "4.3.5",
            Solid("M100,92 a28,28 0 1 1 56,0 a28,28 0 1 1 -56,0 Z")),
        Sign(
            "atemschutzeinsatz",
            "Atemschutzeinsatz",
            "Umluftunabhängig",
            "4.3.6",
            Line("M110,60 H146 V116 Q146,130 128,130 Q110,130 110,116 Z M128,130 V138 M121,145 a7,7 0 1 1 14,0 a7,7 0 1 1 -14,0 Z", 6)),
        Sign("erkunden", "Erkunden", "Auch Beobachten und Überwachen", "4.4.1", Line("M84,122 L176,64")),
        Sign(
            "orten-biologisch",
            "Orten, biologisch",
            "Mit Hunden, zum Beispiel Mantrailing oder Flächensuche",
            "4.4.2",
            Line("M80,60 L96,88 H174 L158,60 L142,88 M96,88 L82,118 M96,88 L110,118 M142,88 L128,118 M142,88 L156,118", 6)),
        Sign(
            "orten-technisch",
            "Orten, technisch",
            null,
            "4.4.3",
            Line("M86,108 A44,44 0 0 1 130,60 M98,72 L128,104 L132,88 L160,122 M160,106 V122 H144")),
        Sign("bergen", "Bergen", null, "4.5.1", Line("M74,78 H92 A36,36 0 0 0 164,78 H182")),
        Sign(
            "retten-tragbare-leiter",
            "Retten mit tragbarer Leiter",
            "Aus Höhen und Tiefen",
            "4.5.2",
            Line("M104,60 V146 M152,60 V146 M104,76 H152 M104,102 H152 M104,128 H152")),
        Sign("retten-drehleiter", "Retten mit Drehleiter", "Aus Höhen und Tiefen", "4.5.3", Line("M100,138 L148,88 M148,60 H176 V88 H148 Z")),
        Sign(
            "retten-hubarbeitsbuehne",
            "Retten mit Hubarbeitsbühne",
            "Aus Höhen und Tiefen, auch mit Teleskopgelenkmast",
            "4.5.4",
            Line("M98,138 L114,98 L148,88 M148,60 H176 V88 H148 Z")),
        Sign(
            "wasserfahrzeuge-einsetzen",
            "Einsatz von Wasserfahrzeugen",
            null,
            "4.5.5",
            Line("M102,74 H154 A26,26 0 0 1 102,74 Z", 6),
            Line("M60,82 C64.25,82 64.25,75 68.5,75 S72.75,82 77,82 S81.25,75 85.5,75 S89.75,82 94,82 M162,82 C166.25,82 166.25,75 170.5,75 S174.75,82 179,82 S183.25,75 187.5,75 S191.75,82 196,82 M60,95 C64.25,95 64.25,88 68.5,88 S72.75,95 77,95 S81.25,88 85.5,88 S89.75,95 94,95 M162,95 C166.25,95 166.25,88 170.5,88 S174.75,95 179,95 S183.25,88 187.5,88 S191.75,95 196,95", 5)),
        Sign("bergrettung", "Bergrettung", null, "4.5.6", Line("M128,56 L150,78 L128,100 L106,78 Z"), Solid("M128,102 L148,144 H108 Z")),
        Sign(
            "spezielle-rettung-hoehen-tiefen",
            "Spezielle Rettung aus Höhen und Tiefen",
            null,
            "4.5.7",
            Line("M128,83 L145,100 L128,117 L111,100 Z M128,73 V55 M119,64 L128,55 L137,64 M128,127 V145 M119,136 L128,145 L137,136", 6)),
        Sign(
            "wasserrettung",
            "Wasserrettung",
            "Auch Tauchen",
            "4.5.8",
            Line("M88,66 C98,66 98,56 108,56 S118,66 128,66 S138,56 148,56 S158,66 168,66 M88,80 C98,80 98,70 108,70 S118,80 128,80 S138,70 148,70 S158,80 168,80", 6),
            Line("M128,92 L154,118 L128,144 L102,118 Z")),
        Sign("medizinische-massnahme", "Medizinische Maßnahme", "Sanitätswesen", "4.6.1", Line("M128,58 V150 M84,92 H172")),
        Sign("pflege", "Pflege", null, "4.6.2", Line("M128,58 V150 M84,92 H172 M102,78 V106")),
        Sign("notfallmedizin", "Notfallmedizin", "Rettungswesen, auch Intensivmedizin", "4.6.3", Line("M128,58 V150 M84,92 H172 M154,78 V106")),
        Sign("aerztliche-massnahme", "Ärztliche Maßnahme", "Arztwesen", "4.6.4", Line("M128,58 V150 M84,92 H172 M112,126 H144")),
        Sign(
            "patiententransport",
            "Patiententransport",
            null,
            "4.6.5",
            Line("M128,58 V150 M84,92 H172 M104,92 a24,24 0 1 1 48,0 a24,24 0 1 1 -48,0 Z M111,75 L145,109 M145,75 L111,109", 6)),
        Sign(
            "deich-verteidigen",
            "Deichverteidigung",
            "Abwehr von Wassergefahren",
            "4.7.1",
            Line("M84,122 H110 L136,66 H156 L164,90 H176"),
            Line("M68,78 C74,78 74,70 80,70 S86,78 92,78 S98,70 104,70 S110,78 116,78 M68,92 C74,92 74,84 80,84 S86,92 92,92 S98,84 104,84 S110,92 116,92", 5)),
        Sign("baggerarbeiten", "Baggerarbeiten", null, "4.7.2", Line("M92,126 L122,62 L146,74 C150,64 174,64 170,88")),
        Sign("beleuchten", "Beleuchten", null, "4.7.3", Line("M110,144 V76 A16,16 0 0 1 142,76 M129,90 a13,13 0 1 1 26,0 a13,13 0 1 1 -26,0 Z")),
        Sign(
            "belueften",
            "Belüften",
            null,
            "4.7.4",
            Line("M128,56 V72 M128,122 V144 M88,72 L108,84 H166 M155,75 L166,84 L155,93 M88,122 L108,110 H166 M155,101 L166,110 L155,119", 6)),
        Sign(
            "entlueften",
            "Entlüften",
            null,
            "4.7.5",
            Line("M128,56 V76 M128,118 V144 M88,90 H134 L164,74 M150,72 L164,74 L158,87 M88,104 H134 L164,120 M158,107 L164,120 L150,122", 6)),
        Sign(
            "kampfmittelraeumung",
            "Kampfmittelräumung",
            "Auch Entschärfen",
            "4.7.6",
            Line("M98,98 a30,30 0 1 1 60,0 a30,30 0 1 1 -60,0 Z M107,77 L93,63 M149,77 L163,63"),
            Solid("M111,98 a17,17 0 1 1 34,0 a17,17 0 1 1 -34,0 Z")),
        Sign(
            "handarbeit",
            "Handarbeit",
            "Einsatz von Handwerkzeugen",
            "4.7.7",
            Line("M98,134 L152,74 M158,134 L104,74"),
            Solid("M82,72 H106 V96 Z M144,76 L158,62 Q174,58 174,74 L160,90 Z")),
        Sign("lasten-umschlagen", "Lasten umschlagen", "Zum Beispiel mit einem Gabelstapler", "4.7.8", Line("M106,58 V144 M120,58 V104 H162")),
        Sign("lasten-heben", "Lasten heben", "Zum Beispiel mit einem Kran", "4.7.9", Line("M100,138 V62 H138 A14,14 0 0 0 166,62")),
        Sign(
            "anheben",
            "Anheben von Personen oder Lasten",
            "Auch Winschen mit Luftfahrzeugen",
            "4.7.10",
            Line("M128,92 V58 M114,72 L128,58 L142,72 M128,92 L152,116 L128,140 L104,116 Z")),
        Sign("heben-raeumen", "Heben und Räumen", "Zum Beispiel mit einem Teleskoplader", "4.7.11", Line("M92,130 L142,78 M142,58 V92 H176")),
        Sign(
            "manipulieren",
            "Manipulieren mit Greifwerkzeug",
            "Mechanisch, auch ferngesteuert",
            "4.7.12",
            Line("M72,92 H122 L146,68 L162,84 M122,92 L146,116 L162,100")),
        Sign(
            "motorsaegearbeiten",
            "Motorsägearbeiten",
            null,
            "4.7.13",
            Line("M84,74 H116 Q122,74 122,80 V106 Q122,112 116,112 H90 Q84,112 84,106 Z M84,82 H74 V102 H84 M122,82 H168 A11,11 0 0 1 168,104 H122", 6)),
        Sign(
            "pumpen",
            "Pumpen",
            "Auch Lenzen und Beseitigen von Wasserschäden",
            "4.7.14",
            Line("M108,98 a20,20 0 1 1 40,0 a20,20 0 1 1 -40,0 Z M128,118 V130 Q128,140 118,140 M115,83 Q106,74 113,61 M141,83 Q150,71 162,75 M147,105 Q161,106 162,119 M109,105 Q97,110 89,99", 6)),
        Sign(
            "raeumarbeiten",
            "Räumarbeiten mit Maschine",
            "Zum Beispiel mit Planierraupe oder Radlader",
            "4.7.15",
            Line("M78,92 H150 M150,68 V110 L176,114")),
        Sign(
            "schutz-vor-einwirkungen",
            "Schutz vor Einwirkungen",
            "Sicherheit",
            "4.7.16",
            Line("M98,64 L128,56 L158,64 V110 Q158,118 151,122 L128,140 L105,122 Q98,118 98,110 Z")),
        Sign("sprengen", "Sprengen", null, "4.7.17", Solid("M106,60 H150 Q148,144 128,144 Q108,144 106,60 Z")),
        Sign(
            "technische-hilfeleistung",
            "Technische Hilfeleistung",
            "Einschließlich Retten",
            "4.7.18",
            Line("M104,76 H150 V108 H104 Z M150,88 L180,74 M150,96 L176,110", 6),
            Line("M70,84 C76,76 82,76 87,84 S97,92 104,86 M74,98 C80,90 84,90 89,98 S98,106 104,100", 5)),
        Sign(
            "transportieren",
            "Transportieren",
            null,
            "4.7.19",
            Line("M90,98 a38,38 0 1 1 76,0 a38,38 0 1 1 -76,0 Z M128,60 V136 M90,98 H166 M101,71 L155,125 M155,71 L101,125", 6)),
        Sign("tueroeffnung", "Türöffnung", null, "4.7.20", Line("M104,60 L140,74 V146 L104,130 Z M104,60 H154 V130", 6)),
        Sign(
            "hoehenunterschiede-ueberwinden",
            "Höhenunterschiede überwinden",
            "Zum Beispiel mit tragbaren Leitern oder Stegebau",
            "4.7.21",
            Line("M128,64 H176 M82,126 H128 M128,64 V126 M114,78 L128,64 L142,78 M114,112 L128,126 L142,112", 6)),
        Sign(
            "absicherung",
            "Absicherung",
            "Verkehr oder Gefahrenstelle sichern, Absperrung",
            "4.7.22",
            Line("M98,138 H158 M106,138 L121,64 Q122,58 128,58 Q134,58 135,64 L150,138 M114,98 L140,88 M109,124 L146,111", 6)),
        Sign(
            "warnen-optisch",
            "Warnen mit optischen Anzeigen",
            "Auch Informieren, zum Beispiel über eine Videowand",
            "4.7.23",
            Line("M84,60 H172 V112 H84 Z M128,112 V124 M112,125 H144", 6),
            Solid("M123,72 a5,5 0 1 1 10,0 a5,5 0 1 1 -10,0 Z M123,82 H133 V103 H123 Z")),
        Sign(
            "warnen-lautsprecher",
            "Warnen mit Lautsprecherdurchsagen",
            null,
            "4.7.24",
            Line("M82,80 H94 V108 H82 Z M94,80 L134,62 V126 L94,108 M147,76 Q157,94 147,112 M160,68 Q176,94 160,120", 6)),
        Sign("warnen-sirene", "Warnen mit Sirene", null, "4.7.25", Line("M94,82 Q128,40 162,82 Z M128,82 V146")),
        Sign(
            "wasserrueckhaltung",
            "Wasserrückhaltung",
            "Auch Wasserbevorratung",
            "4.7.27",
            Line("M86,90 C94.25,90 94.25,78 102.5,78 S110.75,90 119,90 S127.25,78 135.5,78 S143.75,90 152,90 M84,122 H168 V68")),
        Sign("lasten-ziehen", "Lasten ziehen", null, "4.7.28", Line("M78,74 H112 V108 H78 Z M112,91 H178 M162,75 L178,91 L162,107")),
        Sign(
            "behelfsbrueckenbau",
            "Behelfsbrückenbau",
            null,
            "4.8.4",
            Line("M80,58 L94,72 H162 L176,58 M82,102 L96,87 H160 L174,102", 6),
            Solid("M106,110 H150 V138 H141 V119 H132.5 V138 H123.5 V119 H115 V138 H106 Z")),
        Sign(
            "sandsackverbau",
            "Sandsackverbau",
            null,
            "4.8.7",
            Line("M119,57 H137 L128,66 Z M112,71 Q128,62 144,71 Q150,75 149,84 L145,118 L149,138 Q149,143 144,143 H112 Q107,143 107,138 L111,118 L107,84 Q106,75 112,71 Z", 6)),
        Sign(
            "sandsackbefuellung",
            "Sandsackbefüllung",
            null,
            "4.8.8",
            Line("M82,60 H174 L144,88 V112 H112 V88 Z M112,88 H144 M92,70 V126 M164,70 V126", 6)),
        Sign("iuk", "Information und Kommunikation", "IuK, Fernmeldewesen", "4.9.1", Line("M80,66 L128,104 V76 L176,112")),
        Sign("tieraerztliche-massnahme", "Tierärztliche Maßnahme", "Veterinärwesen", "4.10.1", Line("M86,62 H100 L128,138 L156,62 H170")),
        Sign("schlachten", "Notschlachten", "Auch Schlachten und Keulen", "4.10.2", Line("M72,82 H184 M84,108 L100,84 L116,108 Z")),
    ];

    // Thinner than the triangle, so that a symbol stays readable inside it at map size.
    private static SignShape Line(string path, double thickness = 7) => new(path, SignInk.Blue, Thickness: thickness);

    private static SignShape Solid(string path) => new(path, Fill: SignInk.Blue);

    private static SignDefinition Sign(string key, string name, string? meaning, string reference, params SignPart[] symbol) =>
        new(key, name, meaning, SignCategory.Massnahmen, reference, [SignCatalogue.Measure(), .. symbol]);
}
