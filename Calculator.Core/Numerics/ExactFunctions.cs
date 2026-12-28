using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>
/// Exact special values: trig at multiples of 15° (the classic surd table), inverse trig for
/// those same values, and logarithms whose result is a small rational.
/// </summary>
public static class ExactFunctions
{
    // sin(m·15°) for m = 0..6; the rest of the circle follows by symmetry.
    private static readonly Exact[] SinTable = BuildSinTable();

    // sin(m·15°) for the whole circle and tan(m·15°) for m = −5..5, worked out once: looking an
    // inverse function up in tables that were rebuilt on every call cost atan 30 µs a time.
    private static readonly Exact[] SinCircle = Enumerable.Range(0, 24).Select(FoldSin).ToArray();
    private static readonly Exact?[] TanTable = Enumerable.Range(-5, 11).Select(m => Exact.TryDivide(SinAt(m), CosAt(m))).ToArray();

    private static Exact[] BuildSinTable()
    {
        var sqrt2 = Exact.Sqrt(2)!;
        var sqrt3 = Exact.Sqrt(3)!;
        var sqrt6 = Exact.Sqrt(6)!;
        var half = Exact.FromRational(new BigRational(1, 2));
        var quarter = Exact.FromRational(new BigRational(1, 4));
        return new[]
        {
            Exact.Zero,                     // 0°
            (sqrt6 - sqrt2) * quarter,      // 15°
            half,                           // 30°
            sqrt2 * half,                   // 45°
            sqrt3 * half,                   // 60°
            (sqrt6 + sqrt2) * quarter,      // 75°
            Exact.One,                      // 90°
        };
    }

    private static Exact FoldSin(int m)
    {
        if (m > 12) return -FoldSin(m - 12);
        return SinTable[m > 6 ? 12 - m : m];
    }

    /// <summary>sin of m·15° for any integer m.</summary>
    private static Exact SinAt(int m) => SinCircle[((m % 24) + 24) % 24];

    private static Exact CosAt(int m) => SinAt(m + 6);

    /// <summary>Express an exact angle as an integer multiple of 15° (π/12), if it is one.</summary>
    private static bool TryAngleSteps(Value angle, bool radians, out int steps)
    {
        steps = 0;
        if (!TryExactDegrees(angle, radians, out var degrees)) return false;
        var multiple = degrees / 15;
        if (!multiple.IsInteger) return false;
        // Reduce modulo a full turn before narrowing to int.
        var reduced = BigInteger.Remainder(multiple.Numerator, 24);
        steps = (int)reduced;
        return true;
    }

    /// <summary>The angle in degrees when that is an exact rational: any exact number in degree mode, q·π in radians.</summary>
    internal static bool TryExactDegrees(Value angle, bool radians, out BigRational degrees)
    {
        degrees = BigRational.Zero;
        if (angle.Exact is not { } e) return false;
        if (e.IsZero) return true;
        if (radians)
        {
            // Need q·π exactly: a single term with radicand 1 and π¹.
            if (e.Terms.Count != 1) return false;
            var t = e.Terms[0];
            if (t.PiPower != 1 || !t.Radicand.IsOne) return false;
            degrees = t.Coefficient * 180;
            return true;
        }
        if (e.AsRational is not { } d) return false;
        degrees = d;
        return true;
    }

    private static Value AngleFromSteps(int m, bool radians)
        => radians
            ? Value.FromExact(Exact.Pi * Exact.FromRational(new BigRational(m, 12)))
            : Value.FromInteger(15L * m);

    public static bool TrySin(Value angle, bool radians, out Value result)
    {
        if (TryAngleSteps(angle, radians, out int m)) { result = Value.FromExact(SinAt(m)); return true; }
        result = default;
        return false;
    }

    public static bool TryCos(Value angle, bool radians, out Value result)
    {
        if (TryAngleSteps(angle, radians, out int m)) { result = Value.FromExact(CosAt(m)); return true; }
        result = default;
        return false;
    }

    public static bool TryTan(Value angle, bool radians, out Value result)
    {
        result = default;
        if (!TryAngleSteps(angle, radians, out int m)) return false;
        var cos = CosAt(m);
        if (cos.IsZero) throw new MathErrorException("tan is undefined here");
        var quotient = Exact.TryDivide(SinAt(m), cos);
        if (quotient is null) return false;
        result = Value.FromExact(quotient);
        return true;
    }

    public static bool TryAsin(Value x, bool radians, out Value result)
    {
        result = default;
        if (x.Exact is not { } e) return false;
        for (int m = -6; m <= 6; m++)
        {
            if (SinAt(m).Equals(e)) { result = AngleFromSteps(m, radians); return true; }
        }
        return false;
    }

    public static bool TryAcos(Value x, bool radians, out Value result)
    {
        result = default;
        if (x.Exact is not { } e) return false;
        for (int m = 0; m <= 12; m++)
        {
            if (CosAt(m).Equals(e)) { result = AngleFromSteps(m, radians); return true; }
        }
        return false;
    }

    public static bool TryAtan(Value x, bool radians, out Value result)
    {
        result = default;
        if (x.Exact is not { } e) return false;
        for (int m = -5; m <= 5; m++)
        {
            if (TanTable[m + 5] is { } tan && tan.Equals(e)) { result = AngleFromSteps(m, radians); return true; }
        }
        return false;
    }

    /// <summary>log₁₀ of an exact power of ten (including 0.01 → −2).</summary>
    public static bool TryLog10(Value x, out Value result)
    {
        result = default;
        if (x.Exact?.AsRational is not { } r || r.Sign <= 0) return false;
        if (r.Numerator.IsOne && TryPowerOfTen(r.Denominator, out int k)) { result = Value.FromInteger(-k); return true; }
        if (r.Denominator.IsOne && TryPowerOfTen(r.Numerator, out k)) { result = Value.FromInteger(k); return true; }
        return false;
    }

    private static bool TryPowerOfTen(BigInteger n, out int k)
    {
        k = IntegerMath.DigitCount(n) - 1;
        return BigInteger.Pow(10, k) == n;
    }

    /// <summary>log_b(x) when it is a small rational p/q, verified exactly via b^p = x^q.</summary>
    public static bool TryLogBase(Value @base, Value x, out Value result)
    {
        result = default;
        if (@base.Exact?.AsRational is not { } b || x.Exact?.AsRational is not { } v) return false;
        if (b.Sign <= 0 || b.IsOne) throw new MathErrorException("Invalid logarithm base");
        if (v.Sign <= 0) throw new MathErrorException("Logarithm of a non-positive number");
        if (v.IsOne) { result = Value.Zero; return true; }

        double estimate = (double)(Real.Log(v.ToReal()) / Real.Log(b.ToReal()));
        if (!double.IsFinite(estimate) || Math.Abs(estimate) > 60) return false;   // b so close to 1 that it rounds to it
        for (int q = 1; q <= 24; q++)
        {
            double pd = Math.Round(estimate * q);
            if (Math.Abs(pd / q - estimate) > 1e-9) continue;
            int p = (int)pd;
            if (IntegerMath.DigitCount(b.Numerator) * Math.Abs(p) > 200 || IntegerMath.DigitCount(v.Numerator) * q > 200) return false;
            if (b.Pow(p) == v.Pow(q))
            {
                result = Value.FromRational(new BigRational(p, q));
                return true;
            }
            return false;
        }
        return false;
    }
}
