using Calculator.Core;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Layout;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>Σ / Π, d/dx, the fraction key, history replay and S⇔D on Ans.</summary>
public class SumAndDerivativeTests
{
    [Theory]
    [InlineData("sum(1,5,X)", 15)]
    [InlineData("sum(1,10,X^2)", 385)]
    [InlineData("sum(0,3,2)", 8)]
    [InlineData("sum(5,1,X)", 0)]              // empty sum
    [InlineData("prod(1,5,X)", 120)]
    [InlineData("prod(3,2,X)", 1)]             // empty product
    [InlineData("sum(1,3000,X)", 4501500)]     // beyond the exact range: double arithmetic
    [InlineData("2sum(1,3,X)", 12)]
    [InlineData("sum(1,3,sum(1,X,1))", 6)]     // nested
    [InlineData("sum(1,1000,sum(1,1000,X))", 500500000)]   // the inner sum is the same every time, and runs once
    public void SumsAndProducts(string expr, double expected) => Assert.Equal(expected, Eval(expr), 6);

    [Theory]
    [InlineData("sum(1,3,frac(1,X))", "11/6")]
    [InlineData("sum(0,10,sqrt(2))", "11√2")]
    [InlineData("sum(1,4,X^2)", "30")]
    [InlineData("prod(1,3,frac(X,2))", "3/4")]
    public void SumsStayExact(string expr, string expected) => Assert.Equal(expected, Exact(expr));

    [Theory]
    [InlineData("sum(1,frac(1,2),X)")]
    [InlineData("sum(0.5,3,X)")]
    public void SumMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

