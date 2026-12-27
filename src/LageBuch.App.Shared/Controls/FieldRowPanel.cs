using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// A <see cref="StackPanel"/> whose horizontal line breaks: a child that no longer fits starts the
/// next line. Upright it is the plain StackPanel, which hands every child the full width.
/// </summary>
/// <remarks>
/// Written for the Aufgaben docks, whose last fields and buttons lay beyond the edge of a window at
/// its opening width. Not a <see cref="WrapPanel"/>: upright, that keeps each child at its own width,
/// and the phone's form needs its fields to fill the line.
/// </remarks>
public sealed class FieldRowPanel : StackPanel
{
    public static readonly StyledProperty<double> LineSpacingProperty =
        AvaloniaProperty.Register<FieldRowPanel, double>(nameof(LineSpacing));

    static FieldRowPanel() => AffectsMeasure<FieldRowPanel>(LineSpacingProperty);

    /// <summary>The gap between two lines once the row has broken.</summary>
    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(StackPanel);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Orientation == Orientation.Vertical)
        {
            return base.MeasureOverride(availableSize);
        }

        foreach (var child in Children)
        {
            child.Measure(availableSize);
        }

        var lines = Lines(availableSize.Width);
        return lines.Count == 0
            ? default
            : new Size(lines.Max(l => l.Width), lines.Sum(l => l.Height) + (LineSpacing * (lines.Count - 1)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Orientation == Orientation.Vertical)
        {
            return base.ArrangeOverride(finalSize);
        }

        var y = 0.0;
        foreach (var line in Lines(finalSize.Width))
        {
            var x = 0.0;
            foreach (var child in line.Children)
            {
                child.Arrange(new Rect(x, y, child.DesiredSize.Width, line.Height));
                x += child.DesiredSize.Width + Spacing;
            }

            y += line.Height + LineSpacing;
        }

        return finalSize;
    }

    private List<Line> Lines(double width)
    {
        var lines = new List<Line>();
        foreach (var child in Children.Where(c => c.IsVisible))
        {
            var size = child.DesiredSize;

            // Half a pixel of slack: layout rounding must not break a line that was measured to fit.
            if (lines.Count > 0 && lines[^1] is var last && last.Width + Spacing + size.Width <= width + 0.5)
            {
                last.Children.Add(child);
                lines[^1] = last with { Width = last.Width + Spacing + size.Width, Height = Math.Max(last.Height, size.Height) };
            }
            else
            {
                lines.Add(new Line([child], size.Width, size.Height));
            }
        }

        return lines;
    }

    private sealed record Line(List<Control> Children, double Width, double Height);
}
