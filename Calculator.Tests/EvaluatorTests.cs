using Calculator.Core;
using Calculator.Core.Editing;
using Calculator.Core.Numerics;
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
    [InlineData("1000!")]          // 2568 digits: past what can be kept exact, and far past a double
    public void InvalidFactorialsAreMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Theory]
    // Factorials, nPr and nCr are integer-in, integer-out and run in BigInteger. They used to be
    // capped at 170 — the largest factorial that fits a double — although nPr and nCr never needed
    // it, and 170! then failed anyway because its exact value could not be converted back.
    [InlineData("170!", "7.257415615E+306")]
    [InlineData("200!", "7.886578674E+374")]
    [InlineData("ncr(171,1)", "171")]
    [InlineData("ncr(1000,1)", "1000")]
    [InlineData("ncr(200,2)", "19900")]
    [InlineData("ncr(500,499)", "500")]
    [InlineData("npr(300,2)", "89700")]
    [InlineData("ncr(200,100)", "9.054851466E+58")]
    public void BigCombinatorics(string expr, string expected)
    {
        var value = EvalValue(expr);
        Assert.True(value.IsExact);
        Assert.Equal(expected, NumberFormat.FormatExact(value.Exact!.AsRational!.Value));
    }

    [Theory]
    // Math.Pow is NaN for any negative base with a fractional exponent, but an odd denominator
    // makes the root real. The exact path handles the clean cases; this is the fallback.
    [InlineData("(-8)^(1/3)", -2)]
    [InlineData("(-2)^(2/3)", 1.5874010519681994)]
    [InlineData("(-2)^(1/3)", -1.2599210498948732)]
    [InlineData("(-32)^(1/5)", -2)]
    public void OddRootsOfNegativeBases(string expr, double expected) => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("(-2)^(1/2)")]
    [InlineData("(-2)^(3/4)")]
    public void EvenRootsOfNegativeBasesAreMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Fact]
    public void ExtremeExponentsDoNotEscapeAsUnhandledExceptions()
    {
        // Math.Abs(int.MinValue) throws OverflowException, which is not a CalculatorException, so
        // it escaped the session's catch during live preview — before "=" was even pressed.
        foreach (string expr in new[] { "2^-2147483648", "2^2147483648", "2^-2147483647", "2^2147483647" })
        {
            var error = Record.Exception(() => Eval(expr));
            Assert.True(error is null or CalculatorException, $"{expr} threw {error?.GetType().Name}");
        }
    }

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

    [Theory]
    // sin/cos/tan used to be quantised to 14 significant digits before being stored, which is a
    // ~1e-14 perturbation of the value itself — invisible until something subtracts or divides.
    [InlineData("1-cos(0.001)", 4.999999583255033e-7)]
    [InlineData("frac(1,1-cos(0.001))", 2000000.1666980009)]
    [InlineData("frac(sin(2*10^(-15)),10^(-15))", 2.0)]
    public void TrigResultsAreNotQuantisedBeforeUse(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), Math.Abs(expected) * 1e-11);

    [Theory]
    // ln(200!) is 863 — an ordinary number even though 200! itself is far outside double range,
    // so the logarithm is taken from the integer rather than from its (infinite) approximation.
    [InlineData("ln(200!)", 863.2319871924054)]
    [InlineData("log10(200!)", 374.8968886400403)]
    [InlineData("logbase(2,200!)", 1245.3805070592084)]
    [InlineData("ln(frac(1,200!))", -863.2319871924054)]
    [InlineData("log10(10^(400))", 400.0)]
    public void LogarithmsOfValuesOutsideDoubleRange(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), Math.Abs(expected) * 1e-9);

    [Fact]
    public void DeeplyNestedBracketsAreRefusedNotFatal()
    {
        // Recursion here is one level per bracket, and a StackOverflowException cannot be caught:
        // a few thousand of these (holding the key down is enough) terminated the process.
        var row = new Calculator.Core.Editing.MathRow();
        for (int i = 0; i < 20000; i++) row.Add(SymbolNode.Operator(SymbolKind.OpenParen));
        row.Add(SymbolNode.Digit('1'));
        Assert.Throws<MathErrorException>(() => new Calculator.Core.Evaluation.Evaluator(true).Evaluate(row));
    }

    [Fact]
    public void EmptyRowIsIncomplete()
        => Assert.Throws<IncompleteExpressionException>(() => new Calculator.Core.Evaluation.Evaluator(true).Evaluate(new Calculator.Core.Editing.MathRow()));

    [Theory]
    [InlineData("logbase(10^(400),10^(800))", 2)]
    [InlineData("logbase(10^(-400),10^(800))", -2)]
    [InlineData("logbase(10^(400),10^(5))", 0.0125)]
    public void ALogarithmBaseMayExceedTheRangeOfADouble(string text, double expected)
        => Assert.Equal(expected, Eval(text), 12);

    // ----- exact numbers that do not survive the conversion to a double -----

    [Theory]
    [InlineData("(1+1E(-9))^(1E(9))", 2.7182818270999043)]          // ended in …052, off in the 7th digit
    [InlineData("(1+1E(-12))^(1E(12))", 2.718281828457686)]
    [InlineData("(1+frac(0.05,31536000))^(31536000)", 1.0512710963343546)]
    [InlineData("(-1.000000001)^(1E(9)+1)", -2.7182818298181863)]
    [InlineData("ln(1.0000000001)", 9.9999999995e-11)]
    [InlineData("ln(1+1E(-20))", 1e-20)]
    [InlineData("log(1.0000000001)", 4.342944818815371e-11)]
    [InlineData("root(3,200!)", 9.239097424397179e124)]
    [InlineData("root(3,-200!)", -9.239097424397179e124)]
    [InlineData("(200!)^(frac(1,200))", 74.90045280473886)]
    [InlineData("sqrt(10^(400)+1)", 1e200)]
    [InlineData("root(3,10^(-900))", 1e-300)]
    public void PowersRootsAndLogarithmsUseTheExactNumber(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-11, 1 + 1e-11);

    [Theory]
    [InlineData("(-1)^(10^(16)+1)", -1)]
    [InlineData("1^(10^(400))", 1)]
    [InlineData("0.5^(1E(9))", 0)]
    public void PowersWithHugeExponents(string text, double expected) => Assert.Equal(expected, Eval(text));

    [Theory]
    [InlineData("tan(89.99999)", 5729577.951308174)]
    [InlineData("tan(-89.99999)", -5729577.951308174)]
    [InlineData("tan(225.25)", 1.0087649461764958)]
    [InlineData("sin(180.00001)", -1.745329251994321e-7)]
    [InlineData("cos(90.0000001)", -1.7453292519943295e-9)]
    [InlineData("sin(1E(12)+1)", -0.981627183447664)]
    [InlineData("cos(1E(12)+1)", 0.19080899537654492)]
    public void DegreesAreReducedBeforeTheyAreConverted(string text, double expected)
        => Assert.InRange(Eval(text, radians: false) / expected, 1 - 1e-12, 1 + 1e-12);

    [Theory]
    [InlineData(-725.5)]
    [InlineData(-181)]
    [InlineData(-46)]
    [InlineData(-1)]
    [InlineData(44)]
    [InlineData(46)]
    [InlineData(134)]
    [InlineData(224)]
    [InlineData(316)]
    [InlineData(1000.25)]
    public void EveryQuadrantHasTheRightSign(double degrees)
    {
        // Once as an exact number and once as a double, which 0·ln(2) turns it into.
        foreach (string angle in new[] { $"({degrees})", $"({degrees}+0*ln(2))" }.Select(a => a.Replace(',', '.')))
        {
            double rad = degrees * Math.PI / 180;
            Assert.Equal(Math.Sin(rad), Eval($"sin({angle})", radians: false), 12);
            Assert.Equal(Math.Cos(rad), Eval($"cos({angle})", radians: false), 12);
            Assert.Equal(Math.Tan(rad), Eval($"tan({angle})", radians: false), 10);
        }
    }
}
