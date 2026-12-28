using System.Globalization;
using LageBuch.Domain;
using LageBuch.Domain.Map;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace LageBuch.Documents.Sections;

/// <summary>The Schlauchstrecken imported onto the Lagekarte: each one's length, height difference and stations.</summary>
public static class HoseLinesSection
{
    private static readonly string[] HeaderTitles = ["Nr.", "Station", "Entfernung", "Höhe"];

    /// <summary>Whether there is a Schlauchstrecke to print; without one the section is left out.</summary>
    public static bool HasContent(Incident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        return incident.MapOverlays.Any(o => o.HoseLine is not null);
    }

    public static void Compose(IContainer container, Incident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        container.Column(column =>
        {
            column.Spacing(4);
            column.Item().Text("Schlauchstrecken").FontSize(14).SemiBold().FontColor(Colors.Blue.Darken1);
            foreach (var overlay in incident.MapOverlays)
            {
                if (overlay.HoseLine is { } line)
                {
                    column.Item().Element(c => ComposeLine(c, overlay, line));
                }
            }
        });
    }

    private static void ComposeLine(IContainer container, MapOverlay overlay, HoseLine line) =>
        container.PaddingBottom(6).Column(column =>
        {
            column.Spacing(2);
            column.Item().Text(overlay.Name).SemiBold();
            column.Item().Text(Formatting.HoseLineFigures(line, " · "));
            column.Item().Text($"Importiert {Formatting.Timestamp(overlay.ImportedAt)}, {Formatting.OrDash(overlay.ImportedBy)}")
                .FontColor(Colors.Grey.Darken1);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(28); // Nr.
                    columns.RelativeColumn(); // Station
                    columns.ConstantColumn(80); // Entfernung
                    columns.ConstantColumn(80); // Höhe
                });

                table.Header(header =>
                {
                    foreach (var title in HeaderTitles)
                    {
                        header.Cell().Element(Cells.Header).Text(title).SemiBold();
                    }
                });

                for (var i = 0; i < line.Stations.Count; i++)
                {
                    var station = line.Stations[i];
                    table.Cell().Element(Cells.Body).Text((i + 1).ToString(CultureInfo.InvariantCulture));
                    table.Cell().Element(Cells.Body).Text(station.Name);
                    table.Cell().Element(Cells.Body).Text(Formatting.GroupedMetres(station.DistanceMetres));
                    table.Cell().Element(Cells.Body).Text(station.HeightMetres is { } height ? Formatting.Height(height) : "—");
                }
            });
        });
}
