using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using LageBuch.AppLogic.ViewModels;

namespace LageBuch.App.Shared.Behaviors;

/// <summary>
/// Android's Back key undoes the topmost thing and never closes the app: Android would otherwise end
/// the Activity, and with it the Atemschutz countdown. An open soft keyboard takes the key before the
/// app sees it.
/// </summary>
/// <remarks>
/// Only on a touch device. Avalonia raises the same event for Alt+Left on the desktop, which has Esc
/// for this.
/// </remarks>
internal static class BackKey
{
    internal static void OnBackRequested(Visual shell, MainWindowViewModel? viewModel, RoutedEventArgs e)
    {
        if (e.Handled || !SoftKeyboard.IsOnTouchDevice(shell))
        {
            return;
        }

        e.Handled = true;
        if (!Escape(shell) && !Overlay.CancelTopmost(shell))
        {
            viewModel?.GoBackCommand.Execute(null);
        }
    }

    // A drop-down or flyout lies above any dialog and closes on Esc by itself, as does a form that
    // is being edited in place.
    private static bool Escape(Visual shell)
    {
        if (TopLevel.GetTopLevel(shell)?.FocusManager?.GetFocusedElement() is not { } focused)
        {
            return false;
        }

        var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
        focused.RaiseEvent(key);
        return key.Handled;
    }
}
