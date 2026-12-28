using Calculator.Core;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using Calculator.Core.Symbolic;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>
/// ∫ with both bound boxes left empty antidifferentiates instead of running quadrature. Unlike
/// differentiation this is best effort — most elementary functions have no elementary
/// antiderivative — so "no closed form" is a real and correct answer here.
/// </summary>
public class SymbolicIntegrationTests
{
    private static string Antiderivative(string integrand, bool radians = true)
    {
        var expr = new IntegralExpr(null, null, RowParser.Parse(MathText.Parse(integrand)));
        return Text(ExprRenderer.ToRow(SymbolicMath.Resolve(expr, radians, Value.Zero)));
    }

    [Theory]
    [InlineData("5", "5X")]
    [InlineData("X", "frac(X^(2),2)")]
    [InlineData("X^2", "frac(X^(3),3)")]
    [InlineData("3X^2+2X+1", "X^(3)+X^(2)+X")]
    [InlineData("2X+3", "X^(2)+3X")]
    [InlineData("frac(1,X)", "ln(abs(X))")]
    // 1/X² is a negative power hiding in a denominator, which the power rule has to be told about.
    [InlineData("frac(1,X^2)", "-frac(1,X)")]
    [InlineData("X^(-3)", "-frac(1,2X^(2))")]
    [InlineData("sqrt(X)", "frac(2X^(frac(3,2)),3)")]
    [InlineData("cbrt(X)", "frac(3X^(frac(4,3)),4)")]
    [InlineData("frac(1,sqrt(X))", "2sqrt(X)")]
    public void PowersAndPolynomials(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    // ∫g(aX+b) = G(aX+b)/a. Linearity of the argument is tested by differentiating it.
    [InlineData("(2X+1)^5", "frac((2X+1)^(6),12)")]
    [InlineData("frac(1,2X+1)", "frac(ln(abs(2X+1)),2)")]
    [InlineData("sin(2X)", "-frac(cos(2X),2)")]
    [InlineData("cos(3X+1)", "frac(sin(3X+1),3)")]
    [InlineData("exp(2X)", "frac(exp(2X),2)")]
    [InlineData("sqrt(2X+1)", "frac((2X+1)^(frac(3,2)),3)")]
    [InlineData("frac(1,(3X+2)^2)", "-frac(1,3(3X+2))")]
    public void LinearArguments(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    [InlineData("sin(X)", "-cos(X)")]
    [InlineData("cos(X)", "sin(X)")]
    [InlineData("tan(X)", "-ln(abs(cos(X)))")]
    [InlineData("exp(X)", "exp(X)")]
    [InlineData("ℯ^X", "e^(X)")]
    [InlineData("2^X", "frac(2^(X),ln(2))")]
    [InlineData("ln(X)", "Xln(X)-X")]
    [InlineData("sinh(X)", "cosh(X)")]
    [InlineData("cosh(X)", "sinh(X)")]
    [InlineData("tanh(X)", "ln(cosh(X))")]
    [InlineData("asin(X)", "Xasin(X)+sqrt(1-X^(2))")]
    [InlineData("atan(X)", "Xatan(X)-frac(ln(X^(2)+1),2)")]
    [InlineData("abs(X)", "frac(Xabs(X),2)")]
    public void StandardForms(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    // c + k·u² is read by extraction, not by pattern matching, so the coefficients may be anything
    // — 1/(4X²+1) and 1/(X²+4) work, not just the textbook 1/(X²+1).
    [InlineData("frac(1,X^2+1)", "atan(X)")]
    [InlineData("frac(1,4X^2+1)", "frac(atan(2X),2)")]
    [InlineData("frac(1,X^2+4)", "frac(atan(frac(X,2)),2)")]
    [InlineData("frac(1,2X^2+1)", "frac(atan(Xsqrt(2)),sqrt(2))")]
    [InlineData("frac(1,1-X^2)", "frac(ln(abs(frac(X+1,1-X))),2)")]
    [InlineData("frac(1,1-4X^2)", "frac(ln(abs(frac(2X+1,1-2X))),4)")]
    [InlineData("frac(1,3-X^2)", "frac(ln(abs(frac(sqrt(3)+X,sqrt(3)-X))),2sqrt(3))")]
    [InlineData("frac(1,sqrt(1-X^2))", "asin(X)")]
    [InlineData("frac(1,sqrt(4-X^2))", "asin(frac(X,2))")]
    [InlineData("frac(1,sqrt(X^2+1))", "asinh(X)")]
    [InlineData("frac(1,sqrt(X^2-4))", "ln(abs(X+sqrt(X^(2)-4)))")]
    [InlineData("frac(1,cos(X)^2)", "tan(X)")]
    [InlineData("frac(1,cosh(X)^2)", "tanh(X)")]
    public void ReciprocalForms(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    // Derivative-divides: if f/u' depends on X only through u then the substitution closes. No
    // table can hold these — the inner function is arbitrary.
    [InlineData("X*exp(X^2)", "frac(exp(X^(2)),2)")]
    [InlineData("sin(X)cos(X)", "-frac(cos(X)^(2),2)")]
    [InlineData("frac(X,X^2+1)", "frac(ln(abs(X^(2)+1)),2)")]
    [InlineData("X*sqrt(X^2+1)", "frac((X^(2)+1)^(frac(3,2)),3)")]
    [InlineData("frac(ln(X),X)", "frac(ln(X)^(2),2)")]
    [InlineData("sin(X)^3*cos(X)", "frac(sin(X)^(4),4)")]
    [InlineData("frac(exp(X),exp(X)+1)", "ln(abs(exp(X)+1))")]
    public void Substitution(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    // ∫u·v' = u·v − ∫u'·v, with u picked by the LIATE order. Differentiating u shrinks a
    // polynomial factor, which is what makes the recursion end.
    [InlineData("X*sin(X)", "sin(X)-Xcos(X)")]
    [InlineData("X*cos(X)", "Xsin(X)+cos(X)")]
    [InlineData("X*exp(X)", "Xexp(X)-exp(X)")]
    [InlineData("X*ln(X)", "frac(X^(2)ln(X),2)-frac(X^(2),4)")]
    [InlineData("X^3*ln(X)", "frac(X^(4)ln(X),4)-frac(X^(4),16)")]
    [InlineData("X^2*exp(X)", "X^(2)exp(X)-2(Xexp(X)-exp(X))")]
    public void IntegrationByParts(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    [InlineData("X^2+sin(X)", "frac(X^(3),3)-cos(X)")]
    [InlineData("3sin(X)+2cos(X)", "2sin(X)-3cos(X)")]
    [InlineData("2exp(X)-3X", "2exp(X)-frac(3X^(2),2)")]
    public void Linearity(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    // In degree mode sin(X) means sin(πX/180), so integrating one multiplies by 180/π — and where
    // the *antiderivative* is an inverse trig function, which answers in degrees, it is π/180
    // instead. Both directions occur, and both are silent when wrong.
    [InlineData("sin(X)", "-frac(180cos(X),π)")]
    [InlineData("cos(X)", "frac(180sin(X),π)")]
    [InlineData("tan(X)", "-frac(180ln(abs(cos(X))),π)")]
    [InlineData("sin(2X)", "-frac(90cos(2X),π)")]
    [InlineData("frac(1,cos(X)^2)", "frac(180tan(X),π)")]
    [InlineData("frac(1,X^2+1)", "frac(πatan(X),180)")]
    [InlineData("frac(1,sqrt(1-X^2))", "frac(πasin(X),180)")]
    [InlineData("atan(X)", "Xatan(X)-frac(90ln(X^(2)+1),π)")]
    [InlineData("asin(X)", "Xasin(X)+frac(180sqrt(1-X^(2)),π)")]
    // Neither the hyperbolic family nor plain algebra takes an angle.
    [InlineData("sinh(X)", "cosh(X)")]
    [InlineData("X^2", "frac(X^(3),3)")]
    public void DegreeModeScalesTheTrigAntiderivatives(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand, radians: false));

    [Theory]
    // These have no elementary antiderivative at all (the first three are the classic proofs).
    // Saying so is the right answer; inventing one would not be.
    [InlineData("exp(-X^2)")]
    [InlineData("frac(sin(X),X)")]
    [InlineData("sqrt(1+X^3)")]
    [InlineData("frac(1,ln(X))")]
    [InlineData("X!")]
    // Elementary, but it needs the cyclic by-parts trick of solving for the integral itself,
    // which this integrator does not do — a known limit, reported rather than guessed at.
    [InlineData("exp(X)sin(X)")]
    public void WhatHasNoClosedFormIsRefused(string integrand)
        => Assert.Throws<MathErrorException>(() => Antiderivative(integrand));

    [Theory]
    // The real check: F(b) − F(a) must equal what the numeric integrator gets over the same
    // interval. A wrong constant factor or a wrong degree scale survives everything else.
    [InlineData("X^3-2X^2+X-7", -1, 2, true)]
    [InlineData("frac(1,2X+1)", 1, 3, true)]
    [InlineData("X^2*sin(X)", 0, 1, true)]
    [InlineData("frac(1,X^2+4)", 0, 2, true)]
    [InlineData("X*exp(X^2)", 0, 1, true)]
    [InlineData("ln(X)", 1, 3, true)]
    [InlineData("frac(1,sqrt(4-X^2))", -1, 1, true)]
    [InlineData("sin(X)", 0, 90, false)]
    [InlineData("frac(1,X^2+1)", 0, 2, false)]
    [InlineData("X*sin(X)", 0, 90, false)]
    public void TheAntiderivativeMatchesNumericQuadrature(string integrand, double from, double to, bool radians)
    {
        var f = RowParser.Parse(MathText.Parse(integrand));
        var antiderivative = SymbolicMath.Resolve(new IntegralExpr(null, null, f), radians, Value.Zero);
        var evaluator = new Evaluator(radians);

        double symbolic = ValueAt(antiderivative, to, radians) - ValueAt(antiderivative, from, radians);
        double numeric = evaluator.Evaluate(new IntegralExpr(Number(from), Number(to), f)).ToDouble();
        Assert.Equal(numeric, symbolic, Math.Abs(numeric) * 1e-6 + 1e-9);
    }

    private static NumberExpr Number(double d)
        => new(BigRational.Parse(d.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static double ValueAt(Expr e, double at, bool radians)
        => new Evaluator(radians).Evaluate(Substitute(e, Number(at))).ToDouble();

    private static Expr Substitute(Expr e, NumberExpr at) => e switch
    {
        VariableExpr => at,
        UnaryExpr u => new UnaryExpr(u.Op, Substitute(u.Operand, at)),
        BinaryExpr b => new BinaryExpr(b.Op, Substitute(b.Left, at), Substitute(b.Right, at)),
        FunctionExpr f => new FunctionExpr(f.Function, Substitute(f.Argument, at)),
        RootExpr r => new RootExpr(r.Index is null ? null : Substitute(r.Index, at), Substitute(r.Radicand, at)),
        LogBaseExpr l => new LogBaseExpr(Substitute(l.Base, at), Substitute(l.Argument, at)),
        _ => e,
    };

    // ----- the keypad -----

    private static string ResultText(CalculatorSession s) => s.ResultRow() is { } r ? Text(r) : "";

    [Fact]
    public void EmptyBoundsAntidifferentiateOnEquals()
    {
        var s = new CalculatorSession();
        s.Integral();
        s.Variable(); s.Square();        // ∫X² dX, both bounds left empty
        Assert.Equal("integral(▢,▢,X^(2))", Text(s.Editor));

        // Nothing while typing: an empty bound box is also what a half-typed bound looks like.
        Assert.Null(s.ResultRow());
        Assert.Null(s.Preview());

        s.Evaluate();
        Assert.Null(s.Error);
        Assert.True(s.HasSymbolicResult);
        Assert.Equal("frac(X^(3),3)", ResultText(s));
    }

    [Fact]
    public void BoundsStillIntegrateNumerically()
    {
        var s = new CalculatorSession();
        s.Integral();
        s.Variable(); s.Square();
        s.Right(); s.Digit('0');          // lower bound
        s.Right(); s.Digit('3');          // upper bound
        s.Evaluate();
        Assert.False(s.HasSymbolicResult);
        Assert.Equal(9.0, s.Answer.ToDouble(), 1e-9);
    }

    [Fact]
    public void OneEmptyBoundIsStillJustUnfinished()
    {
        var s = new CalculatorSession();
        s.Integral();
        s.Variable(); s.Square();
        s.Right(); s.Digit('0');          // lower bound only
        s.Evaluate();
        Assert.Equal("Syntax ERROR", s.Error);
    }

    [Fact]
    public void AnIntegralWithNoClosedFormIsAMathError()
    {
        var s = new CalculatorSession();
        s.Integral();
        s.Function(FunctionKind.Exp); s.Subtract(); s.Variable(); s.Square();   // ∫ℯ^(−X²)
        s.Evaluate();
        Assert.Equal("Math ERROR", s.Error);
        Assert.False(s.HasCommittedResult);
    }

    [Fact]
    public void DifferentiatingAnAntiderivativeGivesTheIntegrandBack()
    {
        // ∫ then d/dX of the same body, in one expression: the two passes compose.
        var row = MathText.Parse("deriv(,integral(,,sin(X)))");
        Assert.Equal("sin(X)", Text(SymbolicMath.ResolveToRow(row, true, Value.Zero)));
    }

    [Fact]
    public void ARootOfASquareIntegratesAsAnAbsoluteValue()
        => Assert.Equal("frac(Xabs(X),2)", Antiderivative("sqrt(X^2)"));

    [Fact]
    public void ANegativePowerOfZeroIsAMathError()
    {
        var s = new CalculatorSession();
        s.Integral(); s.Digit('0'); s.Reciprocal();
        s.Evaluate();
        Assert.Equal("Math ERROR", s.Error);
    }

    // ----- cost -----

    [Theory]
    [InlineData("frac(X^3*3^X,2^X)")]
    [InlineData("frac(1,sqrt(X)*(X-10)^(frac(2,3)))")]
    [InlineData("frac(1,sqrt(X)*root(3,X-1))")]
    [InlineData("frac(1,root(3,X)*abs(2X))")]
    [InlineData("frac(1,root(3,X)*sqrt(X^2))")]
    public void AnIntegrandThatOutgrowsTheRulesIsGivenUpQuickly(string integrand)
    {
        // The rules were counted, but not the size of what they were applied to: up to 15 s.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Throws<MathErrorException>(() => Antiderivative(integrand));
        Assert.True(watch.Elapsed.TotalSeconds < 3, $"took {watch.Elapsed.TotalSeconds:0.0} s");
    }

    // ----- the whole domain -----

    [Theory]
    [InlineData("frac(1,1-X^2)", 2, 3)]
    [InlineData("frac(1,1-X^2)", -0.5, 0.5)]
    [InlineData("frac(1,9-4X^2)", -4, -2)]
    [InlineData("frac(1,sqrt(X^2-4))", -5, -3)]
    [InlineData("frac(1,sqrt(X^2-4))", 3, 5)]
    [InlineData("frac(1,sqrt(3X^2-4))", -5, -3)]
    [InlineData("frac(X+1,1-X^2)", 2, 3)]
    public void AnAntiderivativeIsDefinedWhereverItsIntegrandIs(string integrand, double from, double to)
    {
        double At(double x) => Eval(Antiderivative(integrand).Replace("X", $"({x.ToString(System.Globalization.CultureInfo.InvariantCulture)})"));
        double definite = Eval($"integral({from},{to},{integrand})".Replace("0,5", "0.5"));
        Assert.Equal(definite, At(to) - At(from), 9);
    }

    // ----- how it reads -----

    [Theory]
    [InlineData("(X^2+3X)*exp(2X)", "frac((X^(2)+3X)exp(2X),2)-frac((2X+3)exp(2X)-exp(2X),4)")]
    [InlineData("(X^2+X)*cos(2X)", "frac((X^(2)+X)sin(2X),2)-frac(sin(2X)-(2X+1)cos(2X),4)")]
    [InlineData("(X+1)*2^X", "frac(2^(X)(X+1),ln(2))-frac(2^(X),ln(2)^(2))")]
    public void APolynomialIsTheFactorThatGetsDifferentiated(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));

    [Theory]
    [InlineData("frac(X+1,1-X^2)", "frac(ln(abs(frac(X+1,1-X))),2)-frac(ln(abs(1-X^(2))),2)")]
    [InlineData("frac(X+1,X^2+1)", "frac(ln(abs(X^(2)+1)),2)+atan(X)")]
    [InlineData("frac(X+1,X)", "X+ln(abs(X))")]
    public void ASumOverADenominatorIsIntegratedTermByTerm(string integrand, string expected)
        => Assert.Equal(expected, Antiderivative(integrand));
}
