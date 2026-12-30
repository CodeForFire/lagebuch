using LageBuch.AppLogic.Services.Map.Signs;
using LageBuch.Domain.Map;

namespace LageBuch.AppLogic.Tests;

public class SignCatalogueTests
{
    [Fact]
    public void Every_sign_has_a_key_of_its_own_that_an_Einsatz_can_store()
    {
        Assert.Equal(SignCatalogue.All.Count, SignCatalogue.All.Select(s => s.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(SignCatalogue.All, s =>
        {
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", s.Key);
            Assert.InRange(s.Key.Length, 1, MapSign.MaxKeyLength);
            Assert.InRange(s.Name.Length, 1, MapSign.MaxNameLength);
            Assert.NotEmpty(s.Reference);
            Assert.NotEmpty(s.Parts);
        });
    }

    [Fact]
    public void The_default_favourites_are_the_twenty_three_signs_asked_for()
    {
        Assert.Equal(23, SignCatalogue.DefaultFavourites.Distinct(StringComparer.Ordinal).Count());
        Assert.All(SignCatalogue.DefaultFavourites, key => Assert.NotNull(SignCatalogue.Find(key)));
    }

    [Fact]
    public void Every_sign_is_found_by_its_name()
    {
        Assert.All(SignCatalogue.All, s => Assert.Contains(s, SignCatalogue.Search(s.Name)));
    }

    [Theory]
    [InlineData("5.8 brand", new[] { "entstehungsbrand", "fortentwickelter-brand", "vollbrand" })]
    [InlineData("MINERALOL", new[] { "gefahr-mineraloel" })]
    [InlineData("einsatzkräfte befahrbar", new[] { "gesperrt", "nicht-befahrbar" })]
    [InlineData("5.8.9.2", new[] { "einbahnstrasse" })]
    [InlineData("5.8.6", new[] { "tier-verletzt", "tier-kontaminiert", "tier-tot" })]
    [InlineData("sichtungskategorie", new[] { "person-verletzt-sk-1", "person-verletzt-sk-2", "person-verletzt-sk-3", "person-verletzt-sk-4" })]
    [InlineData("bedeckungsgrad", new[]
    {
        "wetter-bedeckungsgrad-0", "wetter-bedeckungsgrad-1", "wetter-bedeckungsgrad-2",
        "wetter-bedeckungsgrad-3", "wetter-bedeckungsgrad-4", "wetter-bedeckungsgrad-5",
        "wetter-bedeckungsgrad-6", "wetter-bedeckungsgrad-7", "wetter-bedeckungsgrad-8",
    })]
    [InlineData("regnerisch", new[] { "wetter-regnerisch-schwach", "wetter-regnerisch-mittelstark", "wetter-regnerisch-stark", "wetter-regnerisch-extrem" })]
    [InlineData("hagelnd", new[] { "wetter-hagelnd-schwach", "wetter-hagelnd-mittelstark", "wetter-hagelnd-stark", "wetter-hagelnd-extrem" })]
    [InlineData("gewittrig", new[] { "wetter-gewittrig-schwach", "wetter-gewittrig-mittelstark", "wetter-gewittrig-stark", "wetter-gewittrig-extrem" })]
    [InlineData("schneiend", new[] { "wetter-schneiend-schwach", "wetter-schneiend-mittelstark", "wetter-schneiend-stark", "wetter-schneiend-extrem" })]
    [InlineData("LNA", new[] { "leitender-notarzt" })]
    [InlineData("UHS", new[] { "unfallhilfsstelle", "unfallhilfsstelle-arztbesetzt" })]
    [InlineData("BHP", new[] { "behandlungsplatz" })]
    [InlineData("RMHP", new[] { "rettungsmittelhalteplatz" })]
    [InlineData("Ladezone", new[] { "ladezone", "ladezone-betreuungspflichtige", "ladezone-mobilitaetseingeschraenkte" })]
    [InlineData("Spotfeuer", new[] { "spotfeuer", "gefahr-spotfeuer" })]
    [InlineData("Löschwasser", new[] { "loeschwasserfoerderung", "loeschwasserfoerderung-fahrzeuge" })]
    [InlineData("unterspulung", new[] { "punktuelle-unterspuelung", "unterspuelung" })]
    [InlineData("ungebundene", new[] { "spontanhelfer", "sammelraum-spontanhelfer", "kontaktstelle-spontanhelfer" })]
    [InlineData("messpunkt", new[] { "markanter-punkt" })]
    [InlineData("5.2 bewegung", new[] { "richtung-massnahme", "bewegung-beginn", "richtung", "bewegung-zwei-richtungen", "bewegung-ende", "sammeln" })]
    [InlineData("PSNV", new[] { "psychosoziale-notfallversorgung" })]
    [InlineData("sandsack", new[] { "sandsackverbau", "sandsackbefuellung" })]
    [InlineData("warnen", new[] { "warnen-optisch", "warnen-lautsprecher", "warnen-sirene" })]
    [InlineData("Geschosse", new[] { "obere-geschosse", "mittlere-geschosse", "untere-geschosse" })]
    [InlineData("Boote", new[] { "slip-stelle", "anlegestelle" })]
    [InlineData("Spontanhelfer", new[] { "spontanhelfer", "sammelraum-spontanhelfer", "kontaktstelle-spontanhelfer" })]
    [InlineData("gibtesnicht", new string[0])]
    public void The_search_reads_name_meaning_and_number_whatever_case_or_umlaut(string query, string[] keys)
    {
        Assert.Equal(keys, SignCatalogue.Search(query).Select(s => s.Key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_blank_search_finds_every_sign(string? query)
    {
        Assert.Equal(SignCatalogue.All, SignCatalogue.Search(query));
    }

    [Fact]
    public void Only_the_signs_that_point_somewhere_or_follow_a_road_can_be_turned()
    {
        Assert.Equal(
            [
                "richtung-massnahme",
                "bewegung-beginn",
                "richtung",
                "bewegung-zwei-richtungen",
                "bewegung-ende",
                "sammeln",
                "einsatztaktik-retten",
                "einsatztaktik-angreifen",
                "einsatztaktik-verteidigen",
                "einsatztaktik-rueckzug",
                "wetter-windig",
                "gesperrt",
                "einbahnstrasse",
                "schwierig-befahrbar",
                "nicht-befahrbar",
            ],
            SignCatalogue.All.Where(s => s.IsRotatable).Select(s => s.Key));
    }

    [Fact]
    public void Grundzeichen_has_those_that_say_something_on_their_own()
    {
        // Left out: units, vehicles and persons (1.1 to 1.5), a room or container (1.8), an area (1.9)
        // and the Ereignis (1.13), which has to carry a text.
        Assert.Equal(
            ["1.6", "1.7", "1.10", "1.11", "1.12", "1.14"],
            SignCatalogue.All.Where(s => s.Category == SignCategory.Grundzeichen).Select(s => s.Reference));
    }

    [Fact]
    public void Massnahmen_has_what_one_does_in_the_order_of_the_Empfehlungen()
    {
        // Left out: substances, objects, facilities and animals, what the appendix Versorgung has, and
        // 4.7.26, which is drawn like the Löschwasserförderung of appendix M.
        int[] signsPerSection = [8, 5, 6, 3, 8, 6, 28, 16, 1, 7];
        string[] leftOut =
        [
            "4.1.6", "4.1.7", "4.1.8", "4.3.2", "4.6.6", "4.7.26",
            "4.8.1", "4.8.2", "4.8.3", "4.8.5", "4.8.6", "4.8.9", "4.8.10",
            "4.8.11", "4.8.12", "4.8.13", "4.8.14", "4.8.15", "4.8.16",
            "4.10.3", "4.10.4", "4.10.5", "4.10.6", "4.10.7",
        ];
        var expected = signsPerSection.SelectMany((count, i) => Enumerable.Range(1, count).Select(n => $"4.{i + 1}.{n}")).Except(leftOut);

        Assert.Equal(expected, SignCatalogue.All.Where(s => s.Category == SignCategory.Massnahmen).Select(s => s.Reference));
    }

    [Fact]
    public void Richtungen_is_complete_and_in_the_order_of_the_Empfehlungen()
    {
        Assert.Equal(
            Enumerable.Range(1, 6).Select(n => $"5.2.{n}"),
            SignCatalogue.All.Where(s => s.Category == SignCategory.Richtungen).Select(s => s.Reference));
    }

    [Fact]
    public void Chapter_5_8_is_complete_and_in_the_order_of_the_Empfehlungen()
    {
        int[] signsPerSection = [14, 4, 3, 3, 3, 3, 10, 17, 4];
        var expected = signsPerSection.SelectMany((count, i) => Enumerable.Range(1, count).Select(n => $"5.8.{i + 1}.{n}"));

        // The Sichtungskategorien share a number, and so do the steps of the weather.
        Assert.Equal(
            expected,
            SignCatalogue.All.Where(s => s.Category == SignCategory.GefahrenUndSchaeden).Select(s => s.Reference).Distinct());
    }

    [Fact]
    public void Fuehrung_has_its_general_signs_in_the_order_of_the_Empfehlungen()
    {
        // Left out: D.2.2, which would be a second kind of Bereitstellungsraum, and the examples of single
        // organisations and districts, D.3.8 to D.4.5.
        var expected = Enumerable.Range(1, 9).Select(n => $"D.1.{n}")
            .Concat(["D.2.1", "D.2.3", "D.2.4", "D.2.5", "D.2.6", "D.2.7"])
            .Concat(Enumerable.Range(1, 7).Select(n => $"D.3.{n}"));

        Assert.Equal(expected, SignCatalogue.All.Where(s => s.Category == SignCategory.Fuehrung).Select(s => s.Reference));
    }

    [Fact]
    public void A_Fuehrung_sign_is_found_by_the_abbreviation_drawn_on_it()
    {
        var labelled = SignCatalogue.All.Where(s => s.Category == SignCategory.Fuehrung)
            .SelectMany(s => s.Parts.OfType<SignText>(), (s, text) => (Sign: s, text.Text));

        Assert.All(labelled, l => Assert.Contains(l.Sign, SignCatalogue.Search(l.Text)));
    }

    [Fact]
    public void Sanitaet_und_Betreuung_has_its_places_in_the_order_of_the_Empfehlungen()
    {
        // Left out: F.3.8, the Bereitstellungsraum, which is listed under Führung.
        var expected = Enumerable.Range(1, 19).Where(n => n != 8).Select(n => $"F.3.{n}");

        Assert.Equal(expected, SignCatalogue.All.Where(s => s.Category == SignCategory.SanitaetUndBetreuung).Select(s => s.Reference));
    }

    [Fact]
    public void Versorgung_Wasserrettung_and_Sonstige_have_their_general_signs_and_places()
    {
        // Left out: the units and vehicles, and places that are an example of the Polizei, the Bundeswehr or one day.
        Assert.Equal([.. Enumerable.Range(1, 8).Select(n => $"G.{n}"), "G.3.1", "G.3.3", "G.3.4"], References(SignCategory.Versorgung));
        Assert.Equal(["I.4.1", "I.4.2", "I.4.3"], References(SignCategory.Wasserrettung));
        Assert.Equal(["N.2.1", "N.2.2"], References(SignCategory.Sonstige));

        static IEnumerable<string> References(SignCategory category) =>
            SignCatalogue.All.Where(s => s.Category == category).Select(s => s.Reference);
    }

    [Fact]
    public void Bauwerksschaeden_are_complete_and_in_the_order_of_the_Empfehlungen()
    {
        Assert.Equal(
            Enumerable.Range(1, 18).Select(n => $"K.{n}"),
            SignCatalogue.All.Where(s => s.Category == SignCategory.Bauwerksschaeden).Select(s => s.Reference));
    }

    [Fact]
    public void Deichverteidigung_is_complete_and_in_the_order_of_the_Empfehlungen()
    {
        Assert.Equal(
            Enumerable.Range(1, 10).Select(n => $"L.{n}"),
            SignCatalogue.All.Where(s => s.Category == SignCategory.Deichverteidigung).Select(s => s.Reference));
    }

    [Fact]
    public void Vegetationsbrand_is_complete_and_in_the_order_of_the_Empfehlungen()
    {
        Assert.Equal(
            Enumerable.Range(1, 14).Select(n => $"M.{n}"),
            SignCatalogue.All.Where(s => s.Category == SignCategory.Vegetationsbrand).Select(s => s.Reference));
    }

    [Fact]
    public void Every_group_has_a_label()
    {
        Assert.All(Enum.GetValues<SignCategory>(), c => Assert.NotEmpty(SignCatalogue.Label(c)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SignCatalogue.Label((SignCategory)99));
    }
}
