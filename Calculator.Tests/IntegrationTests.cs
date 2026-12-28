using Calculator.Core;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Layout;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>Definite integrals: numeric quadrature, the X variable, the template and its layout.</summary>
public class IntegrationTests
{
    [Theory]
    [InlineData("integral(0,frac(π,2),cos(X))", 1.0)]            // the display example
    [InlineData("integral(0,1,X^2)", 1.0 / 3)]
    [InlineData("integral(0,2,2X)", 4.0)]
    [InlineData("integral(1,ℯ,frac(1,X))", 1.0)]
    [InlineData("integral(0,1,sqrt(X))", 2.0 / 3)]                 // derivative singularity at 0
    [InlineData("integral(0,1,ln(X))", -1.0)]                      // integrable endpoint singularity
    [InlineData("integral(0,π,sin(X))", 2.0)]
    [InlineData("integral(1,0,X)", -0.5)]                          // reversed bounds
    [InlineData("integral(3,3,X)", 0.0)]
    [InlineData("integral(-1,1,abs(X))", 1.0)]                     // kink in the middle
    [InlineData("integral(0,1,ℯ^X)", 1.718281828459045)]
    [InlineData("2integral(0,1,X)", 1.0)]                          // implicit multiplication
    [InlineData("integral(0,1,integral(0,X,1))", 0.5)]             // nested: ∫₀¹ x dx
    public void DefiniteIntegrals(string expr, double expected) => Assert.Equal(expected, Eval(expr), 9);

