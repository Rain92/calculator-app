using System.Globalization;

namespace Calculator.Core.Numerics;

/// <summary>Decimal ("D" mode) formatting, of a decimal or — without losing digits — of an exact rational.</summary>
public static class NumberFormat
{
    /// <summary>Significant digits shown for a value that is not a plain integer, unless it is a large one.</summary>
    public const int DisplayDigits = 10;

    /// <summary>
    /// Decimals a large value keeps in any case, as far as <see cref="PlainIntegerDigits"/> allows:
    /// 1234567890.5 in ten digits is 1234567891, which looks like an integer and is not even the right one.
    /// </summary>
    private const int LeastDecimals = 4;

    /// <summary>Numbers of up to this many digits are printed in full rather than in E notation.</summary>
    public const int PlainIntegerDigits = 15;

    // The largest and the smallest power of ten written without an exponent, for a value that is not an
    // integer: 12345678901234.5, which has just one decimal left, and 0.0001.
    private const int LargestPlainExponent = PlainIntegerDigits - 2;
    private const int SmallestPlainExponent = -4;

    // A value is an integer when that is what its first 20 digits say. A calculated one has some 30.
    private static readonly Real IntegerTolerance = Real.ScaleB(1, -20);
    private static readonly Real LargestPlainInteger = Real.ScaleB(1, PlainIntegerDigits);

    /// <summary>
    /// Display string for a value: integers without a decimal point, otherwise 10 significant digits,
    /// or up to 15 for the sake of the decimals, switching to E notation for very large or very small values.
    /// </summary>
    public static string FormatDecimal(Real value)
    {
        if (!Real.IsFinite(value)) return "Math ERROR";
        if (value == Real.Zero) return "0";
        var size = Real.Abs(value);
        var integer = Real.Round(value);
        if (size < LargestPlainInteger && integer != Real.Zero && Real.Abs(value - integer) <= size * IntegerTolerance)
            return ((long)integer).ToString(CultureInfo.InvariantCulture);

        int magnitude = Real.ILogB(size);
        bool large = magnitude > LargestPlainExponent;
        var (mantissa, exponent) = RealMath.Round(value,
            large ? DisplayDigits : Math.Clamp(magnitude + 1 + LeastDecimals, DisplayDigits, PlainIntegerDigits));
        string digits = mantissa.ToString(CultureInfo.InvariantCulture).TrimEnd('0');
        string sign = value < Real.Zero ? "-" : "";
        if (large || exponent < SmallestPlainExponent)
            return $"{sign}{WithPoint(digits, 1)}E{(exponent < 0 ? "-" : "+")}{Math.Abs(exponent).ToString(CultureInfo.InvariantCulture)}";
        return exponent < 0 ? $"{sign}0.{new string('0', -exponent - 1)}{digits}" : sign + WithPoint(digits, exponent + 1);
    }

    /// <summary>The digits with a decimal point after the given number of them, unless none is needed.</summary>
    private static string WithPoint(string digits, int integerDigits)
        => digits.Length <= integerDigits ? digits.PadRight(integerDigits, '0') : $"{digits[..integerDigits]}.{digits[integerDigits..]}";

    /// <summary>Display string for an exact rational. Integers print every digit they have.</summary>
    public static string FormatExact(BigRational value)
        => value.IsInteger && IntegerMath.DigitCount(value.Numerator) <= PlainIntegerDigits
            ? value.Numerator.ToString(CultureInfo.InvariantCulture)
            : FormatDecimal(value.ToReal());
}
