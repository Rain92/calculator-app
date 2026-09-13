using Calculator.Core.Display;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>The symbolic engine: results stay exact (fractions, surds, π) whenever they can.</summary>
public class ExactArithmeticTests
{
    [Theory]
    [InlineData("1/3", "1/3")]
    [InlineData("0.1+0.2", "3/10")]
    [InlineData("frac(1,2)+frac(1,3)", "5/6")]
    [InlineData("2^10", "1024")]
    [InlineData("10^-2", "1/100")]
    [InlineData("3!", "6")]
    [InlineData("20!", "2432902008176640000")]
    [InlineData("7%3", "1")]
    [InlineData("frac(7,2)%2", "3/2")]
    public void RationalsStayExact(string expr, string expected) => Assert.Equal(expected, Exact(expr));

    [Theory]
    [InlineData("sqrt(12)", "2√3")]
    [InlineData("sqrt(2)*sqrt(2)", "2")]
    [InlineData("sqrt(2)^2", "2")]
    [InlineData("sqrt(8)", "2√2")]
    [InlineData("sqrt(frac(1,2))", "1/2√2")]
    [InlineData("frac(1,sqrt(2))", "1/2√2")]
    [InlineData("frac(6,3sqrt(3))", "2/3√3")]
    [InlineData("frac(2sqrt(3),3)+frac(6,3sqrt(3))", "4/3√3")]   // the example on the display
    [InlineData("sqrt(2)+sqrt(3)", "√2 + √3")]
    [InlineData("(sqrt(2)+sqrt(3))^2", "5 + 2√6")]
    [InlineData("frac(1,2+sqrt(3))", "2 - √3")]                  // rationalised with the conjugate
    [InlineData("2^0.5", "√2")]
    [InlineData("8^(1/3)", "2")]
    [InlineData("nthroot(3,frac(8,27))", "2/3")]
    [InlineData("cbrt(-27)", "-3")]
    [InlineData("nthroot(4,16)", "2")]
    [InlineData("nthroot(4,8)", "√2")]                            // 8^(1/4) = √(√8) = √(2√2)?? no: 8^(1/4) = (8^(1/2))^(1/2); exact only when the inner root is rational — see test below
    public void SurdsStayExact(string expr, string expected)
    {
        if (expr == "nthroot(4,8)")
        {
            // 8^(1/4) = 2^(3/4) is not a simple surd; the engine must fall back to a decimal.
            Assert.StartsWith("≈", Exact(expr));
            return;
        }
        Assert.Equal(expected, Exact(expr));
    }

    [Theory]
    [InlineData("2π", "2π")]
    [InlineData("π^2", "π^2")]
    [InlineData("frac(π,2)", "1/2π")]
    [InlineData("π+π", "2π")]
    [InlineData("frac(2π,π)", "2")]
    [InlineData("π*sqrt(2)", "√2π")]
    public void PiStaysExact(string expr, string expected) => Assert.Equal(expected, Exact(expr));

    [Theory]
    [InlineData("frac(1,π)")]
    [InlineData("sin(1)")]
    [InlineData("sqrt(π)")]
    [InlineData("ln(2)")]
    [InlineData("ℯ")]
    [InlineData("2^π")]
    public void NonRepresentableValuesBecomeDecimals(string expr) => Assert.StartsWith("≈", Exact(expr));

    [Theory]
    [InlineData("sin(π/6)", true, "1/2")]
    [InlineData("cos(π/3)", true, "1/2")]
    [InlineData("sin(π/4)", true, "1/2√2")]
    [InlineData("tan(π/3)", true, "√3")]
    [InlineData("sin(30)", false, "1/2")]
    [InlineData("sin(15)", false, "-1/4√2 + 1/4√6")]
    [InlineData("tan(15)", false, "2 - √3")]
    [InlineData("cos(180)", false, "-1")]
    [InlineData("sin(390)", false, "1/2")]         // wraps around the circle
    [InlineData("sin(-30)", false, "-1/2")]
    [InlineData("asin(frac(1,2))", true, "1/6π")]
    [InlineData("acos(frac(1,2))", true, "1/3π")]
    [InlineData("atan(1)", true, "1/4π")]
    [InlineData("atan(sqrt(3))", false, "60")]
    [InlineData("asin(1)", false, "90")]
    public void ExactTrigonometry(string expr, bool radians, string expected) => Assert.Equal(expected, Exact(expr, radians));

