using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic.ViewModels;

namespace LageBuch.Acceptance.Tests;

// #262: the section-selection dialog shown before a PDF export, replacing the previous
// unconditional one-click "render everything" flow. Hosted directly, same idiom as
// TaskDialogRenderTests -- this is the "after" screenshot for the PR (there is no prior UI for
// this brand-new overlay to compare against).
public class PdfExportOptionsRenderTests
{
    [AvaloniaFact]
    public void Dialog_renders_with_all_fourteen_sections_checked_by_default()
    {
        var dialogVm = new PdfExportOptionsViewModel(_ => Task.CompletedTask);

        var view = new PdfExportOptionsView { DataContext = dialogVm };
        var window = new Window { Content = view, Width = 560, Height = 620 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(14, dialogVm.Items.Count);
        Assert.All(dialogVm.Items, i => Assert.True(i.IsSelected));

        var dir = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, "pdf-export-options.png"));
    }

    // The list outgrew the window with its fourteenth section: it scrolls, the buttons stay.
    [AvaloniaTheory]
    [InlineData(1080, 740)] // the desktop window as it opens
    [InlineData(380, 600)] // as small as it gets
    [InlineData(915, 412)] // a phone on its side
    public void The_buttons_stay_on_screen_and_every_section_can_be_reached(double width, double height)
    {
        var view = new PdfExportOptionsView { DataContext = new PdfExportOptionsViewModel(_ => Task.CompletedTask) };
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        foreach (var name in new[] { "ExportButton", "CancelButton" })
        {
            var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            var bottom = Assert.NotNull(button.TranslatePoint(new Point(0, button.Bounds.Height), window)).Y;
            Assert.InRange(bottom, 0, height - 16);
        }

        var last = view.GetVisualDescendants().OfType<CheckBox>().Last();
        last.BringIntoView();
        Dispatcher.UIThread.RunJobs();

        var export = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ExportButton");
        var end = Assert.NotNull(last.TranslatePoint(new Point(0, last.Bounds.Height), window)).Y;
        Assert.InRange(end, 0, Assert.NotNull(export.TranslatePoint(default, window)).Y);
    }
}
