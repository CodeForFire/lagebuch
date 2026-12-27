using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.AppLogic.ViewModels;

namespace LageBuch.Acceptance.Tests;

// Android closes the app on every Back press the app leaves unhandled, and the Atemschutz countdown
// with it. So on a touch device each one has to be handled, whatever is on screen.
public class BackKeyTests
{
    private static ShellHarness OnTouch(ShellHarness shell)
    {
        shell.Window.Classes.Add("touch");
        return shell;
    }

    private static bool PressBack(ShellHarness shell)
    {
        var back = new RoutedEventArgs(TopLevel.BackRequestedEvent);
        shell.Window.RaiseEvent(back);
        Dispatcher.UIThread.RunJobs();
        return back.Handled;
    }

    // What a tap beside a text field does on a touch device, to close the keyboard.
    private static void ClearFocus(ShellHarness shell)
    {
        var focus = shell.Window.FocusManager;
        Assert.NotNull(focus);
        focus.Focus(null);
    }

    [AvaloniaFact]
    public void Back_on_the_Startseite_does_nothing()
    {
        var shell = OnTouch(ShellHarness.ShowHome());

        Assert.True(PressBack(shell));

        Assert.Same(shell.Home, shell.Main.CurrentView);
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void Back_in_an_open_Einsatz_stays_in_the_module()
    {
        var shell = OnTouch(ShellHarness.ShowIncident());
        var workspace = shell.Workspace;

        foreach (var item in workspace.NavItems.ToList())
        {
            workspace.SelectedNavItem = item;
            Dispatcher.UIThread.RunJobs();

            Assert.True(PressBack(shell), $"{item.Header} left Back to Android.");
            Assert.Same(workspace, shell.Main.CurrentView);
            Assert.Same(item, workspace.SelectedNavItem);
            Assert.Null(workspace.PendingConfirm);
        }

        shell.Window.Close();
    }

    [AvaloniaFact]
    public void Back_cancels_the_open_dialog_and_nothing_behind_it()
    {
        var shell = OnTouch(ShellHarness.ShowIncident());
        var workspace = shell.Workspace;
        workspace.Lagekarte.IsFullScreen = true;
        workspace.EditIncidentDataCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(workspace.PendingIncidentDataDialog);

        Assert.True(PressBack(shell));
        Assert.Null(workspace.PendingIncidentDataDialog);
        Assert.True(workspace.IsMapFullScreen);

        Assert.True(PressBack(shell));
        Assert.False(workspace.IsMapFullScreen);
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void Back_cancels_a_dialog_that_does_not_hold_the_focus()
    {
        var shell = OnTouch(ShellHarness.ShowHome());
        shell.Main.ShowAboutCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        ClearFocus(shell);

        // No RunJobs in between: the overlay would take the focus back.
        shell.Window.RaiseEvent(new RoutedEventArgs(TopLevel.BackRequestedEvent));

        Assert.Null(shell.Main.PendingAbout);
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void Back_cancels_an_edit_in_the_list_that_does_not_hold_the_focus()
    {
        var shell = OnTouch(ShellHarness.ShowIncident());
        var workspace = shell.Workspace;
        workspace.SelectedNavItem = workspace.NavItems.Single(item => item.Header == "ETB");
        workspace.Etb.NewText = "Lagemeldung übermittelt";
        workspace.Etb.AddEntryCommand.Execute(null);
        workspace.Etb.Entries.Single(entry => entry.Text == "Lagemeldung übermittelt").BeginEditCommand.Execute(null);
        workspace.EditIncidentDataCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(workspace.Etb.IsEditing);

        // The dialog lies above the edit, so it goes first.
        Assert.True(PressBack(shell));
        Assert.Null(workspace.PendingIncidentDataDialog);
        Assert.True(workspace.Etb.IsEditing);

        ClearFocus(shell);
        Assert.True(PressBack(shell));
        Assert.False(workspace.Etb.IsEditing);
        Assert.Contains(workspace.Etb.Entries, entry => entry.Text == "Lagemeldung übermittelt");
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void Back_closes_an_open_drop_down()
    {
        var shell = OnTouch(ShellHarness.ShowIncident());
        ComboBox? picker = null;
        foreach (var item in shell.Workspace.NavItems.ToList())
        {
            shell.Workspace.SelectedNavItem = item;
            Dispatcher.UIThread.RunJobs();
            picker = shell.Window.GetVisualDescendants().OfType<ComboBox>()
                .FirstOrDefault(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled);
            if (picker is not null)
            {
                break;
            }
        }

        Assert.NotNull(picker);
        picker.Focus();
        picker.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(PressBack(shell));

        Assert.False(picker.IsDropDownOpen);
        shell.Window.Close();
    }

    // Leaving the Stammdaten underneath an open menu would undo the wrong thing.
    [AvaloniaFact]
    public void Back_closes_the_open_overflow_menu_before_it_leaves_the_Stammdaten()
    {
        var shell = OnTouch(ShellHarness.ShowHome());
        shell.Window.Width = 400;
        shell.Main.ShowMasterDataCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var menu = shell.Window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Name == "MoreActionsButton" && b.IsEffectivelyVisible);
        var flyout = menu.Flyout;
        Assert.NotNull(flyout);
        menu.Focus();
        flyout.ShowAt(menu);
        Dispatcher.UIThread.RunJobs();
        Assert.True(flyout.IsOpen);

        Assert.True(PressBack(shell));
        Assert.False(flyout.IsOpen);
        Assert.IsType<MasterDataEditorViewModel>(shell.Main.CurrentView);

        Assert.True(PressBack(shell));
        Assert.Same(shell.Home, shell.Main.CurrentView);
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void Back_in_the_Stammdaten_returns_to_the_Startseite()
    {
        var shell = OnTouch(ShellHarness.ShowHome());
        shell.Main.ShowMasterDataCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<MasterDataEditorViewModel>(shell.Main.CurrentView);

        Assert.True(PressBack(shell));

        Assert.Same(shell.Home, shell.Main.CurrentView);
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void On_the_desktop_the_event_is_left_alone()
    {
        var shell = ShellHarness.ShowHome();
        shell.Main.ShowMasterDataCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(PressBack(shell));

        Assert.IsType<MasterDataEditorViewModel>(shell.Main.CurrentView);
        shell.Window.Close();
    }
}
