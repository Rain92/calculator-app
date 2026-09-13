using Calculator.Core;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>Arithmetic, precedence and functions evaluated through the tree parser.</summary>
public class EvaluatorTests
{
    [Theory]
    [InlineData("2+3", 5)]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("2*3+4", 10)]
    [InlineData("10-2-3", 5)]
    [InlineData("10-2*3", 4)]
    [InlineData("8/2/2", 2)]
    [InlineData("frac(1,2)+frac(1,3)", 5.0 / 6)]
    [InlineData("frac(frac(2,3),4)", 1.0 / 6)]
    public void Arithmetic(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("50%", 0.5)]
    [InlineData("200*10%", 20)]
    [InlineData("50%+1", 1.5)]
    [InlineData("(20+30)%", 0.5)]
    public void PercentIsPostfixDivisionByHundred(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    // Unary minus binds looser than a power: −2² = −4 (conventional; the old engine gave 4).
    [Theory]
    [InlineData("-2^2", -4)]
    [InlineData("(-2)^2", 4)]
    [InlineData("2^-1", 0.5)]
    [InlineData("--3", 3)]
    [InlineData("+-3", -3)]
    [InlineData("3-+2", 1)]
    [InlineData("2*-3", -6)]
    public void UnaryMinus(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("2^3^2", 512)]   // right-associative
    [InlineData("2^2^2", 16)]
    [InlineData("2^3", 8)]
    [InlineData("4^0.5", 2)]
    [InlineData("2^10", 1024)]
    [InlineData("(1+1)^3", 8)]
    public void Powers(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("3.5", 3.5)]
    [InlineData("0.1+0.2", 0.3)]
    [InlineData(".5", 0.5)]
    [InlineData("1E3", 1000)]
    [InlineData("2E3", 2000)]
    [InlineData("1.5E-2", 0.015)]
    [InlineData("2.5E+2", 250)]
    public void Numbers(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("2π", 6.283185307)]
    [InlineData("2(3)", 6)]
    [InlineData("(2)(3)", 6)]
    [InlineData("(2+3)2", 10)]
    [InlineData("2π+1", 7.283185307)]
    [InlineData("2sin(0)", 0)]
    [InlineData("πℯ", 8.539734222)]
    [InlineData("0.5π", 1.570796326)]
    [InlineData("2.5(2)", 5)]
    [InlineData("2log10(100)", 4)]
    [InlineData("2sqrt(4)", 4)]
    [InlineData("2frac(1,2)", 1)]
    [InlineData("1/2π", 0.159154943)]       // juxtaposition binds tighter than ÷: 1/(2π)
    [InlineData("6/2(1+2)", 1)]             // = 6/(2·3)
    public void ImplicitMultiplication(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);

    [Theory]
    [InlineData("sin(0)", 0)]
    [InlineData("sin(π)", 0)]
    [InlineData("cos(0)", 1)]
    [InlineData("cos(π)", -1)]
    [InlineData("tan(0)", 0)]
    [InlineData("sin(π/2)", 1)]
    [InlineData("sin(1)", 0.8414709848)]
    [InlineData("cos(2)", -0.41614683654714)]
    public void TrigRadians(string expr, double expected) => Assert.Equal(expected, Eval(expr), 9);

    [Theory]
    [InlineData("sin(30)", 0.5)]
    [InlineData("cos(60)", 0.5)]
    [InlineData("cos(0)", 1)]
    [InlineData("tan(45)", 1)]
    [InlineData("sin(90)", 1)]
    [InlineData("sin(10)", 0.1736481777)]
    public void TrigDegrees(string expr, double expected) => Assert.Equal(expected, Eval(expr, radians: false), 9);

    [Theory]
    [InlineData("tan(90)", false)]
    [InlineData("tan(π/2)", true)]
    [InlineData("tan(270)", false)]
    public void TanUndefinedIsMathError(string expr, bool radians)
        => Assert.Throws<MathErrorException>(() => Eval(expr, radians));

    [Theory]
    [InlineData("sinh(0)", 0)]
    [InlineData("cosh(0)", 1)]
    [InlineData("tanh(0)", 0)]
    [InlineData("asinh(0)", 0)]
    public void Hyperbolic(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("asin(1)", 1.570796326)]
    [InlineData("acos(0)", 1.570796326)]
    [InlineData("atan(1)", 0.785398163)]
    [InlineData("asin(0.3)", 0.3046926540)]
    public void InverseTrigRadians(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);

    [Theory]
    [InlineData("asin(0.5)", 30)]
    [InlineData("acos(0.5)", 60)]
    [InlineData("atan(1)", 45)]
    public void InverseTrigDegrees(string expr, double expected) => Assert.Equal(expected, Eval(expr, radians: false), 8);

    [Theory]
    [InlineData("log10(100)", 2)]
    [InlineData("log(1000)", 3)]
    [InlineData("log10(1)", 0)]
    [InlineData("log10(0.01)", -2)]
    [InlineData("log10(5)", 0.6989700043)]
    [InlineData("ln(ℯ)", 1)]
    [InlineData("ln(1)", 0)]
    [InlineData("exp(0)", 1)]
    [InlineData("exp(1)", 2.718281828)]
    [InlineData("ℯ^2", 7.389056099)]
    [InlineData("sqrt(4)", 2)]
    [InlineData("sqrt(2)", 1.414213562)]
    [InlineData("cbrt(8)", 2)]
    [InlineData("cbrt(-8)", -2)]
    [InlineData("abs(-5)", 5)]
    [InlineData("abs(5)", 5)]
    public void SingleArgumentFunctions(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);

    [Theory]
    [InlineData("10^2", 100)]
    [InlineData("10^3", 1000)]
    [InlineData("10^-1", 0.1)]
    public void TenPower(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("logbase(2,8)", 3)]
    [InlineData("logbase(10,1000)", 3)]
    [InlineData("logbase(10,100)", 2)]
    [InlineData("logbase(16,2)", 0.25)]
    [InlineData("logbase(2,10)", 3.3219280948874)]
    [InlineData("nthroot(3,8)", 2)]
    [InlineData("nthroot(3,27)", 3)]
    [InlineData("nthroot(2,16)", 4)]
    [InlineData("nthroot(10,1024)", 2)]
    [InlineData("nthroot(3,10)", 2.154434690)]
    public void TwoArgumentFunctions(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);

    [Theory]
    [InlineData("π", 3.141592654)]
    [InlineData("ℯ", 2.718281828)]
    [InlineData("2π", 6.283185307)]
    public void Constants(string expr, double expected) => Assert.Equal(expected, Eval(expr), 9);

    [Theory]
    [InlineData("5!", 120)]
    [InlineData("0!", 1)]
    [InlineData("1!", 1)]
    [InlineData("3!", 6)]
    [InlineData("10!", 3628800)]
    [InlineData("(3)!", 6)]
    [InlineData("(2+1)!", 6)]
    [InlineData("(5-2)!", 6)]
    [InlineData("(3!)!", 720)]
    [InlineData("3!!", 720)]
    [InlineData("2*3!", 12)]     // postfix binds tighter than ×
    public void Factorials(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("2.5!")]
    [InlineData("0.5!")]
    [InlineData("(-1)!")]
    [InlineData("(-3)!")]
    [InlineData("200!")]
    public void InvalidFactorialsAreMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Theory]
    [InlineData("npr(8,2)", 56)]
    [InlineData("npr(5,5)", 120)]
    [InlineData("npr(5,0)", 1)]
    [InlineData("npr(10,3)", 720)]
    [InlineData("ncr(8,2)", 28)]
    [InlineData("ncr(5,5)", 1)]
    [InlineData("ncr(5,0)", 1)]
    [InlineData("ncr(10,3)", 120)]
    [InlineData("ncr(10,7)", 120)]
    [InlineData("2npr(4,1)", 8)]      // 2 × (4P1)
    [InlineData("2ncr(8,2)", 56)]
    public void PermutationsAndCombinations(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("npr(-1,2)")]
    [InlineData("npr(2,-1)")]
    [InlineData("npr(2.5,1)")]
    [InlineData("npr(5,8)")]
    [InlineData("ncr(-1,2)")]
    [InlineData("ncr(5,8)")]
    [InlineData("ncr(2.5,1)")]
    public void InvalidCombinatoricsAreMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Theory]
    [InlineData("1/0")]
    [InlineData("frac(1,0)")]
    [InlineData("frac(1,2-2)")]
    [InlineData("sqrt(-1)")]
    [InlineData("nthroot(2,-4)")]
    [InlineData("ln(0)")]
    [InlineData("log10(-1)")]
    [InlineData("asin(2)")]
    [InlineData("0^-1")]
    [InlineData("logbase(1,5)")]
    public void MathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Theory]
    [InlineData("2+")]
    [InlineData("()")]
    [InlineData("sin()")]
    [InlineData("2*")]
    [InlineData("frac(1,2)+")]
    public void IncompleteExpressions(string expr) => Assert.Throws<IncompleteExpressionException>(() => Eval(expr));

    [Theory]
    [InlineData("2)")]
    [InlineData(")(")]
    [InlineData("2..3")]
    [InlineData("2+)")]
    public void SyntaxErrors(string expr) => Assert.Throws<SyntaxErrorException>(() => Eval(expr));

    [Theory]
    [InlineData("2(3+4", 14)]     // missing ')' is closed implicitly
    [InlineData("sin(0", 0)]
    [InlineData("((2+3", 5)]
    public void MissingClosingBracketsAreTolerated(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Fact]
    public void EmptyRowIsIncomplete()
        => Assert.Throws<IncompleteExpressionException>(() => new Calculator.Core.Evaluation.Evaluator(true).Evaluate(new Calculator.Core.Editing.MathRow()));
}
