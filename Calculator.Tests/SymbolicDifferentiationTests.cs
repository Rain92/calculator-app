using Calculator.Core;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using Calculator.Core.Symbolic;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>
/// d/dX with its point box left empty differentiates algebraically instead of sampling, and
/// answers with an expression in X.
/// </summary>
public class SymbolicDifferentiationTests
{
    private static string Derivative(string body, bool radians = true)
    {
        var expr = new DerivativeExpr(null, RowParser.Parse(MathText.Parse(body)));
        return Text(ExprRenderer.ToRow(SymbolicMath.Resolve(expr, radians, Value.Zero)));
    }

    [Theory]
    [InlineData("X", "1")]
    [InlineData("5", "0")]
    [InlineData("5X", "5")]
    [InlineData("X^2", "2X")]
    [InlineData("X*X", "2X")]
    [InlineData("X^2*X^3", "5X^(4)")]
    [InlineData("X^3-2X^2+X-7", "3X^(2)-4X+1")]
    [InlineData("(X+1)^3", "3(X+1)^(2)")]
    [InlineData("(2X)^3", "24X^(2)")]
    [InlineData("(X^2+1)^5", "10X(X^(2)+1)^(4)")]
    [InlineData("πX^2", "2πX")]
    public void Polynomials(string body, string expected) => Assert.Equal(expected, Derivative(body));

    [Theory]
    [InlineData("frac(1,X)", "-frac(1,X^(2))")]
    [InlineData("frac(X,2)", "frac(1,2)")]
    [InlineData("frac(1,X^2)", "-frac(2,X^(3))")]
    // The numerator has to be collected, or the quotient rule leaves "X-1-(X+1)" standing.
    [InlineData("frac(X+1,X-1)", "-frac(2,(X-1)^(2))")]
    [InlineData("frac(sin(X),X)", "frac(Xcos(X)-sin(X),X^(2))")]
    public void Quotients(string body, string expected) => Assert.Equal(expected, Derivative(body));

    [Theory]
    [InlineData("sqrt(X)", "frac(1,2sqrt(X))")]
    [InlineData("cbrt(X)", "frac(1,3X^(frac(2,3)))")]
    [InlineData("X^frac(1,2)", "frac(1,2sqrt(X))")]
    [InlineData("sqrt(X^2+1)", "frac(X,sqrt(X^(2)+1))")]
    [InlineData("frac(1,sqrt(X))", "-frac(1,2X^(frac(3,2)))")]
    [InlineData("sqrt(sin(X))", "frac(cos(X),2sqrt(sin(X)))")]
    public void Roots(string body, string expected) => Assert.Equal(expected, Derivative(body));

    [Theory]
    [InlineData("sin(X)", "cos(X)")]
    [InlineData("cos(X)", "-sin(X)")]
    [InlineData("tan(X)", "frac(1,cos(X)^(2))")]
    [InlineData("sin(X^2)", "2Xcos(X^(2))")]
    [InlineData("sin(2X)", "2cos(2X)")]
    [InlineData("sin(X)cos(X)", "cos(X)^(2)-sin(X)^(2)")]
    [InlineData("sin(cos(X))", "-cos(cos(X))sin(X)")]
    [InlineData("asin(X)", "frac(1,sqrt(1-X^(2)))")]
    [InlineData("acos(X)", "-frac(1,sqrt(1-X^(2)))")]
    [InlineData("atan(X)", "frac(1,X^(2)+1)")]
    [InlineData("sinh(X)", "cosh(X)")]
    [InlineData("cosh(X)", "sinh(X)")]
    [InlineData("tanh(X)", "frac(1,cosh(X)^(2))")]
    [InlineData("atanh(X)", "frac(1,1-X^(2))")]
    public void Trigonometry(string body, string expected) => Assert.Equal(expected, Derivative(body));

