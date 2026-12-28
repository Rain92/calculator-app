global using Real = System.Numerics.Decimal128;

using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>
/// What <see cref="Real"/> — the 34-digit decimal that stands in for a number without an exact form —
/// does not bring along itself: the way to and from big integers, and a reduction of angles.
/// </summary>
internal static class RealMath
{
    /// <summary>Significant digits of a <see cref="Real"/>.</summary>
    public const int Digits = 34;

    /// <summary>
    /// How far, in proportion, a calculated value may be off. One operation is good to 5·10⁻³⁴; this
    /// allows for a chain of them, and for the exponent that ℯˣ and xʸ multiply an error by.
    /// </summary>
    private const int NoiseExponent = -31;

    /// <summary>True when <paramref name="rest"/> is no more than the rounding error of a value of the given size.</summary>
    public static bool IsNoise(Real rest, Real size) => Real.Abs(rest) <= Real.ScaleB(Real.Abs(size), NoiseExponent);

    // The widest power of ten below the limit of an Int128, 1.7·10³⁸.
    private const int WorkingDigits = 37;

    public static Real FromInteger(BigInteger n) => FromScaled(n, 0);

    /// <summary>n / 10^scale.</summary>
    public static Real FromScaled(BigInteger n, int scale)
    {
        int excess = BigInteger.Abs(n).GetBitLength() <= 126 ? 0 : IntegerMath.DigitCount(n) - WorkingDigits;
        if (excess > 0) n /= BigInteger.Pow(10, excess);
        var value = (Real)(Int128)n;
        return excess == scale ? value : Real.ScaleB(value, excess - scale);
    }

    public static Real FromRational(BigRational r)
    {
        // Up to 112 bits an integer converts without rounding, and the division rounds once.
        if (BigInteger.Abs(r.Numerator).GetBitLength() <= 112 && r.Denominator.GetBitLength() <= 112)
            return r.Denominator.IsOne ? (Real)(Int128)r.Numerator : (Real)(Int128)r.Numerator / (Real)(Int128)r.Denominator;
        int shift = WorkingDigits - (IntegerMath.DigitCount(r.Numerator) - IntegerMath.DigitCount(r.Denominator));
        var quotient = shift >= 0
            ? r.Numerator * BigInteger.Pow(10, shift) / r.Denominator
            : r.Numerator / (r.Denominator * BigInteger.Pow(10, -shift));
        return FromScaled(quotient, shift);
    }

    /// <summary>The value as coefficient · 10^exponent with a coefficient of 34 digits; not for zero.</summary>
    public static (Int128 Coefficient, int Exponent) Split(Real x)
    {
        int exponent = Real.ILogB(x) - (Digits - 1);
        return ((Int128)Real.ScaleB(x, -exponent), exponent);
    }

    /// <summary>
    /// The first digits of |x| as an integer, rounded half up, and the power of ten of the leading one:
    /// 0.0012345 to 3 digits is (123, −3).
    /// </summary>
    public static (Int128 Mantissa, int Exponent) Round(Real x, int digits)
    {
        var (coefficient, exponent) = Split(Real.Abs(x));
        var divisor = PowerOfTen(Digits - digits);
        var mantissa = (coefficient + divisor / 2) / divisor;
        int leading = exponent + Digits - 1;
        // 9.99 to two digits is 10, one digit too many.
        return mantissa == PowerOfTen(digits) ? (mantissa / 10, leading + 1) : (mantissa, leading);
    }

    /// <summary>
    /// A measured value with the digits that stand clear of its error, of which there are at most 15 —
    /// the ones after them are the binary noise of a double. The digits in front of the point stay, up
    /// to the 10 of the display: 8755604 with two uncertain digits is no 8755600.
    /// </summary>
    public static Real FromMeasured(double d, double error)
    {
        if (d == 0 || !double.IsFinite(d)) return (Real)d;
        int integerDigits = (int)Math.Clamp(Math.Floor(Math.Log10(Math.Abs(d))) + 1, 1, NumberFormat.DisplayDigits);
        int digits = (int)Math.Clamp(-Math.Log10(Math.Abs(error / d)), integerDigits, 15);
        var (mantissa, exponent) = Round((Real)d, digits);
        var rounded = Real.ScaleB((Real)mantissa, exponent - (digits - 1));
        return d < 0 ? -rounded : rounded;
    }

