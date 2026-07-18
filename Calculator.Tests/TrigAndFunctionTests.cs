using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Trigonometric and hyperbolic functions in both RAD and DEG, plus single-arg
/// scientific functions and two-arg logₐx / ⁿ√ via their eval forms.
/// </summary>
public class TrigAndFunctionTests
{
    private static double Rad(string expr) => CalculatorEvaluator.EvaluateExpression(expr, useRadians: true);
    private static double Deg(string expr) => CalculatorEvaluator.EvaluateExpression(expr, useRadians: false);

    [Theory]
    [InlineData("sin(0)", 0)]
    [InlineData("sin(π)", 0)]            // float noise → rounded to 0
    [InlineData("cos(0)", 1)]
    [InlineData("cos(π)", -1)]
    [InlineData("tan(0)", 0)]
    [InlineData("sin(π/2)", 1)]
    public void TrigRadians(string expr, double expected) => Assert.Equal(expected, Rad(expr), 10);

    [Theory]
    [InlineData("sin(30)", 0.5)]
    [InlineData("cos(60)", 0.5)]
    [InlineData("cos(0)", 1)]
    [InlineData("tan(45)", 1)]
    [InlineData("sin(90)", 1)]
    public void TrigDegrees(string expr, double expected) => Assert.Equal(expected, Deg(expr), 10);

    [Theory]
    [InlineData("sinh(0)", 0)]
    [InlineData("cosh(0)", 1)]
    [InlineData("tanh(0)", 0)]
    public void Hyperbolic(string expr, double expected) => Assert.Equal(expected, Rad(expr), 10);

    [Theory]
    [InlineData("asin(1)", 1.570796326)]   // π/2
    [InlineData("acos(0)", 1.570796326)]
    [InlineData("atan(1)", 0.785398163)]    // π/4
    public void InverseTrigRadians(string expr, double expected) => Assert.Equal(expected, Rad(expr), 8);

    [Theory]
    [InlineData("log10(100)", 2)]
    [InlineData("ln(ℯ)", 1)]
    [InlineData("ln(1)", 0)]
    [InlineData("exp(0)", 1)]
    [InlineData("exp(1)", 2.718281828)]
    [InlineData("sqrt(4)", 2)]
    [InlineData("sqrt(2)", 1.414213562)]
    [InlineData("cbrt(8)", 2)]
    [InlineData("cbrt(-8)", -2)]
    [InlineData("abs(-5)", 5)]
    [InlineData("abs(5)", 5)]
    public void SingleArgFunctions(string expr, double expected) => Assert.Equal(expected, Rad(expr), 8);

    [Theory]
    [InlineData("10^2", 100)]
    [InlineData("10^3", 1000)]
    [InlineData("10^-1", 0.1)]
    public void TenPower(string expr, double expected) => Assert.Equal(expected, Rad(expr), 10);

    // Two-argument functions via their evaluatable surface (what InsertLogBaseTemplate /
    // InsertNthRootTemplate produce after filling).
    [Theory]
    [InlineData("logbase(2,8)", 3)]
    [InlineData("logbase(10,1000)", 3)]
    [InlineData("logbase(10,100)", 2)]
    [InlineData("logbase(16,2)", 0.25)]     // ln2/ln16
    [InlineData("nthroot(3,8)", 2)]
    [InlineData("nthroot(3,27)", 3)]
    [InlineData("nthroot(2,16)", 4)]
    public void TwoArgFunctions(string expr, double expected) => Assert.Equal(expected, Rad(expr), 10);

    [Theory]
    [InlineData("π", 3.141592654)]
    [InlineData("ℯ", 2.718281828)]
    [InlineData("2π", 6.283185307)]
    public void Constants(string expr, double expected) => Assert.Equal(expected, Rad(expr), 9);
}
