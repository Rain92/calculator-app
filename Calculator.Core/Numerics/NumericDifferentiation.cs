namespace Calculator.Core.Numerics;

/// <summary>
/// Numeric first derivative via a five-point central stencil (truncation error O(h⁴)).
/// <para>
/// No single step size works: too large and the stencil leaves the region where the function looks
/// like a quartic (the derivative of sin at 1000 came out 3 % wrong, and at 10000 with the wrong
/// sign); too small and subtracting nearly equal function values destroys the answer (the
/// derivative of 10¹²+x² was reported as 0). So the stencil is evaluated over a ladder of step
/// sizes and the rung with the smallest combined truncation-plus-round-off estimate wins. That
/// estimate is also how many digits the answer is rounded to, so no digit is displayed that the
/// two estimates did not agree on.
/// </para>
/// </summary>
public static class NumericDifferentiation
{
    private const double Epsilon = 2.220446049250313e-16;   // double.Epsilon is the subnormal minimum, not this
    private const double SmallestStep = 1e-7;               // relative to max(1, |at|)
    private const double LargestStep = 0.5;                 // keeps at ± 2h inside [at − unit, at + unit]
    private const double Degradation = 4;                   // stop widening once the estimate is this much worse

    public static double Derivative(Func<double, double> f, double at)
    {
        if (!double.IsFinite(at)) throw new MathErrorException("Derivative point must be finite");
        double centre = f(at);   // undefined here means undefined, full stop — and it sets the noise floor
        if (!double.IsFinite(centre)) throw new MathErrorException("Derivative is undefined");

        double unit = Math.Max(1.0, Math.Abs(at));
        double best = double.NaN, bestUncertainty = double.MaxValue;
        double? previous = null;
        double previousNoise = 0, previousStep = 0;

        for (double h = SmallestStep * unit; h <= LargestStep * unit; h *= 2)
        {
            double? stencil = Stencil(f, at, h, out double noise);
            if (stencil is null)
            {
                previous = null;   // this rung reached outside the domain; the pair is broken
                continue;
            }
            if (previous is double finer)
            {
                // previousStep is h/2, so Richardson cancels the O(h⁴) term of the finer estimate.
                double refined = (16 * finer - stencil.Value) / 15;
                double truncation = Math.Abs(finer - stencil.Value) / 15;
                // Function values are only known to ~ε of their own magnitude, and at ± h is only
                // known to ~ε|at| — which the derivative multiplies. Both are divided by the step.
                double roundOff = 1.5 * Epsilon
                    * (Math.Max(Math.Max(noise, previousNoise), Math.Abs(centre)) + Math.Abs(at) * Math.Abs(finer))
                    / previousStep;
                double uncertainty = truncation + roundOff;
                if (uncertainty < bestUncertainty)
                {
                    bestUncertainty = uncertainty;
                    best = refined;
                }
                else if (uncertainty > Degradation * bestUncertainty)
                {
                    break;   // widening is now costing truncation faster than it saves round-off
                }
            }
            previous = stencil;
            previousNoise = noise;
            previousStep = h;
        }

        if (!double.IsFinite(best)) throw new MathErrorException("Derivative is undefined");
        return RoundToKnownDigits(best, bestUncertainty);
    }

    /// <summary>The stencil at one step size, or null when any sample is outside the domain.</summary>
    private static double? Stencil(Func<double, double> f, double at, double h, out double noise)
    {
        noise = 0;
        double near, far;
        try
        {
            double left = f(at - h), right = f(at + h), outerLeft = f(at - 2 * h), outerRight = f(at + 2 * h);
            noise = Math.Max(Math.Max(Math.Abs(left), Math.Abs(right)), Math.Max(Math.Abs(outerLeft), Math.Abs(outerRight)));
            if (!double.IsFinite(noise)) return null;
            near = right - left;
            far = outerRight - outerLeft;
        }
        catch (CalculatorException e) when (e is not WorkLimitException)
        {
            return null;   // e.g. ln of a negative sample: a wider step simply does not apply here
        }
        double derivative = (8 * near - far) / (12 * h);
        return double.IsFinite(derivative) ? derivative : null;
    }

    /// <summary>
    /// Round to the coarsest power of ten that is still finer than the display's 10 significant
    /// digits, so an uncertain answer shows only the digits it has (10¹²+x² gives exactly 2, not
    /// 1.999527151) and residual noise around zero shows as 0.
    /// </summary>
    private static double RoundToKnownDigits(double value, double uncertainty)
    {
        double grid = Math.Max(Math.Abs(value) * 1e-10, uncertainty);
        if (grid <= 0 || !double.IsFinite(grid)) return value;
        double decade = Math.Pow(10, Math.Round(Math.Log10(grid)));
        while (decade < grid) decade *= 10;
        while (decade / 10 >= grid) decade /= 10;
        return Math.Round(value / decade) * decade;
    }
}
