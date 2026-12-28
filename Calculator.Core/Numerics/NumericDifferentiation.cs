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
/// <para>
/// An estimate that fails that comparison may also just have been taken at the wrong scale: next to
/// a pole the wide rungs reach across to the other branch and agree with each other on nonsense, and
/// sin(10⁷x) looks like noise until the step is well below 10⁻⁷. So the search is repeated further
/// down a few times before the function is declared to have no derivative.
/// </para>
/// </summary>
public static class NumericDifferentiation
{
    private const double Epsilon = 2.220446049250313e-16;   // double.Epsilon is the subnormal minimum, not this
    private const double SmallestStep = 0.8765432109e-7;    // relative to max(1, |at|); uneven, because steps of
                                                            // 10⁻⁷ are whole periods of sin(2π·10⁸x) and see only 0
    private const double LargestStep = 0.5;                 // keeps at ± 2h inside [at − unit, at + unit]
    private const double Degradation = 4;                   // stop widening once the estimate is this much worse
    private const int MaxHalvings = 100;                    // how far below SmallestStep the ladder may continue
    private const int MaxRetries = 4;                       // searches at a finer scale after a rejected estimate

    public static double Derivative(Func<double, double> f, double at)
    {
        if (!double.IsFinite(at)) throw new MathErrorException("Derivative point must be finite");
        double centre = f(at);   // undefined here means undefined, full stop — and it sets the noise floor
        if (!double.IsFinite(centre)) throw new MathErrorException("Derivative is undefined");

        double smallest = SmallestStep * Math.Max(1.0, Math.Abs(at));
        // Close to 0 the natural scale is |at| itself, not 1.
        double fine = at == 0 ? smallest : Math.Min(smallest, Math.Abs(at) / 4);

        var ladder = new Ladder(f, at, centre);
        ladder.Climb(smallest);
        if (!ladder.HasEstimate || ladder.BestStep == smallest) ladder.Descend(fine);

        for (int attempt = 0; ladder.HasEstimate; attempt++)
        {
            var verdict = CompareSlopes(f, at, centre, ladder);
            // The first estimate stands unless the slopes speak against it. A later one was found by
            // going looking for it, close to where round-off hides a corner, so it needs their consent.
            if (verdict == Slopes.Agree || (verdict == Slopes.Unclear && attempt == 0))
                return RoundToKnownDigits(ladder.Best, ladder.Uncertainty);
            if (attempt == MaxRetries) break;
            double start = Math.Min(fine, ladder.BestStep / 8);
            ladder = new Ladder(f, at, centre);
            ladder.Descend(start);
        }
        throw new MathErrorException("Derivative is undefined");
    }

    /// <summary>The stencil over a series of step sizes, and the best estimate it has produced so far.</summary>
    private sealed class Ladder
    {
        private readonly Func<double, double> _f;
        private readonly double _at, _centre;

        public Ladder(Func<double, double> f, double at, double centre)
        {
            _f = f;
            _at = at;
            _centre = centre;
        }

        public double Best { get; private set; } = double.NaN;
        public double Uncertainty { get; private set; } = double.MaxValue;
        public double BestStep { get; private set; }
        public bool HasEstimate => double.IsFinite(Best);

        /// <summary>Widens the step from <paramref name="smallest"/> until truncation takes over.</summary>
        public void Climb(double smallest)
        {
            double? previous = null;
            double previousNoise = 0, previousStep = 0;
            for (double h = smallest; h <= LargestStep * Math.Max(1.0, Math.Abs(_at)); h *= 2)
            {
                double? stencil = Stencil(_f, _at, h, out double noise);
                if (stencil is null)
                {
                    previous = null;   // this rung reached outside the domain; the pair is broken
                    continue;
                }
                if (previous is double finer)
                {
                    var (truncation, roundOff) = Consider(finer, previousNoise, stencil.Value, noise, previousStep);
                    // Widening is now costing truncation faster than it saves round-off.
                    if (truncation + roundOff > Degradation * Uncertainty) break;
                }
                previous = stencil;
                previousNoise = noise;
                previousStep = h;
            }
        }

        /// <summary>Narrows the step from <paramref name="start"/> until round-off takes over.</summary>
        public void Descend(double start)
        {
            double? previous = null;
            double previousNoise = 0;
            double h = start;
            for (int i = 0; i < MaxHalvings && h > 4 * Epsilon * Math.Abs(_at); i++, h /= 2)
            {
                double? stencil = Stencil(_f, _at, h, out double noise);
                if (stencil is double finer && previous is double coarser)
                {
                    double before = Uncertainty;
                    var (truncation, roundOff) = Consider(finer, noise, coarser, previousNoise, h);
                    // As long as truncation dominates, a worse rung only means that the right scale
                    // is still further down.
                    if (truncation + roundOff >= before && roundOff >= truncation) break;
                }
                previous = stencil;
                previousNoise = noise;
            }
        }

