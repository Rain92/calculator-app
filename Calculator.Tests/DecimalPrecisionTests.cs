using System.Diagnostics;
using System.Globalization;
using Calculator.Core;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>
/// Values without an exact form are decimals of 34 digits. The expected values were calculated
/// independently, with 130 digits.
/// </summary>
public class DecimalPrecisionTests
{
    private static Real Number(string text) => Real.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>Asserts that the value is right to the given number of digits.</summary>
    private static void AssertDigits(string expected, string text, int digits, bool radians = true)
    {
        Real want = Number(expected), got = EvalValue(text, radians).ToReal();
        Assert.True(Real.Abs(got - want) <= Real.Abs(want) * Real.ScaleB(1, -digits), $"{text} is {want}, not {got}");
    }

    [Theory]
    [InlineData("sqrt(2)*ℯ", "3.844231028159116824863671637426277E+0")]
    [InlineData("π*ℯ", "8.539734222673567065463550869546574E+0")]
    [InlineData("root(7,ℯ)", "1.153564994895107753461339624471862E+0")]
    [InlineData("logbase(7,1234.5)", "3.658144910874243098627831686938734E+0")]
    [InlineData("ln(200!)", "8.632319871924054734957066166881352E+2")]
    [InlineData("root(3,200!)", "9.239097424397147156681385096444882E+124")]
    [InlineData("(1+1E(-9))^(1E(9))", "2.718281827099904322376644023860333E+0")]
    [InlineData("(1+1E(-40))^(1E(40))", "2.718281828459045235360287471352662E+0")]
    [InlineData("(1+frac(1E(-25),3))^(1E(25))", "1.395612425086089528628125311849184E+0")]
    [InlineData("ln(1+1E(-40))", "1.000000000000000000000000000000000E-40")]
    [InlineData("logbase(1+1E(-40),2)", "6.931471805599453094172321214581766E+39")]
    [InlineData("log(1.0000000001)", "4.342944818815371035574139758069509E-11")]
    [InlineData("atan(2)", "6.343494882292201064842780627954671E+1", false)]
    [InlineData("acos(0.3)", "7.254239687627790770975395420755506E+1", false)]
    [InlineData("sum(1,3000,sin(X))", "1.917825991589765250805260279414753E+0")]
    [InlineData("sum(1,5000,frac(1,X))", "9.094508852984436967261245533393439E+0")]
    [InlineData("sum(0,10000,frac(2^X,X!))", "7.389056098930650227230427460575008E+0")]
    [InlineData("prod(1,3000,1+frac(1,X^2))", "3.674852959433860758219445918257177E+0")]
    public void FunctionsAreRightToThirtyDigits(string text, string expected, bool radians = true)
        => AssertDigits(expected, text, 30, radians);

    [Theory]
    // The sine of .NET itself loses digits for angles such as 887.5, and all of them around 10⁴⁰.
    [InlineData("sin(12345678.3)", "-9.898166304631385076923174178458791E-1")]
    [InlineData("sin(887.5)", "9.999999971603686271659898981019984E-1")]
    [InlineData("cos(1967442994348.5)", "8.649525311603491427709438053707368E-1")]
    [InlineData("sin(355)", "-3.014435335948844921433028000865010E-5")]
    [InlineData("cos(11)", "4.425697988050785748355024723941573E-3")]
    [InlineData("sin(1000+frac(1,3))", "9.653730169426912263781982055998613E-1")]
    [InlineData("cos(1E(12)+frac(1,7))", "8.704071558788015975334511790808692E-1")]
    [InlineData("tan(1.57079632679489661923)", "7.566061325681536674538448153328093E+20")]
    [InlineData("sin(10^40)", "-5.696334009536363273080341815735687E-1")]
    [InlineData("sin(3.820047808655040375318295099782771E(40))", "-9.478011546805524248255464462470565E-1")]
    [InlineData("tan(10^100)", "4.012319619908143541857543436532950E-1")]
    [InlineData("sin(1E(12)+1)", "-9.816271834476639534965048998181408E-1", false)]
    [InlineData("tan(89.99999)", "5.729577951308173910038082336973140E+6", false)]
    [InlineData("sin(ln(2)*1000)", "-4.517001998731401179456957627433639E-1", false)]
    public void AnglesOfAnySizeAreReducedExactly(string text, string expected, bool radians = true)
        => AssertDigits(expected, text, 30, radians);

    [Theory]
    // All of these were a Math ERROR, or 0.
    [InlineData("ℯ^1000", "1.970071114017046993888879352243323E+434")]
    [InlineData("ℯ^(-5000)", "3.369694148308917514450032323813220E-2172")]
    [InlineData("2^10000", "1.995063116880758384883742162683585E+3010")]
    [InlineData("0.5^(10000)", "5.012372749206452009297555933742978E-3011")]
    [InlineData("frac(ℯ^1000,ℯ^999)", "2.718281828459045235360287471352662E+0")]
    [InlineData("500!", "1.220136825991110068701238785423047E+1134")]
    [InlineData("2000!", "3.316275092450633241175393380576324E+5735")]
    [InlineData("ncr(5000,2500)", "1.593718685349438375691025792935919E+1503")]
    [InlineData("npr(3000,1000)", "1.251210918202685959230173149826242E+3395")]
    public void ValuesReachFarBeyondADouble(string text, string expected) => AssertDigits(expected, text, 28);

