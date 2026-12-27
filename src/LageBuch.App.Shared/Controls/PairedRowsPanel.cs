using Avalonia;
using Avalonia.Controls;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// Stacks its children as full-width rows, or, with <see cref="IsPaired"/>, puts two of them side by
/// side wherever both keep <see cref="MinItemWidth"/>. A row left alone takes the full width.
/// </summary>
/// <remarks>
/// Written for the incident header on a tablet, where every Meldung that falls due took another 58px
/// from the module below. The order stays: left to right, then down.
/// </remarks>
public sealed class PairedRowsPanel : Panel
{
    public static readonly StyledProperty<bool> IsPairedProperty =
        AvaloniaProperty.Register<PairedRowsPanel, bool>(nameof(IsPaired));

    public static readonly StyledProperty<double> MinItemWidthProperty =
        AvaloniaProperty.Register<PairedRowsPanel, double>(nameof(MinItemWidth));

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<PairedRowsPanel, double>(nameof(Spacing));

    static PairedRowsPanel()
    {
        AffectsMeasure<PairedRowsPanel>(IsPairedProperty, MinItemWidthProperty, SpacingProperty);
    }

    public bool IsPaired
    {
        get => GetValue(IsPairedProperty);
        set => SetValue(IsPairedProperty, value);
    }

    /// <summary>What each of two rows on one line must at least get.</summary>
    public double MinItemWidth
    {
        get => GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    /// <summary>The gap between two rows, across and down.</summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        foreach (var line in Lines(availableSize.Width))
        {
            var itemWidth = ItemWidth(line, availableSize.Width);
            foreach (var child in line)
            {
                child.Measure(new Size(itemWidth, double.PositiveInfinity));
            }

            width = Math.Max(width, line.Sum(c => c.DesiredSize.Width) + (Spacing * (line.Length - 1)));
            height += line.Max(c => c.DesiredSize.Height) + (height > 0 ? Spacing : 0);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (var line in Lines(finalSize.Width))
        {
            var itemWidth = ItemWidth(line, finalSize.Width);
            var lineHeight = line.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < line.Length; i++)
            {
                line[i].Arrange(new Rect(i * (itemWidth + Spacing), y, itemWidth, lineHeight));
            }

            y += lineHeight + Spacing;
        }

        return finalSize;
    }

    private double ItemWidth(Control[] line, double width) => (width - (Spacing * (line.Length - 1))) / line.Length;

    private IEnumerable<Control[]> Lines(double width)
    {
        var fitsTwo = IsPaired && width >= (2 * MinItemWidth) + Spacing;
        return Children.Where(c => c.IsVisible).Chunk(fitsTwo ? 2 : 1);
    }
}
