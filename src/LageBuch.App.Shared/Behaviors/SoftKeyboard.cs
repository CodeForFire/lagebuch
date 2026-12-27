using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace LageBuch.App.Shared.Behaviors;

/// <summary>
/// Keeps the soft keyboard out of the way on a touch device, i.e. below the <c>touch</c> class
/// <c>MainView</c> carries. Android opens the keyboard for whatever text field takes focus, so
/// there the app never focuses one by itself: the keyboard opens when the user taps a field.
/// With <see cref="ClosesOnTapProperty"/> a tap beside the field closes it again; without that,
/// a tap on anything that takes no focus itself leaves the field focused and the keyboard open.
/// </summary>
public static class SoftKeyboard
{
    /// <summary>Set on the app's root: a tap outside a text field gives up the field's focus.</summary>
    public static readonly AttachedProperty<bool> ClosesOnTapProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("ClosesOnTap", typeof(SoftKeyboard));

    static SoftKeyboard()
    {
        ClosesOnTapProperty.Changed.AddClassHandler<Control>((root, e) =>
        {
            root.RemoveHandler(InputElement.TappedEvent, OnTapped);
            if (e.NewValue is true)
            {
                root.AddHandler(InputElement.TappedEvent, OnTapped, RoutingStrategies.Bubble, handledEventsToo: true);
            }
        });
    }

    public static void SetClosesOnTap(Control target, bool value)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.SetValue(ClosesOnTapProperty, value);
    }

    public static bool GetClosesOnTap(Control target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.GetValue(ClosesOnTapProperty);
    }

    /// <summary>
    /// Focuses <paramref name="target"/> on the app's own initiative, unless that would open the
    /// soft keyboard. Returns whether it was allowed to.
    /// </summary>
    internal static bool TryFocus(InputElement target, NavigationMethod method = NavigationMethod.Unspecified)
    {
        if (IsTextInput(target) && IsOnTouchDevice(target))
        {
            return false;
        }

        target.Focus(method);
        return true;
    }

    /// <summary>On a touch device, takes focus off a text field, which closes the keyboard.</summary>
    internal static void Close(Visual within)
    {
        if (IsOnTouchDevice(within) && TopLevel.GetTopLevel(within)?.FocusManager is { } focusManager
            && focusManager.GetFocusedElement() is Visual focused && IsInTextInput(focused))
        {
            focusManager.Focus(null);
        }
    }

    private static void OnTapped(object? sender, TappedEventArgs e)
    {
        // A tap in a drop-down bubbles here too, though its list is not inside the root: picking a
        // suggestion is part of filling the field.
        if (sender is Control root && e.Source is Visual source && root.IsVisualAncestorOf(source) && !IsInTextInput(source))
        {
            Close(root);
        }
    }

    internal static bool IsOnTouchDevice(Visual visual) =>
        visual.GetSelfAndVisualAncestors().OfType<StyledElement>().Any(e => e.Classes.Contains("touch"));

    private static bool IsInTextInput(Visual visual) =>
        visual.GetSelfAndVisualAncestors().Any(IsTextInput);

    private static bool IsTextInput(Visual visual) =>
        visual is TextBox or AutoCompleteBox or NumericUpDown or ComboBox { IsEditable: true };
}
