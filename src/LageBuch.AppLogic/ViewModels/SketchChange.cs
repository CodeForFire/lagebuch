using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>What was changed on a line or an area; null leaves a value as it is.</summary>
internal sealed record SketchChange(
    Guid SketchId, IReadOnlyList<GeoPoint>? Points = null, bool? IsPlanned = null, bool? IsReversed = null, bool? HasArrows = null)
{
    public MapSketch On(MapSketch sketch) => sketch.With(null, Points, IsPlanned, IsReversed, HasArrows);
}
