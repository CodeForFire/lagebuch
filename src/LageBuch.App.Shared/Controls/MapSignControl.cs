using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LageBuch.AppLogic.Services.Map.Signs;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// Draws a taktisches Zeichen from its <see cref="SignDefinition"/> (#1079): on the Lagekarte, among
/// the favourites and in the picker. Every line has a white halo and every closed shape a white
/// ground, so the sign reads on the day map, the night map and a Luftbild alike. The colours are the
/// Empfehlungen's, not the theme's: a sign means the same in both.
/// <para>
/// The sign's own middle is always the control's middle, where <see cref="MapMarkerPanel"/> puts the
/// spot: the "?" and "!" in front widen the control on both sides alike. A sign this release cannot
/// draw is shown as a plate with its <see cref="SignName"/>.
/// </para>
/// </summary>
public sealed class MapSignControl : Control
{
    public static readonly StyledProperty<SignDefinition?> DefinitionProperty =
        AvaloniaProperty.Register<MapSignControl, SignDefinition?>(nameof(Definition));

    public static readonly StyledProperty<string?> SignNameProperty =
        AvaloniaProperty.Register<MapSignControl, string?>(nameof(SignName));

    /// <summary>The sign's width and height; a mark in front adds to the width.</summary>
    public static readonly StyledProperty<double> SymbolSizeProperty =
        AvaloniaProperty.Register<MapSignControl, double>(nameof(SymbolSize), defaultValue: 48);

    public static readonly StyledProperty<bool> IsSuspectedProperty =
        AvaloniaProperty.Register<MapSignControl, bool>(nameof(IsSuspected));

    public static readonly StyledProperty<bool> IsAcuteProperty =
        AvaloniaProperty.Register<MapSignControl, bool>(nameof(IsAcute));

    /// <summary>The sign's own turn in degrees clockwise, measured from the map's north.</summary>
    public static readonly StyledProperty<double> RotationProperty =
        AvaloniaProperty.Register<MapSignControl, double>(nameof(Rotation));

    /// <summary>The map's turn. Only a sign that can be turned itself turns with it; the others stay upright.</summary>
    public static readonly StyledProperty<double> MapRotationProperty =
        AvaloniaProperty.Register<MapSignControl, double>(nameof(MapRotation));

    // A mark in front: this much of the sign's height, and this wide.
    private const double HintScale = 0.62;
    private const double HintWidth = 0.34;

    // The white rim around every line, on each side, in the grid's units.
    private const double Halo = 7;

    private const double PlateFontSize = 12;
    private const double PlateMaxWidth = 140;

    private static readonly ImmutableSolidColorBrush Red = new(Color.FromRgb(0xF0, 0x10, 0x10));
    private static readonly ImmutableSolidColorBrush Blue = new(Color.FromRgb(0x1F, 0x55, 0xE6));
    private static readonly ImmutableSolidColorBrush Yellow = new(Color.FromRgb(0xFF, 0xFF, 0x00));
    private static readonly ImmutableSolidColorBrush Green = new(Color.FromRgb(0x18, 0xA0, 0x20));
    private static readonly ImmutableSolidColorBrush Grey = new(Color.FromRgb(0xBE, 0xBE, 0xBE));
    private static readonly IPen PlateOutline = new ImmutablePen(Brushes.Black, 1);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("de-DE");

    // The app's own font: the system's falls back glyph by glyph, and drew one sign with serifs.
    private static readonly Typeface Bold = new(new FontFamily("avares://LageBuch.App.Shared/Assets/Fonts#Barlow"), FontStyle.Normal, FontWeight.SemiBold);

    // The catalogue's paths are few and fixed, so each is parsed once.
    private static readonly ConcurrentDictionary<string, Geometry> Geometries = new(StringComparer.Ordinal);

    static MapSignControl()
    {
        AffectsMeasure<MapSignControl>(DefinitionProperty, SignNameProperty, SymbolSizeProperty, IsSuspectedProperty, IsAcuteProperty);
        AffectsRender<MapSignControl>(
            DefinitionProperty,
            SignNameProperty,
            SymbolSizeProperty,
            IsSuspectedProperty,
            IsAcuteProperty,
            RotationProperty,
            MapRotationProperty);
    }

    public SignDefinition? Definition
    {
        get => GetValue(DefinitionProperty);
        set => SetValue(DefinitionProperty, value);
    }

    public string? SignName
    {
        get => GetValue(SignNameProperty);
        set => SetValue(SignNameProperty, value);
    }

    public double SymbolSize
    {
        get => GetValue(SymbolSizeProperty);
        set => SetValue(SymbolSizeProperty, value);
    }

    public bool IsSuspected
    {
        get => GetValue(IsSuspectedProperty);
        set => SetValue(IsSuspectedProperty, value);
    }

    public bool IsAcute
    {
        get => GetValue(IsAcuteProperty);
        set => SetValue(IsAcuteProperty, value);
    }

    public double Rotation
    {
        get => GetValue(RotationProperty);
        set => SetValue(RotationProperty, value);
    }

