namespace LageBuch.AppLogic.Services.Map.Sketches;

/// <summary>What sets a line or an area apart from a plain one of its colour.</summary>
public enum SketchMark
{
    None,

    /// <summary>Dots along the line, as on a Rettungsweg.</summary>
    Dots,

    /// <summary>Short strokes on one side of the line, towards the danger or the way it spreads.</summary>
    Ticks,

    /// <summary>A short text in a gap of the line, as in a border.</summary>
    Text,

    /// <summary>Slanted lines across the area.</summary>
    Hatch,
}
