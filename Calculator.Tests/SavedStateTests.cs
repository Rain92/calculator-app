using Calculator.Core;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>What is stored when the app goes to the background has to come back as it was.</summary>
public class SavedStateTests
{
    private static string ResultText(CalculatorSession s) => s.ResultRow() is { } r ? Text(r) : "";

    /// <summary>A new session, as after a restart, that took over the state of the given one.</summary>
    private static CalculatorSession Restart(CalculatorSession s)
    {
        var restarted = new CalculatorSession { UseRadians = s.UseRadians, ShowDecimal = s.ShowDecimal };
        Assert.True(restarted.RestoreState(s.SaveState()));
        return restarted;
    }

    // ----- rows -----

    [Theory]
    [InlineData("")]
    [InlineData("12.5+3-4*5/6")]
    [InlineData("frac(1,2)+frac(,)")]
    [InlineData("sqrt(2)root(3,8)root(,X)")]
    [InlineData("logbase(2,8)abs(-3)")]
    [InlineData("sum(1,3,X)prod(1,3,X)deriv(,X)integral(,,X)integral(0,1,X)")]
    [InlineData("5P2+5C2+4!+50%")]
    [InlineData("sin(cos(tan(asin(acos(atan(")]
    [InlineData("sinh(cosh(tanh(asinh(acosh(atanh(log(ln(exp(")]
    [InlineData("Ans*π+ℯ^(X)-2E(-3)")]
    public void ARowSurvivesEncoding(string text)
    {
        var row = MathText.Parse(text);
        Assert.Equal(Text(row), Text(RowCodec.Decode(RowCodec.Encode(row))));
    }

    [Fact]
    public void WhatTheReadableFormLosesSurvivesEncoding()
    {
        // MathText reads "XX" as an unknown name and 5^(2)^(3), which is (5²)³, as 5^(2³).
        var s = new CalculatorSession();
        s.Variable(); s.Variable(); s.Add(); s.Digit('5'); s.Square(); s.Cube();
        var decoded = RowCodec.Decode(RowCodec.Encode(s.Editor.Root));
        Assert.Equal(Text(s.Editor.Root), Text(decoded));
        Assert.Equal(6, decoded.Count);
        Assert.IsType<PowerNode>(decoded[4]);
        Assert.IsType<PowerNode>(decoded[5]);
    }

    [Theory]
    [InlineData("}")]
    [InlineData("/{1}")]
    [InlineData("/{1}{2")]
    [InlineData("f")]
    [InlineData("fz")]
    [InlineData("?")]
    public void GarbageIsRefused(string text) => Assert.Throws<FormatException>(() => RowCodec.Decode(text));

    [Fact]
    public void AnythingThatCanBeTypedSurvivesARestart()
    {
        var keys = new Action<CalculatorSession>[]
        {
            s => s.Digit('7'), s => s.Digit('0'), s => s.DecimalPoint(), s => s.Pi(), s => s.Euler(), s => s.Ans(), s => s.Variable(),
            s => s.OpenParen(), s => s.CloseParen(), s => s.Function(FunctionKind.Sin), s => s.Function(FunctionKind.Atanh),
            s => s.Add(), s => s.Subtract(), s => s.Multiply(), s => s.Divide(), s => s.Permutation(), s => s.Combination(),
            s => s.Fraction(), s => s.Percent(), s => s.Sum(), s => s.Product(), s => s.Derivative(), s => s.Integral(), s => s.Factorial(),
            s => s.Square(), s => s.Reciprocal(), s => s.Power(), s => s.Exp10(), s => s.Sqrt(), s => s.CubeRoot(), s => s.NthRoot(),
            s => s.LogBase(), s => s.Abs(), s => s.TenPower(), s => s.EPower(), s => s.Delete(), s => s.Left(), s => s.Right(),
            s => s.Left(), s => s.Right(), s => s.HistoryBack(), s => s.HistoryForward(), s => s.Evaluate(), s => s.Evaluate(), s => s.Clear(),
        };
        var random = new Random(20261228);
        for (int round = 0; round < 150; round++)
        {
            var s = new CalculatorSession { PreviewTimeLimit = TimeSpan.Zero };
            for (int i = 0; i < 60; i++) keys[random.Next(keys.Length)](s);
            var restarted = Restart(s);
            restarted.PreviewTimeLimit = TimeSpan.Zero;
            Assert.Equal(s.SaveState(), restarted.SaveState());
            Assert.Equal(Text(s.Editor), Text(restarted.Editor));
            Assert.Equal(s.Answer.ToString(), restarted.Answer.ToString());
            Assert.Equal(s.IsEditing, restarted.IsEditing);
            // An error message is not stored; the expression that caused it is.
            if (s.Error is null) Assert.Equal(ResultText(s), ResultText(restarted));
            // And it goes on as if nothing had happened.
            foreach (var session in new[] { s, restarted }) { session.Digit('4'); session.Evaluate(); }
            Assert.Equal(Text(s.Editor), Text(restarted.Editor));
            Assert.Equal(s.Answer.ToString(), restarted.Answer.ToString());
        }
    }

