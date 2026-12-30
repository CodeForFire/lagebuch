using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain.Map;

namespace LageBuch.AppLogic.Tests;

public class SketchCatalogueTests
{
    [Fact]
    public void The_kinds_are_these_in_this_order()
    {
        Assert.Equal(
            [
                ("rettungsweg", "Rettungsweg / Evakuierungsstrecke", false, SketchMark.Dots, null),
                ("riegelstellung", "Riegelstellung", false, SketchMark.Ticks, null),
                ("brandausbreitung", "Brandausbreitung", false, SketchMark.Ticks, null),
                ("grenze-einsatzabschnitt", "Grenze eines Einsatzabschnittes", false, SketchMark.Text, "EA"),
                ("grenze-untereinsatzabschnitt", "Grenze eines Untereinsatzabschnittes", false, SketchMark.Text, "UEA"),
                ("grenze-einsatzraum-tel", "Grenze des Einsatzraumes einer TEL", false, SketchMark.Text, "TEL"),
                ("ueberschwemmtes-gebiet-flaeche", "Überschwemmtes Gebiet", true, SketchMark.None, null),
                ("gefahrenbereich", "Gefahrenbereich", true, SketchMark.None, null),
                ("kontamination", "Kontamination", true, SketchMark.Hatch, null),
                ("sicherer-bereich", "Sicherer Bereich", true, SketchMark.None, null),
            ],
            SketchCatalogue.All.Select(d => (d.Key, d.Name, d.IsArea, d.Mark, d.LineText)));
    }

    [Fact]
    public void Every_name_and_key_fits_the_domain()
    {
        Assert.Equal(SketchCatalogue.All.Count, SketchCatalogue.All.Select(d => d.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(SketchCatalogue.All, d =>
        {
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", d.Key);
            Assert.InRange(d.Key.Length, 1, MapSketch.MaxKeyLength);
            Assert.InRange(d.Name.Length, 1, MapSketch.MaxNameLength);
        });
    }

    [Fact]
    public void An_area_is_filled_with_its_own_colour_and_a_line_is_not()
    {
        Assert.All(SketchCatalogue.All, d => Assert.Equal(d.IsArea ? 0x40000000 | (d.StrokeArgb & 0x00FFFFFF) : 0u, d.FillArgb));
    }

    [Fact]
    public void A_kind_is_found_by_its_key_only()
    {
        Assert.Equal("Riegelstellung", SketchCatalogue.Find("riegelstellung")?.Name);
        Assert.Null(SketchCatalogue.Find("Riegelstellung"));
    }
}
