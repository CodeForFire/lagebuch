using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.App.Shared.Controls;

/// <summary>A small sample of a line or an area (#1102), drawn just as the Lagekarte draws it by day.</summary>
public sealed class SketchSwatch : Control
{
    public static readonly StyledProperty<SketchDefinition?> DefinitionProperty =
        AvaloniaProperty.Register<SketchSwatch, SketchDefinition?>(nameof(Definition));

    static SketchSwatch() => AffectsRender<SketchSwatch>(DefinitionProperty);

    public SketchDefinition? Definition
    {
        get => GetValue(DefinitionProperty);
        set => SetValue(DefinitionProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Definition is not { } definition)
        {
            return;
        }

        // The sample's corners as fractions of the control, longitude to the right and latitude down.
        var size = Bounds.Size;
        GeoPoint[] points = definition.IsArea
            ? [new(0.15, 0.08), new(0.15, 0.92), new(0.85, 0.92), new(0.85, 0.08)]
            : [new(0.6, 0.02), new(0.6, 0.98)];
        var drawing = SketchMarks.LayOut(
            SketchLayer.Shapes(definition, points)[0], p => new Point(p.Longitude * size.Width, p.Latitude * size.Height), size);
        using (context.PushClip(new Rect(size)))
        {
            SketchMarks.Draw(context, drawing, size);
            SketchMarks.DrawTexts(context, drawing, MapStyle.Day);
        }
    }
}