    public double MapRotation
    {
        get => GetValue(MapRotationProperty);
        set => SetValue(MapRotationProperty, value);
    }

    private List<SignDefinition> Hints => new[]
    {
        IsSuspected ? SignCatalogue.Find(SignCatalogue.VermutungKey) : null,
        IsAcute ? SignCatalogue.Find(SignCatalogue.AkuteSituationKey) : null,
    }.OfType<SignDefinition>().ToList();

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);

        // The whole square takes the pointer: a finger does not hit a line two pixels wide.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var body = BodySize();
        var middle = new Point(Bounds.Width / 2, Bounds.Height / 2);
        if (Definition is { } sign)
        {
            var turn = sign.IsRotatable ? (Rotation + MapRotation) * Math.PI / 180 : 0;
            Draw(context, sign, SymbolSize, middle, turn);
        }
        else if (Plate() is { } name)
        {
            var plate = new Rect(middle.X - (body.Width / 2), middle.Y - (body.Height / 2), body.Width, body.Height).Deflate(1);
            context.DrawRectangle(Brushes.White, PlateOutline, plate, 3, 3);
            context.DrawText(name, new Point(middle.X - (name.Width / 2), middle.Y - (name.Height / 2)));
        }

        var hints = Hints;
        var width = SymbolSize * HintWidth;
        for (var i = 0; i < hints.Count; i++)
        {
            var x = middle.X - (body.Width / 2) - ((hints.Count - i - 0.5) * width);
            Draw(context, hints[i], SymbolSize * HintScale, new Point(x, middle.Y), 0);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var body = BodySize();
        return new Size(body.Width + (2.0 * Hints.Count * SymbolSize * HintWidth), body.Height);
    }

    private static void Draw(DrawingContext context, SignDefinition sign, double size, Point middle, double radians)
    {
        const double half = SignDefinition.GridSize / 2;
        var place = Matrix.CreateTranslation(-half, -half)
            * Matrix.CreateScale(size / SignDefinition.GridSize, size / SignDefinition.GridSize)
            * Matrix.CreateRotation(radians)
            * Matrix.CreateTranslation(middle.X, middle.Y);
        using (context.PushTransform(place))
        {
            // Every rim first, so that none of them cuts into a line drawn before it.
            foreach (var shape in sign.Parts.OfType<SignShape>())
            {
                var line = shape.Stroke == SignInk.None ? 0 : shape.Thickness;
                context.DrawGeometry(null, Pen(SignInk.White, line + (2 * Halo)), Parsed(shape.Path));
            }

            // A letter beside the shape, such as a person's "B", needs the rim as much as a line does.
            foreach (var text in sign.Parts.OfType<SignText>())
            {
                var letters = Letters(text);
                if (letters.BuildGeometry(Place(text, letters)) is { } outline)
                {
                    context.DrawGeometry(null, Pen(SignInk.White, 2 * Halo), outline);
                }
            }

            foreach (var part in sign.Parts)
            {
                switch (part)
                {
                    case SignShape shape:
                        context.DrawGeometry(
                            Brush(shape.Fill),
                            shape.Stroke == SignInk.None ? null : Pen(shape.Stroke, shape.Thickness),
                            Parsed(shape.Path));
                        break;
                    case SignText text:
                        var letters = Letters(text);
                        context.DrawText(letters, Place(text, letters));
                        break;
                    default:
                        throw new NotSupportedException($"Unknown part {part.GetType().Name}.");
                }
            }
        }
    }

    private static FormattedText Letters(SignText text) =>
        new(text.Text, Culture, FlowDirection.LeftToRight, Bold, text.Size, Brush(text.Ink));

    private static Point Place(SignText text, FormattedText letters) =>
        new(text.CenterX - (letters.Width / 2), text.CenterY - (letters.Height / 2));

    private static Geometry Parsed(string path) => Geometries.GetOrAdd(path, StreamGeometry.Parse);

    private static ImmutablePen Pen(SignInk ink, double thickness) =>
        new(Brush(ink), thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private static IImmutableBrush? Brush(SignInk ink) => ink switch
    {
        SignInk.Black => Brushes.Black,
        SignInk.White => Brushes.White,
        SignInk.Red => Red,
        SignInk.Blue => Blue,
        SignInk.Yellow => Yellow,
        SignInk.Green => Green,
        SignInk.Grey => Grey,
        _ => null,
    };

    private Size BodySize() =>
        Definition is null && Plate() is { } name
            ? new Size(Math.Max(name.Width + 14, SymbolSize), Math.Max(name.Height + 10, SymbolSize / 2))
            : new Size(SymbolSize, SymbolSize);

    private FormattedText? Plate() =>
        string.IsNullOrWhiteSpace(SignName)
            ? null
            : new FormattedText(SignName, Culture, FlowDirection.LeftToRight, Bold, PlateFontSize, Brushes.Black)
            {
                MaxTextWidth = PlateMaxWidth,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
            };
}
