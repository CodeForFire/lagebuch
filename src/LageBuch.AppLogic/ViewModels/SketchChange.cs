using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>What was changed on an open card's line or area; null leaves a value as it is.</summary>
internal sealed record SketchChange(
    IReadOnlyList<GeoPoint>? Points = null, bool? IsPlanned = null, bool? IsReversed = null, bool? HasArrows = null)
{
    public MapSketch On(MapSketch sketch) => sketch.With(null, Points, IsPlanned, IsReversed, HasArrows);

    /// <summary>Whether the sketch has it already.</summary>
    public bool IsIn(MapSketch sketch) =>
        (Points is null || Points.SequenceEqual(sketch.Points))
        && (IsPlanned ?? sketch.IsPlanned) == sketch.IsPlanned
        && (IsReversed ?? sketch.IsReversed) == sketch.IsReversed
        && (HasArrows ?? sketch.HasArrows) == sketch.HasArrows;
}
