using Avalonia;
using Avalonia.Styling;
using LageBuch.AppLogic.Services;

namespace LageBuch.App.Shared.Theme;

/// <summary>What DARSTELLUNG in ÜBER means to Avalonia.</summary>
public static class ThemeChoice
{
    /// <summary>
    /// The theme variant to ask for: <see cref="ThemeVariant.Default"/> follows the device, the
    /// other two hold whatever the device is set to.
    /// </summary>
    public static ThemeVariant VariantOf(AppTheme theme) => theme switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.System => ThemeVariant.Default,
        _ => ThemeVariant.Dark,
    };

    /// <summary>Draws <paramref name="app"/> in the chosen theme, now and after every change.</summary>
    public static void Follow(Application app, ThemeSetting setting)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(setting);
        app.RequestedThemeVariant = VariantOf(setting.Theme);
        setting.Changed += (_, _) => app.RequestedThemeVariant = VariantOf(setting.Theme);
    }
}
