using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Theme;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;

namespace LageBuch.Acceptance.Tests;

public class ThemeChoiceTests
{
    // Dark on a light desktop: following the system is a choice, never the default.
    [Fact]
    public void Each_choice_asks_for_its_theme()
    {
        Assert.Equal(ThemeVariant.Dark, ThemeChoice.VariantOf(AppTheme.Dark));
        Assert.Equal(ThemeVariant.Light, ThemeChoice.VariantOf(AppTheme.Light));
        Assert.Equal(ThemeVariant.Default, ThemeChoice.VariantOf(AppTheme.System));
    }

    [AvaloniaFact]
    public void Choosing_HELL_in_Ueber_redraws_the_open_card_at_once()
    {
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        try
        {
            var setting = new ThemeSetting();
            ThemeChoice.Follow(app, setting);
            var vm = new AboutViewModel(new FakeDialogs(), "0.1.0", theme: setting);
            var window = new Window { Content = new AboutView { DataContext = vm }, Width = 640, Height = 900 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var text = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Ein Projekt von CodeForFire");
            var dark = Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color;

            var helmet = window.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "CodeForFireMark");
            var helmetOnDark = helmet.Source;
            Assert.NotNull(helmetOnDark);

            window.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == "ThemeLight").IsChecked = true;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(AppTheme.Light, setting.Theme);
            Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            Assert.NotEqual(dark, Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color);

            // The helmet for a dark ground is white and would vanish on the light card.
            Assert.NotNull(helmet.Source);
            Assert.NotSame(helmetOnDark, helmet.Source);
            window.Close();
        }
        finally
        {
            app.RequestedThemeVariant = before;
        }
    }
}