    [Theory]
    [InlineData("sum(1,10^7,1)")]
    // One budget is shared by every loop in an evaluation. A per-Σ limit let these multiply to
    // 4×10¹⁰ iterations on the UI thread — with Preview() running on every keypress and no abort.
    [InlineData("sum(1,199999,sum(1,199999,1))")]
    [InlineData("sum(1,1000,sum(1,X,X))")]
    public void TooMuchWorkIsRefusedQuickly(string expr)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        Assert.Throws<WorkLimitException>(() => Eval(expr));
        Assert.True(started.ElapsedMilliseconds < 5000, $"{expr} took {started.ElapsedMilliseconds} ms to refuse");
    }

    [Theory]
    // Derivatives that a fixed step size got wrong: h = 1e-3·|x| left the stencil's region of
    // validity for trig (sin at 10000 came back with the wrong sign), and the snap to a grid set by
    // |f(x)| turned a correct derivative into 0 whenever the function had a large additive constant.
    [InlineData("deriv(1000,sin(X))", 0.5623790762907029)]
    [InlineData("deriv(10000,sin(X))", -0.9521553682590148)]
    [InlineData("deriv(100,sin(X))", 0.8623188722876839)]
    [InlineData("deriv(1,10^12+X^2)", 2)]
    [InlineData("deriv(2,10^6+X^2)", 4)]
    [InlineData("deriv(3,123456+X^2)", 6)]
    [InlineData("deriv(10^9,ln(X))", 1e-9)]
    public void DerivativesOfAwkwardFunctions(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), Math.Abs(expected) * 1e-8 + 1e-12);

    [Theory]
    [InlineData("deriv(2,X^2)", 4)]
    [InlineData("deriv(0,sin(X))", 1)]
    [InlineData("deriv(1,ln(X))", 1)]
    [InlineData("deriv(π,cos(X))", 0)]
    [InlineData("deriv(3,5)", 0)]
    [InlineData("deriv(1,ℯ^X)", 2.718281828459045)]
    [InlineData("deriv(4,sqrt(X))", 0.25)]
    public void Derivatives(string expr, double expected) => Assert.Equal(expected, Eval(expr), 8);

    [Fact]
    public void DerivativeNoiseIsSnappedAway()
        => Assert.Equal("0", Text(Calculator.Core.Display.ValueFormatter.ToRow(EvalValue("deriv(π,cos(X))"), decimalMode: true)));

    [Fact]
    public void DerivativeOfUndefinedFunctionIsMathError()
        => Assert.Throws<MathErrorException>(() => Eval("deriv(0,frac(1,X))"));

    [Fact]
    public void SumTemplateKeyFlow()
    {
        var s = new CalculatorSession();
        s.Sum(); s.Variable(); s.Square();
        s.Right(); s.Digit('1');
        s.Right(); s.Digit('4');
        Assert.Equal("sum(1,4,X^(2))", Text(s.Editor));
        s.Evaluate();
        Assert.Equal("30", Text(s.ResultRow()!));
    }

    [Fact]
    public void DerivativeTemplateKeyFlow()
    {
        var s = new CalculatorSession();
        s.Derivative(); s.Variable(); s.Cube();
        s.Right(); s.Digit('2');
        Assert.Equal("deriv(2,X^(3))", Text(s.Editor));
        s.Evaluate();
        Assert.Equal("12", Text(s.ResultRow()!));
    }

    [Fact]
    public void FractionKeyWrapsLeftOperandAndDivideStaysInline()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Fraction();
        Assert.Equal("frac(2,▢)", Text(s.Editor));
        s.Digit('4'); s.Right(); s.Divide(); s.Digit('2');
        Assert.Equal("frac(2,4)/2", Text(s.Editor));
        s.Evaluate();
        Assert.Equal("frac(1,4)", Text(s.ResultRow()!));

        s.Clear();
        s.Fraction();                                   // nothing on the left: empty template
        Assert.Equal("frac(▢,▢)", Text(s.Editor));
    }

    [Fact]
    public void PercentKey()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Digit('5'); s.Percent(); s.Evaluate();
        Assert.Equal("frac(1,4)", Text(s.ResultRow()!));
    }

    [Theory]
    [InlineData("sum(1,10,X)+prod(1,3,X)-deriv(2,X^(2))+50%")]
    [InlineData("5P2+5C2")]          // what the writer emits for nPr/nCr; the reader rejected it
    [InlineData("2^(3^(2))")]
    [InlineData("(5)P(2)")]
    public void RoundTripText(string text) => Assert.Equal(text, Text(MathText.Parse(text)));

    [Fact]
    public void PermutationTextRoundTripsThroughTheWriter()
    {
        var row = MathText.Parse("npr(5,2)");
        Assert.Equal(Text(row), Text(MathText.Parse(Text(row))));
    }

    // ----- history -----

    [Fact]
    public void HistoryReplaysEvaluatedExpressionsForEditing()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Add(); s.Digit('2'); s.Evaluate();
        s.Digit('3'); s.Multiply(); s.Digit('4'); s.Evaluate();
        Assert.True(s.CanHistoryBack);
        Assert.False(s.CanHistoryForward);

        s.HistoryBack();
        Assert.Equal("1+2", Text(s.Editor));
        Assert.False(s.HasCommittedResult);
        Assert.Equal("3", Text(s.ResultRow()!));          // live preview of the recalled expression
        Assert.Equal(new Cursor(s.Editor.Root, 3), s.Editor.Cursor);

        s.HistoryBack();                                   // nothing earlier
        Assert.Equal("1+2", Text(s.Editor));

        s.HistoryForward();
        Assert.Equal("3*4", Text(s.Editor));
        s.HistoryForward();                                // back to the (empty) live draft
        Assert.True(s.Editor.IsEmpty);
        Assert.False(s.CanHistoryForward);
    }

    [Fact]
    public void HistoryKeepsTheDraftBeingTyped()
    {
        var s = new CalculatorSession();
        s.Digit('7'); s.Evaluate();
        s.Digit('9'); s.Add();                              // unfinished draft
        s.HistoryBack();
        Assert.Equal("7", Text(s.Editor));
        s.HistoryForward();
        Assert.Equal("9+", Text(s.Editor));
    }

    [Fact]
    public void EditedRecallBecomesANewHistoryEntry()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Add(); s.Digit('2'); s.Evaluate();
        s.Digit('3'); s.Multiply(); s.Digit('4'); s.Evaluate();
        s.HistoryBack();                                   // skips "3×4" (still on screen) → "1+2"
        Assert.Equal("1+2", Text(s.Editor));
        s.Digit('5'); s.Evaluate();                        // edit it and evaluate: a new entry
        Assert.Equal(26.0, s.Answer.ToDouble());
        s.HistoryBack();
        Assert.Equal("3*4", Text(s.Editor));
        s.HistoryBack();
        Assert.Equal("1+2", Text(s.Editor));
        s.HistoryForward(); s.HistoryForward();
        Assert.Equal("1+25", Text(s.Editor));
        s.HistoryForward();
        Assert.True(s.Editor.IsEmpty);
    }

    [Fact]
    public void RightAfterEvaluatingTheOnlyEntryBackDoesNothing()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Add(); s.Digit('2'); s.Evaluate();
        s.HistoryBack();
        Assert.Equal("1+2", Text(s.Editor));
        Assert.True(s.HasCommittedResult);               // untouched: ◀ is the way to edit it
        s.Left(); s.Digit('5'); s.Evaluate();
        Assert.Equal(26.0, s.Answer.ToDouble());
    }

    [Fact]
    public void IdenticalConsecutiveEvaluationsAreStoredOnce()
    {
        var s = new CalculatorSession();
        s.Digit('4'); s.Evaluate(); s.Evaluate();
        s.Digit('5'); s.Evaluate();
        s.HistoryBack(); s.HistoryBack();
        Assert.Equal("4", Text(s.Editor));
        Assert.False(s.CanHistoryBack);
    }

    // ----- S⇔D without input -----

    [Fact]
    public void ToggleWithEmptyInputDoesNotTouchAnsOrTheEditor()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Divide(); s.Digit('3'); s.Evaluate();
        s.Clear();
        s.ToggleDisplayMode();
        Assert.False(s.HasCommittedResult);
        Assert.True(s.Editor.IsEmpty);
        Assert.Equal("0", Text(s.ResultRow()!));
        Assert.Equal(1.0 / 3, s.Answer.ToDouble(), 12);
        s.Ans(); s.Evaluate();                             // Ans is still 1/3, now shown in D mode
        Assert.Equal("0.3333333333", Text(s.ResultRow()!));
    }

    // ----- layout -----

    private sealed class FakeMeasurer : ITextMeasurer
    {
        public double MeasureWidth(string text, double fontSize) => text.Length * fontSize * 0.55;
    }

    [Fact]
    public void SumLayoutStacksBoundsAroundTheSign()
    {
        var r = MathLayout.Layout(MathText.Parse("sum(1,10,X)"), 20, new FakeMeasurer());
        var sign = Assert.Single(r.Commands.OfType<SumSignCommand>());
        Assert.False(sign.IsProduct);
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var upper = texts.Single(t => t.Text == "1" && t.X < sign.X + sign.Width + 1 && t.Baseline < sign.Top + 1);
        var assign = texts.Single(t => t.Text == "X=");
        var body = texts.Single(t => t.Text == "X");
        Assert.True(upper.Baseline < sign.Top, "upper bound above the sign");
        Assert.True(assign.Baseline - assign.FontSize * 0.72 > sign.Top + sign.Height - 1e-6, "lower bound below the sign");
        Assert.True(body.X > sign.X + sign.Width, "body to the right of the sign");
        Assert.Equal(2, r.Commands.OfType<ParenCommand>().Count());
        Assert.True(assign.FontSize < body.FontSize);
    }

    [Fact]
    public void ProductUsesTheProductSign()
    {
        var r = MathLayout.Layout(MathText.Parse("prod(1,3,X)"), 20, new FakeMeasurer());
        Assert.True(r.Commands.OfType<SumSignCommand>().Single().IsProduct);
    }

    [Fact]
    public void DerivativeLayoutHasOperatorFractionBarAndEvaluationBar()
    {
        var r = MathLayout.Layout(MathText.Parse("deriv(2,X^(2))"), 20, new FakeMeasurer());
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var d = texts.Single(t => t.Text == "d");
        var dx = texts.Single(t => t.Text == "dx");
        var assign = texts.Single(t => t.Text == "X=");
        var lines = r.Commands.OfType<LineCommand>().ToList();
        Assert.Contains(lines, l => l.Y1 == l.Y2 && l.X1 < dx.X + 1 && l.X2 > dx.X);   // d over dx bar
        Assert.Contains(lines, l => l.X1 == l.X2 && l.X1 > dx.X);                       // evaluation bar
        Assert.True(d.Baseline < dx.Baseline);
        Assert.True(assign.X > dx.X && assign.FontSize < dx.FontSize);
    }

    // ----- where the derivative does not exist, or hides next to a domain edge -----

    [Theory]
    [InlineData("deriv(0,abs(X))")]                 // a corner: the slopes are −1 and 1
    [InlineData("deriv(0,abs(X)+X)")]
    [InlineData("deriv(1,abs(X-1)+X^2)")]
    [InlineData("deriv(0,root(3,X))")]              // a vertical tangent
    [InlineData("deriv(0,1+root(3,X))")]
    [InlineData("deriv(0,root(3,X^2))")]            // a cusp
    [InlineData("deriv(0,sqrt(X))")]                // nothing to the left of 0
    public void NoDerivativeIsAMathError(string text)
        => Assert.Throws<MathErrorException>(() => Eval(text));

    [Theory]
    [InlineData("deriv(0,X*abs(X))", 0)]
    [InlineData("deriv(0,abs(X)^3)", 0)]
    [InlineData("deriv(0,X^5)", 0)]
    [InlineData("deriv(0,X^2)", 0)]
    [InlineData("deriv(1,(X-1)^2)", 0)]
    [InlineData("deriv(0,cos(X))", 0)]
    [InlineData("deriv(0,X-4X^3)", 1)]
    [InlineData("deriv(0,X-100X^3)", 1)]
    [InlineData("deriv(1.001,abs(X-1))", 1)]
    [InlineData("deriv(-3,abs(X))", -1)]
    [InlineData("deriv(-8,root(3,X))", 1.0 / 12)]
    [InlineData("deriv(0,exp(X)-X)", 0)]
    public void ASmoothPointNextToTroubleStillHasADerivative(string text, double expected)
        => Assert.Equal(expected, Eval(text), 9);

    [Theory]
    [InlineData("deriv(1E(-9),ln(X))", 1e9)]
    [InlineData("deriv(1E(-8),sqrt(X))", 5000)]
    [InlineData("deriv(1E(-30),ln(X))", 1e30)]
    [InlineData("deriv(1E(-6),ln(X))", 1e6)]
    [InlineData("deriv(1E(-6),frac(1,X))", -1e12)]
    [InlineData("deriv(0,ln(X+1E(-9)))", 1e9)]
    public void DerivativesCloseToADomainEdgeAreResolved(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-8, 1 + 1e-8);

    // ----- cost -----

    [Theory]
    [InlineData("sum(1,400,sum(1,400,sqrt(X+1E(12))))")]
    [InlineData("sum(1,400,sum(1,400,sqrt(X+1E(300))))")]
    [InlineData("sum(1,400,sum(1,400,X!))")]
    [InlineData("sum(1,400,sum(1,400,frac(1,X)))")]
    [InlineData("sum(1,400,sum(1,400,X^(300)))")]
    public void AnExpensiveBodyCannotStallAKeypress(string text)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { Eval(text); }
        catch (WorkLimitException) { /* giving up is fine, hanging is not */ }
        Assert.True(watch.Elapsed.TotalSeconds < 3, $"took {watch.Elapsed.TotalSeconds:0.0} s");
    }

    [Theory]
    // The inner bounds depend on X here, so nothing can be worked out in advance. Every one of these
    // stayed within the budget of iterations and took between 5 and 18 seconds.
    [InlineData("sum(1,440,sum(1,X,(1-frac(1,365))^(3X)))")]
    [InlineData("sum(1,440,sum(1,X,atan(X)))")]
    [InlineData("sum(1,440,sum(1,X,frac(1,1.7^X)))")]
    [InlineData("sum(1,440,sum(1,X,frac(1,X!)))")]
    [InlineData("sum(1,440,sum(1,X,(1+sqrt(2))^X))")]
    [InlineData("sum(1,440,sum(1,X,ncr(X+440,X)))")]
    [InlineData("integral(0,3,frac((1+frac(0.05,12))^(360),sqrt(abs(X-1))))")]
    public void ExactArithmeticHasABudgetOfItsOwn(string text) => AnExpensiveBodyCannotStallAKeypress(text);

    [Fact]
    public void RunningOutOfTheExactBudgetKeepsTheValueRight()
        // Σ over X of the partial sums of 1/X! is a sum of 97,020 terms, too many to stay exact.
        => Assert.Equal(755.0440045, Eval("sum(1,440,sum(1,X,frac(1,X!)))"), 7);

    // ----- terms whose parts are out of range -----

    [Theory]
    // 3^2000 is no double, and past the exact range that made the whole sum a Math ERROR.
    [InlineData("sum(1,2001,frac(1,2^X))", 1)]
    [InlineData("sum(0,2000,frac(2^X,3^X))", 3)]
    [InlineData("sum(0,1999,frac(5^X,7^X))", 3.5)]            // fewer terms, larger numbers
    [InlineData("sum(1,5000,frac(X,2^X))", 2)]
    [InlineData("sum(0,3000,frac(2^X+1,3^X))", 4.5)]
    [InlineData("sum(0,10000,frac(1,X!))", 2.718281828459045)]
    [InlineData("sum(0,3000,frac((-1)^X*2^X,X!))", 0.1353352832366127)]
    public void AConvergentSumMayHaveAnyNumberOfTerms(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-12, 1 + 1e-12);

    [Theory]
    [InlineData("sum(1,30000,2^X)")]                           // the terms themselves are too large
    [InlineData("sum(-5,3000,frac(1,X))")]                     // 1/0 is undefined, not out of range
    [InlineData("sum(1,3000,sqrt(-X))")]
    public void ASumThatIsUndefinedStillIs(string text) => Assert.Throws<MathErrorException>(() => Eval(text));

    // ----- the scale a derivative is taken at -----

    [Theory]
    [InlineData("deriv(1E(-7),frac(1,X))", -1e14)]            // the wide steps reached across the pole
    [InlineData("deriv(2E(-7),frac(1,X))", -2.5e13)]
    [InlineData("deriv(1E(-9),frac(1,X))", -1e18)]
    [InlineData("deriv(2.7043334E(-7),frac(1,X^2))", -1.0112284970e+20)]
    [InlineData("deriv(1E(-8),root(3,X))", 71814.489668)]
    [InlineData("deriv(0,sin(1E(7)X))", 1e7)]                 // gave 182000
    [InlineData("deriv(0,sin(2π*1E(8)X))", 628318530.7)]      // gave −9.55×10⁻⁸
    public void TheStepFollowsTheScaleOfTheFunction(string text, double expected)
        => Assert.InRange(Eval(text) / expected, 1 - 1e-8, 1 + 1e-8);
}
