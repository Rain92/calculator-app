namespace Calculator.Core.Numerics;

/// <summary>
/// Adaptive Gauss–Kronrod (7/15) quadrature. Bounds must be finite; the interval with the largest
/// error estimate is bisected until the total error is negligible or the interval budget is spent.
/// <para>
/// The interval is seeded with a uniform subdivision rather than one segment, and no result is
/// accepted before the first bisection: a single 15-point sample of ∫₀^10000 e^(−x) dx never comes
/// near the origin, and both rules agreeing on ~0 looked exactly like convergence.
/// </para>
/// <para>
/// Sample points are strictly interior, so integrable endpoint singularities such as ∫₀¹ ln(x) dx
/// work. A point where the integrand is undefined — the segment midpoint, or a bound that a
/// deeply bisected abscissa rounds onto — contributes nothing and instead charges the segment for
/// the contribution it could not see, which vanishes as the segment shrinks around an integrable
/// singularity and does not for a divergent one.
/// </para>
/// </summary>
public static class NumericIntegration
{
    // Kronrod abscissae on [0, 1] (symmetric about 0); odd indices are the Gauss-7 nodes.
    private static readonly double[] Nodes =
    {
        0.991455371120812639206854697526329,
        0.949107912342758524526189684047851,
        0.864864423359769072789712788640926,
        0.741531185599394439863864773280788,
        0.586087235467691130294144838258730,
        0.405845151377397166906606412076961,
        0.207784955007898467600689403773245,
        0.0,
    };

    private static readonly double[] KronrodWeights =
    {
        0.022935322010529224963732008058970,
        0.063092092629978553290700663189204,
        0.104790010322250183839876322541518,
        0.140653259715525918745189590510238,
        0.169004726639267902826583426598550,
        0.190350578064785409913256402421014,
        0.204432940075298892414161999234649,
        0.209482141084727828012999174891714,
    };

    // Gauss-7 weights for nodes 1, 3, 5 and the centre (index 7).
    private static readonly double[] GaussWeights =
    {
        0.129484966168869693270611432679082,
        0.279705391489276667901467771423780,
        0.381830050505118944950369775488975,
        0.417959183673469387755102040816327,
    };

    private const int MaxIntervals = 3000;
    private const int SeedSegments = 16;
    private const double RelativeTolerance = 1e-12;
    private const double AcceptableTolerance = 1e-7;
    private const double SmallResultTolerance = 1e-10;
    private const int PatientIntervals = 100;

    public static double Integrate(Func<double, double> f, double a, double b)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b)) throw new MathErrorException("Integration bounds must be finite");
        if (a == b) return 0;
        if (a > b) return -Integrate(f, b, a);

        // Shared boundaries are computed once so neighbouring segments meet exactly.
        var bounds = new double[SeedSegments + 1];
        for (int i = 0; i <= SeedSegments; i++) bounds[i] = a + (b - a) * i / SeedSegments;
        bounds[SeedSegments] = b;

        var intervals = new List<Segment>(SeedSegments);
        for (int i = 0; i < SeedSegments; i++) intervals.Add(Evaluate(f, bounds[i], bounds[i + 1]));

        bool bisected = false;
        while (true)
        {
            double total = 0, error = 0, absolute = 0;
            int worst = 0;
            for (int i = 0; i < intervals.Count; i++)
            {
                total += intervals[i].Value;
                error += intervals[i].Error;
                absolute += intervals[i].Absolute;
                if (intervals[i].Error > intervals[worst].Error) worst = i;
            }
            if (!double.IsFinite(total)) throw new MathErrorException("Integral is undefined");

            double scale = Math.Max(1, Math.Abs(total));
            // The first tolerance is absolute for a result below 1, and says nothing about the
            // digits of ∫√x over [0, 10⁻⁹]. So the error also has to be small next to ∫|f| — for a
            // limited number of bisections, because an integrand that is itself mostly round-off
            // never gets there.
            bool resolved = error <= SmallResultTolerance * absolute || intervals.Count >= PatientIntervals;
            if (bisected && error <= RelativeTolerance * scale && resolved) return total;
            if (intervals.Count >= MaxIntervals)
            {
                if (error <= AcceptableTolerance * scale) return total;
                throw new MathErrorException("Integral did not converge");
            }

            var s = intervals[worst];
            double mid = 0.5 * (s.Left + s.Right);
            intervals[worst] = Evaluate(f, s.Left, mid);
            intervals.Add(Evaluate(f, mid, s.Right));
            bisected = true;
        }
    }

    /// <param name="Absolute">∫|f| over the segment: the scale its error has to be judged by.</param>
    private readonly record struct Segment(double Left, double Right, double Value, double Error, double Absolute);

    private static Segment Evaluate(Func<double, double> f, double left, double right)
    {
        double centre = 0.5 * (left + right);
        double half = 0.5 * (right - left);
        var samples = new Sampler(f);

        double fc = samples.At(centre);
        double kronrod = KronrodWeights[7] * fc;
        double gauss = GaussWeights[3] * fc;
        double absolute = KronrodWeights[7] * Math.Abs(fc);
        for (int k = 0; k < 7; k++)
        {
            double dx = half * Nodes[k];
            double lower = samples.At(centre - dx), upper = samples.At(centre + dx);
            double pair = lower + upper;
            absolute += KronrodWeights[k] * (Math.Abs(lower) + Math.Abs(upper));
            kronrod += KronrodWeights[k] * pair;
            if (k % 2 == 1) gauss += GaussWeights[k / 2] * pair;
        }
        kronrod *= half;
        gauss *= half;

        if (samples.Defined == 0)
        {
            // A segment too narrow to bisect any further has nothing left to discover: every
            // abscissa has rounded onto a bound. Its contribution is negligible by construction.
            if (!(left < centre && centre < right)) return new Segment(left, right, 0, 0, 0);
            // Otherwise the integrand is defined nowhere here, which no amount of bisection fixes.
            throw samples.Failure ?? new MathErrorException("Integral is undefined");
        }

        double error = Math.Abs(kronrod - gauss);
        // The unseen neighbourhood of an undefined sample is bounded by the segment's width times
        // the largest value it did see, so this segment is bisected before any other. That bound
        // shrinks to nothing around an integrable singularity and stays put around a pole.
        if (samples.Undefined) error += 2 * Math.Abs(half) * Math.Max(samples.Largest, 1);
        return new Segment(left, right, kronrod, error, absolute * half);
    }

    /// <summary>Samples the integrand, counting points where it is undefined as zero contributions.</summary>
    private sealed class Sampler
    {
        private readonly Func<double, double> _f;

        public Sampler(Func<double, double> f) => _f = f;

        public int Defined { get; private set; }
        public bool Undefined { get; private set; }
        public double Largest { get; private set; }
        public CalculatorException? Failure { get; private set; }

        public double At(double x)
        {
            double value;
            try
            {
                value = _f(x);
            }
            catch (CalculatorException e) when (e is not WorkLimitException)
            {
                Undefined = true;
                Failure ??= e;
                return 0;
            }
            if (!double.IsFinite(value))
            {
                Undefined = true;
                return 0;
            }
            Defined++;
            Largest = Math.Max(Largest, Math.Abs(value));
            return value;
        }
    }
}