        // Combines the estimates of two neighbouring rungs, h/2 and h, and returns its two errors.
        private (double Truncation, double RoundOff) Consider(
            double finer, double finerNoise, double coarser, double coarserNoise, double finerStep)
        {
            // Richardson cancels the O(h⁴) term of the finer estimate.
            double refined = (16 * finer - coarser) / 15;
            double truncation = Math.Abs(finer - coarser) / 15;
            // Function values are only known to ~ε of their own magnitude, and at ± h is only
            // known to ~ε|at| — which the derivative multiplies. Both are divided by the step.
            double roundOff = 1.5 * Epsilon
                * (Math.Max(Math.Max(coarserNoise, finerNoise), Math.Abs(_centre)) + Math.Abs(_at) * Math.Abs(finer))
                / finerStep;
            if (truncation + roundOff < Uncertainty)
            {
                Uncertainty = truncation + roundOff;
                Best = refined;
                BestStep = finerStep;
            }
            return (truncation, roundOff);
        }
    }

    private enum Slopes { Agree, Disagree, Unclear }

    /// <summary>
    /// Compares the slopes to the left and to the right of the point. Around a smooth point they
    /// approach each other in proportion to the step, and the estimate lies between them; at a
    /// corner the gap between them stays, and at a vertical tangent or a cusp the slopes keep
    /// growing. The three smallest steps that stand clear of round-off decide, each 8 times finer
    /// than the last: no smooth function keeps that up by coincidence, and curvature cannot hide a
    /// corner there. The verdict is unclear when round-off or the edge of the domain left too few.
    /// </summary>
    private static Slopes CompareSlopes(Func<double, double> f, double at, double centre, Ladder ladder)
    {
        var gaps = new List<double>();
        var slopes = new List<double>();
        var misses = new List<double>();
        double firstThrough = 0, lastThrough = 0;
        int clear = 0;
        double step = ladder.BestStep;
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
                return Slopes.Unclear;   // nothing to compare
            }
            double leftSlope = (centre - left) / step, rightSlope = (right - centre) / step;
            double gap = Math.Abs(rightSlope - leftSlope);
            double slope = Math.Max(Math.Abs(leftSlope), Math.Abs(rightSlope));
            if (!double.IsFinite(slope)) return Slopes.Unclear;
            double magnitude = Math.Max(Math.Abs(centre), Math.Max(Math.Abs(left), Math.Abs(right)));
            double resolution = 1000 * Epsilon * (magnitude + Math.Abs(at) * slope) / step;
            if (gaps.Count == i && gap > resolution) gaps.Add(gap);
            if (slopes.Count == i && slope > resolution) slopes.Add(slope);
            if (resolution < 0.1 * slope) clear++;

            // The slope through both neighbours closes in on the derivative as the step shrinks. If
            // it settles somewhere else instead, the estimate belongs to another scale.
            double through = 0.5 * (leftSlope + rightSlope);
            double miss = Math.Abs(through - ladder.Best);
            double larger = Math.Max(Math.Abs(through), Math.Abs(ladder.Best));
            double tolerance = 0.02 * larger + resolution + Math.Min(10 * ladder.Uncertainty, 0.1 * larger);
            if (i >= 2 && miss > tolerance) misses.Add(miss);
            if (i == 2) firstThrough = Math.Abs(through);
            lastThrough = Math.Abs(through);
        }
        // Not if it dwindles to nothing: x|x| at 0 has the derivative 0, and any estimate of it,
        // however small, is far from that in proportion.
        bool dwindles = lastThrough < 0.1 * firstThrough;
        if (KeepsUp(gaps, 0.95) || KeepsUp(slopes, 1.1) || (KeepsUp(misses, 0.5) && !dwindles)) return Slopes.Disagree;
        return clear >= 3 ? Slopes.Agree : Slopes.Unclear;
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
    internal static double RoundToKnownDigits(double value, double uncertainty)
    {
        double grid = Math.Max(Math.Abs(value) * 1e-10, uncertainty);
        if (grid <= 0 || !double.IsFinite(grid)) return value;
        double decade = Math.Pow(10, Math.Round(Math.Log10(grid)));
        while (decade < grid) decade *= 10;
        while (decade / 10 >= grid) decade /= 10;
        return Math.Round(value / decade) * decade;
    }
}
