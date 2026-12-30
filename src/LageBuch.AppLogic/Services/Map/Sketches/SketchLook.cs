namespace LageBuch.AppLogic.Services.Map.Sketches;

/// <summary>How one drawn line or area looks, beside the colours of its <see cref="OverlayStyle"/>.</summary>
public sealed record SketchLook(SketchMark Mark, string? LineText, string? Label, bool IsPlanned, bool IsReversed, bool HasArrows);
