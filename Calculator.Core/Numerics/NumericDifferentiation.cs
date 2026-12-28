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
/// <para>
/// The ladder normally starts at 10⁻⁷. When that is still too coarse — the edge of the domain is
/// closer than that (ln at 10⁻⁹), or the estimate was best on the very first rung — it is continued
/// downwards. And because a central stencil is blind to a corner (|x| at 0 cancels to exactly 0),
/// the slopes on both sides are compared before an answer is believed.
/// </para>
/// </summary>
public static class NumericDifferentiation
{
    private const double Epsilon = 2.220446049250313e-16;   // double.Epsilon is the subnormal minimum, not this
    private const double SmallestStep = 1e-7;               // relative to max(1, |at|)
    private const double LargestStep = 0.5;                 // keeps at ± 2h inside [at − unit, at + unit]
    private const double Degradation = 4;                   // stop widening once the estimate is this much worse
    private const int MaxHalvings = 100;                    // how far below SmallestStep the ladder may continue

    public static double Derivative(Func<double, double> f, double at)
    {
        if (!double.IsFinite(at)) throw new MathErrorException("Derivative point must be finite");
        double centre = f(at);   // undefined here means undefined, full stop — and it sets the noise floor
        if (!double.IsFinite(centre)) throw new MathErrorException("Derivative is undefined");

        double unit = Math.Max(1.0, Math.Abs(at));
        double best = double.NaN, bestUncertainty = double.MaxValue, bestStep = 0;
        double? previous = null;
        double previousNoise = 0, previousStep = 0;

        // Combines the estimates of two neighbouring rungs, h/2 and h, and returns the uncertainty.
        double Consider(double finer, double finerNoise, double coarser, double coarserNoise, double finerStep)
        {
            // Richardson cancels the O(h⁴) term of the finer estimate.
            double refined = (16 * finer - coarser) / 15;
            double truncation = Math.Abs(finer - coarser) / 15;
            // Function values are only known to ~ε of their own magnitude, and at ± h is only
            // known to ~ε|at| — which the derivative multiplies. Both are divided by the step.
            double roundOff = 1.5 * Epsilon
                * (Math.Max(Math.Max(coarserNoise, finerNoise), Math.Abs(centre)) + Math.Abs(at) * Math.Abs(finer))
                / finerStep;
            double uncertainty = truncation + roundOff;
            if (uncertainty < bestUncertainty)
            {
                bestUncertainty = uncertainty;
                best = refined;
                bestStep = finerStep;
            }
            return uncertainty;
        }

        double smallest = SmallestStep * unit;
        for (double h = smallest; h <= LargestStep * unit; h *= 2)
        {
            double? stencil = Stencil(f, at, h, out double noise);
            if (stencil is null)
            {
                previous = null;   // this rung reached outside the domain; the pair is broken
                continue;
            }
            if (previous is double finer
                && Consider(finer, previousNoise, stencil.Value, noise, previousStep) > Degradation * bestUncertainty)
            {
                break;   // widening is now costing truncation faster than it saves round-off
            }
            previous = stencil;
            previousNoise = noise;
            previousStep = h;
        }

        if (!double.IsFinite(best) || bestStep == smallest)
        {
            // Close to 0 the natural scale is |at| itself, not 1.
            double h = at == 0 ? smallest : Math.Min(smallest, Math.Abs(at) / 4);
            previous = null;
            for (int i = 0; i < MaxHalvings && h > 4 * Epsilon * Math.Abs(at); i++, h /= 2)
            {
                double? stencil = Stencil(f, at, h, out double noise);
                if (stencil is double finer && previous is double coarser
                    && Consider(finer, noise, coarser, previousNoise, h) > bestUncertainty)
                {
                    break;   // round-off has taken over
                }
                previous = stencil;
                previousNoise = noise;
            }
        }

        if (!double.IsFinite(best) || !SlopesSettle(f, at, centre, bestStep))
            throw new MathErrorException("Derivative is undefined");
        return RoundToKnownDigits(best, bestUncertainty);
    }

    /// <summary>
    /// False when the function has no tangent at the point. Around a smooth point the slopes to the
    /// left and to the right approach each other in proportion to the step; at a corner the gap
    /// between them stays, and at a vertical tangent or a cusp the slopes keep growing. The three
    /// smallest steps that stand clear of round-off decide, each 8 times finer than the last: no
    /// smooth function keeps that up by coincidence, and curvature cannot hide a corner there.
    /// </summary>
    private static bool SlopesSettle(Func<double, double> f, double at, double centre, double step)
    {
        var gaps = new List<double>();
        var slopes = new List<double>();
        for (int i = 0; i < 5; i++, step /= 8)
        {
            double left, right;
            try
            {
                left = f(at - step);
                right = f(at + step);
            }
            catch (CalculatorException e) when (e is not WorkLimitException)
            {
                return true;   // nothing to compare; the stencil has already been accepted
            }
            double leftSlope = (centre - left) / step, rightSlope = (right - centre) / step;
            double gap = Math.Abs(rightSlope - leftSlope);
            double slope = Math.Max(Math.Abs(leftSlope), Math.Abs(rightSlope));
            if (!double.IsFinite(slope)) return true;
            double magnitude = Math.Max(Math.Abs(centre), Math.Max(Math.Abs(left), Math.Abs(right)));
            double resolution = 1000 * Epsilon * (magnitude + Math.Abs(at) * slope) / step;
            if (gaps.Count == i && gap > resolution) gaps.Add(gap);
            if (slopes.Count == i && slope > resolution) slopes.Add(slope);
        }
        return !KeepsUp(gaps, 0.95) && !KeepsUp(slopes, 1.1);
    }

    /// <summary>True when each of the last three values is at least the given multiple of the one before.</summary>
    private static bool KeepsUp(List<double> values, double factor)
        => values.Count >= 3 && values[^1] > factor * values[^2] && values[^2] > factor * values[^3];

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
