using Avalonia;
using Avalonia.Controls;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// Lays tiles of one width out in rows, as many side by side as fit, and hands the rows to its items
/// panel. With a <see cref="VirtualizingStackPanel"/> only the rows near the view are built, which a
/// <see cref="WrapPanel"/> cannot do: the picker's 250 signs froze a tablet for 14 seconds.
/// </summary>
/// <remarks>Each item is a row, an <see cref="IReadOnlyList{T}"/> of the <see cref="Tiles"/>.</remarks>
public sealed class TileRows : ItemsControl
{
    public static readonly StyledProperty<IEnumerable<object>?> TilesProperty =
        AvaloniaProperty.Register<TileRows, IEnumerable<object>?>(nameof(Tiles));

    public static readonly StyledProperty<double> TileWidthProperty =
        AvaloniaProperty.Register<TileRows, double>(nameof(TileWidth), defaultValue: 140);

    /// <summary>The gap between two tiles of a row.</summary>
    public static readonly StyledProperty<double> TileSpacingProperty =
        AvaloniaProperty.Register<TileRows, double>(nameof(TileSpacing));

    // None until the first layout says how wide the rows are: a guess would build them twice.
    private int _tilesPerRow;

    public IEnumerable<object>? Tiles
    {
        get => GetValue(TilesProperty);
        set => SetValue(TilesProperty, value);
    }

    public double TileWidth
    {
        get => GetValue(TileWidthProperty);
        set => SetValue(TileWidthProperty, value);
    }

    public double TileSpacing
    {
        get => GetValue(TileSpacingProperty);
        set => SetValue(TileSpacingProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(ItemsControl);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == TilesProperty)
        {
            ShowRows();
        }
        else if (change.Property == TileWidthProperty || change.Property == TileSpacingProperty)
        {
            FitTo(Bounds.Width);
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnSizeChanged(e);
        FitTo(e.NewSize.Width);
    }

    private void FitTo(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var fit = Math.Max(1, (int)((width + TileSpacing) / (TileWidth + TileSpacing)));
        if (fit != _tilesPerRow)
        {
            _tilesPerRow = fit;
            ShowRows();
        }
    }

    private void ShowRows() =>
        ItemsSource = _tilesPerRow == 0 || Tiles is null ? null : Tiles.Chunk(_tilesPerRow).ToList();
}
