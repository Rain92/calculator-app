using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Token-aware implicit multiplication. The headline regression: the digit '0' inside
/// 'log10(' must NOT be split off as a number-then-paren (which injected '*' → "log10*(").
/// </summary>
public class ImplicitMultiplicationTests
{
    private static double Eval(string expr, bool rad = true) =>
        CalculatorEvaluator.EvaluateExpression(expr, rad);

    [Theory]
    [InlineData("2π", 6.283185307)]       // 2 * π
    [InlineData("2(3)", 6)]              // 2 * (3)
    [InlineData("(2)(3)", 6)]            // ) ( → ) * (
    [InlineData("(2+3)2", 10)]           // ) 2 → ) * 2
    [InlineData("2π+1", 7.283185307)]
    [InlineData("2sin(0)", 0)]
    [InlineData("πℯ", 8.539734222)]      // π * e  (≈ 8.5397)
    public void ImplicitMult(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);

    // The big one: log10(100) must reach the parser intact, not "log10*(".
    [Theory]
    [InlineData("log10(100)", 2)]
    [InlineData("log10(1000)", 3)]
    [InlineData("log10(1)", 0)]
    [InlineData("2log10(100)", 4)]        // implicit 2 * log10(100)
    public void Log10NotBroken(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    // Decimal then function/paren/constant.
    [Theory]
    [InlineData("0.5π", 1.570796326)]
    [InlineData("2.5(2)", 5)]
    public void DecimalImplicitMult(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);
}
