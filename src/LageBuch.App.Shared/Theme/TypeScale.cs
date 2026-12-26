using System.Globalization;
using Avalonia;

namespace LageBuch.App.Shared.Theme;

/// <summary>
/// Scales the type ramp of <c>Theme/Brand/Scale.axaml</c> by the device's font size. The scaled
/// sizes go into the application's own resources, which every <c>DynamicResource</c> finds before
/// the theme's.
/// </summary>
public static class TypeScale
{
    /// <summary>No step gets smaller than this, however small the device's font size is.</summary>
    public const double Smallest = 11;

    /// <summary>The resource that holds the scale itself, for layouts that depend on it.</summary>
    public const string ScaleKey = "FontScale";

    /// <summary>Every step of the ramp.</summary>
    public static IReadOnlyList<string> Keys { get; } =
    [
        "FontSizeTiny",
        "FontSizeSmall",
        "FontSizeLabel",
        "FontSizeBody",
        "FontSizeLine",
        "FontSizeSubtitle",
        "FontSizeHeading",
        "FontSizeLarge",
        "FontSizeDisplay",
        "FontSizeMetric",
        "FontSizeHero",
        "FontSizeGiant",
    ];

    /// <summary>
    /// Shows the ramp at <paramref name="scale"/> times the brand's sizes. A second call replaces
    /// the first: Android recreates the Activity, not the application, when the font size changes.
    /// </summary>
    public static void Apply(Application app, double scale)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Resources[ScaleKey] = scale;
        foreach (var key in Keys)
        {
            app.Resources.Remove(key);
            if (!app.TryGetResource(key, null, out var size))
            {
                throw new InvalidOperationException($"The theme has no {key}.");
            }

            app.Resources[key] = Math.Max(Smallest, Convert.ToDouble(size, CultureInfo.InvariantCulture) * scale);
        }
    }
}
