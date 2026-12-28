using Calculator.Core.Numerics;
using Xunit;

namespace Calculator.Tests;

/// <summary>Decimal (D-mode) formatting and floating-point noise suppression.</summary>
public class FormattingTests
{
    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(1.0, "1")]
    [InlineData(100.0, "100")]
    [InlineData(-5.0, "-5")]
    [InlineData(3.14159265358979, "3.141592654")]
    [InlineData(2.71828182845905, "2.718281828")]
    [InlineData(0.5, "0.5")]
    [InlineData(-0.5, "-0.5")]
    [InlineData(1000000.0, "1000000")]
    [InlineData(1e20, "1E+20")]
    public void FormatDecimalShapes(double value, string expected) => Assert.Equal(expected, NumberFormat.FormatDecimal((Real)value));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ErrorValues(double value) => Assert.Equal("Math ERROR", NumberFormat.FormatDecimal((Real)value));

    [Fact]
    public void SmallValuesKeepTheirMagnitude()
    {
        // There used to be an absolute "below 1e-14 is zero" clamp here. sin(π) is exactly 0 from
        // the exact trig table, so the clamp bought nothing and cost every genuinely small result:
        // Planck's constant displayed as "0" while the stored value was unharmed.
        Assert.Equal("6.62607015E-34", NumberFormat.FormatDecimal((Real)6.62607015e-34));
        Assert.Equal("1E-15", NumberFormat.FormatDecimal((Real)1e-15));
        Assert.Equal("0", NumberFormat.FormatDecimal((Real)0.0));
    }

    [Fact]
    public void FloatNoiseSuppressed() => Assert.Equal("0.3", NumberFormat.FormatDecimal((Real)(0.1 + 0.2)));

    [Fact]
    public void LargeIntegersFormatWithoutExponent() => Assert.Equal("1024", NumberFormat.FormatDecimal((Real)Math.Pow(2, 10)));

    [Theory]
    // Rounding to 12 significant digits and then formatting with G10 rounds twice, which puts the
    // last displayed digit out by one for about one value in two hundred.
    [InlineData(22.360679774997898, "22.36067977")]
    [InlineData(6.708203932499369, "6.708203932")]
    [InlineData(0.04950495049504951, "0.0495049505")]
    public void DigitsAreRoundedOnlyOnce(double value, string expected)
        => Assert.Equal(expected, NumberFormat.FormatDecimal((Real)value));

    [Theory]
    // An integer is printed in full up to 15 digits, but only if it is one: ln(2)·10¹² came out as
    // 693147180560, and 1234567890.5 as 1234567891.
    [InlineData("999999999999", "999999999999")]
    [InlineData("1234567890123", "1234567890123")]
    [InlineData("1E15", "1E+15")]
    [InlineData("693147180559.9453094", "693147180559.945")]
    [InlineData("6.999999999999999999999999999999999", "7")]
    [InlineData("-41.99999999999999999999999999", "-42")]
    [InlineData("1234567890.5", "1234567890.5")]
    [InlineData("-1234567890.5", "-1234567890.5")]
    // Ten digits, and four decimals as long as that makes no more than 15.
    [InlineData("99999.123456", "99999.12346")]
    [InlineData("123456.123456", "123456.1235")]
    [InlineData("1234567.123456", "1234567.1235")]
    [InlineData("1414213562.373095", "1414213562.3731")]
    [InlineData("12345678901234.56", "12345678901234.6")]
    [InlineData("123456789012345.6", "1.23456789E+14")]
    [InlineData("99999999999999.96", "100000000000000")]
    // A half is rounded up as on paper.
    [InlineData("0.12345678905", "0.1234567891")]
    [InlineData("-1234567890.12345", "-1234567890.1235")]
    [InlineData("9.99999999996E+99", "1E+100")]
    // Where the exponent takes over.
    [InlineData("0.00012345", "0.00012345")]
    [InlineData("0.000012345", "1.2345E-5")]
    [InlineData("-2.5E-6000", "-2.5E-6000")]
    [InlineData("-0", "0")]
    [InlineData("0E+17", "0")]
    public void DecimalsPrintTheDigitsTheyHave(string value, string expected)
        => Assert.Equal(expected, NumberFormat.FormatDecimal(Real.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    // An exact rational is formatted from the rational, so every digit it prints is real.
    [InlineData("1234567890123", "1234567890123")]
    [InlineData("99999899000001", "99999899000001")]
    [InlineData("1000000000000000", "1E+15")]
    [InlineData("-1/3", "-0.3333333333")]
    public void ExactValuesPrintTheDigitsTheyHave(string literal, string expected)
        => Assert.Equal(expected, NumberFormat.FormatExact(Rational(literal)));

    private static BigRational Rational(string literal)
    {
        int slash = literal.IndexOf('/');
        return slash < 0
            ? BigRational.Parse(literal)
            : BigRational.Parse(literal[..slash]) / BigRational.Parse(literal[(slash + 1)..]);
    }
}
