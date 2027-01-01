using System.Globalization;
using LageBuch.Domain.Map;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Domain;

public static class Formatting
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>The de-DE number format, for an input that takes a decimal the way the user types
    /// it ("20,9"), whatever culture the device runs in (#410).</summary>
    public static NumberFormatInfo NumberFormat => De.NumberFormat;

    /// <summary>A whole number the way the user reads it (de-DE grouping).</summary>
    public static string Number(int value) => value.ToString("N0", De);

    /// <summary>A whole number without grouping, "1600", as a map marker labels it.</summary>
    // Stryker disable once String : an int's empty format is "G", so "" prints the same digits
    public static string UngroupedNumber(int value) => value.ToString("0", De);

    /// <summary>A height or length in whole metres, without grouping: "554 m", as a map labels it.</summary>
    public static string Metres(double value) => Math.Round(value).ToString(De) + " m";

    /// <summary>A distance as it is said: "515 m" below a kilometre, "1,4 km" from one on.</summary>
    public static string Distance(double metres) =>
        metres < 999.5 ? Metres(metres) : (metres / 1000).ToString("0.0", De) + " km";

    /// <summary>A height above NHN to a tenth of a metre: "554,6 m".</summary>
    public static string Height(double value) => value.ToString("0.0", De) + " m";

    /// <summary>An air temperature to a tenth of a degree: "0,3 °C".</summary>
    public static string Celsius(double value) => value.ToString("0.0", De) + " °C";

    /// <summary>A wind speed in whole kilometres per hour: "16 km/h". A tenth is noise at a station.</summary>
    public static string Speed(double kmh) => Math.Round(kmh).ToString(De) + " km/h";

    /// <summary>A distance given in metres, shown in kilometres to a tenth: "4,6 km".</summary>
    public static string Kilometres(double metres) => (metres / 1000).ToString("0.0", De) + " km";

    /// <summary>Precipitation to a tenth of a millimetre: "1,2 mm".</summary>
    public static string Millimetres(double value) => value.ToString("0.0", De) + " mm";

    /// <summary>Day and clock time without the year, "05.11. 23:00", for something that ends within days.</summary>
    public static string DayAndTime(DateTimeOffset t) => Time(t, "dd.MM. HH:mm");

    /// <summary>A height difference in whole metres, signed: "+15 m", "−5 m", "±0 m".</summary>
    public static string HeightDifference(double metres)
    {
        var rounded = Math.Round(metres);
        return rounded switch
        {
            > 0 => "+" + rounded.ToString(De) + " m",
            < 0 => "−" + (-rounded).ToString(De) + " m",
            _ => "±0 m",
        };
    }

    /// <summary>A length in whole metres with grouping, "1.635 m", as FwAssist shows a Schlauchstrecke's.</summary>
    public static string GroupedMetres(double metres) => Math.Round(metres).ToString("N0", De) + " m";

    /// <summary>A height difference to a tenth of a metre, signed: "+12,5 m", "−3,0 m", "±0 m".</summary>
    public static string PreciseHeightDifference(double metres)
    {
        var tenths = Math.Round(metres * 10);
        var amount = (Math.Abs(tenths) / 10).ToString("0.0", De);
        return tenths switch
        {
            > 0 => $"+{amount} m",
            < 0 => $"−{amount} m",
            _ => "±0 m",
        };
    }

    /// <summary>
    /// A Schlauchstrecke in one line, "1.635 m · +12,5 m · 3 Verstärkerpumpen", its parts joined by
    /// <paramref name="separator"/>. What the recording lacks is left out.
    /// </summary>
    public static string HoseLineFigures(HoseLine line, string separator)
    {
        ArgumentNullException.ThrowIfNull(line);
        var parts = new List<string> { GroupedMetres(line.LengthMetres) };
        if (line.HeightDifferenceMetres is { } difference)
        {
            parts.Add(PreciseHeightDifference(difference));
        }

        if (line.PumpCount is > 0 and var pumps)
        {
            parts.Add(pumps == 1 ? "1 Verstärkerpumpe" : $"{Number(pumps)} Verstärkerpumpen");
        }

        return string.Join(separator, parts);
    }

    /// <summary>
    /// A position as decimal degrees, five places (about a metre), hemisphere as a letter:
    /// "48,17850° N, 11,25550° O". O, not E: it is read out in German.
    /// </summary>
    public static string Coordinates(GeoPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        var lat = Math.Abs(point.Latitude).ToString("0.00000", De);
        var lon = Math.Abs(point.Longitude).ToString("0.00000", De);
        return $"{lat}° {(point.Latitude < 0 ? "S" : "N")}, {lon}° {(point.Longitude < 0 ? "W" : "O")}";
    }

    /// <summary>A gas reading the way the meter shows it: "20,9 Vol-%", "120 ppm" (#410). At most
    /// two decimals and no grouping, so a CO value reads exactly as it did when it was an integer.
    /// </summary>
    public static string Measurement(decimal value, string unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        var number = value.ToString("0.##", De);
        return unit.Length == 0 ? number : $"{number} {unit}";
    }

    public static string Timestamp(DateTimeOffset t) => Time(t, "dd.MM.yyyy HH:mm");

    /// <summary>A calendar day alone, "27.10.2026", for something dated rather than timed.</summary>
    public static string Date(DateTimeOffset t) => Time(t, "dd.MM.yyyy");

    /// <summary>Clock time alone, for series read within one Einsatz (a CO-Messreihe), where the
    /// date is the same on every line and only the minute carries information.</summary>
    public static string TimeOfDay(DateTimeOffset t) => Time(t, "HH:mm");

    private static string Time(DateTimeOffset t, string format) =>
        UnreadableTime.IsUnreadable(t) ? UnreadableTime.Label : t.ToString(format, De);

    public static string State(IncidentState state) => state switch
    {
        IncidentState.Open => "Offen",
        IncidentState.Closed => "Abgeschlossen",
        _ => state.ToString(),
    };

    /// <summary>Upper case for a header label built from configured text ("ILS", "Kreisleitstelle").</summary>
    public static string Upper(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.ToUpper(De);
    }

    /// <summary>
    /// How far this device's clock is off the host's, for a joined device's footer.
    /// <paramref name="hostAhead"/> is the host's time minus this device's, so positive means this
    /// device's clock is slow ("geht nach"). Seconds under a minute, whole minutes above.
    /// </summary>
    public static string ClockSkew(TimeSpan hostAhead)
    {
        var size = hostAhead.Duration();
        var amount = size < TimeSpan.FromMinutes(1)
            ? string.Create(De, $"{(int)size.TotalSeconds} s")
            : string.Create(De, $"{(long)Math.Round(size.TotalMinutes, MidpointRounding.AwayFromZero)} min");
        return $"Geräteuhr geht {amount} {(hostAhead > TimeSpan.Zero ? "nach" : "vor")}";
    }

    public static string OrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    /// <summary>
    /// What the edit at <paramref name="index"/> replaced: "„Lage“", or, when it changed Von or
    /// An, "Von Florian 1/44 an ELW 1, „Lage“". Shared by the Verlauf and the PDF so the two never
    /// tell a rewrite differently.
    /// </summary>
    public static string EtbPriorVersion(Etb.EtbEntry entry, int index)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var edit = entry.Edits[index];
        var parties = entry.EditChangedParties(index)
            ? $"Von {OrDash(edit.PreviousFrom)} an {OrDash(edit.PreviousTo)}, "
            : string.Empty;
        return $"{parties}„{edit.PreviousText}“";
    }

    // "Straße Hausnr., Ortsteil, PLZ Ort" with blank parts dropped, in the order of a German
    // postal address; null when nothing is set. Shared by the workspace header and the PDF
    // header so the two never render the address differently.
    public static string? Address(
        string? street, string? district, string? houseNumber = null, string? postalCode = null, string? place = null)
    {
        var joined = Join(", ", Join(" ", street, houseNumber), district, Join(" ", postalCode, place));
        return joined.Length == 0 ? null : joined;
    }

    public static string? Address(Incident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        return Address(incident.Street, incident.District, incident.HouseNumber, incident.PostalCode, incident.Place);
    }

    /// <summary>
    /// The address as a Lagemeldung names the Einsatzstelle: street and house number, without
    /// Ortsteil, PLZ or Ort, which the Leitstelle already has. Without a street, the rest of the
    /// address; null when there is none.
    /// </summary>
    public static string? StreetAddress(Incident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        return string.IsNullOrWhiteSpace(incident.Street)
            ? Address(incident)
            : Address(incident.Street, null, incident.HouseNumber);
    }

    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.OfType<string>().Select(s => s.Trim()).Where(s => s.Length > 0));

    public static string Level(TaskImportance importance) => importance switch
    {
        TaskImportance.High => "Hoch",
        TaskImportance.Medium => "Mittel",
        _ => "Niedrig",
    };

    public static string Level(TaskUrgency urgency) => urgency switch
    {
        TaskUrgency.High => "Hoch",
        TaskUrgency.Medium => "Mittel",
        _ => "Niedrig",
    };
}
