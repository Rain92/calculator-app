using Calculator.Core.Editing;

namespace Calculator.Core.Layout;

/// <summary>Font-metric source. The UI implements this with the real canvas; tests use a stub.</summary>
public interface ITextMeasurer
{
    double MeasureWidth(string text, double fontSize);
}

public readonly record struct LayoutPoint(double X, double Y);

/// <summary>Resolution-independent drawing primitives; coordinates in the same units as the font size.</summary>
public abstract record DrawCommand;

/// <summary>Draw text with its baseline at <see cref="Baseline"/>.</summary>
public sealed record TextCommand(string Text, double X, double Baseline, double FontSize, bool Dim = false) : DrawCommand;

public sealed record LineCommand(double X1, double Y1, double X2, double Y2, double Thickness) : DrawCommand;

/// <summary>Connected stroke — used for the radical sign plus its vinculum.</summary>
public sealed record PolylineCommand(IReadOnlyList<LayoutPoint> Points, double Thickness) : DrawCommand;

/// <summary>Outlined rectangle — the empty-box placeholder.</summary>
public sealed record RectCommand(double X, double Y, double Width, double Height, double Thickness, bool Dim = false) : DrawCommand;

/// <summary>A parenthesis stretched to <see cref="Height"/>; the curve bulges to the left for "(" and right for ")".</summary>
public sealed record ParenCommand(double X, double Top, double Width, double Height, double Thickness, bool IsOpen) : DrawCommand;

/// <summary>An integral sign stretched to <see cref="Height"/>, its stem centred in the box.</summary>
public sealed record IntegralSignCommand(double X, double Top, double Width, double Height, double Thickness) : DrawCommand;

/// <summary>A Σ (or Π when IsProduct) sign filling the given box.</summary>
public sealed record SumSignCommand(double X, double Top, double Width, double Height, double Thickness, bool IsProduct) : DrawCommand;

/// <summary>Where the caret for one cursor position is drawn.</summary>
public sealed record CaretSlot(Cursor Cursor, double X, double Top, double Bottom);

public sealed class LayoutResult
{
    public LayoutResult(double width, double height, double baseline, IReadOnlyList<DrawCommand> commands, IReadOnlyList<CaretSlot> carets)
    {
        Width = width;
        Height = height;
        Baseline = baseline;
        Commands = commands;
        Carets = carets;
    }

    public double Width { get; }
    public double Height { get; }
    /// <summary>Distance from the top of the layout to the top-level row's baseline.</summary>
    public double Baseline { get; }
    public IReadOnlyList<DrawCommand> Commands { get; }
    public IReadOnlyList<CaretSlot> Carets { get; }

    public CaretSlot? FindCaret(Cursor cursor)
    {
        foreach (var c in Carets)
            if (ReferenceEquals(c.Cursor.Row, cursor.Row) && c.Cursor.Index == cursor.Index) return c;
        return null;
    }

    /// <summary>The caret slot closest to a point — tap-to-position.</summary>
    public CaretSlot? NearestCaret(double x, double y)
    {
        CaretSlot? best = null;
        double bestDist = double.MaxValue;
        foreach (var c in Carets)
        {
            double cy = Math.Clamp(y, c.Top, c.Bottom);
            double dx = c.X - x, dy = cy - y;
            // Vertical misses cost more: rows stacked in a fraction are close together, and a
            // tap clearly above the bar should land in the numerator even if an x-boundary of
            // the denominator happens to be nearer.
            double d = dx * dx + 2.5 * dy * dy;
            if (d < bestDist) { bestDist = d; best = c; }
        }
        return best;
    }
}
