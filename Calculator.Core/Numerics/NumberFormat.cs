using System.Globalization;
using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>Decimal ("D" mode) formatting, of a double or — without losing digits — of an exact rational.</summary>
public static class NumberFormat
{
    /// <summary>Significant digits shown for a value that is not a plain integer.</summary>
    public const int DisplayDigits = 10;

    /// <summary>Exact integers up to this many digits are printed in full rather than in E notation.</summary>
    public const int PlainIntegerDigits = 15;

    // Floating-point noise lives in the last two or three digits of a double, so a value is tested
    // for integrality at 12 digits rather than all 15. The rounded value is never printed with
    // more digits than this, which is why the plain-integer branch below stops at 1e12.
    private const int RoundingDigits = 12;

    /// <summary>Round to 12 significant digits, suppressing floating-point noise in the tail.</summary>
    public static double RoundResult(double value)
    {
        if (value == 0 || !double.IsFinite(value)) return value;
        double magnitude = Math.Floor(Math.Log10(Math.Abs(value))) + 1;
        double scale = Math.Pow(10, RoundingDigits - magnitude);
        double scaled = value * scale;
        // Subnormal or near-overflow values cannot be scaled without losing everything.
        if (!double.IsFinite(scale) || scale == 0 || !double.IsFinite(scaled)) return value;
        return Math.Round(scaled) / scale;
    }

    /// <summary>
    /// Display string for a double: integers without a decimal point while every digit of the
    /// integer is one the double still holds, otherwise 10 significant digits, switching to E
    /// notation for very large or very small values.
    /// </summary>
    public static string FormatDecimal(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "Math ERROR";
        if (value == 0) return "0";
        double rounded = RoundResult(value);
        double abs = Math.Abs(rounded);
        // Printing an integer in full is only honest below 1e12: past that the 12-digit rounding
        // above has replaced real digits with zeros, so those values go to E notation instead.
        if (abs >= 1 && abs < 1e12 && rounded == Math.Truncate(rounded))
            return ((long)rounded).ToString(CultureInfo.InvariantCulture);
        // The unrounded value is formatted, so the tail is rounded once rather than twice
        // (12 digits and then 10 puts the last displayed digit of √500 out by one).
        return value.ToString("G10", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Display string for an exact rational. Integers print every digit they have, and values
    /// outside the range of a double (200! is 375 digits long) still get a correct mantissa and
    /// exponent because nothing here goes through a double.
    /// </summary>
    public static string FormatExact(BigRational value)
    {
        if (value.IsZero) return "0";
        if (value.IsInteger && IntegerMath.DigitCount(value.Numerator) <= PlainIntegerDigits)
            return value.Numerator.ToString(CultureInfo.InvariantCulture);
        double approximation = value.ToDouble();
        if (double.IsFinite(approximation) && approximation != 0) return FormatDecimal(approximation);
        return Scientific(value);
    }

    /// <summary>10 significant digits plus an exponent, computed from the rational itself.</summary>
    private static string Scientific(BigRational value)
    {
        var numerator = BigInteger.Abs(value.Numerator);
        var denominator = value.Denominator;
        // Digit counts bracket the exponent to within one; the loop below corrects it, including
        // the case where rounding carries 9.999999999 up to 10.
        int exponent = IntegerMath.DigitCount(numerator) - IntegerMath.DigitCount(denominator);
        BigInteger digits = BigInteger.Zero;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            digits = RoundedDigits(numerator, denominator, DisplayDigits - 1 - exponent);
            int length = IntegerMath.DigitCount(digits);
            if (length == DisplayDigits) break;
            exponent += length - DisplayDigits;
        }

        string text = digits.ToString(CultureInfo.InvariantCulture);
        string fraction = text[1..].TrimEnd('0');
        string mantissa = fraction.Length == 0 ? text[..1] : $"{text[..1]}.{fraction}";
        string sign = exponent < 0 ? "-" : "+";
        return $"{(value.IsNegative ? "-" : "")}{mantissa}E{sign}{Math.Abs(exponent).ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>round(numerator · 10^shift / denominator) for non-negative operands.</summary>
    private static BigInteger RoundedDigits(BigInteger numerator, BigInteger denominator, int shift)
    {
        if (shift >= 0) numerator *= BigInteger.Pow(10, shift);
        else denominator *= BigInteger.Pow(10, -shift);
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        return remainder * 2 >= denominator ? quotient + BigInteger.One : quotient;
    }
}
