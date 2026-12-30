using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>A line or an area while its points are being tapped; nothing of it is in the Einsatz yet.</summary>
public sealed record SketchDraft(SketchDefinition Definition, IReadOnlyList<GeoPoint> Points)
{
    public bool CanFinish => Points.Count >= MapSketch.MinPoints(Definition.IsArea);

    public bool IsFull => Points.Count >= MapSketch.MaxPoints;

    /// <summary>"Riegelstellung: Punkte antippen (2)".</summary>
    public string Hint => Definition.Name + ": " + Points.Count switch
    {
        0 => "Punkte antippen",
        >= MapSketch.MaxPoints => $"höchstens {MapSketch.MaxPoints} Punkte",
        var count => $"Punkte antippen ({count})",
    };
}
