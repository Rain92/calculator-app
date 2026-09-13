namespace Calculator.Core.Numerics;

/// <summary>
/// Adaptive Gauss–Kronrod (7/15) quadrature. Bounds must be finite; the interval with the
/// largest error estimate is bisected until the total error is negligible or the interval budget
/// is spent. Sample points are strictly interior, so integrable endpoint singularities such as
/// ∫₀¹ ln(x) dx work; divergent integrands run out of budget and are reported as a math error.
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
    private const double RelativeTolerance = 1e-12;
    private const double AcceptableTolerance = 1e-7;

    public static double Integrate(Func<double, double> f, double a, double b)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b)) throw new MathErrorException("Integration bounds must be finite");
        if (a == b) return 0;
        if (a > b) return -Integrate(f, b, a);

        var intervals = new List<Segment> { Evaluate(f, a, b) };
        while (true)
        {
            double total = 0, error = 0;
            int worst = 0;
            for (int i = 0; i < intervals.Count; i++)
            {
                total += intervals[i].Value;
                error += intervals[i].Error;
                if (intervals[i].Error > intervals[worst].Error) worst = i;
            }
            if (!double.IsFinite(total)) throw new MathErrorException("Integral is undefined");

            double scale = Math.Max(1, Math.Abs(total));
            if (error <= RelativeTolerance * scale) return total;
            if (intervals.Count >= MaxIntervals)
            {
                if (error <= AcceptableTolerance * scale) return total;
                throw new MathErrorException("Integral did not converge");
            }

            var s = intervals[worst];
            double mid = 0.5 * (s.Left + s.Right);
            intervals[worst] = Evaluate(f, s.Left, mid);
            intervals.Add(Evaluate(f, mid, s.Right));
        }
    }

    private readonly record struct Segment(double Left, double Right, double Value, double Error);

    private static Segment Evaluate(Func<double, double> f, double left, double right)
    {
        double centre = 0.5 * (left + right);
        double half = 0.5 * (right - left);
        double fc = f(centre);
        double kronrod = KronrodWeights[7] * fc;
        double gauss = GaussWeights[3] * fc;
        for (int k = 0; k < 7; k++)
        {
            double dx = half * Nodes[k];
            double pair = f(centre - dx) + f(centre + dx);
            kronrod += KronrodWeights[k] * pair;
            if (k % 2 == 1) gauss += GaussWeights[k / 2] * pair;
        }
        kronrod *= half;
        gauss *= half;
        return new Segment(left, right, kronrod, Math.Abs(kronrod - gauss));
    }
}
