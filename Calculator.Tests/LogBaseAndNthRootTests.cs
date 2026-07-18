using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Regression coverage for the reported logₐx bug plus the redesigned log▢(▢) / ▢√(▢)
/// templates. These drive the real <see cref="CalculatorInput"/> input model — the same
/// code path the buttons use — so they assert the actual behavior a user sees.
/// </summary>
public class LogBaseAndNthRootTests
{
    // The reported bug: after typing the first number into logₐx, the comma appeared
    // BEFORE the number ("logₐ(,2▢)") because Append removed the placeholder box without
    // stepping the cursor back. The reconstructed expr became "logbase(,2)" → Math ERROR.
    [Fact]
    public void LogBase_FillingBaseThenValue_ProducesValidExpr()
    {
        var input = new CalculatorInput();
        input.InsertLogBaseTemplate();   // log▢(▢), cursor after base box
        input.Append("2");                // fill base box
        input.CursorRight();             // move past the hidden separator into the value box
        input.Append("8");                // fill value box

        Assert.Equal("logbase(2,8)", input.Expression);
        Assert.NotEqual("logbase(,2)", input.Expression);   // the bug shape, must NOT regress
        Assert.Equal(3.0, CalculatorEvaluator.EvaluateExpression(input.Expression, useRadians: true));
    }

    // The bug's own intermediate step: after typing ONLY the base, the expr must already
    // be a valid prefix (the box dropped cleanly, no stray comma before the number).
    [Fact]
    public void LogBase_AfterFillingOnlyBase_HasNoCommaJump()
    {
        var input = new CalculatorInput();
        input.InsertLogBaseTemplate();
        input.Append("2");

        Assert.Equal("logbase(2,)", input.Expression);   // base filled, value box still empty
    }

    // ⁿ√ uses the identical template mechanism and had the SAME bug. Same redesign:
    // degree box where ⁿ was, hidden separator, value box in parens.
    [Fact]
    public void NthRoot_FillingDegreeThenValue_ProducesValidExpr()
    {
        var input = new CalculatorInput();
        input.InsertNthRootTemplate();
        input.Append("3");
        input.CursorRight();
        input.Append("8");

        Assert.Equal("nthroot(3,8)", input.Expression);
        Assert.Equal(2.0, CalculatorEvaluator.EvaluateExpression(input.Expression, useRadians: true));
    }

    // Display surface: the empty templates render as the new syntax, with the base/degree
    // box marked Subscript (small) and the comma hidden by a separator token that shows "(".
    [Fact]
    public void LogBase_EmptyTemplate_DisplaysAsLogBoxParenBox_WithSubscriptBase()
    {
        var input = new CalculatorInput();
        input.InsertLogBaseTemplate();

        // Display string: log ▢ ( ▢ )  — no visible comma.
        Assert.Equal("log▢(▢)", string.Concat(input.Tokens.Select(t => t.Display)));
        // But expr has the comma the parser expects (plus the closing paren from the template).
        Assert.Equal("logbase(,)", input.Expression);
        // The base box is the subscript one.
        Assert.True(input.Tokens[1].IsPlaceholder && input.Tokens[1].Subscript);
        Assert.False(input.Tokens[3].Subscript); // value box is full-size
    }

    [Fact]
    public void NthRoot_EmptyTemplate_DisplaysAsBoxRootParenBox_WithSuperscriptDegree()
    {
        var input = new CalculatorInput();
        input.InsertNthRootTemplate();

        // ▢ √ ( ▢ )  — invisible leading token contributes "" to display, "nthroot(" to expr.
        Assert.Equal("▢√(▢)", string.Concat(input.Tokens.Select(t => t.Display)));
        Assert.Equal("nthroot(,)", input.Expression);
        // The degree box is Superscript (raised/high, like ⁿ√), NOT the low Subscript a log base
        // uses — that was the "n is centered instead of upper" rendering bug.
        Assert.True(input.Tokens[1].IsPlaceholder && input.Tokens[1].Superscript);
        Assert.False(input.Tokens[1].Subscript);
    }

    // The degree inherits Superscript across a multi-digit run so e.g. "36" renders fully raised
    // (both digits high), mirroring how a multi-digit log base stays low across its digits.
    [Fact]
    public void NthRoot_MultiDigitDegree_StaysSuperscriptAndLandsInDegreeSlot()
    {
        var input = new CalculatorInput();
        input.InsertNthRootTemplate();
        input.Append("1");
        input.Append("0");
        input.CursorRight();
        input.Append("1024");

        Assert.Equal("nthroot(10,1024)", input.Expression);   // 10√1024 = 2 (2^10 = 1024)
        Assert.True(input.Tokens[1].Superscript);  // the "1"
        Assert.True(input.Tokens[2].Superscript);  // the "0"
        Assert.False(input.Tokens[1].Subscript);
        Assert.False(input.Tokens[2].Subscript);
        Assert.Equal(2.0, CalculatorEvaluator.EvaluateExpression(input.Expression, useRadians: true));
    }

    // Multi-digit base: each digit inherits Subscript so "12" stays low, and lands in the
    // base slot (no comma sneaks between digits).
    [Fact]
    public void LogBase_MultiDigitBase_StaysSubscriptAndLandsInBaseSlot()
    {
        var input = new CalculatorInput();
        input.InsertLogBaseTemplate();
        input.Append("1");
        input.Append("6");
        input.CursorRight();
        input.Append("2");   // value

        Assert.Equal("logbase(16,2)", input.Expression);
        Assert.True(input.Tokens[1].Subscript);  // the "1"
        Assert.True(input.Tokens[2].Subscript);  // the "6"
        // log_16(2) = ln2/ln16 = 0.25
        Assert.Equal(0.25, CalculatorEvaluator.EvaluateExpression(input.Expression, useRadians: true), 12);
    }

    // Both boxes can be left/right navigated and filled in either order via cursor moves
    // (the base box is first, so going left from the value box reaches it).
    [Fact]
    public void LogBase_CanFillValueFirstViaCursorLeft()
    {
        var input = new CalculatorInput();
        input.InsertLogBaseTemplate();   // cursor after base box
        input.CursorRight();             // into value box
        input.Append("8");               // fill value
        input.CursorLeft();              // back to base box
        input.CursorLeft();
        input.Append("2");               // fill base

        Assert.Equal("logbase(2,8)", input.Expression);
    }
}
