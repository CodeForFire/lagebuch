using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>What the Lagekarte says about a drawn line or area after a tap on it.</summary>
public sealed class SketchCard
{
    private readonly MapSketch _sketch;

    public SketchCard(MapSketch sketch)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        _sketch = sketch;
        Definition = SketchCatalogue.Find(sketch.Key);
    }

    public Guid SketchId => _sketch.Id;

    /// <summary>How it is drawn; null when only another release knows it.</summary>
    public SketchDefinition? Definition { get; }

    /// <summary>The name it was drawn under, whatever this release calls it.</summary>
    public string Name => _sketch.Name;

    /// <summary>The Lagebuchführer's own name for it.</summary>
    public string? Label => _sketch.Label;

    public string Title => _sketch.Title;

    public IReadOnlyList<GeoPoint> Points => _sketch.Points;

    /// <summary>What the map draws for it.</summary>
    internal OverlayShape Shape(IReadOnlyList<GeoPoint> points) => SketchLayer.Shape(_sketch.With(null, points, null, null, null));

    /// <summary>The card as it reads once a change that was sent has arrived.</summary>
    internal SketchCard Changed(IReadOnlyList<GeoPoint>? points, bool? isPlanned, bool? isReversed, bool? hasArrows) =>
        new(_sketch.With(null, points, isPlanned, isReversed, hasArrows));

    /// <summary>Planned or expected, and so drawn dashed.</summary>
    public bool IsPlanned => _sketch.IsPlanned;

    public bool IsReversed => _sketch.IsReversed;

    public bool HasArrows => _sketch.HasArrows;

    /// <summary>Whether its strokes stand on one side of the line, which can be the wrong one.</summary>
    public bool HasSides => Definition is { Mark: SketchMark.Ticks };

    /// <summary>Whether it can show the way it is to be walked or driven.</summary>
    public bool TakesArrows => Definition is { Mark: SketchMark.Dots };

    public bool CanTurnArrows => TakesArrows && HasArrows;

    /// <summary>"Die Striche zeigen zur Gefahr · geplant · gezeichnet 30.12. 14:32".</summary>
    public string Detail => string.Join(
        " · ",
        new[]
        {
            Definition is null ? "In dieser Version nicht bekannt" : Definition.Meaning,
            _sketch.IsPlanned ? "geplant" : null,
            $"gezeichnet {Formatting.DayAndTime(_sketch.DrawnAt)}",
        }.OfType<string>());
}
