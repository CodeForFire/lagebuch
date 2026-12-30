using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LageBuch.App.Shared.Controls;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.App.Shared.Views;

public partial class LagekarteView : UserControl
{
    public LagekarteView() => InitializeComponent();

    private LagekarteViewModel? ViewModel => DataContext as LagekarteViewModel;

    // A choice in a Flyout does not dismiss it (#832); one pick is all the GELÄNDE picker is for.
    // Closed once the click is over, as in ScbaView, so the radio button's binding has written first.
    private void OnTerrainPicked(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => TerrainButton.Flyout?.Hide());

    // LUFTBILD LADEN asks for what the map shows, which only the map control knows.
    private void OnLoadLuftbild(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Overlays.LoadLuftbildCommand is { } load && Map.VisibleBounds() is { } visible && load.CanExecute(visible))
        {
            load.Execute(visible);
        }
    }

    private void OnSketchNameLeft(object? sender, RoutedEventArgs e) => ViewModel?.RenameSketchCommand.Execute(null);

    private void OnMarkerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: LagekarteMarker marker } control
            || ViewModel is not { } vm
            || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var at = e.GetPosition(Map);

        // MapMarkerPanel centres a mark on its spot, so the mark's centre is where it stands.
        var spot = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Map) ?? at;
        if (vm.BeginMarkerDrag(marker, (at.X, at.Y), (spot.X, spot.Y)))
        {
            e.Pointer.Capture(control);
        }

        e.Handled = true;
    }

    private void OnMarkerMoved(object? sender, PointerEventArgs e)
    {
        var at = e.GetPosition(Map);
        if (IsDragged(sender) && ViewModel?.ContinueMarkerDrag((at.X, at.Y), ScreenToGeo) is true)
        {
            e.Handled = true;
        }
    }

    private void OnMarkerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var at = e.GetPosition(Map);
        if (IsDragged(sender) && ViewModel?.EndMarkerDrag((at.X, at.Y), ScreenToGeo) is true)
        {
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    // A captured pointer reports places beside the map too, and nothing may be put there.
    private GeoPoint? ScreenToGeo(double x, double y) =>
        new Rect(Map.Bounds.Size).Contains(new Point(x, y)) ? Map.ScreenToGeo(new Point(x, y)) : null;

    private bool IsDragged(object? sender) =>
        sender is Control { DataContext: LagekarteMarker marker } && ViewModel?.IsDragged(marker) is true;

    // A mark taken off the map has lost its marker by now, and its drag ends as well.
    private void OnMarkerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (IsDragged(sender) || sender is not Control { DataContext: LagekarteMarker })
        {
            ViewModel?.CancelMarkerDrag();
        }
    }

    private void OnSignPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: LagekarteMarker marker } control
            || ViewModel is not { } vm || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var at = e.GetPosition(Map);
        vm.BeginSignDrag(marker, (at.X, at.Y), MapMarkerPanel.GetResolvedOffset(control) ?? new LabelOffset(0, 0));
        e.Pointer.Capture(control);
        e.Handled = true;
    }

    private void OnSignMoved(object? sender, PointerEventArgs e)
    {
        var at = e.GetPosition(Map);
        if (ViewModel?.UpdateSignDrag((at.X, at.Y)) == true)
        {
            e.Handled = true;
        }
    }

    private void OnSignReleased(object? sender, PointerReleasedEventArgs e)
    {
        var at = e.GetPosition(Map);
        if (ViewModel?.EndSignDrag((at.X, at.Y), ScreenToGeo) == true)
        {
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void OnSignCaptureLost(object? sender, PointerCaptureLostEventArgs e) => ViewModel?.CancelSignDrag();
}
