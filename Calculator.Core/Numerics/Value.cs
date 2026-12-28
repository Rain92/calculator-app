using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>
/// The result of evaluating (part of) an expression: either an <see cref="Exact"/> symbolic
/// number or a decimal approximation of 34 digits. Every operation stays exact as long as the
/// mathematics allows and silently degrades to a decimal otherwise, so "√2 × √2" is exactly 2
/// while "sin(1)" is a decimal.
/// <para>
/// A decimal that is an integer, or zero, to within its own rounding error becomes that integer:
/// sin(2)²+cos(2)² is 1, not 0.999…9, and taking 1 from it leaves 0, not 10⁻³⁴.
/// </para>
/// </summary>
public readonly struct Value
{
    // Before the values below, whose construction makes use of them.
    private static readonly Real Half = (Real)0.5m;
    private static readonly Real LargestSettled = Real.ScaleB(1, 15);   // beyond, the noise itself nears whole units
    private static readonly Real IntegerTolerance = Real.ScaleB(1, -9);
    private static readonly Real LargestInteger = Real.ScaleB(1, 18);

    public static readonly Value Zero = FromExact(Exact.Zero);
    public static readonly Value One = FromExact(Exact.One);
    public static readonly Value Pi = FromExact(Exact.Pi);
    public static readonly Value E = FromReal(Real.E);

    private readonly Exact? _exact;
    private readonly Real _approx;

    private Value(Exact? exact, Real approx)
    {
        _exact = exact;
        _approx = approx;
    }

    public Exact? Exact => _exact;
    public bool IsExact => _exact is not null;
    public bool IsZero => _exact?.IsZero ?? _approx == Real.Zero;
    public Real ToReal() => _exact?.ToReal() ?? _approx;

    /// <summary>The nearest double; ±∞ or 0 for a value outside its range, which is much smaller than that of a value.</summary>
    public double ToDouble() => (double)ToReal();

    public static Value FromReal(Real r)
    {
        if (!Real.IsFinite(r)) throw new MathErrorException("Result is undefined");
        var size = Real.Abs(r);
        if (size > Half && size < LargestSettled)
        {
            var integer = Real.Round(r);
            if (RealMath.IsNoise(r - integer, size)) r = integer;
        }
        else if (size == Real.Zero) r = Real.Zero;   // not −0, nor one of the many zeros with an exponent
        return new Value(null, r);
    }

    /// <summary>The result of a method that works in doubles, such as a numeric integral.</summary>
    public static Value FromMeasured(double d, double error) => FromReal(RealMath.FromMeasured(d, error));

    public static Value FromExact(Exact e) => e.IsWithinBounds ? new Value(e, Real.Zero) : FromReal(e.ToReal());
    public static Value FromRational(BigRational r) => FromExact(Numerics.Exact.FromRational(r));
    public static Value FromInteger(long n) => FromRational(n);

    /// <summary>The same value as a decimal, whatever it was before.</summary>
    public Value Approximate() => IsExact ? FromReal(ToReal()) : this;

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
        var rounded = Real.Round(_approx);
        if (Real.Abs(_approx - rounded) < IntegerTolerance && Real.Abs(_approx) < LargestInteger)
        {
            result = (BigInteger)(Int128)rounded;
            return true;
        }
        result = default;
        return false;
    }


    // ----- arithmetic -----

    public static Value operator +(Value a, Value b)
        => a.IsExact && b.IsExact ? FromExact(a._exact! + b._exact!) : Add(a.ToReal(), b.ToReal());

    public static Value operator -(Value a, Value b)
        => a.IsExact && b.IsExact ? FromExact(a._exact! - b._exact!) : Add(a.ToReal(), -b.ToReal());

    /// <summary>a + b, or 0 when what is left of them is no more than their own rounding error.</summary>
    private static Value Add(Real a, Real b)
    {
        var sum = a + b;
        return FromReal(RealMath.IsNoise(sum, Real.MaxMagnitude(a, b)) ? Real.Zero : sum);
    }

    public static Value operator -(Value a) => a.IsExact ? FromExact(-a._exact!) : FromReal(-a._approx);

    public static Value operator *(Value a, Value b)
        => a.IsExact && b.IsExact ? FromExact(a._exact! * b._exact!) : FromReal(a.ToReal() * b.ToReal());

    public static Value operator /(Value a, Value b)
    {
        if (b.IsZero) throw new MathErrorException("Division by zero");
        if (a.IsExact && b.IsExact && Numerics.Exact.TryDivide(a._exact!, b._exact!) is { } quotient) return FromExact(quotient);
        return FromReal(a.ToReal() / b.ToReal());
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
        // Pow is NaN for every negative base with a fractional exponent, but a^(p/q) with an
        // odd q is a perfectly real number: (−2)^(2/3) is +∛4, not "Math ERROR".
        if (IsNegative(@base) && exponent._exact?.AsRational is { } rational && !rational.Denominator.IsEven)
        {
            var magnitude = PositivePower(-@base, exponent.ToReal());
            return FromReal(rational.Numerator.IsEven ? magnitude : -magnitude);
        }
        return FromReal(PositivePower(@base, exponent.ToReal()));
    }

    /// <summary>
    /// base^exponent for a positive base. Next to 1 it goes through the logarithm of the exact base:
    /// 34 digits of 1+10⁻²⁵/3 leave 9 of the part that matters, which the exponent 10²⁵ brings to the
    /// front.
    /// </summary>
    private static Real PositivePower(Value @base, Real exponent)
        => Real.Abs(exponent) > 1000 && IsNearOne(@base, out _)
            ? Real.Exp(exponent * NaturalLog(@base))
            : Real.Pow(@base.ToReal(), exponent);

    private static bool IsNegative(Value v) => v._exact is { } e ? e.Sign < 0 : v._approx < Real.Zero;

    /// <summary>Principal n-th root (n ≥ 1). Odd n accepts negative radicands.</summary>
    public static Value NthRoot(Value index, Value radicand)
    {
        if (index.TryGetInteger(out var nBig) && nBig >= 1 && nBig <= 512)
        {
            int n = (int)nBig;
            if (IsNegative(radicand))
            {
                if (n % 2 == 0) throw new MathErrorException("Even root of a negative number");
                return -NthRoot(index, -radicand);
            }
            if (radicand.IsExact)
            {
                var root = TryExactRoot(radicand._exact!, n);
                if (root is not null) return FromExact(root);
            }
            return FromReal(Real.RootN(radicand.ToReal(), n));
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
        return FromReal(Real.Abs(a._approx));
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

    // These three are integer-in, integer-out and run in BigInteger as long as the result can be kept
    // exact, so 200! (375 digits) and 200 nCr 100 both work. Beyond that they go on as decimals.
    public static Value Factorial(Value a)
    {
        int n = RequireCount(a, "Factorial");
        if (n < Factorials.Length) return FromExact(Numerics.Exact.FromInteger(Factorials[n]));
        if (n >= DecimalFactorials.Value.Length) throw new MathErrorException("Factorial result is too large");
        return FromReal(DecimalFactorials.Value[n]);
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

    /// <summary>All factorials that are not out of range (some 2,000) as decimals.</summary>
    private static readonly Lazy<Real[]> DecimalFactorials = new(() =>
    {
        // Carried on with 50 digits, so that not one of the 34 is lost on the way.
        const int kept = 50;
        var table = new List<Real>();
        var mantissa = BigInteger.One;
        int exponent = 0;
        for (int n = 1; ; n++)
        {
            var factorial = RealMath.FromScaled(mantissa, -exponent);
            if (!Real.IsFinite(factorial)) return table.ToArray();
            table.Add(factorial);
            mantissa *= n;
            int excess = IntegerMath.DigitCount(mantissa) - kept;
            if (excess <= 0) continue;
            mantissa /= BigInteger.Pow(10, excess);
            exponent += excess;
        }
    });

    /// <summary>ln(n!), also for an n whose factorial is far beyond anything representable.</summary>
    internal static Real LogFactorial(BigInteger n)
    {
        if (n < Factorials.Length) return Real.Log(DecimalFactorials.Value[(int)n]);
        var x = RealMath.FromInteger(n);   // Stirling's series; from n = 400 on the next term is below 10⁻³⁵
        Real sum = (x + Half) * Real.Log(x) - x + Real.Log(2 * Real.Pi) / 2, power = x;
        foreach (var (numerator, denominator) in StirlingTerms)
        {
            sum += (Real)numerator / (denominator * power);
            power *= x * x;
        }
        return sum;
    }

    private static readonly (int Numerator, int Denominator)[] StirlingTerms =
        { (1, 12), (-1, 360), (1, 1260), (-1, 1680), (1, 1188), (-691, 360360) };

    /// <summary>
    /// nPr or nCr as a decimal, for results too large to be exact and for a caller that needs very
    /// many of them; null when the result is out of range or the arguments are not valid counts.
    /// </summary>
    internal static Value? ApproximateArrangements(Value n, Value r, bool ordered)
    {
        if (!n.TryGetInteger(out var nBig) || !r.TryGetInteger(out var rBig)) return null;
        if (rBig.Sign < 0 || rBig > nBig || nBig > MaxCombinatoricInput) return null;
        int ni = (int)nBig, ri = (int)rBig;
        var table = DecimalFactorials.Value;
        Real result;
        if (ni < table.Length)
        {
            result = table[ni] / table[ni - ri];
            if (!ordered) result /= table[ri];
        }
        else
        {
            var log = LogFactorial(ni) - LogFactorial(ni - ri);
            result = Real.Exp(ordered ? log : log - LogFactorial(ri));
        }
        return Real.IsFinite(result) ? FromReal(result) : null;
    }

    public static Value Permutation(Value n, Value r)
    {
        int ni = RequireCount(n, "nPr"), ri = RequireCount(r, "nPr");
        if (ri > ni) throw new MathErrorException("nPr requires r ≤ n");
        BigInteger result = BigInteger.One;
        for (int i = ni - ri + 1; i <= ni; i++)
        {
            result *= i;
            if (!FitsExact(result)) return ApproximateArrangements(n, r, ordered: true) ?? throw new MathErrorException("nPr result is too large");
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
            if (!FitsExact(result)) return ApproximateArrangements(n, r, ordered: false) ?? throw new MathErrorException("nCr result is too large");
        }
        return FromExact(Numerics.Exact.FromInteger(result));
    }

    private static bool FitsExact(BigInteger running) => running.GetBitLength() <= Numerics.Exact.MaxRationalBits;

    // ----- transcendental functions -----

    // The results are stored as computed, not quantised: rounding sin/cos to 14 digits before
    // storing them perturbed the value by ~1e-14, which any later subtraction or division exposed
    // (1 − cos(0.001) came out wrong from its 8th digit). Exactly representable angles are already
    // handled by ExactFunctions, which is what makes sin(π) exactly 0.
    public static Value Sin(Value angle, bool radians)
        => ExactFunctions.TrySin(angle, radians, out var exact) ? exact : FromReal(SinOf(angle, radians, quarterTurns: 0));

    public static Value Cos(Value angle, bool radians)
        => ExactFunctions.TryCos(angle, radians, out var exact) ? exact : FromReal(SinOf(angle, radians, quarterTurns: 1));

    /// <summary>sin of the angle plus a number of quarter turns, so that cos is sin one quarter further on.</summary>
    private static Real SinOf(Value angle, bool radians, int quarterTurns)
    {
        var rest = ReduceAngle(angle, radians, out int quadrant);
        return ((quadrant + quarterTurns) % 4) switch
        {
            0 => Real.Sin(rest),
            1 => Real.Cos(rest),
            2 => -Real.Sin(rest),
            _ => -Real.Cos(rest),
        };
    }

    public static Value Tan(Value angle, bool radians)
    {
        if (ExactFunctions.TryTan(angle, radians, out var exact)) return exact;
        var tan = Real.Tan(ReduceAngle(angle, radians, out int quadrant));
        if (quadrant % 2 == 0) return FromReal(tan);
        if (tan == Real.Zero) throw new MathErrorException("tan is undefined here");
        return FromReal(-1 / tan);
    }

    /// <summary>
    /// The angle in radians, brought between −π/4 and π/4 by taking off whole quarter turns, which are
    /// counted in <paramref name="quadrant"/> (0 to 3). An exact angle is reduced exactly: π/180 times
    /// 10¹²+1 is known to fewer digits than the 1° that is left of it. Of any other angle nothing is
    /// left, rather than its rounding error, when it is a whole number of quarter turns.
    /// </summary>
    private static Real ReduceAngle(Value angle, bool radians, out int quadrant)
    {
        if (ExactFunctions.TryExactDegrees(angle, radians, out var degrees))
        {
            var quarters = (degrees / 90 + new BigRational(1, 2)).Floor();
            quadrant = (int)(((quarters % 4) + 4) % 4);
            return (degrees - quarters * (BigRational)90).ToReal() * Real.Pi / 180;
        }

        quadrant = 0;
        var size = angle.ToReal();
        if (radians)
        {
            if (Real.Abs(size) < SmallAngle) return size;
            if (angle._exact?.AsRational is not { } r) return WithoutNoise(RealMath.ReduceRadians(size, out quadrant));
            // 34 digits hold every integer of up to 34 digits, but of 10⁹+1/3 only 24 after the point.
            return Real.Abs(size) < LargeAngle || (r.IsInteger && Real.Abs(size) < LargestInteger)
                ? RealMath.ReduceRadians(size, out quadrant)
                : RealMath.ReduceRadians(r.Numerator, r.Denominator, 0, out quadrant);
        }

        var withinTurn = Real.Ieee754Remainder(size, 360);   // exact, unlike a division
        var turns = Real.Round(withinTurn / 90);
        quadrant = ((int)turns + 4) % 4;
        return WithoutNoise(withinTurn - 90 * turns) * Real.Pi / 180;

        Real WithoutNoise(Real rest) => RealMath.IsNoise(rest, size) ? Real.Zero : rest;
    }

    private static readonly Real SmallAngle = (Real)0.78m;   // just below π/4
    private static readonly Real LargeAngle = 100;

    public static Value Asin(Value x, bool radians)
        => ExactFunctions.TryAsin(x, radians, out var exact) ? exact : FromReal(FromRadians(Real.Asin(x.ToReal()), radians));

    public static Value Acos(Value x, bool radians)
        => ExactFunctions.TryAcos(x, radians, out var exact) ? exact : FromReal(FromRadians(Real.Acos(x.ToReal()), radians));

    public static Value Atan(Value x, bool radians)
        => ExactFunctions.TryAtan(x, radians, out var exact) ? exact : FromReal(FromRadians(Real.Atan(x.ToReal()), radians));

    public static Value Sinh(Value x) => FromReal(Real.Sinh(x.ToReal()));
    public static Value Cosh(Value x) => FromReal(Real.Cosh(x.ToReal()));
    public static Value Tanh(Value x) => FromReal(Real.Tanh(x.ToReal()));
    public static Value Asinh(Value x) => FromReal(Real.Asinh(x.ToReal()));
    public static Value Acosh(Value x) => FromReal(Real.Acosh(x.ToReal()));
    public static Value Atanh(Value x) => FromReal(Real.Atanh(x.ToReal()));

    public static Value Exp(Value x) => x.IsZero ? One : FromReal(Real.Exp(x.ToReal()));

    public static Value Ln(Value x)
    {
        if (x._exact is { } e && e.Equals(Numerics.Exact.One)) return Zero;
        return FromReal(NaturalLog(x));
    }

    public static Value Log10(Value x)
    {
        if (ExactFunctions.TryLog10(x, out var exact)) return exact;
        return FromReal(IsNearOne(x, out var distance) ? Real.Log10P1(distance) : Real.Log10(x.ToReal()));
    }

    public static Value LogBase(Value @base, Value x)
    {
        if (ExactFunctions.TryLogBase(@base, x, out var exact)) return exact;
        // Checked on the exact value: 1+10⁻⁴⁰ is a valid base although it rounds to 1.
        bool valid = @base._exact is { } b
            ? b.Sign > 0 && !b.Equals(Numerics.Exact.One)
            : @base._approx > Real.Zero && @base._approx != Real.One;
        if (!valid) throw new MathErrorException("Invalid logarithm base");
        return FromReal(NaturalLog(x) / NaturalLog(@base));
    }

    /// <summary>
    /// ln x. Next to 1 it is taken from the distance to 1, which 34 digits of the value itself have
    /// mostly lost: ln(1+10⁻⁴⁰) is 10⁻⁴⁰ and not 0.
    /// </summary>
    private static Real NaturalLog(Value x)
        => IsNearOne(x, out var distance) ? Real.LogP1(distance) : Real.Log(x.ToReal());

    /// <summary>
    /// Sign and ln|x| of a value, for arithmetic on numbers whose size is out of range. The
    /// logarithm of zero is −∞.
    /// </summary>
    internal static (int Sign, Real Log) SignAndLog(Value x)
    {
        if (x.IsZero) return (0, Real.NegativeInfinity);
        return IsNegative(x) ? (-1, NaturalLog(-x)) : (1, NaturalLog(x));
    }

    /// <summary>True for an exact rational close to 1 but not equal to it, with x − 1 to full precision.</summary>
    private static bool IsNearOne(Value x, out Real distance)
    {
        distance = Real.Zero;
        if (x._exact?.AsRational is not { } r || r.IsOne) return false;
        distance = (r - BigRational.One).ToReal();
        return Real.Abs(distance) < Half;
    }

    private static Real FromRadians(Real rad, bool radians) => radians ? rad : rad * 180 / Real.Pi;

    public override string ToString() => _exact?.ToString() ?? _approx.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
}