    [Theory]
    // In degree mode sin(x) means sin(x·π/180), so the chain rule leaves a π/180 behind — and the
    // inverse functions, which answer in degrees, leave a 180/π. Missing this is silent and wrong.
    [InlineData("sin(X)", "frac(πcos(X),180)")]
    [InlineData("cos(X)", "-frac(πsin(X),180)")]
    [InlineData("tan(X)", "frac(π,180cos(X)^(2))")]
    [InlineData("sin(X^2)", "frac(πXcos(X^(2)),90)")]
    [InlineData("asin(X)", "frac(180,πsqrt(1-X^(2)))")]
    [InlineData("atan(X)", "frac(180,π(X^(2)+1))")]
    // The hyperbolic family takes no angle, exactly as when it is evaluated.
    [InlineData("sinh(X)", "cosh(X)")]
    public void DegreeModeScalesTheTrigDerivatives(string body, string expected)
        => Assert.Equal(expected, Derivative(body, radians: false));

    [Theory]
    [InlineData("ln(X)", "frac(1,X)")]
    [InlineData("ln(2X)", "frac(1,X)")]
    [InlineData("exp(X)", "exp(X)")]
    [InlineData("ℯ^X", "e^(X)")]                      // and not "ℯ^X·ln(ℯ)"
    [InlineData("2^X", "2^(X)ln(2)")]
    [InlineData("log10(X)", "frac(1,Xln(10))")]
    [InlineData("logbase(2,X)", "frac(1,Xln(2))")]
    [InlineData("ln(sin(X))", "frac(cos(X),sin(X))")]
    [InlineData("X*ln(X)", "ln(X)+1")]
    // X in the base and the exponent needs logarithmic differentiation; the power rule is wrong.
    [InlineData("X^X", "X^(X)(ln(X)+1)")]
    public void ExponentialsAndLogarithms(string body, string expected) => Assert.Equal(expected, Derivative(body));

    [Fact]
    public void AbsoluteValueDifferentiatesToItsSign() => Assert.Equal("frac(X,abs(X))", Derivative("abs(X)"));

    [Theory]
    [InlineData("X!")]
    [InlineData("(4)P(X)")]
    [InlineData("(4)C(X)")]
    [InlineData("sum(1,X,X)")]
    [InlineData("prod(1,X,X)")]
    [InlineData("integral(0,X,X)")]
    [InlineData("nthroot(X,2)")]
    public void ConstructsWithNoDerivativeAreMathErrors(string body)
        => Assert.Throws<MathErrorException>(() => Derivative(body));

    [Theory]
    // Σ, Π and ∫ bind X in their body, so a derivative sees them as constants — which is right.
    [InlineData("sum(1,5,X)", "0")]
    [InlineData("integral(0,1,X^2)", "0")]
    [InlineData("3", "0")]
    public void BoundVariablesAreConstants(string body, string expected) => Assert.Equal(expected, Derivative(body));

    [Fact]
    public void DerivativesNest()
    {
        // The inner d/dx is expanded before the outer one differentiates it, so the second
        // derivative comes out of the same machinery.
        Assert.Equal("6X", Text(SymbolicRow("deriv(,deriv(,X^3))")));
        Assert.Equal("4X", Text(SymbolicRow("2deriv(,X^2)")));
        Assert.Equal("2X+1", Text(SymbolicRow("deriv(,X^2)+1")));
    }

    private static MathRow SymbolicRow(string text, bool radians = true)
        => SymbolicMath.ResolveToRow(MathText.Parse(text), radians, Value.Zero);