    [Theory]
    [InlineData("ℯ^(20000)")]
    [InlineData("10^(6200)*ln(2)")]
    [InlineData("(ℯ^(9000))^2")]
    [InlineData("ncr(30000,15000)")]
    public void BeyondThatTheyAreStillAnError(string text) => Assert.Throws<MathErrorException>(() => EvalValue(text));

    // ----- differences -----

    [Theory]
    [InlineData("ℯ^(1E(-12))-1", "1.000000000000500000000000166666667E-12", 20)]      // 1.000088901×10⁻¹²
    [InlineData("1-cos(1E(-6))", "4.999999999999583333333333347222222E-13", 20)]      // 5.000444503×10⁻¹³
    [InlineData("ln(2)*1E(15)-693147180559945", "0.3094172321214581765680755001343603", 17)]   // 0.25
    [InlineData("ln(10^(20)+1)-ln(10^(20))", "9.999999999999999999950000000000000E-21", 12)]    // 0
    public void WhatIsLeftOfNearlyEqualNumbersIsRight(string text, string expected, int digits)
        => AssertDigits(expected, text, digits);

    [Theory]
    [InlineData("sin(2)^2+cos(2)^2-1")]
    [InlineData("ℯ^(0.5)*ℯ^(0.5)-ℯ")]
    [InlineData("asin(0.3)+acos(0.3)-frac(π,2)")]
    [InlineData("atanh(0.5)-frac(ln(3),2)")]
    [InlineData("sin(π*frac(ℯ,ℯ))")]
    [InlineData("sin(ln(2)*frac(5π,ln(2)))")]
    [InlineData("acos(sin(2)^2+cos(2)^2)")]
    [InlineData("ln(sin(2)^2+cos(2)^2)")]
    public void WhatIsLeftOfEqualNumbersIsZero(string text)
    {
        var value = EvalValue(text);
        Assert.True(value.IsZero, $"{text} is {value}");
        Assert.Throws<MathErrorException>(() => EvalValue($"frac(1,{text})"));
    }

    [Theory]
    [InlineData("ℯ^(ln(7))", 7)]
    [InlineData("ln(ℯ^5)", 5)]
    [InlineData("ln(ℯ)", 1)]
    [InlineData("(-2)^(ln(ℯ^3))", -8)]
    [InlineData("ℯ^(ln(123456789012))", 123456789012)]
    public void AnIntegerInAllButTheRoundingErrorIsOne(string text, double expected)
        => Assert.Equal((Real)expected, EvalValue(text).ToReal());

    [Fact]
    public void ATangentWithoutAValueIsAnError()
        => Assert.Throws<MathErrorException>(() => EvalValue("tan(ln(2)*frac(π,2ln(2)))"));

    // ----- derivatives -----

    [Theory]
    [InlineData("deriv(1,ℯ^X)", "2.718281828459045235360287471352662")]
    [InlineData("deriv(2,X^X)", "6.772588722239781237668928485832706")]
    [InlineData("deriv(10000,sin(X))", "-0.9521553682590148512402180463371543")]
    [InlineData("deriv(0.3,frac(1,X^2))", "-74.07407407407407407407407407407407")]
    public void DerivativesAreRightToTwentyDigits(string text, string expected) => AssertDigits(expected, text, 20);

    [Fact]
    public void ADerivativeOfADerivativeStillHasTheDigitsOnScreen()
        => AssertDigits("12", "deriv(1,deriv(X,X^4))", 11);

    [Fact]
    public void ADerivativeOfAnIntegralKnowsThatTheIntegralIsADouble()
        => AssertDigits("0.8414709848078965", "deriv(1,integral(0,X,sin(X)))", 9);

    // ----- integrals, which are calculated in doubles -----

    [Theory]
    [InlineData("integral(-1,8,root(3,X))", 11.25)]
    [InlineData("integral(-1,8,X^(frac(1,3)))", 11.25)]
    [InlineData("integral(-1,1,X^(frac(2,3)))", 1.2)]
    [InlineData("integral(-1,1,root(5,X)^2)", 10.0 / 7)]
    [InlineData("integral(1,9,sqrt(X))", 52.0 / 3)]
    [InlineData("integral(2,8,logbase(2,X))", 13.343829754666217)]
    [InlineData("integral(0,2,sum(0,3,X))", 12)]                       // the inner X is the sum's own
    [InlineData("integral(0,1,integral(0,X,X^2))", 1.0 / 12)]
    [InlineData("integral(0,1,X*(200!)*frac(1,199!))", 100)]           // constants beyond a double
    [InlineData("integral(1,1E(300),frac(1,X^2))", 1)]                 // X² beyond a double
    [InlineData("integral(-2,2,(-2)^2*abs(X)-X)", 16)]
    public void IntegrandsMeanTheSameInDoubles(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-9, 1 + 1e-9);

