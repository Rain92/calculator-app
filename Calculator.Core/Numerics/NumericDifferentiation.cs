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
/// two estimates did not agree on. With decimals some 25 digits are left.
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
    private static readonly Real SmallestStep = (Real)0.8765432109e-7m;  // relative to max(1, |at|); uneven, because steps
                                                            // of 10⁻⁷ are whole periods of sin(2π·10⁸x) and see only 0
    private static readonly Real LargestStep = (Real)0.5m;  // keeps at ± 2h inside [at − unit, at + unit]
    private const int Degradation = 4;                      // stop widening once the estimate is this much worse
    private const int MaxHalvings = 100;                    // how far below SmallestStep the ladder may continue
    private const int MaxRetries = 4;                       // searches at a finer scale after a rejected estimate

    /// <summary>What a function calculated with decimals is known to, as a fraction of its value.</summary>
    public const double DecimalPrecision = 1e-32;

    /// <summary>
    /// What a derivative is known to, given that for the function. The best step size loses a good
    /// quarter of the digits — 7 of them go with a double, 9 with a decimal — and this leaves a reserve.
    /// </summary>
    public static double ResultPrecision(double precision) => Math.Pow(precision, 0.65);

    public static Real Derivative(Func<Real, Real> f, Real at, double precision = DecimalPrecision)
    {
        if (!Real.IsFinite(at)) throw new MathErrorException("Derivative point must be finite");
        var centre = f(at);   // undefined here means undefined, full stop — and it sets the noise floor
        if (!Real.IsFinite(centre)) throw new MathErrorException("Derivative is undefined");

        var smallest = SmallestStep * Real.Max(1, Real.Abs(at));
        // Close to 0 the natural scale is |at| itself, not 1.
        var fine = at == Real.Zero ? smallest : Real.Min(smallest, Real.Abs(at) / 4);
        var epsilon = (Real)precision;

        var ladder = new Ladder(f, at, centre, epsilon);
        ladder.Climb(smallest);
        if (!ladder.HasEstimate || ladder.BestStep == smallest) ladder.Descend(fine);

        for (int attempt = 0; ladder.HasEstimate; attempt++)
        {
            var verdict = CompareSlopes(f, at, centre, epsilon, ladder);
            // The first estimate stands unless the slopes speak against it. A later one was found by
            // going looking for it, close to where round-off hides a corner, so it needs their consent.
            if (verdict == Slopes.Agree || (verdict == Slopes.Unclear && attempt == 0))
                return RoundToKnownDigits(ladder.Best, ladder.Uncertainty, (Real)ResultPrecision(precision));
            if (attempt == MaxRetries) break;
            var start = Real.Min(fine, ladder.BestStep / 8);
            ladder = new Ladder(f, at, centre, epsilon);
            ladder.Descend(start);
        }
        throw new MathErrorException("Derivative is undefined");
    }

    /// <summary>The stencil over a series of step sizes, and the best estimate it has produced so far.</summary>
    private sealed class Ladder
    {
        private readonly Func<Real, Real> _f;
        private readonly Real _at, _centre, _epsilon;

        public Ladder(Func<Real, Real> f, Real at, Real centre, Real epsilon)
        {
            _f = f;
            _at = at;
            _centre = centre;
            _epsilon = epsilon;
        }

        public Real Best { get; private set; } = Real.NaN;
        public Real Uncertainty { get; private set; } = Real.MaxValue;
        public Real BestStep { get; private set; }
        public bool HasEstimate => Real.IsFinite(Best);

        /// <summary>Widens the step from <paramref name="smallest"/> until truncation takes over.</summary>
        public void Climb(Real smallest)
        {
            Real? previous = null;
            Real previousNoise = Real.Zero, previousStep = Real.Zero;
            var largest = LargestStep * Real.Max(1, Real.Abs(_at));
            for (var h = smallest; h <= largest; h *= 2)
            {
                var stencil = Stencil(_f, _at, h, out var noise);
                if (stencil is null)
                {
                    previous = null;   // this rung reached outside the domain; the pair is broken
                    continue;
                }
                if (previous is { } finer)
                {
                    var (truncation, roundOff) = Consider(finer, previousNoise, stencil.Value, noise, previousStep);
                    // Widening is now costing truncation faster than it saves round-off.
                    if ((truncation + roundOff) / Degradation > Uncertainty) break;
                }
                previous = stencil;
                previousNoise = noise;
                previousStep = h;
            }
        }

        /// <summary>Narrows the step from <paramref name="start"/> until round-off takes over.</summary>
        public void Descend(Real start)
        {
            Real? previous = null;
            var previousNoise = Real.Zero;
            var h = start;
            for (int i = 0; i < MaxHalvings && h > 4 * _epsilon * Real.Abs(_at); i++, h /= 2)
            {
                var stencil = Stencil(_f, _at, h, out var noise);
                if (stencil is { } finer && previous is { } coarser)
                {
                    var before = Uncertainty;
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
        private (Real Truncation, Real RoundOff) Consider(
            Real finer, Real finerNoise, Real coarser, Real coarserNoise, Real finerStep)
        {
            // Richardson cancels the O(h⁴) term of the finer estimate.
            var refined = (16 * finer - coarser) / 15;
            var truncation = Real.Abs(finer - coarser) / 15;
            // Function values are only known to ~ε of their own magnitude, and at ± h is only
            // known to ~ε|at| — which the derivative multiplies. Both are divided by the step.
            var roundOff = 3 * _epsilon / 2
                * (Real.Max(Real.Max(coarserNoise, finerNoise), Real.Abs(_centre)) + Real.Abs(_at) * Real.Abs(finer))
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
    private static Slopes CompareSlopes(Func<Real, Real> f, Real at, Real centre, Real epsilon, Ladder ladder)
    {
        var gaps = new List<Real>();
        var slopes = new List<Real>();
        var misses = new List<Real>();
        Real firstThrough = Real.Zero, lastThrough = Real.Zero;
        int clear = 0;
        var step = ladder.BestStep;
        for (int i = 0; i < 5; i++, step /= 8)
        {
            Real left, right;
            try
            {
                left = f(at - step);
                right = f(at + step);
            }
            catch (CalculatorException e) when (e is not WorkLimitException)
            {
                return Slopes.Unclear;   // nothing to compare
            }
            Real leftSlope = (centre - left) / step, rightSlope = (right - centre) / step;
            var gap = Real.Abs(rightSlope - leftSlope);
            var slope = Real.Max(Real.Abs(leftSlope), Real.Abs(rightSlope));
            if (!Real.IsFinite(slope)) return Slopes.Unclear;
            var magnitude = Real.Max(Real.Abs(centre), Real.Max(Real.Abs(left), Real.Abs(right)));
            var resolution = 1000 * epsilon * (magnitude + Real.Abs(at) * slope) / step;
            if (gaps.Count == i && gap > resolution) gaps.Add(gap);
            if (slopes.Count == i && slope > resolution) slopes.Add(slope);
            if (10 * resolution < slope) clear++;

            // The slope through both neighbours closes in on the derivative as the step shrinks. If
            // it settles somewhere else instead, the estimate belongs to another scale.
            var through = (leftSlope + rightSlope) / 2;
            var miss = Real.Abs(through - ladder.Best);
            var larger = Real.Max(Real.Abs(through), Real.Abs(ladder.Best));
            var tolerance = larger / 50 + resolution + Real.Min(10 * ladder.Uncertainty, larger / 10);
            if (i >= 2 && miss > tolerance) misses.Add(miss);
            if (i == 2) firstThrough = Real.Abs(through);
            lastThrough = Real.Abs(through);
        }
        // Not if it dwindles to nothing: x|x| at 0 has the derivative 0, and any estimate of it,
        // however small, is far from that in proportion.
        bool dwindles = 10 * lastThrough < firstThrough;
        if (KeepsUp(gaps, 95) || KeepsUp(slopes, 110) || (KeepsUp(misses, 50) && !dwindles)) return Slopes.Disagree;
        return clear >= 3 ? Slopes.Agree : Slopes.Unclear;
    }

    /// <summary>True when each of the last three values is more than the given percentage of the one before.</summary>
    private static bool KeepsUp(List<Real> values, int percent)
        => values.Count >= 3 && 100 * values[^1] > percent * values[^2] && 100 * values[^2] > percent * values[^3];

    /// <summary>The stencil at one step size, or null when any sample is outside the domain.</summary>
    private static Real? Stencil(Func<Real, Real> f, Real at, Real h, out Real noise)
    {
        noise = Real.Zero;
        Real near, far;
        try
        {
            Real left = f(at - h), right = f(at + h), outerLeft = f(at - 2 * h), outerRight = f(at + 2 * h);
            noise = Real.Max(Real.Max(Real.Abs(left), Real.Abs(right)), Real.Max(Real.Abs(outerLeft), Real.Abs(outerRight)));
            if (!Real.IsFinite(noise)) return null;
            near = right - left;
            far = outerRight - outerLeft;
        }
        catch (CalculatorException e) when (e is not WorkLimitException)
        {
            return null;   // e.g. ln of a negative sample: a wider step simply does not apply here
        }
        var derivative = (8 * near - far) / (12 * h);
        return Real.IsFinite(derivative) ? derivative : null;
    }

    /// <summary>
    /// Round to the power of ten above the uncertainty, so an answer has only the digits that are
    /// known (10¹²+x² gives exactly 2) and residual noise around zero is 0.
    /// </summary>
    /// <param name="finest">The fraction of the value below which no digit is believed, however certain.</param>
    private static Real RoundToKnownDigits(Real value, Real uncertainty, Real finest)
    {
        var grid = Real.Max(Real.Abs(value) * finest, uncertainty);
        if (grid == Real.Zero) return value;
        int exponent = Real.ILogB(grid);
        if (Real.ScaleB(1, exponent) < grid) exponent++;
        return Real.ScaleB(Real.Round(Real.ScaleB(value, -exponent)), exponent);
    }
}
