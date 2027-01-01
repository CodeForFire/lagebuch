using System.Globalization;
using System.Text.Json;
using LageBuch.Domain.Time;

namespace LageBuch.Persistence;

/// <summary>
/// Reads the dates, ids and JSON of one Einsatzdatei without ever refusing one, and notes where one
/// did not read (#1106, #1110). A handed-over file is untrusted: one damaged value must not hide the rest.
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

        /// <summary>
        /// The entries of a stored JSON object. One that does not read is left out, and a text that is no
        /// JSON object has none. Null, in the column or as JSON, says there are none and is not damage.
        /// </summary>
        public Dictionary<string, T?> Entries<T>(string? json)
        {
            var entries = new Dictionary<string, T?>(StringComparer.Ordinal);
            foreach (var (key, stored) in Object(json))
            {
                try
                {
                    entries[key] = stored.Deserialize<T>();
                }
                catch (JsonException)
                {
                    Damaged(key);
                }
            }

            return entries;
        }

        /// <summary><see cref="Entries{T}"/> keyed by floor. Left out too: a key that is no number, a value it cannot have.</summary>
        public Dictionary<int, T?> EntriesByFloor<T>(string? json, Func<T?, bool>? isPossible = null)
        {
            var entries = new Dictionary<int, T?>();
            foreach (var (key, value) in Entries<T>(json))
            {
                if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var floor)
                    && isPossible?.Invoke(value) != false)
                {
                    entries[floor] = value;
                }
                else
                {
                    Damaged(key);
                }
            }

            return entries;
        }

        private Dictionary<string, JsonElement> Object(string? json)
        {
            try
            {
                return json is null ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [];
            }
            catch (JsonException)
            {
                return Damaged<Dictionary<string, JsonElement>>([]);
            }
        }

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
