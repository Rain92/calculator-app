using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Factorial handling: integer, parenthesised group, nested, and the rejection of
/// non-integer / negative arguments. These were previously-verified bugs (e.g. 2.5!
/// silently returned 2.12, (3)! failed).
/// </summary>
public class FactorialTests
{
    private static double Eval(string expr) => CalculatorEvaluator.EvaluateExpression(expr, useRadians: true);

    [Theory]
    [InlineData("5!", 120)]
    [InlineData("0!", 1)]
    [InlineData("1!", 1)]
    [InlineData("3!", 6)]
    [InlineData("10!", 3628800)]
    public void IntegerFactorials(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    // !( after ) was never replaced by the old regex; now a balanced group is the argument.
    [Theory]
    [InlineData("(3)!", 6)]
    [InlineData("(2+1)!", 6)]
    [InlineData("(5-2)!", 6)]
    public void ParenthesisedFactorials(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("(3!)!", 720)]           // nested: (6)! = 720 — innermost-first
    public void NestedFactorials(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    // Non-integer / negative factorials must throw (previously returned garbage).
    [Theory]
    [InlineData("2.5!")]
    [InlineData("0.5!")]
    [InlineData("(-1)!")]
    [InlineData("(-3)!")]
    public void NonIntegerOrNegativeFactorialThrows(string expr)
    {
        Assert.ThrowsAny<Exception>(() => Eval(expr));
    }
}
