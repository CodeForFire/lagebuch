using System.Text.Json.Serialization;

namespace LageBuch.AppLogic.Services;

/// <summary>The choices under DARSTELLUNG in ÜBER.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AppTheme>))]
public enum AppTheme
{
    /// <summary>DUNKEL, the default.</summary>
    Dark,

    /// <summary>HELL, for daylight.</summary>
    Light,

    /// <summary>WIE SYSTEM: whatever the device is set to.</summary>
    System,
}

/// <summary>
/// DARSTELLUNG in ÜBER. It belongs to this device, not to an Einsatz, and is kept the way
/// <see cref="AlarmMute"/> is: a small JSON file beside <c>recent.json</c>, never in the incident
/// file and never on the wire. A missing, corrupt or unreadable file reads as dark.
/// </summary>
public sealed class ThemeSetting
{
    private readonly JsonFileStore<AppTheme>? _file;

    /// <param name="path">The file to keep the choice in, or <see langword="null"/> to keep it in
    /// memory only, for a host without app storage.</param>
    public ThemeSetting(string? path = null)
    {
        if (path is not null)
        {
            _file = new JsonFileStore<AppTheme>(path);
            Theme = Read(_file);
        }
    }

    /// <summary>The chosen theme.</summary>
    public AppTheme Theme { get; private set; }

    // Read while the app starts, which a colour choice must not prevent: the user sees the dark theme
    // and can choose again, and a write that fails is reported there.
    private static AppTheme Read(JsonFileStore<AppTheme> file)
    {
        try
        {
            return file.TryRead(out var theme) && Enum.IsDefined(theme) ? theme : AppTheme.Dark;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return AppTheme.Dark;
        }
    }

    /// <summary>Raised after <see cref="Theme"/> changed, so the app can redraw in it.</summary>
    public event EventHandler? Changed;

    /// <summary>Sets the theme and keeps it for the next start.</summary>
    /// <exception cref="IOException">The file could not be written; the choice keeps its value.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be written; the choice keeps its value.</exception>
    public void Set(AppTheme theme)
    {
        if (theme == Theme)
        {
            return;
        }

        _file?.Write(theme);
        Theme = theme;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