    [Theory]
    // A single 15-point sample of the whole interval never comes near the origin here, and both
    // rules agreeing on ~0 was indistinguishable from convergence: these all returned 0.
    [InlineData("integral(0,10000,ℯ^(-X))", 1.0)]
    [InlineData("integral(0,8000,ℯ^(-X))", 1.0)]
    [InlineData("integral(-5000,5000,frac(ℯ^(-frac(X^2,2)),sqrt(2π)))", 1.0)]
    [InlineData("integral(0,100,ℯ^(-1000(X-50)^2))", 0.05604991216397929)]
    public void WideIntervalsWithLocalisedMassAreFound(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), 7);

    [Theory]
    // The segment midpoint is always sampled and bisection splits there again, so every dyadic
    // point of the interval eventually gets evaluated — an interior singularity aborted the whole
    // integral, and near a bound a deeply bisected abscissa rounded onto the bound itself.
    [InlineData("integral(-1,1,ln(abs(X)))", -2.0)]
    [InlineData("integral(-1,3,ln(abs(X)))", -0.7041631339956709)]
    [InlineData("integral(-1,1,frac(1,sqrt(abs(X))))", 4.0)]
    [InlineData("integral(-1,1,frac(sin(X),X))", 1.8921661407343662)]
    [InlineData("integral(0,1,frac(1,sqrt(1-X)))", 2.0)]
    public void IntegrableSingularitiesAreStepppedOver(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), 6);

    [Fact]
    public void DegreeModeAppliesInsideTheIntegrand()
        => Assert.Equal(180.0 / Math.PI * 2, Eval("integral(0,180,sin(X))", radians: false), 8);

    [Theory]
    [InlineData("X")]                              // X outside an integral has no value
    [InlineData("2X+1")]
    [InlineData("integral(0,1,frac(1,X))")]        // divergent
    [InlineData("integral(-1,1,frac(1,X^2))")]     // divergent
    [InlineData("integral(0,1,frac(1,0))")]        // integrand itself invalid
    public void IntegrationMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Fact]
    public void IncompleteIntegralIsIncomplete()
    {
        var row = new MathRow();
        row.Add(new IntegralNode());
        Assert.Throws<IncompleteExpressionException>(() => new Evaluator(true).Evaluate(row));
    }

    [Fact]
    public void IntegralResultIsDecimalButRoundsCleanly()
    {
        var s = new CalculatorSession();
        s.Integral();
        s.Function(FunctionKind.Cos); s.Variable(); s.CloseParen();
        s.Right();                       // integrand → lower bound
        s.Digit('0');
        s.Right();                       // lower → upper bound
        s.Pi(); s.Fraction(); s.Digit('2');
        Assert.Equal("integral(0,frac(π,2),cos(X))", Text(s.Editor));
        s.Evaluate();
        Assert.Null(s.Error);
        Assert.False(s.Result!.Value.IsExact);
        Assert.Equal("1", Text(s.ResultRow()!));
        s.ToggleDisplayMode();
        Assert.Equal("1", Text(s.ResultRow()!));
    }

    [Fact]
    public void CursorOrderIsIntegrandLowerUpperThenOut()
    {
        var e = new MathEditor();
        var integral = new IntegralNode();
        e.InsertTemplate(integral, integral.Integrand);
        Assert.Equal(new Cursor(integral.Integrand, 0), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(integral.Lower, 0), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(integral.Upper, 0), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(e.Root, 1), e.Cursor);
        e.MoveLeft();
        Assert.Equal(new Cursor(integral.Upper, 0), e.Cursor);
    }

    [Fact]
    public void EmptyIntegralIsDeletedByBackspace()
    {
        var e = new MathEditor();
        var integral = new IntegralNode();
        e.InsertTemplate(integral, integral.Integrand);
        e.Backspace();
        Assert.True(e.IsEmpty);
    }

    [Fact]
    public void VariableSerialisesAndParses()
    {
        const string text = "integral(0,1,X^(2)+sin(X))";
        Assert.Equal(text, Text(MathText.Parse(text)));
    }

    private sealed class FakeMeasurer : ITextMeasurer
    {
        public double MeasureWidth(string text, double fontSize) => text.Length * fontSize * 0.55;
    }

    [Fact]
    public void LayoutPlacesBoundsOnTheSignAndDxAfterTheIntegrand()
    {
        var row = MathText.Parse("integral(0,frac(π,2),cos(X))");
        var r = MathLayout.Layout(row, 20, new FakeMeasurer());
        var sign = Assert.Single(r.Commands.OfType<IntegralSignCommand>());
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var dx = texts.Single(t => t.Text == "dx");
        var cos = texts.Single(t => t.Text == "cos");
        var zero = texts.Single(t => t.Text == "0");
        var pi = texts.Single(t => t.Text == "π");

        Assert.True(sign.Height > 1.5 * 20, "sign is taller than a line of text");
        Assert.True(zero.FontSize < cos.FontSize && pi.FontSize < cos.FontSize, "bounds are script-sized");
        Assert.True(pi.Baseline < zero.Baseline, "upper bound is above the lower bound");
        Assert.True(zero.X > sign.X + sign.Width && zero.X < cos.X, "bounds sit between the sign and the integrand");
        Assert.True(dx.X > cos.X, "dx follows the integrand");
        Assert.Equal(20, dx.FontSize);
        Assert.True(sign.Top <= pi.Baseline - pi.FontSize * 0.72 + 1e-6, "the sign reaches the top of the upper bound");
        Assert.True(sign.Top + sign.Height >= zero.Baseline - 1e-6, "the sign reaches the bottom of the lower bound");
        Assert.True(r.Height >= sign.Height);
    }

    [Fact]
    public void IntegralSignGrowsWithTallIntegrand()
    {
        double Height(string text) => MathLayout.Layout(MathText.Parse(text), 20, new FakeMeasurer()).Commands.OfType<IntegralSignCommand>().Single().Height;
        Assert.True(Height("integral(0,1,frac(frac(1,X),2))") > Height("integral(0,1,X)"));
    }

    // ----- results far below 1 -----

    [Theory]
    [InlineData("integral(0,1E(-9),sqrt(X))", 2.1081851067789195e-14)]
    [InlineData("integral(0,1E(-6),ln(X))", -1.4815510557964274e-5)]
    [InlineData("integral(0,1E(-3),X^2)", 3.3333333333333333e-10)]
    [InlineData("integral(0,1E(-8),frac(1,sqrt(X)))", 2e-4)]
    public void SmallIntegralsKeepTenDigits(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 2e-10, 1 + 2e-10);

    [Theory]
    [InlineData("integral(0,1,integral(0,X,X^2))", 1.0 / 12)]
    [InlineData("integral(0,1,integral(0,X,sin(X)))", 0.1585290151921035)]
    [InlineData("integral(0,0.1,integral(0,X,sqrt(X)))", 8.432740427115678e-4)]
    public void NestedSmallIntegralsStayWithinTheWorkBudget(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-8, 1 + 1e-8);

    // ----- wide intervals, and peaks on a boundary between segments -----

    [Theory]
    // There is no ∞ key, so this is how people integrate to infinity. Half of the peak at 0 was
    // found and the other half taken for resolved: exactly half the answer.
    [InlineData("integral(-50000,50000,e^(-X^2))", 1.7724538509055159)]
    [InlineData("integral(-20000,20000,e^(-X^2))", 1.7724538509055159)]
    [InlineData("integral(-1E(12),1E(12),e^(-X^2))", 1.7724538509055159)]
    [InlineData("integral(-1E(6),1E(6),e^(-abs(X)))", 2)]
    [InlineData("integral(0,1E(7),e^(-X))", 1)]
    [InlineData("integral(0,1E(9),X*e^(-X))", 1)]
    [InlineData("integral(1,1E(12),frac(1,X^2))", 1)]
    [InlineData("integral(-10000,10000,e^(-(X-3)^2))", 1.7724538509055159)]
    [InlineData("integral(0,1E(6),e^(-frac((X-500)^2,200)))", 25.066282746310002)]
    public void VeryWideIntervalsFindTheWholePeak(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-9, 1 + 1e-9);

    [Fact]
    public void APeakOnASegmentBoundaryIsNotCutInHalf()
        // The peak at 0 is a boundary of the first subdivision, and only visible from close by.
        => Assert.InRange(Eval("integral(-1,1,e^(-(1500X)^2))") / (1.7724538509055159 / 1500), 1 - 1e-9, 1 + 1e-9);

    // ----- areas that cancel -----

    [Theory]
    [InlineData("integral(-1,1,X)")]
    [InlineData("integral(0,2,X-1)")]
    [InlineData("integral(0,2π,sin(X))")]
    [InlineData("integral(0,2π,cos(X))")]
    [InlineData("integral(-1000,1000,X^3)")]
    [InlineData("integral(2000π,2002π,sin(X))")]          // the abscissae are only known to 10⁻¹² here
    [InlineData("integral(0,1,ln(X)+1)")]
    public void AreasThatCancelGiveZeroAndNotRoundOff(string text) => Assert.Equal(0.0, Eval(text));

    [Fact]
    public void WhatIsLeftOfCancellingAreasIsNotRoundedAway()
        => Assert.InRange(Eval("integral(0,2.0001,X-1)") / 0.000100005, 1 - 1e-9, 1 + 1e-9);
}
