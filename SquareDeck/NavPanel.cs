using System.Windows;
using System.Windows.Controls;

namespace SquareDeck;

/// <summary>
/// The home screen's round buttons (9.0.30). A StackPanel as before, so everything that lines them up in a row or a
/// column works as it always has; Experimental > UI layout can also set them out as a grid (Diagonal Split) or along
/// a curve (Arc Dock). Hidden buttons take no place in either.
/// </summary>
public sealed class NavPanel : StackPanel
{
    /// <summary>"line" (a StackPanel), "grid" (<see cref="Columns"/> across) or "arc" (a row that curves down at both ends).</summary>
    public string Mode
    {
        get => _mode;
        set { if (_mode == value) return; _mode = value; InvalidateMeasure(); }
    }
    private string _mode = "line";

    public int Columns
    {
        get => _columns;
        set { if (_columns == value) return; _columns = Math.Max(1, value); InvalidateMeasure(); }
    }
    private int _columns = 5;

    /// <summary>Space between buttons in grid and arc modes (each button's own margin counts too).</summary>
    public double Gap
    {
        get => _gap;
        set { if (_gap == value) return; _gap = value; InvalidateMeasure(); }
    }
    private double _gap = 8;

    /// <summary>How far the ends of the arc drop below its middle.</summary>
    public double ArcDepth
    {
        get => _arcDepth;
        set { if (_arcDepth == value) return; _arcDepth = value; InvalidateMeasure(); }
    }
    private double _arcDepth = 70;

    private List<UIElement> Shown() => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    /// <summary>Where the button at <paramref name="index"/> (among the visible ones) sits in grid mode.</summary>
    public (int Row, int Column) Cell(int index) => (index / _columns, index % _columns);

    public int RowCount => (Shown().Count + _columns - 1) / _columns;

    protected override Size MeasureOverride(Size constraint)
    {
        if (_mode == "line") return base.MeasureOverride(constraint);
        double w = 0, h = 0, total = 0;
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (c.Visibility == Visibility.Collapsed) continue;
            w = Math.Max(w, c.DesiredSize.Width);
            h = Math.Max(h, c.DesiredSize.Height);
            total += c.DesiredSize.Width;
        }
        int n = Shown().Count;
        if (n == 0) return new Size(0, 0);
        if (_mode == "grid")
        {
            int cols = Math.Min(_columns, n), rows = (n + _columns - 1) / _columns;
            return new Size(cols * w + (cols - 1) * _gap, rows * h + (rows - 1) * _gap);
        }
        return new Size(total + (n - 1) * _gap, h + _arcDepth);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (_mode == "line") return base.ArrangeOverride(arrangeSize);
        var shown = Shown();
        foreach (UIElement c in InternalChildren)
            if (c.Visibility == Visibility.Collapsed) c.Arrange(new Rect(0, 0, 0, 0));
        if (shown.Count == 0) return arrangeSize;
        if (_mode == "grid")
        {
            double w = shown.Max(c => c.DesiredSize.Width), h = shown.Max(c => c.DesiredSize.Height);
            for (int i = 0; i < shown.Count; i++)
            {
                var (row, col) = Cell(i);
                shown[i].Arrange(new Rect(col * (w + _gap), row * (h + _gap), w, h));
            }
            return arrangeSize;
        }
        // Arc: along a parabola, the middle highest, the two ends lowest; centered in the space given.
        double total = shown.Sum(c => c.DesiredSize.Width) + (shown.Count - 1) * _gap;
        double x = Math.Max(0, (arrangeSize.Width - total) / 2);
        for (int i = 0; i < shown.Count; i++)
        {
            var c = shown[i];
            double t = shown.Count == 1 ? 0 : i / (shown.Count - 1.0) * 2 - 1;
            c.Arrange(new Rect(x, _arcDepth * t * t, c.DesiredSize.Width, c.DesiredSize.Height));
            x += c.DesiredSize.Width + _gap;
        }
        return arrangeSize;
    }
}