    // ----- sessions -----

    [Fact]
    public void AHalfTypedExpressionComesBackWithItsCursor()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Fraction(); s.Digit('2'); s.Add();      // in the denominator
        var restarted = Restart(s);
        restarted.Digit('3');
        Assert.Equal("frac(1,2+3)", Text(restarted.Editor));
    }

    [Fact]
    public void AResultComesBackAsAResult()
    {
        var s = new CalculatorSession();
        s.Digit('5'); s.Evaluate();
        s.Multiply(); s.Digit('2'); s.Evaluate();               // Ans×2 = 10
        var restarted = Restart(s);
        Assert.Equal("10", ResultText(restarted));              // evaluated again it would be 20
        Assert.False(restarted.IsEditing);
        restarted.Add(); restarted.Digit('1'); restarted.Evaluate();
        Assert.Equal("11", ResultText(restarted));
    }

    [Fact]
    public void AnExactAnswerStaysExact()
    {
        var s = new CalculatorSession();
        s.Editor.Load(MathText.Parse("frac(sqrt(2)+3π,4)"));
        s.Evaluate();
        var restarted = Restart(s);
        Assert.Equal(s.Answer.Exact, restarted.Answer.Exact);
        Assert.Equal(ResultText(s), ResultText(restarted));
    }

    [Fact]
    public void ASymbolicResultAndAClosedFormComeBack()
    {
        foreach (var (body, expected) in new[] { ("X^2", "2X"), ("ℯ*X", "e") })
        {
            var s = new CalculatorSession();
            s.Editor.Load(MathText.Parse($"deriv(,{body})"));
            s.Evaluate();
            var restarted = Restart(s);
            Assert.Equal(expected, ResultText(restarted));
            Assert.Equal(s.HasSymbolicResult, restarted.HasSymbolicResult);
        }
    }

    [Fact]
    public void TheHistoryComesBack()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Add(); s.Digit('2'); s.Evaluate();
        s.Digit('3'); s.Multiply(); s.Digit('4'); s.Evaluate();
        s.Clear();
        var restarted = Restart(s);
        restarted.HistoryBack();
        Assert.Equal("3*4", Text(restarted.Editor));
        restarted = Restart(restarted);                         // in the middle of stepping through it
        restarted.HistoryBack();
        Assert.Equal("1+2", Text(restarted.Editor));
        Assert.True(restarted.CanHistoryForward);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("calculator-session-99\neditor=1")]
    [InlineData("calculator-session-1\neditor=1")]
    [InlineData("calculator-session-1\neditor=?\ncursor=0\nhistoryCursor=0")]
    [InlineData("calculator-session-1\neditor=1\ncursor=x\nhistoryCursor=0")]
    [InlineData("calculator-session-1\neditor=1\ncursor=0\nhistoryCursor=0\nans=1/0/1/0")]
    [InlineData("calculator-session-1\nnonsense")]
    public void AStateThatCannotBeReadChangesNothing(string? state)
    {
        var s = new CalculatorSession();
        s.Digit('4'); s.Digit('2');
        Assert.False(s.RestoreState(state));
        Assert.Equal("42", Text(s.Editor));
    }
}
