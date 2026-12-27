namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>
/// A taktisches Zeichen of the app's own set (#1079): what it is called, what it means and how it is
/// drawn. All of it is data, so a sign the Empfehlungen change is replaced in
/// <see cref="SignCatalogue"/> alone.
/// </summary>
/// <param name="Key">
/// What an Einsatz stores. Our own word rather than the number in the Empfehlungen, which a later
/// edition may give to another sign. Never reused for a sign of another meaning.
/// </param>
/// <param name="Name">The name, as the Lagebuchführer reads it.</param>
/// <param name="Meaning">What the name alone does not say; null where it says it all.</param>
/// <param name="Category">The group it is listed under.</param>
/// <param name="Reference">Its number in the Empfehlungen, for whoever checks the drawing.</param>
/// <param name="Parts">The drawing, bottom first.</param>
public sealed record SignDefinition(
    string Key,
    string Name,
    string? Meaning,
    SignCategory Category,
    string Reference,
    IReadOnlyList<SignPart> Parts)
{
    /// <summary>The drawing's width and height in its own units.</summary>
    public const double GridSize = 256;

    /// <summary>Follows a road or points somewhere, so it can be turned and keeps its direction when the map is turned.</summary>
    public bool IsRotatable { get; init; }

    /// <summary>
    /// Vermutung and akute Situation can be put in front of it. Not so for those two themselves:
    /// they are what is put in front.
    /// </summary>
    public bool TakesHints { get; init; } = true;

    /// <summary>Name and meaning in one line, for a screen reader.</summary>
    public string Description => Meaning is null ? Name : $"{Name}: {Meaning}";
}
