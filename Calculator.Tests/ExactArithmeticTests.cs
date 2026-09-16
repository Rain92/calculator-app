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
    [InlineData("50%", "1/2")]
    [InlineData("12.5%", "1/8")]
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
    public void BigIntegersStayExactUpToTheRepresentableLimit()
    {
        // Integer arithmetic runs in BigInteger, so a 301-digit power is exact — the old 40-digit
        // ceiling dropped it to a double long before anything forced it to.
        var v = EvalValue("(10^30)^10");
        Assert.True(v.IsExact);
        Assert.Equal(System.Numerics.BigInteger.Pow(10, 300), v.Exact!.AsRational!.Value.Numerator);

        // Past ~1023 digits the value can no longer be kept exact, and it is far outside double
        // range too, so it is a Math ERROR rather than a hang or a 10001-digit integer.
        Assert.Throws<Calculator.Core.MathErrorException>(() => EvalValue("((((10^10)^10)^10)^10)"));
    }

    [Theory]
    [InlineData("200!", 375)]                 // the headline case: 200! does not fit a double at all
    [InlineData("100!", 158)]
    [InlineData("2^2000", 603)]
    [InlineData("ncr(200,100)", 59)]
    public void LargeIntegerResultsAreExact(string expr, int digits)
    {
        var v = EvalValue(expr);
        Assert.True(v.IsExact);
        var n = v.Exact!.AsRational!.Value;
        Assert.True(n.IsInteger);
        Assert.Equal(digits, Calculator.Core.Numerics.IntegerMath.DigitCount(n.Numerator));
    }

    [Theory]
    [InlineData("200!", "7.886578674E(374)")]         // no double can hold this; the digits come from the integer
    [InlineData("100!", "9.332621544E(157)")]
    [InlineData("99999999*999999", "99999899000001")] // 14 digits, all of them real
    [InlineData("1234567890123", "1234567890123")]
    [InlineData("2^40", "1099511627776")]
    [InlineData("3^27", "7625597484987")]
    public void LargeIntegersDisplayEveryDigitTheyHave(string expr, string expected)
        => Assert.Equal(expected, Text(ValueFormatter.ToRow(EvalValue(expr), decimalMode: true)));

    [Fact]
    public void CancellingSurdSumsKeepTheirValueAndTheirSign()
    {
        // 768398401 − 543339720√2 is 6.5e-10, and both terms are ~7.7e8: adding their doubles
        // leaves nothing at all. Collapsing it to 0 also made Sign report 0, which skipped the
        // even-root guard and let Abs return a negative number.
        var value = EvalValue("(sqrt(2)-1)^(24)");
        Assert.True(value.IsExact);
        Assert.Equal(6.507041130607454e-10, value.ToDouble(), 1e-20);
        Assert.Equal(1, value.Exact!.Sign);
        Assert.Equal("6.507041131E(-10)", Text(ValueFormatter.ToRow(value, decimalMode: true)));

        var negative = EvalValue("(1-sqrt(2))^(23)");
        Assert.Equal(-1, negative.Exact!.Sign);
        Assert.Equal(1.5709386948432074e-9, EvalValue("abs((1-sqrt(2))^(23))").ToDouble(), 1e-20);
        Assert.Throws<Calculator.Core.MathErrorException>(() => EvalValue("sqrt((1-sqrt(2))^(23))"));
        Assert.Equal(-21.152966088469032, EvalValue("ln((sqrt(2)-1)^(24))").ToDouble(), 1e-9);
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
