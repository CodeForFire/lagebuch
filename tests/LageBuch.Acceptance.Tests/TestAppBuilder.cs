using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using LageBuch.App.Shared.Theme;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(LageBuch.Acceptance.Tests.TestAppBuilder))]

namespace LageBuch.Acceptance.Tests;

internal static class TestAppBuilder
{
    // UseHeadlessDrawing = false keeps the real Skia text/render backend (bundled via
    // Avalonia.Desktop) so embedded custom fonts can be rasterized. The default headless
    // drawing stub cannot realize embedded glyph typefaces and throws on first text layout.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<LageBuch.App.Shared.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .AfterSetup(_ => UseRenderTheme());

    // RENDER_THEME=light and RENDER_FONTSCALE=1.3 render every screenshot that way.
    private static void UseRenderTheme()
    {
        if (Environment.GetEnvironmentVariable("RENDER_THEME") == "light")
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        }

        if (double.TryParse(Environment.GetEnvironmentVariable("RENDER_FONTSCALE"), NumberStyles.Float, CultureInfo.InvariantCulture, out var scale))
        {
            TypeScale.Apply(Application.Current!, scale);
        }
    }
}
