using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Pure-evaluator arithmetic, precedence, unary, modulo, and constants. RAD modes unless
/// noted. Uses loose precision (12 sig digits) to match the evaluator's rounding.
/// </summary>
public class EvaluatorTests
{
    private static double Eval(string expr, bool rad = true) =>
        CalculatorEvaluator.EvaluateExpression(expr, rad);

    [Theory]
    [InlineData("2+3", 5)]
    [InlineData("2+3*4", 14)]            // * before +
    [InlineData("(2+3)*4", 20)]
    [InlineData("2*3+4", 10)]
    [InlineData("10-2-3", 5)]            // left-assoc subtract
    [InlineData("10-2*3", 4)]
    [InlineData("8/2/2", 2)]             // left-assoc divide
    [InlineData("7%3", 1)]               // modulo
    [InlineData("2*3%4", 2)]             // % same precedence as * , left-assoc
    public void Arithmetic(string expr, double expected)
    {
        Assert.Equal(expected, Eval(expr), 10);
    }

    // Documented existing behaviour: unary minus binds tighter than ^, so -2^2 == (-2)^2 == 4.
    // (Conventional textbook would give -4; this is a known, accepted choice, not a bug.)
    [Theory]
    [InlineData("-2^2", 4)]
    [InlineData("2^-1", 0.5)]
    [InlineData("--3", 3)]
    [InlineData("+-3", -3)]
    [InlineData("3-+2", 1)]
    public void UnaryMinus(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    // Right-associative power: 2^3^2 == 2^(3^2) == 512. This was a previously-verified bug;
    // the test pins the fix.
    [Theory]
    [InlineData("2^3^2", 512)]
    [InlineData("2^2^2", 16)]
    [InlineData("2^3", 8)]
    [InlineData("4^0.5", 2)]
    [InlineData("2^10", 1024)]
    public void PowerRightAssociative(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("3.5", 3.5)]
    [InlineData("0.1+0.2", 0.3)]         // float noise gone after rounding
    [InlineData("1E3", 1000)]
    [InlineData("2E3", 2000)]
    [InlineData("1.5E-2", 0.015)]
    public void Numbers(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);
}
