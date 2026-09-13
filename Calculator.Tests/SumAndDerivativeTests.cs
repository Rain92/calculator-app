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
    [InlineData("sum(1,10^7,1)")]
    public void SumMathErrors(string expr) => Assert.Throws<MathErrorException>(() => Eval(expr));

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

    [Fact]
    public void RoundTripText()
    {
        const string text = "sum(1,10,X)+prod(1,3,X)-deriv(2,X^(2))+50%";
        Assert.Equal(text, Text(MathText.Parse(text)));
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
}
