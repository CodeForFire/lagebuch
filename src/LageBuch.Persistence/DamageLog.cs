using System.Globalization;
using LageBuch.Domain.Time;

namespace LageBuch.Persistence;

/// <summary>
/// Reads the dates and ids of one Einsatzdatei without ever refusing one, and counts what did not
/// read (#1106). A handed-over file is untrusted: one damaged value must cost no more than itself.
/// </summary>
internal sealed class DamageLog
{
    // Outside these years a date is damage, not a record. It would also overflow as soon as an
    // Einsatzzeit is added to it, and that would keep the Einsatz from opening all the same.
    private const int FirstYear = 1900;
    private const int LastYear = 2199;

    private readonly List<Area> _areas = [];
    private readonly Dictionary<string, Guid> _replacedIds = new(StringComparer.Ordinal);
    private bool _losesOriginal;

    /// <summary>The part of the Einsatz the following values belong to, named as the app names it.</summary>
    public Area In(string name)
    {
        var area = new Area(this, name);
        _areas.Add(area);
        return area;
    }

    public LoadDamage ToDamage()
    {
        var lines = _areas.Select(a => a.Line).OfType<string>().ToList();
        return lines.Count == 0 ? LoadDamage.None : new LoadDamage(lines, _losesOriginal);
    }

    internal sealed class Area(DamageLog log, string name)
    {
        private int _times;
        private int _ids;
        private int _unplaced;
        private int _contents;

        public string? Line
        {
            get
            {
                var parts = new[]
                {
                    Count(_times, "Zeit unlesbar", "Zeiten unlesbar"),
                    Count(_ids, "Kennung unlesbar", "Kennungen unlesbar"),
                    Count(_unplaced, "Eintrag nicht zuzuordnen", "Einträge nicht zuzuordnen"),
                    Count(_contents, "Dateiinhalt nicht zuzuordnen", "Dateiinhalte nicht zuzuordnen"),
                }.OfType<string>().ToList();
                return parts.Count == 0 ? null : $"{name}: {string.Join(", ", parts)}";
            }
        }

        /// <summary>The stored time, or <see cref="UnreadableTime.Value"/>.</summary>
        public DateTimeOffset Date(string? stored)
        {
            if (TryParse(stored, out var time))
            {
                if (time.Year is >= FirstYear and <= LastYear)
                {
                    return time;
                }

                if (UnreadableTime.IsUnreadable(time))
                {
                    // Written by an earlier save of a damaged file: still worth saying, but there
                    // is no original left to lose.
                    _times++;
                    return UnreadableTime.Value;
                }
            }

            _times++;
            log._losesOriginal = true;
            return UnreadableTime.Value;
        }

        /// <summary>Null only where the file says so: "no time" and "a time nobody can read" differ.</summary>
        public DateTimeOffset? NullableDate(string? stored) => stored is null ? null : Date(stored);

        /// <summary>As <see cref="Date"/>, for an Aufgabe, where the last moment there is means "no timer".</summary>
        public DateTimeOffset DueDate(string? stored) =>
            TryParse(stored, out var time) && time == DateTimeOffset.MaxValue ? time : Date(stored);

        /// <summary>A row's own id. An unreadable one is replaced, so that the row is kept.</summary>
        public Guid Id(string? stored)
        {
            if (!Guid.TryParse(stored, out _))
            {
                _ids++;
                log._losesOriginal = true;
            }

            return Key(stored);
        }

        /// <summary>
        /// The id under which a row's children find it. The same damaged text gives the same id
        /// within one load, so rows that were damaged alike stay together. Counts nothing.
        /// </summary>
        public Guid Key(string? stored)
        {
            if (Guid.TryParse(stored, out var id))
            {
                return id;
            }

            // SQLite lets any number of rows have no id at all; nothing says they belong together.
            if (stored is null)
            {
                return Guid.NewGuid();
            }

            if (!log._replacedIds.TryGetValue(stored, out var replacement))
            {
                replacement = Guid.NewGuid();
                log._replacedIds.Add(stored, replacement);
            }

            return replacement;
        }

        /// <summary>A link to another row. An unreadable one reads as no link.</summary>
        public Guid? Reference(string? stored)
        {
            if (stored is null)
            {
                return null;
            }

            if (Guid.TryParse(stored, out var id))
            {
                return id;
            }

            _ids++;
            log._losesOriginal = true;
            return null;
        }

        /// <summary>An attachment's id, which is also the name its bytes are stored under.</summary>
        public Guid FileId(string? stored)
        {
            if (!Guid.TryParse(stored, out _))
            {
                _contents++;
                log._losesOriginal = true;
            }

            return Key(stored);
        }

        /// <summary>Counts rows that are left out because nothing they belong to can be found.</summary>
        public void Unplaced(int count)
        {
            if (count > 0)
            {
                _unplaced += count;
                log._losesOriginal = true;
            }
        }

        /// <summary>
        /// Counts rows that nothing shows because what they belong to cannot be found, but that every
        /// save writes back as they are.
        /// </summary>
        public void Hidden(int count) => _unplaced += count;

        private static bool TryParse(string? stored, out DateTimeOffset time) =>
            DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time);

        private static string? Count(int count, string one, string many) => count switch
        {
            0 => null,
            1 => $"1 {one}",
            _ => $"{count.ToString(CultureInfo.InvariantCulture)} {many}",
        };
    }
}
