using Calculator.Core;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// Permutations (nPr) and combinations (nCr): the new two-argument scientific functions.
/// Covers the evaluatable surface (pure-eval style, like the Trig suite) and the
/// <see cref="CalculatorInput"/> template round-trip (the two-box ▢P(▢) / pre-fill path
/// the buttons drive), mirroring <see cref="LogBaseAndNthRootTests"/>.
/// </summary>
public class PermutationCombinationTests
{
    private static double Eval(string expr) => CalculatorEvaluator.EvaluateExpression(expr, useRadians: true);

    [Theory]
    [InlineData("npr(8,2)", 56)]
    [InlineData("npr(5,5)", 120)]
    [InlineData("npr(5,0)", 1)]
    [InlineData("npr(10,3)", 720)]
    [InlineData("ncr(8,2)", 28)]
    [InlineData("ncr(5,5)", 1)]
    [InlineData("ncr(5,0)", 1)]
    [InlineData("ncr(10,3)", 120)]
    [InlineData("ncr(10,7)", 120)]     // nCr(n,r) == nCr(n,n-r) symmetry
    public void PermutationAndCombination(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), 10);

    // nPr/nCr commute with implicit multiplication: "2 ncr(8,2)" must multiply, not fuse.
    [Theory]
    [InlineData("2npr(4,1)", 8)]       // 2 * 4 = 8
    [InlineData("2ncr(8,2)", 56)]      // 2 * 28 = 56
    public void ImplicitMultiplicationBeforeFunction(string expr, double expected)
        => Assert.Equal(expected, Eval(expr), 10);

    [Theory]
    [InlineData("npr(-1,2)")]          // negative n
    [InlineData("npr(2,-1)")]          // negative r
    [InlineData("npr(2.5,1)")]         // non-integer n
    [InlineData("npr(5,8)")]           // r > n
    [InlineData("ncr(-1,2)")]
    [InlineData("ncr(5,8)")]
    [InlineData("ncr(2.5,1)")]
    public void InvalidArgsThrow(string expr) => Assert.ThrowsAny<Exception>(() => Eval(expr));

    // Empty two-box template (no previous entry): cursor in the n box, expr is npr(,).
    // The "P" separator shows as a bare letter (no paren) between the boxes — the closing
    // ')' is implicit on an invisible trailing token, so the screen reads ▢P▢.
    [Fact]
    public void Npr_EmptyTemplate_IsTwoBoxWithCursorInNBox()
    {
        var input = new CalculatorInput();
        input.InsertNprTemplate();

        Assert.Equal("▢P▢", string.Concat(input.Tokens.Select(t => t.Display)));
        Assert.Equal("npr(,)", input.Expression);
        Assert.True(input.Tokens[1].IsPlaceholder && input.Tokens[1].Subscript == false);
    }

    // Npr and Ncr share the separator-between-boxes cursor model with logₐx / ⁿ√: from the
    // r box, one CursorLeft reaches the n box.
    [Fact]
    public void Ncr_EmptyTemplate_FillsValueFirstViaCursorLeft()
    {
        var input = new CalculatorInput();
        input.InsertNcrTemplate();
        input.CursorRight();   // into r box
        input.Append("2");     // fill r
        input.CursorLeft();    // back across separator into n box
        input.CursorLeft();
        input.Append("8");     // fill n

        Assert.Equal("ncr(8,2)", input.Expression);
        Assert.Equal(28, Eval(input.Expression), 10);
    }

    // Pre-fill: a previous entry to the left becomes the `n` argument. Type 8, press nPr,
    // then type the r box — expr becomes npr(8,2) without the user retyping the 8.
    [Fact]
    public void Npr_PreFill_LeftEntryBecomesNArgument()
    {
        var input = new CalculatorInput();
        input.Append("8");
        input.InsertNprTemplate();   // wraps the 8 as n, cursor in the r box
        input.Append("2");

        Assert.Equal("8P2", string.Concat(input.Tokens.Select(t => t.Display)));
        Assert.Equal("npr(8,2)", input.Expression);
        Assert.Equal(56, Eval(input.Expression), 10);
    }

    [Fact]
    public void Ncr_PreFill_LeftEntryBecomesNArgument()
    {
        var input = new CalculatorInput();
        input.Append("8");
        input.InsertNcrTemplate();
        input.Append("2");

        Assert.Equal("ncr(8,2)", input.Expression);
        Assert.Equal(28, Eval(input.Expression), 10);
    }
}
