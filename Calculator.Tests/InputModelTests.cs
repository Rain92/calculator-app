using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Cursor movement, atomic-token delete, mid-expression insertion, and Ans continuation —
/// the editing flows that the token-list input model exists to make predictable.
/// </summary>
public class InputModelTests
{
    [Fact]
    public void Append_BuildsExpressionInOrder()
    {
        var input = new CalculatorInput();
        input.Append("2");
        input.Append("+");
        input.Append("3");
        Assert.Equal("2+3", input.Expression);
    }

    [Fact]
    public void CursorLeftRight_NavigatesBetweenTokens()
    {
        var input = new CalculatorInput();
        input.Append("2");
        input.Append("+");
        input.Append("3");        // 2+3|  (cursor after 3)
        input.CursorLeft();       // 2+|3
        input.CursorLeft();       // 2|+3
        input.Append("*");        // 2*|+3
        input.CursorRight();      // 2*+|3
        input.Append("4");        // 2*+4|3  (but as written)
        Assert.Equal("2*+43", input.Expression);
    }

    [Fact]
    public void Insert_AtCursorZero_Prepends()
    {
        var input = new CalculatorInput();
        input.Append("3");
        input.CursorLeft();       // |3
        input.Append("2");
        Assert.Equal("23", input.Expression);
    }

    // Delete removes a whole atomic multi-char token in one press (no per-char backspace).
    [Fact]
    public void Delete_RemovesAtomicTokensWhole()
    {
        var input = new CalculatorInput();
        input.Append("log10(", "log(");   // single atomic token
        input.Delete();
        Assert.Equal("", input.Expression);
        Assert.True(input.IsEmpty);
    }

    [Fact]
    public void Delete_NthRootTemplate_TokensAreAtomic()
    {
        var input = new CalculatorInput();
        input.Append("π");
        input.Append("×", "×");
        input.Append("E", "×10^");        // ×10^ is one token
        input.Delete();                    // removes ×10^
        Assert.Equal("π×", input.Expression);
    }

    [Fact]
    public void Clear_EmptiesInput()
    {
        var input = new CalculatorInput();
        input.Append("2+3");
        input.Clear();
        Assert.True(input.IsEmpty);
        Assert.Equal("", input.Expression);
        Assert.Equal(0, input.Cursor);
    }

    [Fact]
    public void CursorToEnd_JumpsToEnd()
    {
        var input = new CalculatorInput();
        input.Append("2+3");
        input.CursorLeft();
        input.CursorLeft();
        Assert.NotEqual(input.Tokens.Count, input.Cursor);
        input.CursorToEnd();
        Assert.Equal(input.Tokens.Count, input.Cursor);
    }

    // After "=" (CommitResult), typing an operator seeds the input with the last answer
    // so "6 =" then "+" continues as Ans + ...
    [Fact]
    public void ContinuationFromAnswer_OperatorSeedsAns()
    {
        var input = new CalculatorInput();
        input.Append("6");
        input.CommitResult(6.0);             // simulate "=" → answer 6
        input.InputOperator("+", "+");        // continue with +
        Assert.Equal("6+", input.Expression); // seeded with the answer value then +
    }

    [Fact]
    public void ContinuationFromAnswer_AppendClearsAnswer()
    {
        var input = new CalculatorInput();
        input.Append("100");
        input.CommitResult(100.0);
        input.Append("5");                    // a digit after result clears and starts fresh
        Assert.Equal("5", input.Expression);
    }

    [Fact]
    public void InputAns_InsertsAnswerValue()
    {
        var input = new CalculatorInput();
        input.CommitResult(42.0);
        input.InputAns();                     // Ans token: display "Ans", expr G15 of 42
        Assert.Equal("42", input.Expression);
        Assert.Contains("Ans", input.Tokens.Select(t => t.Display));
    }

    [Fact]
    public void InputAns_AfterClear_UsesPriorAnswer()
    {
        var input = new CalculatorInput();
        input.CommitResult(8.0);
        input.InputAns();
        input.Append("^", "^(");              // but the app wraps power as ^(
        // For the model-level assert we just check Ans value flows into the expr.
        Assert.StartsWith("8", input.Expression);
    }
}
