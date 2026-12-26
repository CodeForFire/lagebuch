using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Views;

namespace LageBuch.Acceptance.Tests;

// The command bar's brand mark used to be a placeholder letter "L" in a colored tile.
// It now shows the app's own icon, so the in-app mark matches the one in the taskbar or dock.
public class MainWindowBrandBadgeTests
{
    [AvaloniaFact]
    public void Title_bar_shows_the_app_icon()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
        Assert.DoesNotContain("L", texts);

        var icon = window.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "BrandIcon");
        Assert.IsType<Bitmap>(icon.Source);
        Assert.True(icon.Bounds.Width > 0, "the title bar icon has zero width -- nothing is drawn");
    }
}
