namespace LageBuch.Domain.Time;

/// <summary>
/// Stands for a time a damaged Einsatzdatei no longer gives (#1106). The record it belongs to is
/// kept, and <see cref="Formatting"/> prints the marker as <see cref="Label"/>.
/// <para>
/// A reserved value rather than null, because null already says something else: a Trupp without an
/// <c>ExitTime</c> is still inside, an Aufgabe without a <c>CompletedAt</c> is open. As an ordinary
/// timestamp it also survives saving and syncing without a change to the schema or the protocol.
/// </para>
/// </summary>
public static class UnreadableTime
{
    public const string Label = "Zeit unlesbar";

    /// <summary>No Einsatz is documented in the year 1, so the marker cannot be mistaken for a time.</summary>
    public static readonly DateTimeOffset Value = DateTimeOffset.MinValue;

    public static bool IsUnreadable(DateTimeOffset time) => time == Value;
}
