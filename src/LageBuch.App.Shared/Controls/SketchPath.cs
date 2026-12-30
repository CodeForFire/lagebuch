using Avalonia;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// A drawn line on the screen, measured from its first point. Marks are placed by their distance
/// along it, so they stay on their spot while the map moves, and only where the line can be seen: at
/// the deepest zoom a border across the Landkreis is tens of thousands of pixels long.
/// </summary>
internal sealed class SketchPath
{
    private readonly List<Point> _points = [];
    private readonly List<double> _at = [];

    public SketchPath(IReadOnlyList<Point> points, bool isClosed)
    {
        foreach (var point in isClosed ? points.Append(points[0]) : points)
        {
            var step = _points.Count == 0 ? 0 : Length(point - _points[^1]);

            // A point on the spot of the one before gives no direction.
            if (_points.Count == 0 || step > 0.01)
            {
                _at.Add(_points.Count == 0 ? 0 : _at[^1] + step);
                _points.Add(point);
            }
        }
    }

    public double Total => _at[^1];

    public Point Start => _points[0];

    public static double Length(Vector v) => double.Hypot(v.X, v.Y);

    /// <summary>The spot at a distance along the line, and the way the line runs there.</summary>
    public (Point At, Vector Direction) Place(double distance)
    {
        var i = _at.BinarySearch(distance);
        i = Math.Clamp(i >= 0 ? i : ~i - 1, 0, _points.Count - 2);
        var direction = (_points[i + 1] - _points[i]) / (_at[i + 1] - _at[i]);
        return (_points[i] + (direction * (distance - _at[i])), direction);
    }

    /// <summary>The stretches of the line inside a rectangle, each from one distance to another.</summary>
    public List<(double From, double To)> Within(Rect view)
    {
        var stretches = new List<(double From, double To)>();
        for (var i = 1; i < _points.Count; i++)
        {
            if (Clip(_points[i - 1], _points[i], view) is not { } seen)
            {
                continue;
            }

            var length = _at[i] - _at[i - 1];
            var (from, to) = (_at[i - 1] + (seen.From * length), _at[i - 1] + (seen.To * length));
            if (stretches.Count > 0 && from - stretches[^1].To < 0.001)
            {
                stretches[^1] = (stretches[^1].From, to);
            }
            else
            {
                stretches.Add((from, to));
            }
        }

        return stretches;
    }

    /// <summary>The line between two distances, with every corner on the way.</summary>
    public IReadOnlyList<Point> Slice(double from, double to)
    {
        var slice = new List<Point> { Place(from).At };
        var next = _at.BinarySearch(from);
        for (var i = next >= 0 ? next + 1 : ~next; i < _points.Count && _at[i] < to; i++)
        {
            slice.Add(_points[i]);
        }

        slice.Add(Place(to).At);
        return slice;
    }

    // Liang and Barsky: the part of a segment inside the rectangle, as fractions of its length.
    private static (double From, double To)? Clip(Point a, Point b, Rect view)
    {
        var (from, to) = (0.0, 1.0);
        var d = b - a;
        foreach (var (step, room) in new[]
                 {
                     (-d.X, a.X - view.Left), (d.X, view.Right - a.X), (-d.Y, a.Y - view.Top), (d.Y, view.Bottom - a.Y),
                 })
        {
            if (Math.Abs(step) < 1e-9)
            {
                if (room < 0)
                {
                    return null;
                }
            }
            else if (step < 0)
            {
                from = Math.Max(from, room / step);
            }
            else
            {
                to = Math.Min(to, room / step);
            }
        }

        return from < to ? (from, to) : null;
    }
}
