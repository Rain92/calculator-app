using Calculator.Core;
using Calculator.Core.Editing;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>The keypad-level controller: Ans continuation, S⇔D, errors and live preview.</summary>
public class SessionTests
{
    private static string ResultText(CalculatorSession s) => s.ResultRow() is { } r ? Text(r) : "";

    [Fact]
    public void EvaluateStoresAnswerAndShowsResult()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Add(); s.Digit('3'); s.Evaluate();
        Assert.True(s.HasCommittedResult);
        Assert.Equal(5.0, s.Answer.ToDouble());
        Assert.Equal("5", ResultText(s));
    }

    [Fact]
    public void OperatorAfterResultContinuesWithAns()
    {
        var s = new CalculatorSession();
        s.Digit('6'); s.Evaluate();
        s.Add(); s.Digit('1');
        Assert.Equal("Ans+1", Text(s.Editor));
        s.Evaluate();
        Assert.Equal(7.0, s.Answer.ToDouble());
    }

    [Fact]
    public void FractionKeyAfterResultWrapsAnsInFraction()
    {
        var s = new CalculatorSession();
        s.Digit('6'); s.Evaluate();
        s.Fraction(); s.Digit('4'); s.Evaluate();
        Assert.Equal("frac(Ans,4)", Text(s.Editor));
        Assert.Equal("frac(3,2)", ResultText(s));
    }

    [Fact]
    public void DivideKeyIsInlineAndContinuesFromAns()
    {
        var s = new CalculatorSession();
        s.Digit('6'); s.Evaluate();
        s.Divide(); s.Digit('4');
        Assert.Equal("Ans/4", Text(s.Editor));
        s.Evaluate();
        Assert.Equal("frac(3,2)", ResultText(s));           // same value, symbolic result
    }

    [Fact]
    public void DigitAfterResultStartsFresh()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Digit('0'); s.Digit('0'); s.Evaluate();
        s.Digit('5');
        Assert.Equal("5", Text(s.Editor));
        Assert.False(s.HasCommittedResult);
    }

    [Fact]
    public void AnsKeyInsertsAnsSymbol()
    {
        var s = new CalculatorSession();
        s.Digit('4'); s.Digit('2'); s.Evaluate();
        s.Ans(); s.Multiply(); s.Digit('2'); s.Evaluate();
        Assert.Equal(84.0, s.Answer.ToDouble());
    }

    [Fact]
    public void SymbolicByDefault_ToggleShowsDecimal()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Divide(); s.Digit('3'); s.Evaluate();
        Assert.False(s.ShowDecimal);
        Assert.Equal("frac(1,3)", ResultText(s));
        s.ToggleDisplayMode();
        Assert.Equal("0.3333333333", ResultText(s));
        s.ToggleDisplayMode();
        Assert.Equal("frac(1,3)", ResultText(s));
    }

    // The display mode is a setting, not a per-result guess: decimal input still gives a symbolic
    // result in S mode.
    [Fact]
    public void DecimalInputStillSymbolicInSMode()
    {
        var s = new CalculatorSession();
        s.Digit('0'); s.DecimalPoint(); s.Digit('5'); s.Evaluate();
        Assert.False(s.ShowDecimal);
        Assert.Equal("frac(1,2)", ResultText(s));
        s.ToggleDisplayMode();
        Assert.Equal("0.5", ResultText(s));
    }

    [Fact]
    public void ToggleWhileTypingChangesThePreviewWithoutEvaluating()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Divide(); s.Digit('2');
        Assert.Equal("frac(1,2)", ResultText(s));
        s.ToggleDisplayMode();
        Assert.False(s.HasCommittedResult);
        Assert.True(s.ShowDecimal);
        Assert.Equal("0.5", ResultText(s));
    }

    [Fact]
    public void DisplayModeIsRememberedLikeTheAngleUnit()
    {
        var s = new CalculatorSession();
        s.ToggleDisplayMode();                              // nothing typed: just switch to D
        Assert.True(s.ShowDecimal);
        Assert.False(s.HasCommittedResult);
        Assert.Equal("0", ResultText(s));
        s.Digit('1'); s.Divide(); s.Digit('3'); s.Evaluate();
        Assert.Equal("0.3333333333", ResultText(s));
        s.Clear();                                          // AC keeps the mode
        Assert.True(s.ShowDecimal);
        s.Digit('2'); s.Divide(); s.Digit('3'); s.Evaluate();
        Assert.Equal("0.6666666667", ResultText(s));
        s.ToggleDisplayMode();                              // back to S, also for what follows
        Assert.Equal("frac(2,3)", ResultText(s));
        s.Digit('1'); s.Divide(); s.Digit('4'); s.Evaluate();
        Assert.Equal("frac(1,4)", ResultText(s));
    }

    [Fact]
    public void TheDisplayExampleEvaluatesSymbolically()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Sqrt(); s.Digit('3'); s.Right(); s.Fraction(); s.Digit('3'); s.Right();
        s.Add(); s.Digit('6'); s.Fraction(); s.Digit('3'); s.Sqrt(); s.Digit('3');
        Assert.Equal("frac(2sqrt(3),3)+frac(6,3sqrt(3))", Text(s.Editor));
        s.Evaluate();
        Assert.Equal("frac(4sqrt(3),3)", ResultText(s));
        s.ToggleDisplayMode();
        Assert.Equal("2.309401077", ResultText(s));
    }

    [Fact]
    public void SyntaxErrorKeepsExpressionEditable()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Add(); s.Evaluate();
        Assert.Equal("Syntax ERROR", s.Error);
        Assert.Equal("Syntax ERROR", ResultText(s));
        s.Digit('3');
        Assert.Null(s.Error);
        Assert.Equal("2+3", Text(s.Editor));
    }

    [Fact]
    public void MathError()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Divide(); s.Digit('0'); s.Evaluate();
        Assert.Equal("Math ERROR", s.Error);
    }

    [Fact]
    public void PreviewShowsLiveValueOnlyWhenComplete()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Add();
        Assert.Null(s.Preview());
        Assert.Null(s.ResultRow());
        s.Digit('3');
        Assert.Equal(5.0, s.Preview()!.Value.ToDouble());
        Assert.Equal("5", ResultText(s));
    }

    [Fact]
    public void EmptyEditorShowsZero()
    {
        var s = new CalculatorSession();
        Assert.Equal("0", ResultText(s));
    }

    [Fact]
    public void LeftAfterResultResumesEditingAtEnd()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Digit('2'); s.Evaluate();
        s.Left();
        Assert.True(s.IsEditing);
        Assert.True(s.HasCommittedResult);   // moving the cursor is not an edit; the result stays put
        Assert.Equal(new Cursor(s.Editor.Root, 2), s.Editor.Cursor);
        s.Right(); // still at end, nothing to do
        s.Digit('3');
        Assert.Equal("123", Text(s.Editor));
    }

    [Fact]
    public void DeleteAfterResultEditsTheExpression()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Digit('2'); s.Evaluate();
        s.Delete();
        Assert.Equal("1", Text(s.Editor));
    }

    [Fact]
    public void ClearResetsEverythingButAnswer()
    {
        var s = new CalculatorSession();
        s.Digit('7'); s.Evaluate();
        s.Clear();
        Assert.True(s.Editor.IsEmpty);
        Assert.False(s.HasCommittedResult);
        Assert.Equal(7.0, s.Answer.ToDouble());
    }

    [Fact]
    public void ClearCommitsThePreviewedResultLikeEquals()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Add(); s.Digit('3');                // never pressed "="
        s.Clear();
        Assert.True(s.Editor.IsEmpty);
        Assert.False(s.HasCommittedResult);
        Assert.Equal("0", ResultText(s));
        Assert.Equal(4.0, s.Answer.ToDouble());

        s.Digit('1'); s.Divide(); s.Ans();
        Assert.Equal("frac(1,4)", ResultText(s));
        s.HistoryBack();
        Assert.Equal("1+3", Text(s.Editor));
    }

    [Fact]
    public void ClearDoesNotEvaluateACommittedResultAgain()
    {
        var s = new CalculatorSession();
        s.Digit('5'); s.Evaluate();
        s.Multiply(); s.Digit('2'); s.Evaluate();           // Ans×2 = 10
        s.Clear();
        Assert.Equal(10.0, s.Answer.ToDouble());

        s.Ans(); s.Multiply(); s.Digit('2'); s.Evaluate();  // 20
        s.Left();                                           // re-opened, 20 still on screen
        s.Clear();
        Assert.Equal(20.0, s.Answer.ToDouble());
    }

    [Fact]
    public void ClearDropsWhatDoesNotEvaluate()
    {
        var s = new CalculatorSession();
        s.Digit('7'); s.Evaluate();
        s.Digit('1'); s.Add(); s.Clear();                   // incomplete
        s.Digit('1'); s.Divide(); s.Digit('0'); s.Clear();  // math error
        s.Clear();                                          // nothing typed
        Assert.Null(s.Error);
        Assert.Equal("0", ResultText(s));
        Assert.Equal(7.0, s.Answer.ToDouble());
        s.HistoryBack();
        Assert.Equal("7", Text(s.Editor));
        Assert.False(s.CanHistoryBack);
    }

    [Fact]
    public void ClearAlsoResetsTheReplayCursor()
    {
        var s = new CalculatorSession();
        s.Digit('1'); s.Add(); s.Digit('2'); s.Evaluate();
        s.Digit('3'); s.Multiply(); s.Digit('4'); s.Evaluate();
        s.HistoryBack();
        s.Clear();
        // AC left the cursor mid-history: SHIFT+◀ was dead with two entries stored, and SHIFT+▶
        // replaced whatever had been typed since with an old expression.
        Assert.True(s.CanHistoryBack);
        Assert.False(s.CanHistoryForward);
        s.Digit('9');
        s.HistoryForward();
        Assert.Equal("9", Text(s.Editor));
    }

    [Fact]
    public void DegreeMode()
    {
        var s = new CalculatorSession { UseRadians = false };
        s.Function(FunctionKind.Sin); s.Digit('3'); s.Digit('0'); s.Evaluate();
        Assert.Equal("frac(1,2)", ResultText(s));
    }

    [Fact]
    public void FixedPowersAndTemplates()
    {
        var s = new CalculatorSession();
        s.Digit('2'); s.Square();
        Assert.Equal("2^(2)", Text(s.Editor));
        s.Add(); s.Digit('2'); s.Reciprocal();
        Assert.Equal("2^(2)+2^(-1)", Text(s.Editor));
        s.Evaluate();
        Assert.Equal("frac(9,2)", ResultText(s));

        s.Clear();
        s.TenPower(); s.Digit('2'); s.Evaluate();
        Assert.Equal("100", ResultText(s));

        s.Clear();
        s.CubeRoot(); s.Digit('2'); s.Digit('7'); s.Evaluate();
        Assert.Equal("3", ResultText(s));

        s.Clear();
        s.NthRoot(); s.Digit('4'); s.Right(); s.Digit('8'); s.Digit('1'); s.Evaluate();
        Assert.Equal("3", ResultText(s));

        s.Clear();
        s.Digit('5'); s.Permutation(); s.Digit('2'); s.Evaluate();
        Assert.Equal("20", ResultText(s));

        s.Clear();
        s.Digit('4'); s.Factorial(); s.Evaluate();
        Assert.Equal("24", ResultText(s));

        s.Clear();
        s.Digit('2'); s.Exp10(); s.Digit('3'); s.Evaluate();
        Assert.Equal("2000", ResultText(s));
    }

    [Fact]
    public void ClearAfterOnlyBrowsingTheHistoryChangesNothing()
    {
        var s = new CalculatorSession();
        s.Digit('5'); s.Evaluate();
        s.Multiply(); s.Digit('2'); s.Evaluate();           // Ans×2 = 10
        s.Clear();
        s.Digit('3'); s.Add(); s.Digit('4'); s.Evaluate();  // 7
        s.HistoryBack();
        Assert.Equal("Ans*2", Text(s.Editor));              // previews 14, but nobody asked for it
        s.Clear();
        Assert.Equal(7.0, s.Answer.ToDouble());
        s.HistoryBack();
        Assert.Equal("3+4", Text(s.Editor));                // no duplicate entry either
    }

    [Fact]
    public void ClearCommitsARecalledExpressionOnceItIsEdited()
    {
        var s = new CalculatorSession();
        s.Digit('3'); s.Add(); s.Digit('4'); s.Evaluate();
        s.Clear();
        s.HistoryBack();
        s.Digit('0');                                       // 3+40
        s.Clear();
        Assert.Equal(43.0, s.Answer.ToDouble());
    }

    // ----- angle unit -----

    private static CalculatorSession SineOfThirtyInRadians()
    {
        var s = new CalculatorSession();
        s.Function(FunctionKind.Sin); s.Digit('3'); s.Digit('0'); s.Evaluate();
        return s;
    }

    [Fact]
    public void SwitchingTheAngleUnitRecalculatesAReopenedResult()
    {
        var s = SineOfThirtyInRadians();
        s.Left();
        s.UseRadians = false;
        Assert.Equal("frac(1,2)", ResultText(s));           // not −0.988 under a DEG label
        Assert.Equal(0.5, s.Answer.ToDouble());             // Ans is what is on screen
        Assert.True(s.IsEditing);
    }

    [Fact]
    public void ReopeningAResultFromTheOtherAngleUnitRecalculatesIt()
    {
        var s = SineOfThirtyInRadians();
        s.UseRadians = false;                               // a finished result is left alone ...
        Assert.StartsWith("-0.988", ResultText(s));
        s.Left();                                           // ... until it is being edited again
        Assert.Equal("frac(1,2)", ResultText(s));
    }

    [Fact]
    public void RecalculatingForTheAngleUnitUsesTheAnsOfTheOriginalCalculation()
    {
        var s = new CalculatorSession();
        s.Digit('5'); s.Evaluate();
        s.Multiply(); s.Digit('2'); s.Evaluate();           // Ans×2 = 10
        s.Left();
        s.UseRadians = false;
        s.UseRadians = true;
        Assert.Equal("10", ResultText(s));                  // not 20 or 40
        Assert.Equal(10.0, s.Answer.ToDouble());
    }
}
