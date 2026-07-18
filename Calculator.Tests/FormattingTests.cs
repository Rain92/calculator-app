using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Number formatting and floating-point noise suppression: RoundResult + FormatNumber.
/// Pins the app's deliberate G10 / integer-detection display shape.
/// </summary>
public class FormattingTests
{
    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(1.0, "1")]
    [InlineData(100.0, "100")]
    [InlineData(-5.0, "-5")]
    [InlineData(3.14159265358979, "3.141592654")]   // π → G10
    [InlineData(2.71828182845905, "2.718281828")]   // e → G10
    [InlineData(0.5, "0.5")]
    [InlineData(-0.5, "-0.5")]
    [InlineData(1000000.0, "1000000")]
    public void FormatNumberShapes(double value, string expected)
    {
        Assert.Equal(expected, CalculatorEvaluator.FormatNumber(value));
    }

    [Theory]
    [InlineData(double.NaN, "Math ERROR")]
    [InlineData(double.PositiveInfinity, "Math ERROR")]
    [InlineData(double.NegativeInfinity, "Math ERROR")]
    public void ErrorValues(double value, string expected) =>
        Assert.Equal(expected, CalculatorEvaluator.FormatNumber(value));

    // sin(π) is a tiny float like 1.2e-16; it must round to 0 and format as "0".
    [Fact]
    public void NearZeroRoundsToZero()
    {
        double noise = Math.Sin(Math.PI);            // ≈ 1.2e-16
        Assert.Equal(0.0, CalculatorEvaluator.RoundResult(noise));
        Assert.Equal("0", CalculatorEvaluator.FormatNumber(noise));
    }

    // 0.1 + 0.2 float noise must not leak into the displayed result.
    [Fact]
    public void FloatAdditionNoiseSuppressed()
    {
        double r = CalculatorEvaluator.EvaluateExpression("0.1+0.2", useRadians: true);
        Assert.Equal(0.3, r, 12);
        Assert.Equal("0.3", CalculatorEvaluator.FormatNumber(r));
    }

    [Fact]
    public void LargeIntegersFormatWithoutExponent()
    {
        double r = CalculatorEvaluator.EvaluateExpression("2^10", useRadians: true);
        Assert.Equal("1024", CalculatorEvaluator.FormatNumber(r));
    }
}