    private static Int128 PowerOfTen(int n)
    {
        Int128 power = 1;
        for (; n > 0; n--) power *= 10;
        return power;
    }

    // ----- angles -----

    // π/2 in two parts. The first is short enough for its product with a number of quarter turns up to
    // 10¹⁰ to be exact, so the subtraction is exact as well; the second makes up for the other digits.
    private static readonly Real QuarterTurnHead = Real.Parse("1.570796326794896619231", CultureInfo.InvariantCulture);
    private static readonly Real QuarterTurnTail = Real.Parse("3.216916397514420985846996875529105E-22", CultureInfo.InvariantCulture);
    private static readonly Real LargestQuickAngle = Real.ScaleB(1, 10);

    /// <summary>
    /// Takes whole quarter turns off an angle in radians and counts them in <paramref name="quadrant"/>
    /// (0 to 3). What is left lies between −π/4 and π/4.
    /// <para>
    /// The sine of .NET 11.0 does this on its own, but loses digits when the fraction of the number is
    /// a binary one, as in 1967442994348.5: 8 of the 34 there, more in larger numbers, and around 10⁴⁰
    /// one result in ten is wrong altogether. Up to π/4 it is right to the last digit.
    /// </para>
    /// </summary>
    public static Real ReduceRadians(Real angle, out int quadrant)
    {
        if (Real.Abs(angle) >= LargestQuickAngle)
        {
            var (coefficient, exponent) = Split(angle);
            return ReduceRadians(coefficient, BigInteger.One, exponent, out quadrant);
        }
        var turns = Real.Round(angle / QuarterTurnHead);
        quadrant = (int)((((long)turns % 4) + 4) % 4);
        return angle - turns * QuarterTurnHead - turns * QuarterTurnTail;
    }

    /// <summary>The same for an angle of any size, given exactly as numerator/denominator · 10^exponent.</summary>
    public static Real ReduceRadians(BigInteger numerator, BigInteger denominator, int exponent, out int quadrant)
    {
        int integerDigits = IntegerMath.DigitCount(numerator) - IntegerMath.DigitCount(denominator) + 1 + exponent;
        // The quotient is known to as many digits as π is, less the ones in front of the point. The
        // rest is wanted to 34 digits, and may start with that many zeros again.
        int scale = integerDigits + 80 <= 120 ? 120 : integerDigits + 80 <= 1200 ? 1200 : 6400;
        var quarter = QuarterTurn(scale);
        int shift = scale + exponent;
        if (shift >= 0) numerator *= BigInteger.Pow(10, shift);
        else denominator *= BigInteger.Pow(10, -shift);
        var angle = numerator / denominator;

        var half = quarter / 2;
        var turns = BigInteger.DivRem(angle + (angle.Sign < 0 ? -half : half), quarter, out _);
        quadrant = (int)(((turns % 4) + 4) % 4);
        return FromScaled(angle - turns * quarter, scale);
    }

    private static readonly ConcurrentDictionary<int, BigInteger> QuarterTurns = new();

    /// <summary>π/2 · 10^digits, by Machin's formula: π/4 = 4·atan(1/5) − atan(1/239).</summary>
    private static BigInteger QuarterTurn(int digits) => QuarterTurns.GetOrAdd(digits, static digits =>
    {
        const int guard = 10;
        var one = BigInteger.Pow(10, digits + guard);
        BigInteger ArcTangentOfReciprocal(int k)
        {
            BigInteger power = one / k, sum = power;
            for (int n = 3; !power.IsZero; n += 2)
            {
                power /= -(k * k);
                sum += power / n;
            }
            return sum;
        }
        return 2 * (4 * ArcTangentOfReciprocal(5) - ArcTangentOfReciprocal(239)) / BigInteger.Pow(10, guard);
    });
}
