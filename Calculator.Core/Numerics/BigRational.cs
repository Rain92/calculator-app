using System.Globalization;
using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>
/// Arbitrary-precision rational number, always kept normalised (denominator &gt; 0, gcd = 1).
/// Decimal literals typed by the user become exact rationals (0.1 = 1/10), which is what makes
/// "0.1 + 0.2 = 0.3" exact instead of a floating-point approximation.
/// </summary>
public readonly struct BigRational : IEquatable<BigRational>, IComparable<BigRational>
{
    public static readonly BigRational Zero = new(BigInteger.Zero, BigInteger.One, normalised: true);
    public static readonly BigRational One = new(BigInteger.One, BigInteger.One, normalised: true);

    public BigInteger Numerator { get; }
    public BigInteger Denominator { get; }

    private BigRational(BigInteger numerator, BigInteger denominator, bool normalised)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

    public BigRational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero) throw new MathErrorException("Division by zero");
        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }
        if (!denominator.IsOne)
        {
            var g = BigInteger.GreatestCommonDivisor(BigInteger.Abs(numerator), denominator);
            if (!g.IsZero && !g.IsOne)
            {
                numerator /= g;
                denominator /= g;
            }
        }
        if (numerator.IsZero) denominator = BigInteger.One;
        Numerator = numerator;
        Denominator = denominator;
    }

    public BigRational(BigInteger integer) : this(integer, BigInteger.One, normalised: true) { }

    public static implicit operator BigRational(long value) => new(new BigInteger(value));
    public static implicit operator BigRational(BigInteger value) => new(value);

    public bool IsZero => Numerator.IsZero;
    public bool IsOne => Numerator.IsOne && Denominator.IsOne;
    public bool IsInteger => Denominator.IsOne;
    public int Sign => Numerator.Sign;
    public bool IsNegative => Numerator.Sign < 0;

    public static BigRational operator +(BigRational a, BigRational b)
    {
        if (a.Denominator == b.Denominator)
            return new(a.Numerator + b.Numerator, a.Denominator);
        return new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);
    }

    public static BigRational operator -(BigRational a, BigRational b) => a + (-b);
    public static BigRational operator -(BigRational a) => new(-a.Numerator, a.Denominator, normalised: true);

    public static BigRational operator *(BigRational a, BigRational b)
        => new(a.Numerator * b.Numerator, a.Denominator * b.Denominator);

    public static BigRational operator /(BigRational a, BigRational b)
    {
        if (b.IsZero) throw new MathErrorException("Division by zero");
        return new(a.Numerator * b.Denominator, a.Denominator * b.Numerator);
    }

    public static bool operator ==(BigRational a, BigRational b) => a.Equals(b);
    public static bool operator !=(BigRational a, BigRational b) => !a.Equals(b);
    public static bool operator <(BigRational a, BigRational b) => a.CompareTo(b) < 0;
    public static bool operator >(BigRational a, BigRational b) => a.CompareTo(b) > 0;
    public static bool operator <=(BigRational a, BigRational b) => a.CompareTo(b) <= 0;
    public static bool operator >=(BigRational a, BigRational b) => a.CompareTo(b) >= 0;

    public BigRational Abs() => IsNegative ? -this : this;
    public BigRational Reciprocal() => new(Denominator, Numerator);

    /// <summary>Integer power with a non-negative exponent.</summary>
    public BigRational Pow(int exponent)
    {
        if (exponent < 0) return Reciprocal().Pow(-exponent);
        return new(BigInteger.Pow(Numerator, exponent), BigInteger.Pow(Denominator, exponent), normalised: true);
    }

    /// <summary>Truncated division remainder, matching C#'s % on doubles (sign follows the dividend).</summary>
    public static BigRational Remainder(BigRational a, BigRational b)
    {
        if (b.IsZero) throw new MathErrorException("Division by zero");
        var q = a / b;
        var truncated = BigInteger.Divide(q.Numerator, q.Denominator); // truncates toward zero
        return a - b * new BigRational(truncated);
    }

    /// <summary>Largest integer ≤ this value.</summary>
    public BigInteger Floor()
    {
        var q = BigInteger.DivRem(Numerator, Denominator, out var rem);
        if (rem.Sign < 0) q -= BigInteger.One;
        return q;
    }

    public bool TryGetInt32(out int value)
    {
        value = 0;
        if (!IsInteger || Numerator < int.MinValue || Numerator > int.MaxValue) return false;
        value = (int)Numerator;
        return true;
    }

    public double ToDouble()
    {
        if (Numerator.IsZero) return 0;
        // Direct conversion overflows to ∞ for astronomically large parts, so each part is shifted
        // into double range *independently* and the exponent difference re-applied afterwards.
        // Shifting both by the same amount would annihilate the smaller one — for an integer-valued
        // rational that means dividing by (1 >> shift) == 0, i.e. ∞ for a perfectly finite value.
        long numBits = BigInteger.Abs(Numerator).GetBitLength();
        long denBits = Denominator.GetBitLength();
        if (numBits <= MaxBits && denBits <= MaxBits)
            return (double)Numerator / (double)Denominator;
        int numShift = (int)Math.Max(0, numBits - MaxBits);
        int denShift = (int)Math.Max(0, denBits - MaxBits);
        double quotient = (double)(Numerator >> numShift) / (double)(Denominator >> denShift);
        return Math.ScaleB(quotient, numShift - denShift);
    }

    // Comfortably inside the 1024-bit exponent range of a double, so neither shifted part
    // overflows and ScaleB is left to decide whether the true value is representable at all.
    private const int MaxBits = 1000;

    /// <summary>Parse a decimal literal such as "12", "0.5", ".5", "5." or "-3.25" exactly.</summary>
    public static BigRational Parse(string literal)
    {
        if (string.IsNullOrEmpty(literal)) throw new FormatException("Empty number");
        bool negative = literal[0] == '-' || literal[0] == '−';
        if (negative) literal = literal[1..];
        int dot = literal.IndexOf('.');
        string digits = dot < 0 ? literal : literal.Remove(dot, 1);
        int scale = dot < 0 ? 0 : literal.Length - dot - 1;
        if (digits.Length == 0 || literal.Count(c => c == '.') > 1 || !digits.All(char.IsDigit))
            throw new FormatException($"Invalid number '{literal}'");
        var num = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
        var result = new BigRational(num, BigInteger.Pow(10, scale));
        return negative ? -result : result;
    }

    public bool Equals(BigRational other) => Numerator == other.Numerator && Denominator == other.Denominator;
    public override bool Equals(object? obj) => obj is BigRational r && Equals(r);
    public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);

    public int CompareTo(BigRational other)
        => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    public override string ToString()
        => IsInteger
            ? Numerator.ToString(CultureInfo.InvariantCulture)
            : $"{Numerator.ToString(CultureInfo.InvariantCulture)}/{Denominator.ToString(CultureInfo.InvariantCulture)}";
}
