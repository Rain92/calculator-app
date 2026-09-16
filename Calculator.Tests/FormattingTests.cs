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
    public void FormatDecimalShapes(double value, string expected) => Assert.Equal(expected, NumberFormat.FormatDecimal(value));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ErrorValues(double value) => Assert.Equal("Math ERROR", NumberFormat.FormatDecimal(value));

    [Fact]
    public void SmallValuesKeepTheirMagnitude()
    {
        // There used to be an absolute "below 1e-14 is zero" clamp here. sin(π) is exactly 0 from
        // the exact trig table, so the clamp bought nothing and cost every genuinely small result:
        // Planck's constant displayed as "0" while the stored value was unharmed.
        Assert.Equal("6.62607015E-34", NumberFormat.FormatDecimal(6.62607015e-34));
        Assert.Equal("1E-15", NumberFormat.FormatDecimal(1e-15));
        Assert.Equal("0", NumberFormat.FormatDecimal(0.0));
    }

    [Fact]
    public void FloatNoiseSuppressed() => Assert.Equal("0.3", NumberFormat.FormatDecimal(0.1 + 0.2));

    [Fact]
    public void LargeIntegersFormatWithoutExponent() => Assert.Equal("1024", NumberFormat.FormatDecimal(Math.Pow(2, 10)));

    [Theory]
    // Rounding to 12 significant digits and then formatting with G10 rounds twice, which puts the
    // last displayed digit out by one for about one value in two hundred.
    [InlineData(22.360679774997898, "22.36067977")]
    [InlineData(6.708203932499369, "6.708203932")]
    [InlineData(0.04950495049504951, "0.0495049505")]
    public void DigitsAreRoundedOnlyOnce(double value, string expected)
        => Assert.Equal(expected, NumberFormat.FormatDecimal(value));

    [Theory]
    // A double only carries 12 trustworthy digits after the noise-suppressing round, so printing a
    // 13- to 15-digit integer "in full" printed zeros the value no longer held.
    [InlineData(1e12, "1E+12")]
    [InlineData(999999999999.0, "999999999999")]
    [InlineData(1234567890123.0, "1.23456789E+12")]
    public void DoublesNeverPrintDigitsTheyHaveLost(double value, string expected)
        => Assert.Equal(expected, NumberFormat.FormatDecimal(value));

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
