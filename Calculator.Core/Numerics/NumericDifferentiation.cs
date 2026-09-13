namespace Calculator.Core.Numerics;

/// <summary>Numeric first derivative via a five-point central stencil (error O(h⁴)).</summary>
public static class NumericDifferentiation
{
    public static double Derivative(Func<double, double> f, double at)
    {
        if (!double.IsFinite(at)) throw new MathErrorException("Derivative point must be finite");
        double h = 1e-3 * Math.Max(1.0, Math.Abs(at));
        double d = (8 * (f(at + h) - f(at - h)) - (f(at + 2 * h) - f(at - 2 * h))) / (12 * h);
        if (!double.IsFinite(d)) throw new MathErrorException("Derivative is undefined");

        // Truncation and round-off leave noise around 1e-13 relative to the function's scale.
        // Snap to 10 significant digits of that scale so d/dx cos(X) at π shows 0, not 3E-14.
        double scale = Math.Max(1.0, Math.Max(Math.Abs(d), Math.Abs(f(at))));
        return Math.Round(d / scale * 1e10) / 1e10 * scale;
    }
}