    [Theory]
    // A symbolic derivative is checkable: evaluated at a point it must agree with the numeric one.
    [InlineData("X^3-2X^2+X-7", 1.7)]
    [InlineData("sin(X^2)", 2.4)]
    [InlineData("frac(X+1,X-1)", 3.5)]
    [InlineData("X^X", 1.3)]
    [InlineData("sqrt(X^2+1)", -1.6)]
    [InlineData("exp(X^2)", 0.9)]
    [InlineData("logbase(2,X)", 4.25)]
    public void SymbolicAgreesWithTheNumericDerivative(string body, double at)
    {
        var bodyExpr = RowParser.Parse(MathText.Parse(body));
        var symbolic = SymbolicMath.Resolve(new DerivativeExpr(null, bodyExpr), true, Value.Zero);
        var point = new NumberExpr(BigRational.Parse(at.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        double numeric = new Evaluator(true).Evaluate(new DerivativeExpr(point, bodyExpr)).ToDouble();
        double symbolicValue = ValueAt(symbolic, point);
        Assert.Equal(numeric, symbolicValue, Math.Abs(numeric) * 1e-6 + 1e-9);
    }

    [Theory]
    // Brackets are part of correctness: the row put on screen has to parse back to the same value.
    [InlineData("sin(cos(X))")]
    [InlineData("(X^2+1)^5")]
    [InlineData("frac(X+1,X-1)")]
    [InlineData("X^X")]
    [InlineData("sqrt(sin(X))")]
    public void TheRenderedRowParsesBackToTheSameExpression(string body)
    {
        var symbolic = SymbolicMath.Resolve(new DerivativeExpr(null, RowParser.Parse(MathText.Parse(body))), true, Value.Zero);
        var reparsed = RowParser.Parse(ExprRenderer.ToRow(symbolic));
        var at = new NumberExpr(new BigRational(2));
        double before = ValueAt(symbolic, at);
        double after = ValueAt(reparsed, at);
        Assert.Equal(before, after, Math.Abs(before) * 1e-12 + 1e-12);
    }

    /// <summary>Evaluates an expression in X by substituting the point for every X in it.</summary>
    private static double ValueAt(Expr e, NumberExpr at) => new Evaluator(true).Evaluate(Substitute(e, at)).ToDouble();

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

    /// <summary>d/dx, body typed, point box left empty — the cursor never leaves the body.</summary>
    private static CalculatorSession TypeDerivativeOfXSquared()
    {
        var s = new CalculatorSession();
        s.Derivative();
        s.Variable(); s.Square();
        return s;
    }

    [Fact]
    public void AnEmptyPointBoxDifferentiatesOnEquals()
    {
        var s = TypeDerivativeOfXSquared();
        Assert.Equal("deriv(▢,X^(2))", Text(s.Editor));

        // Nothing is shown while typing: an empty box is also what a half-typed point looks like,
        // and a derivative flashing up on every keystroke would be noise.
        Assert.Null(s.ResultRow());
        Assert.Null(s.Preview());

        s.Evaluate();
        Assert.Null(s.Error);
        Assert.True(s.HasCommittedResult);
        Assert.True(s.HasSymbolicResult);
        Assert.Equal("2X", ResultText(s));
    }

    [Fact]
    public void APointStillEvaluatesNumerically()
    {
        var s = new CalculatorSession();
        s.Derivative();
        s.Variable(); s.Square();
        s.Right();                      // into the point box
        s.Digit('3');
        s.Evaluate();
        Assert.False(s.HasSymbolicResult);
        Assert.Equal("6", ResultText(s));
    }

    [Fact]
    public void AnExpressionInXIsNotAnAnswer()
    {
        var s = new CalculatorSession();
        s.Digit('7'); s.Evaluate();
        Assert.Equal(7.0, s.Answer.ToDouble());

        s.Clear();
        s.Derivative(); s.Variable(); s.Square();
        s.Evaluate();
        // Ans holds the last *number*; 2X cannot become one, so it is left alone rather than
        // silently reset or half-updated.
        Assert.Equal(7.0, s.Answer.ToDouble());
    }

    [Fact]
    public void AnOperatorAfterASymbolicResultContinuesFromTheExpression()
    {
        var s = TypeDerivativeOfXSquared();
        s.Evaluate();
        s.Multiply(); s.Digit('3');
        // Not "Ans×3": Ans is a stale number here. The brackets keep a following x² from
        // squaring only the X.
        Assert.Equal("(2X)*3", Text(s.Editor));
        Assert.False(s.HasSymbolicResult);
    }

    [Fact]
    public void ADigitAfterASymbolicResultStartsFresh()
    {
        var s = TypeDerivativeOfXSquared();
        s.Evaluate();
        s.Digit('5');
        Assert.Equal("5", Text(s.Editor));
        Assert.False(s.HasCommittedResult);
    }

    [Fact]
    public void AConstantDerivativeIsAnOrdinaryNumber()
    {
        var s = new CalculatorSession();
        s.Derivative();
        s.Digit('5'); s.Variable();      // d/dX(5X) = 5
        s.Evaluate();
        Assert.False(s.HasSymbolicResult);
        Assert.Equal("5", ResultText(s));
        Assert.Equal(5.0, s.Answer.ToDouble());
    }

    [Fact]
    public void SomethingWithNoDerivativeIsAMathError()
    {
        var s = new CalculatorSession();
        s.Derivative();
        s.Variable(); s.Factorial();     // d/dX(X!)
        s.Evaluate();
        Assert.Equal("Math ERROR", s.Error);
        Assert.False(s.HasCommittedResult);
    }

    [Fact]
    public void EditingClearsTheSymbolicResult()
    {
        var s = TypeDerivativeOfXSquared();
        s.Evaluate();
        Assert.True(s.HasSymbolicResult);
        s.Delete();
        Assert.False(s.HasSymbolicResult);
        Assert.False(s.HasCommittedResult);
    }

    [Fact]
    public void ContinuingFromASymbolicResultEvaluatesSymbolically()
    {
        var s = TypeDerivativeOfXSquared();
        s.Evaluate();
        s.Add(); s.Digit('1');
        s.Evaluate();
        Assert.Null(s.Error);
        Assert.Equal("2X+1", ResultText(s));
        s.Square();
        s.Evaluate();
        Assert.Equal("(2X+1)^(2)", ResultText(s));
    }

    // ----- roots of even powers -----

    [Theory]
    [InlineData("sqrt(X^2)", "frac(X,abs(X))")]
    [InlineData("X*sqrt(X^2)", "2abs(X)")]
    [InlineData("sqrt(X^4)", "2X")]
    [InlineData("root(3,X^3)", "1")]
    [InlineData("sqrt(X)^2", "1")]
    public void ARootOfAnEvenPowerIsAnAbsoluteValue(string body, string expected)
        => Assert.Equal(expected, Derivative(body));

    // ----- constants are numbers -----

    private static CalculatorSession DerivativeAfterSeven(params Action<CalculatorSession>[] body)
    {
        var s = new CalculatorSession();
        s.Digit('7'); s.Evaluate();
        s.Clear();
        s.Derivative();
        foreach (var key in body) key(s);
        s.Evaluate();
        return s;
    }

    [Fact]
    public void AnExactConstantGoesIntoAns()
    {
        var s = DerivativeAfterSeven(k => k.Pi(), k => k.Variable());               // d/dX(πX) = π
        Assert.False(s.HasSymbolicResult);
        Assert.Equal("π", ResultText(s));
        Assert.Equal(Math.PI, s.Answer.ToDouble());
        s.ToggleDisplayMode();
        Assert.Equal("3.141592654", ResultText(s));
    }

    [Fact]
    public void AFractionOnScreenIsTheFractionInAns()
    {
        var s = DerivativeAfterSeven(k => k.Variable(), k => k.Divide(), k => k.Digit('2'));
        Assert.Equal("frac(1,2)", ResultText(s));
        s.Clear();
        s.Digit('4'); s.Multiply(); s.Ans(); s.Evaluate();
        Assert.Equal("2", ResultText(s));                                           // was 28, with the old 7
    }

    [Fact]
    public void AConstantWithoutAnExactValueKeepsItsClosedForm()
    {
        var s = DerivativeAfterSeven(k => k.Euler(), k => k.Variable());            // d/dX(ℯX) = ℯ
        Assert.Equal("e", ResultText(s));
        Assert.Equal(Math.E, s.Answer.ToDouble());
        s.ToggleDisplayMode();
        Assert.Equal("2.718281828", ResultText(s));
        s.Multiply(); s.Digit('2'); s.Evaluate();
        Assert.Equal(2 * Math.E, s.Answer.ToDouble(), 12);
    }

    [Fact]
    public void ADerivativeAtAPointInsideASymbolicOneIsEvaluated()
    {
        var s = new CalculatorSession();
        s.Editor.Load(MathText.Parse("deriv(2,deriv(,X^3))"));
        s.Evaluate();
        Assert.Equal("12", ResultText(s));                                          // was d/dX(3X²)|X=2
        Assert.Equal(12.0, s.Answer.ToDouble(), 8);
    }

    [Fact]
    public void AConstantWithoutAValueIsAMathError()
    {
        var s = new CalculatorSession();
        s.Editor.Load(MathText.Parse("deriv(,X*ln(0))"));
        s.Evaluate();
        Assert.Equal("Math ERROR", s.Error);
    }

    [Fact]
    public void ANumberWrittenWithAPowerOfTenIsBracketedUnderAnExponent()
        => Assert.Equal("(1E(16))^(X)ln(1E(16))", Derivative("(1E(16))^X"));
}
