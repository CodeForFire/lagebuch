using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;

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

    // RENDER_THEME=light renders every screenshot in the light theme.
    private static void UseRenderTheme()
    {
        if (Environment.GetEnvironmentVariable("RENDER_THEME") == "light")
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        }
    }
}
