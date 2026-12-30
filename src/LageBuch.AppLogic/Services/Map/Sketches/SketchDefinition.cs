namespace LageBuch.AppLogic.Services.Map.Sketches;

/// <summary>A kind of line or area that can be drawn on the Lagekarte, its colours as ARGB.</summary>
public sealed record SketchDefinition(
    string Key, string Name, string? Meaning, bool IsArea, uint StrokeArgb, uint FillArgb, SketchMark Mark, string? LineText = null);
