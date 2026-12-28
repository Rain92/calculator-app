using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>
/// The result of evaluating (part of) an expression: either an <see cref="Exact"/> symbolic
/// number or a plain double approximation. Every operation stays exact as long as the
/// mathematics allows and silently degrades to a double otherwise, so "√2 × √2" is exactly 2
/// while "sin(1)" is a decimal.
/// </summary>
public readonly struct Value
{
    public static readonly Value Zero = FromExact(Exact.Zero);
    public static readonly Value One = FromExact(Exact.One);
    public static readonly Value Pi = FromExact(Exact.Pi);
    public static readonly Value E = FromDouble(Math.E);

    private readonly Exact? _exact;
    private readonly double _approx;

    private Value(Exact? exact, double approx)
    {
        _exact = exact;
        _approx = approx;
    }

    public Exact? Exact => _exact;
    public bool IsExact => _exact is not null;
    public bool IsZero => _exact?.IsZero ?? _approx == 0;
    public double ToDouble() => _exact?.ToDouble() ?? _approx;

    public static Value FromDouble(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) throw new MathErrorException("Result is undefined");
        return new Value(null, d);
    }

    public static Value FromExact(Exact e) => e.IsWithinBounds ? new Value(e, 0) : FromDouble(e.ToDouble());
    public static Value FromRational(BigRational r) => FromExact(Numerics.Exact.FromRational(r));
    public static Value FromInteger(long n) => FromRational(n);

    /// <summary>The value as an integer when it is exactly (or within 1e-9 of) one.</summary>
    public bool TryGetInteger(out BigInteger result)
    {
        if (_exact is not null)
        {
            if (_exact.AsRational is { IsInteger: true } r)
            {
                result = r.Numerator;
                return true;
            }
            result = default;
            return false;
        }
        double rounded = Math.Round(_approx);
        if (Math.Abs(_approx - rounded) < 1e-9 && Math.Abs(_approx) < 1e18)
        {
            result = new BigInteger(rounded);
            return true;
        }
        result = default;
        return false;
    }

    private static Value Fallback(Exact? exact, Func<double> approx) => exact is not null ? FromExact(exact) : FromDouble(approx());

    // ----- arithmetic -----

    public static Value operator +(Value a, Value b)
        => a.IsExact && b.IsExact ? FromExact(a._exact! + b._exact!) : FromDouble(a.ToDouble() + b.ToDouble());

    public static Value operator -(Value a, Value b)
        => a.IsExact && b.IsExact ? FromExact(a._exact! - b._exact!) : FromDouble(a.ToDouble() - b.ToDouble());

    public static Value operator -(Value a) => a.IsExact ? FromExact(-a._exact!) : FromDouble(-a._approx);

    public static Value operator *(Value a, Value b)
        => a.IsExact && b.IsExact ? FromExact(a._exact! * b._exact!) : FromDouble(a.ToDouble() * b.ToDouble());

    public static Value operator /(Value a, Value b)
    {
        if (b.IsZero) throw new MathErrorException("Division by zero");
        if (a.IsExact && b.IsExact)
            return Fallback(Numerics.Exact.TryDivide(a._exact!, b._exact!), () => a.ToDouble() / b.ToDouble());
        return FromDouble(a.ToDouble() / b.ToDouble());
    }

    // Past this an exact result is impossible anyway, and TryPowInt's repeated squaring abandons
    // the attempt after a handful of steps, so the cap costs nothing.
    private const int MaxExactExponent = 100_000;

    public static Value Power(Value @base, Value exponent)
    {
        if (@base.IsExact && exponent._exact?.AsRational is { } e)
        {
            if (@base.IsZero)
            {
                if (e.IsNegative) throw new MathErrorException("Division by zero");
                return e.IsZero ? One : Zero;
            }
            // The range is checked before the absolute value is taken: TryGetInt32 accepts
            // int.MinValue and Math.Abs(int.MinValue) throws, so "2^-2147483648" used to escape
            // the calculator as an unhandled OverflowException — during live preview, before "=".
            if (e.TryGetInt32(out int k) && k >= -MaxExactExponent && k <= MaxExactExponent)
            {
                var pow = Numerics.Exact.TryPowInt(@base._exact!, Math.Abs(k));
                if (pow is not null && k < 0) pow = Numerics.Exact.TryDivide(Numerics.Exact.One, pow);
                if (pow is not null) return FromExact(pow);
            }
            else if (e.Numerator > -64 && e.Numerator < 64 && e.Denominator <= 64)
            {
                // a^(p/q) = (a^p)^(1/q): exact whenever the root is a clean surd/rational.
                int p = (int)e.Numerator, q = (int)e.Denominator;
                var inner = Numerics.Exact.TryPowInt(@base._exact!, Math.Abs(p));
                if (inner is not null && p < 0) inner = Numerics.Exact.TryDivide(Numerics.Exact.One, inner);
                if (inner is not null)
                {
                    var root = TryExactRoot(inner, q);
                    if (root is not null) return FromExact(root);
                }
            }
        }
        double baseValue = @base.ToDouble(), exponentValue = exponent.ToDouble();
        double result = Math.Pow(baseValue, exponentValue);
        // Math.Pow is NaN for every negative base with a fractional exponent, but a^(p/q) with an
        // odd q is a perfectly real number: (−2)^(2/3) is +∛4, not "Math ERROR".
        if (double.IsNaN(result) && baseValue < 0
            && exponent._exact?.AsRational is { } rational && !rational.Denominator.IsEven)
        {
            double magnitude = Math.Pow(-baseValue, exponentValue);
            result = rational.Numerator.IsEven ? magnitude : -magnitude;
        }
        return FromDouble(result);
    }


    /// <summary>Principal n-th root (n ≥ 1). Odd n accepts negative radicands.</summary>
    public static Value NthRoot(Value index, Value radicand)
    {
        if (index.TryGetInteger(out var nBig) && nBig >= 1 && nBig <= 512)
        {
            int n = (int)nBig;
            bool negative = radicand.IsExact ? radicand._exact!.Sign < 0 : radicand._approx < 0;
            if (negative)
            {
                if (n % 2 == 0) throw new MathErrorException("Even root of a negative number");
                return -NthRoot(index, -radicand);
            }
            if (radicand.IsExact)
            {
                var root = TryExactRoot(radicand._exact!, n);
                if (root is not null) return FromExact(root);
            }
            return FromDouble(Math.Pow(radicand.ToDouble(), 1.0 / n));
        }
        return Power(radicand, One / index);
    }

    public static Value Sqrt(Value a) => NthRoot(FromInteger(2), a);

    private static Exact? TryExactRoot(Exact a, int n)
    {
        if (n == 1) return a;
        if (n == 2) return Numerics.Exact.TrySqrt(a);
        if (n % 2 == 0)
        {
            var half = Numerics.Exact.TryNthRoot(a, n / 2);
            return half is null ? null : Numerics.Exact.TrySqrt(half);
        }
        return Numerics.Exact.TryNthRoot(a, n);
    }

    public static Value Abs(Value a)
    {
        if (a.IsExact) return a._exact!.Sign < 0 ? -a : a;
        return FromDouble(Math.Abs(a._approx));
    }

    // ----- combinatorics -----

    // An argument larger than this is a typo, not a calculation. The size guard inside each loop
    // stops the arithmetic long before the count matters, so this only keeps nonsense from spinning.
    private const int MaxCombinatoricInput = 1_000_000;

    private static int RequireCount(Value v, string what)
    {
        if (!v.TryGetInteger(out var n) || n.Sign < 0)
            throw new MathErrorException($"{what} requires a non-negative integer");
        if (n > MaxCombinatoricInput) throw new MathErrorException($"{what} argument too large");
        return (int)n;
    }

    /// <summary>Abandons a growing integer product once it leaves the exactly representable range.</summary>
    private static void RequireInBounds(BigInteger running, string what)
    {
        if (running.GetBitLength() > Numerics.Exact.MaxRationalBits)
            throw new MathErrorException($"{what} result is too large");
    }

    // These three are integer-in, integer-out and run entirely in BigInteger: the only limit is
    // how large a result can still be kept exact, so 200! (375 digits) and 200 nCr 100 both work.
    public static Value Factorial(Value a)
    {
        int n = RequireCount(a, "Factorial");
        if (n >= Factorials.Length) throw new MathErrorException("Factorial result is too large");
        return FromExact(Numerics.Exact.FromInteger(Factorials[n]));
    }

    /// <summary>Every factorial that can be kept exact (some 400), so X! inside a Σ is a lookup.</summary>
    private static readonly BigInteger[] Factorials = BuildFactorials();

    private static BigInteger[] BuildFactorials()
    {
        var table = new List<BigInteger>();
        var running = BigInteger.One;
        while (running.GetBitLength() <= Numerics.Exact.MaxRationalBits)
        {
            table.Add(running);
            running *= table.Count;
        }
        return table.ToArray();
    }

    public static Value Permutation(Value n, Value r)
    {
        int ni = RequireCount(n, "nPr"), ri = RequireCount(r, "nPr");
        if (ri > ni) throw new MathErrorException("nPr requires r ≤ n");
        BigInteger result = BigInteger.One;
        for (int i = ni - ri + 1; i <= ni; i++)
        {
            result *= i;
            RequireInBounds(result, "nPr");
        }
        return FromExact(Numerics.Exact.FromInteger(result));
    }

    public static Value Combination(Value n, Value r)
    {
        int ni = RequireCount(n, "nCr"), ri = RequireCount(r, "nCr");
        if (ri > ni) throw new MathErrorException("nCr requires r ≤ n");
        ri = Math.Min(ri, ni - ri);
        BigInteger result = BigInteger.One;
        for (int i = 1; i <= ri; i++)
        {
            result = result * (ni - ri + i) / i;
            RequireInBounds(result, "nCr");
        }
        return FromExact(Numerics.Exact.FromInteger(result));
    }

    // ----- transcendental functions -----

    // The results are stored as computed, not quantised: rounding sin/cos to 14 digits before
    // storing them perturbed the value by ~1e-14, which any later subtraction or division exposed
    // (1 − cos(0.001) came out wrong from its 8th digit). Exactly representable angles are already
    // handled by ExactFunctions, which is what makes sin(π) exactly 0.
    public static Value Sin(Value angle, bool radians)
        => ExactFunctions.TrySin(angle, radians, out var exact) ? exact : FromDouble(Math.Sin(ToRadians(angle, radians)));

    public static Value Cos(Value angle, bool radians)
        => ExactFunctions.TryCos(angle, radians, out var exact) ? exact : FromDouble(Math.Cos(ToRadians(angle, radians)));

    public static Value Tan(Value angle, bool radians)
    {
        if (ExactFunctions.TryTan(angle, radians, out var exact)) return exact;
        double rad = ToRadians(angle, radians);
        if (Math.Abs(Math.Cos(rad)) < 1e-15) throw new MathErrorException("tan is undefined here");
        return FromDouble(Math.Tan(rad));
    }

    public static Value Asin(Value x, bool radians)
        => ExactFunctions.TryAsin(x, radians, out var exact) ? exact : FromDouble(FromRadians(Math.Asin(x.ToDouble()), radians));

    public static Value Acos(Value x, bool radians)
        => ExactFunctions.TryAcos(x, radians, out var exact) ? exact : FromDouble(FromRadians(Math.Acos(x.ToDouble()), radians));

    public static Value Atan(Value x, bool radians)
        => ExactFunctions.TryAtan(x, radians, out var exact) ? exact : FromDouble(FromRadians(Math.Atan(x.ToDouble()), radians));

    public static Value Sinh(Value x) => FromDouble(Math.Sinh(x.ToDouble()));
    public static Value Cosh(Value x) => FromDouble(Math.Cosh(x.ToDouble()));
    public static Value Tanh(Value x) => FromDouble(Math.Tanh(x.ToDouble()));
    public static Value Asinh(Value x) => FromDouble(Math.Asinh(x.ToDouble()));
    public static Value Acosh(Value x) => FromDouble(Math.Acosh(x.ToDouble()));
    public static Value Atanh(Value x) => FromDouble(Math.Atanh(x.ToDouble()));

    public static Value Exp(Value x) => x.IsZero ? One : FromDouble(Math.Exp(x.ToDouble()));

    public static Value Ln(Value x)
    {
        if (x._exact is { } e && e.Equals(Numerics.Exact.One)) return Zero;
        return FromDouble(NaturalLog(x));
    }

    public static Value Log10(Value x)
    {
        if (ExactFunctions.TryLog10(x, out var exact)) return exact;
        if (OutsideDoubleRange(x, out var rational))
            return FromDouble(BigInteger.Log10(rational.Numerator) - BigInteger.Log10(rational.Denominator));
        return FromDouble(Math.Log10(x.ToDouble()));
    }

    public static Value LogBase(Value @base, Value x)
    {
        if (ExactFunctions.TryLogBase(@base, x, out var exact)) return exact;
        // Checked on the exact value: 10^-400 is a valid base although it underflows to 0.
        bool valid = @base._exact is { } b
            ? b.Sign > 0 && !b.Equals(Numerics.Exact.One)
            : @base._approx > 0 && @base._approx != 1;
        if (!valid) throw new MathErrorException("Invalid logarithm base");
        return FromDouble(NaturalLog(x) / NaturalLog(@base));
    }

    /// <summary>
    /// ln taken from the rational itself when the value is too large or too small for a double.
    /// ln(200!) is 863, a perfectly ordinary number, even though 200! itself overflows.
    /// </summary>
    private static double NaturalLog(Value x)
    {
        if (OutsideDoubleRange(x, out var rational))
            return BigInteger.Log(rational.Numerator) - BigInteger.Log(rational.Denominator);
        return Math.Log(x.ToDouble());
    }

    private static bool OutsideDoubleRange(Value x, out BigRational rational)
    {
        rational = default;
        double approximation = x.ToDouble();
        if (double.IsFinite(approximation) && approximation != 0) return false;
        if (x._exact?.AsRational is not { Sign: > 0 } r) return false;
        rational = r;
        return true;
    }

    private static double ToRadians(Value angle, bool radians) => radians ? angle.ToDouble() : angle.ToDouble() * Math.PI / 180.0;
    private static double FromRadians(double rad, bool radians) => radians ? rad : rad * 180.0 / Math.PI;

    public override string ToString() => _exact?.ToString() ?? _approx.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}
