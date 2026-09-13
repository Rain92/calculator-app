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
    public void NearZeroRoundsToZero()
    {
        double noise = Math.Sin(Math.PI);
        Assert.Equal(0.0, NumberFormat.RoundResult(noise));
        Assert.Equal("0", NumberFormat.FormatDecimal(noise));
    }

    [Fact]
    public void FloatNoiseSuppressed() => Assert.Equal("0.3", NumberFormat.FormatDecimal(0.1 + 0.2));

    [Fact]
    public void LargeIntegersFormatWithoutExponent() => Assert.Equal("1024", NumberFormat.FormatDecimal(Math.Pow(2, 10)));
}