    [Theory]
    [InlineData("integral(0,90,sin(X))", 57.29577951308232)]
    [InlineData("integral(-45,45,cos(X))", 81.02846845413954)]
    [InlineData("integral(0,45,tan(X))", 19.85720401373864)]
    [InlineData("integral(0,1,atan(X))", 25.142795986261355)]
    public void IntegrandsUseTheAngleUnitInDoubles(string text, double expected)
        => Assert.InRange(Eval(text, radians: false) / expected, 1 - 1e-9, 1 + 1e-9);

    [Theory]
    [InlineData("integral(-2,-1,ln(X))")]
    [InlineData("integral(-2,-1,sqrt(X))")]
    [InlineData("integral(-2,-1,X^(0.5))")]
    [InlineData("integral(-1,1,frac(1,X))")]
    [InlineData("integral(0,1,frac(1,X-X))")]
    public void AnUndefinedIntegrandIsStillAnError(string text) => Assert.Throws<MathErrorException>(() => EvalValue(text));

    [Fact]
    public void AnIntegralIsStoredWithoutTheNoiseOfItsDoubles()
        => Assert.Equal(Number("0.333333333333333"), EvalValue("integral(0,1,X^2)").ToReal());

    [Theory]
    [InlineData("integral(0,1,frac(1,sqrt(X)))", "2")]                       // 1.99999999999977
    [InlineData("integral(0,1,ln(X))", "-1")]                                // −0.999999999999902
    [InlineData("integral(0,10000,X^2)", "333333333333.333")]
    [InlineData("integral(0,1E(12),frac(1,sqrt(X)))", "2000000")]
    [InlineData("integral(0,1E(10),abs(sin(X))^0*1.5)", "15000000000")]
    // These give out after 7 digits, and showed 10: 4.828427077, 636437.6093 and 8755604.15.
    [InlineData("integral(0,3,frac(1,sqrt(abs(X-1))))", "4.828427")]
    [InlineData("integral(0,1000,1000abs(sin(X)))", "636437.6")]
    [InlineData("integral(0,10,10^6*frac(1,sqrt(abs(X-3))))", "8755604")]
    public void AnIntegralShowsOnlyDigitsItHas(string text, string expected)
        => Assert.Equal(expected, NumberFormat.FormatDecimal(EvalValue(text).ToReal()));

    // ----- cost -----

    [Fact]
    public void AVeryLongSumOfALongFormulaGoesOnInDoubles()
    {
        // Σ over 200,000 terms of 33 operations each: 5 s and more in decimals only.
        const string term = "sin(X)*cos(X)*ℯ^(-frac(X,1000))+ln(X)-ln(X)+atan(X)-atan(X)+sqrt(X)*0+cos(X)^2+sin(X)^2-1";
        var watch = Stopwatch.StartNew();
        double value = Eval($"sum(1,199999,{term})");
        Assert.Equal(0.16052309730757, value, 1e-10);
        Assert.True(watch.Elapsed.TotalSeconds < 8, $"took {watch.Elapsed.TotalSeconds:0.0} s");
    }

    [Fact]
    public void TheTermsInDoublesFitTheOnesInDecimals()
        // The harmonic number of 199999, with a formula long enough to use the budget up.
        => Assert.InRange(Eval("sum(1,199999,frac(1,X)+sin(X)-sin(X)+cos(X)-cos(X))") / 12.783285810429623, 1 - 1e-12, 1 + 1e-12);

    // ----- the session -----

    [Fact]
    public void AnsKeepsAllDigitsThroughARestart()
    {
        var s = new CalculatorSession { UseRadians = true };
        s.Editor.Load(MathText.Parse("sin(1)"));
        s.Evaluate();
        var restarted = new CalculatorSession { UseRadians = true };
        Assert.True(restarted.RestoreState(s.SaveState()));
        Assert.Equal(Number("0.8414709848078965066525023216302990"), restarted.Answer.ToReal());
    }

    [Fact]
    public void AStateSavedWithDoublesCanStillBeRead()
    {
        var s = new CalculatorSession { UseRadians = true };
        s.Editor.Load(MathText.Parse("sin(1)"));
        s.Evaluate();
        string state = s.SaveState();
        Assert.Contains("~0.8414709848078965066525023216302990", state);
        var restarted = new CalculatorSession { UseRadians = true };
        Assert.True(restarted.RestoreState(state.Replace("~0.8414709848078965066525023216302990", "~0.8414709848078965")));
        Assert.Equal(0.8414709848078965, restarted.Answer.ToDouble());
    }
}
