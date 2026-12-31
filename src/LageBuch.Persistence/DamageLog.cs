using System.Globalization;
using LageBuch.Domain.Time;

namespace LageBuch.Persistence;

/// <summary>
/// Reads the dates and ids of one Einsatzdatei without ever refusing one, and notes where one did
/// not read (#1106). A handed-over file is untrusted: one damaged value must not hide the rest.
/// </summary>
internal sealed class DamageLog
{
    // A date outside these years overflows as soon as an Einsatzzeit is added to it, and that would
    // keep the Einsatz from opening. It says nothing anyone needs, so it reads as unreadable. But it
    // is not damage: a joined device can send one, and that must not lock a running Einsatz.
    private const int FirstYear = 1900;
    private const int LastYear = 2199;

    private readonly List<string> _damaged = [];

    /// <summary>The names of the areas with something unreadable, in the order they were read.</summary>
    public IReadOnlyList<string> DamagedAreas => _damaged;

    /// <summary>The part of the Einsatz the values read through it belong to, named as the app names it.</summary>
    public Area In(string name) => new(this, name);

    internal sealed class Area(DamageLog log, string name)
    {
        /// <summary>The stored time, or <see cref="UnreadableTime.Value"/>.</summary>
        public DateTimeOffset Date(string? stored) =>
            !TryParse(stored, out var time) ? Damaged(UnreadableTime.Value)
            : time.Year is >= FirstYear and <= LastYear ? time
            : UnreadableTime.Value;

        /// <summary>Null only where the file says so: "no time" and "a time nobody can read" differ.</summary>
        public DateTimeOffset? NullableDate(string? stored) => stored is null ? null : Date(stored);

        /// <summary>
        /// When an Aufgabe is due. Any year will do: a mistyped timer reaches far, the last moment there
        /// is means "no timer", and nothing is added to it.
        /// </summary>
        public DateTimeOffset DueDate(string? stored) =>
            TryParse(stored, out var time) ? time : Damaged(UnreadableTime.Value);

        /// <summary>An id a row cannot do without. An unreadable one is replaced, so that the row is kept.</summary>
        public Guid Id(string? stored) => Guid.TryParse(stored, out var id) ? id : Damaged(Guid.NewGuid());

        /// <summary>A link to another row. An unreadable one reads as no link.</summary>
        public Guid? Reference(string? stored) =>
            stored is null ? null
            : Guid.TryParse(stored, out var id) ? id
            : Damaged<Guid?>(null);

        private static bool TryParse(string? stored, out DateTimeOffset time) =>
            DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time);

        private T Damaged<T>(T standIn)
        {
            if (!log._damaged.Contains(name))
            {
                log._damaged.Add(name);
            }

            return standIn;
        }
    }
}
