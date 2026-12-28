using LageBuch.Domain;
using LageBuch.Domain.Map;
using LageBuch.Domain.Time;

namespace LageBuch.Documents.Tests;

public class HoseLinesSectionTests
{
    private static readonly DateTimeOffset Started = new(2026, 12, 28, 16, 20, 0, TimeSpan.FromHours(1));

    [Fact]
    public void A_Schlauchstrecke_prints_its_figures_and_its_stations_in_order()
    {
        var text = PdfText.Of(WithHoseLine(), Started, IncidentPdfSections.HoseLines);

        PdfText.AssertInOrder(
            text,
            "Schlauchstrecken",
            "Strecke Nord",
            "1.635 m · +12,5 m · 1 Verstärkerpumpe",
            "Importiert 28.12.2026 16:20, Muster",
            "Nr. Station Entfernung Höhe",
            "1 Wasserentnahme 0 m 521,0 m",
            "2 Verstärkerpumpe 2 449 m —",
            "3 Wasserabgabe 1.635 m 533,5 m");
    }

    [Fact]
    public void Without_a_Schlauchstrecke_the_section_is_left_out() =>
        Assert.DoesNotContain("Schlauchstrecken", PdfText.Of(Start(), Started, IncidentPdfSections.All), StringComparison.Ordinal);

    [Fact]
    public void A_deselected_section_does_not_print() =>
        Assert.DoesNotContain("Schlauchstrecken", PdfText.Of(WithHoseLine(), Started, IncidentPdfSections.Etb), StringComparison.Ordinal);

    private static Incident Start() => Incident.Start(new FixedClock(Started), new SessionOperator("Muster"), "Brand");

    private static Incident WithHoseLine()
    {
        var incident = Start();
        var line = HoseLine.Create(
            1635,
            12.5,
            [new(HoseLineStationKind.Intake, "Wasserentnahme", 0, 521), new(HoseLineStationKind.Pump, "Verstärkerpumpe 2", 449, null), new(HoseLineStationKind.Outlet, "Wasserabgabe", 1635, 533.5)]);
        incident.AddMapOverlay(
            new FixedClock(Started), new SessionOperator("Muster"), Guid.NewGuid(), Guid.NewGuid(), "strecke.gpx", "application/gpx+xml", 10, new MapOverlaySummary("Strecke Nord", 1, null, null, HoseLine: line));
        return incident;
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; } = now;
    }
}
