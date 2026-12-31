namespace LageBuch.Persistence;

/// <summary>
/// What an Einsatzdatei held but could not be read when it was opened (#1106). Counts per area
/// only: a value from the file may be personal data, so none is repeated here.
/// </summary>
/// <param name="Lines">German, one per area: "ETB: 2 Zeiten unlesbar". Empty for a healthy file.</param>
/// <param name="LosesOriginal">
/// Whether the next save would destroy something the file still holds, a damaged value or a row that
/// has no place. False when all that is unreadable was already so when the file was last saved.
/// </param>
public sealed record LoadDamage(IReadOnlyList<string> Lines, bool LosesOriginal)
{
    public static LoadDamage None { get; } = new([], false);

    public bool IsNone => Lines.Count == 0;
}
