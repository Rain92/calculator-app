using System.Globalization;

namespace Calculator.Core.Numerics;

/// <summary>Decimal ("D" mode) formatting of a double, with floating-point noise suppression.</summary>
public static class NumberFormat
{
    private const int RoundingDigits = 12;

    /// <summary>Round to 12 significant digits and squash values below 1e-14 to exactly 0.</summary>
    public static double RoundResult(double value)
    {
        if (value == 0 || double.IsNaN(value) || double.IsInfinity(value)) return value;
        if (Math.Abs(value) < 1e-14) return 0;
        double magnitude = Math.Floor(Math.Log10(Math.Abs(value))) + 1;
        double scale = Math.Pow(10, RoundingDigits - magnitude);
        return Math.Round(value * scale) / scale;
    }

    /// <summary>
    /// Display string for a double: integers without a decimal point (up to 15 digits),
    /// otherwise 10 significant digits, switching to E notation for very large/small values.
    /// </summary>
    public static string FormatDecimal(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "Math ERROR";
        value = RoundResult(value);
        if (value == 0) return "0";
        double abs = Math.Abs(value);
        if (abs < 1e15 && abs > 1e-10 && value == Math.Truncate(value))
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        return value.ToString("G10", CultureInfo.InvariantCulture);
    }

    /// <summary>Rounds trig results to 14 significant digits so sin(π) is exactly 0.</summary>
    public static double RoundTrig(double value)
    {
        if (Math.Abs(value) < 1e-14) return 0.0;
        double magnitude = Math.Floor(Math.Log10(Math.Abs(value))) + 1;
        double scale = Math.Pow(10, 14 - magnitude);
        return Math.Round(value * scale) / scale;
    }
}
