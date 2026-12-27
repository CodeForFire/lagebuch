using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.AppLogic.ViewModels;

namespace LageBuch.Acceptance.Tests;

// On a touch device the soft keyboard opens for whatever text field has focus, so it is open
// exactly when focus is in one: the app may never put focus there by itself, and a tap beside the
// field has to take it away again.
public class SoftKeyboardTests
{
    // The class MainView carries on Android.
    private static ShellHarness ShowIncident(bool touch = true)
    {
        var shell = ShellHarness.ShowIncident();
        shell.Window.Classes.Set("touch", touch);
        return shell;
    }

    private static T Named<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Tap(Window window, Control control)
    {
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void TapRail(Window window, string header) =>
        Tap(window, Named<TabControl>(window, "ModuleTabs").GetVisualDescendants().OfType<TabItem>()
            .Single(t => t.DataContext is WorkspaceNavItemViewModel item && item.Header == header));

    private static bool KeyboardIsOpen(Window window) =>
        window.FocusedElement() is Visual focused
        && focused.GetSelfAndVisualAncestors().Any(v => v is TextBox or AutoCompleteBox or NumericUpDown);

    [AvaloniaFact]
    public void Opening_any_module_leaves_the_keyboard_closed()
    {
        var shell = ShowIncident();

        foreach (var header in shell.Workspace.NavItems.Select(item => item.Header).ToList())
        {
            var tab = Named<TabControl>(shell.Window, "ModuleTabs").GetVisualDescendants().OfType<TabItem>()
                .Single(t => t.DataContext is WorkspaceNavItemViewModel item && item.Header == header);
            tab.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            Tap(shell.Window, tab);

            Assert.False(KeyboardIsOpen(shell.Window), $"{header} opened the keyboard.");
        }
    }

    [AvaloniaFact]
    public void Opening_a_module_on_the_desktop_still_starts_in_its_first_field()
    {
        var shell = ShowIncident(touch: false);

        TapRail(shell.Window, "ETB");

        Assert.True(KeyboardIsOpen(shell.Window));
    }

    [AvaloniaFact]
    public void Opening_a_dialog_leaves_the_keyboard_closed_and_focus_on_the_dialog()
    {
        var shell = ShowIncident();

        shell.Workspace.EditIncidentDataCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(KeyboardIsOpen(shell.Window));
        Assert.NotNull(shell.Window.FocusedElement());
    }

    [AvaloniaFact]
    public void The_join_prompt_leaves_the_keyboard_closed()
    {
        var shell = ShellHarness.ShowHome();
        shell.Window.Classes.Add("touch");

        shell.Main.RequestJoinDeviceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<TextBox>(shell.Window, "HostBox").IsEffectivelyVisible);
        Assert.False(KeyboardIsOpen(shell.Window));
    }

    [AvaloniaFact]
    public void Tapping_a_field_opens_the_keyboard_and_tapping_beside_it_closes_it()
    {
        var shell = ShowIncident();
        TapRail(shell.Window, "ETB");

        Tap(shell.Window, Named<TextBox>(shell.Window, "EtbTextBox"));
        Assert.True(KeyboardIsOpen(shell.Window));

        Tap(shell.Window, Named<TextBlock>(shell.Window, "EinsatznummerValue"));
        Assert.False(KeyboardIsOpen(shell.Window));
    }

    [AvaloniaFact]
    public void On_the_desktop_a_click_beside_the_field_keeps_the_caret_in_it()
    {
        var shell = ShowIncident(touch: false);
        TapRail(shell.Window, "ETB");
        var text = Named<TextBox>(shell.Window, "EtbTextBox");
        Tap(shell.Window, text);

        Tap(shell.Window, Named<TextBlock>(shell.Window, "EinsatznummerValue"));

        shell.Window.AssertFocused(text);
    }

    [AvaloniaFact]
    public void Adding_an_entry_closes_the_keyboard()
    {
        var shell = ShowIncident();
        TapRail(shell.Window, "ETB");
        Tap(shell.Window, Named<TextBox>(shell.Window, "EtbTextBox"));
        shell.Window.Type("Erste Lagemeldung");

        shell.Window.Press(PhysicalKey.Enter);

        Assert.Contains(shell.Workspace.Etb.Entries, e => e.Text == "Erste Lagemeldung");
        Assert.False(KeyboardIsOpen(shell.Window));
    }

    [AvaloniaFact]
    public void A_refused_entry_keeps_the_keyboard_open_where_the_user_was_typing()
    {
        var shell = ShowIncident();
        TapRail(shell.Window, "ETB");
        var from = Named<AutoCompleteBox>(shell.Window, "FromBox");
        Tap(shell.Window, from);
        shell.Window.Type("Florian Testort 40/1");

        shell.Window.Press(PhysicalKey.Enter);

        shell.Window.AssertFocused(from);
    }
}