    [Theory]
    [InlineData("log10(1000)", "3")]
    [InlineData("log10(0.001)", "-3")]
    [InlineData("logbase(2,8)", "3")]
    [InlineData("logbase(16,2)", "1/4")]
    [InlineData("logbase(4,8)", "3/2")]
    [InlineData("ln(1)", "0")]
    [InlineData("exp(0)", "1")]
    public void ExactLogarithms(string expr, string expected) => Assert.Equal(expected, Exact(expr));

    [Fact]
    public void ExactValuesAreStructurallyEqual()
    {
        Assert.Equal(EvalValue("sqrt(12)").Exact, EvalValue("2sqrt(3)").Exact);
        Assert.NotEqual(EvalValue("sqrt(12)").Exact, EvalValue("sqrt(13)").Exact);
    }

    [Fact]
    public void HugeIntermediateValuesFallBackToDecimal()
    {
        // 10^(10^4) exceeds double range → Math ERROR rather than a hang or an exact 10001-digit integer.
        Assert.Throws<Calculator.Core.MathErrorException>(() => EvalValue("((((10^10)^10)^10)^10)"));
        // Inside double range but far too big to display: exact bookkeeping is dropped for a plain double.
        var v = EvalValue("(10^30)^10");
        Assert.False(v.IsExact);
        Assert.Equal(1e300, v.ToDouble(), 1e290);
    }

    // ----- display of exact values -----

    [Theory]
    [InlineData("frac(2sqrt(3),3)+frac(6,3sqrt(3))", "frac(4sqrt(3),3)")]
    [InlineData("1/2", "frac(1,2)")]
    [InlineData("-1/2", "-frac(1,2)")]
    [InlineData("frac(1,2+sqrt(3))", "2-sqrt(3)")]
    [InlineData("sin(15)", "frac(-sqrt(2)+sqrt(6),4)")]
    [InlineData("2π", "2π")]
    [InlineData("frac(π^2,4)", "frac(π^(2),4)")]
    [InlineData("frac(π,2)", "frac(π,2)")]
    [InlineData("7", "7")]
    [InlineData("0", "0")]
    [InlineData("-3", "-3")]
    [InlineData("sqrt(2)", "sqrt(2)")]
    [InlineData("-sqrt(2)-1", "-1-sqrt(2)")]
    [InlineData("1-sqrt(2)", "1-sqrt(2)")]
    public void SymbolicResultLayoutTree(string expr, string expected)
    {
        var v = EvalValue(expr, radians: false);
        Assert.True(v.IsExact);
        Assert.Equal(expected, Text(ValueFormatter.ToRow(v, decimalMode: false)));
    }

    [Theory]
    [InlineData("1/2", "0.5")]
    [InlineData("1/3", "0.3333333333")]
    [InlineData("-1/2", "-0.5")]
    [InlineData("20!", "2.432902008E(18)")]
    [InlineData("frac(1,10000)", "0.0001")]
    [InlineData("frac(1,100000)", "1E(-5)")]
    [InlineData("frac(1,10^11)", "1E(-11)")]
    [InlineData("π", "3.141592654")]
    public void DecimalResultLayoutTree(string expr, string expected)
        => Assert.Equal(expected, Text(ValueFormatter.ToRow(EvalValue(expr), decimalMode: true)));

    [Fact]
    public void LongIntegersAreShownAsDecimalsEvenInSymbolicMode()
    {
        Assert.Equal("12345678901", Text(ValueFormatter.ToRow(EvalValue("12345678901"), decimalMode: false)));
        Assert.Equal("2.432902008E(18)", Text(ValueFormatter.ToRow(EvalValue("20!"), decimalMode: false)));
        Assert.False(ValueFormatter.CanShowExact(EvalValue("frac(1,12345678901)").Exact!));
    }

    [Fact]
    public void BigRationalNormalises()
    {
        var r = new BigRational(6, -4);
        Assert.Equal("-3/2", r.ToString());
        Assert.Equal(new BigRational(3, 2), -r);
        Assert.Equal(BigRational.Parse("0.25"), new BigRational(1, 4));
        Assert.Equal(-1.5, r.ToDouble());
    }
}
