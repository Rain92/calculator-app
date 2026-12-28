using Calculator.Core;
using Calculator.Core.Display;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Xunit;

namespace Calculator.Tests;

/// <summary>
/// The plain-text form the long-press copy puts on the clipboard: one line, ASCII operators, and
/// brackets wherever the two-dimensional layout carried the grouping.
/// </summary>
public class ResultTextTests
{
    private static string Text(string expression) => RowText.ToText(MathText.Parse(expression));

    [Theory]
    [InlineData("2+3", "2+3")]
    [InlineData("12.5", "12.5")]
    [InlineData("-7", "-7")]              // the display's − becomes an ASCII hyphen
    [InlineData("2*3", "2*3")]            // × becomes *
    [InlineData("8/2", "8/2")]            // ÷ becomes /
    [InlineData("5!", "5!")]
    [InlineData("50%", "50%")]
    [InlineData("5P2", "5P2")]
    [InlineData("π", "π")]
    [InlineData("X", "X")]
    [InlineData("Ans", "Ans")]
    public void FlatRowsCopyAsTyped(string expression, string expected) => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("frac(1,2)", "1/2")]
    [InlineData("frac(12.5,4)", "12.5/4")]
    [InlineData("frac(π,2)", "π/2")]
    [InlineData("frac(1+2,3)", "(1+2)/3")]            // a sum in the numerator keeps its grouping
    [InlineData("frac(2,3+4)", "2/(3+4)")]
    [InlineData("frac(-1,2)", "(-1)/2")]              // a sign would otherwise bind to nothing
    [InlineData("frac(frac(1,2),3)", "(1/2)/3")]      // nested bars are not associative
    public void FractionBarsBecomeSlashesWithBrackets(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("sqrt(3)", "√3")]
    [InlineData("sqrt(2+3)", "√(2+3)")]
    [InlineData("sqrt(frac(1,2))", "√(1/2)")]
    [InlineData("frac(sqrt(2),2)", "(√2)/2")]         // √2/2 would read as √(2/2)
    [InlineData("root(3,8)", "root(3,8)")]            // ⁿ√ has no readable infix form
    public void RadicalsKeepTheirRadicand(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("2^(3)", "2^3")]
    [InlineData("X^(2)", "X^2")]
    [InlineData("X^(-1)", "X^(-1)")]
    [InlineData("2^(3+1)", "2^(3+1)")]
    // A tower is bracketed rather than left to the reader's associativity rules.
    [InlineData("2^(3)^(2)", "2^(3^2)")]
    public void ExponentsBecomeCaret(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("2.43E(18)", "2.43E18")]
    [InlineData("1.5E-7", "1.5E-7")]
    [InlineData("2E(3+1)", "2E(3+1)")]
    public void Exp10BecomesENotation(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("abs(-3)", "abs(-3)")]
    [InlineData("logbase(2,8)", "log(2,8)")]
    [InlineData("asin(0.5)", "asin(0.5)")]            // the display's sin⁻¹ copies as ASCII
    [InlineData("log10(100)", "log(100)")]
    [InlineData("ln(2)", "ln(2)")]
    public void FunctionsUseAsciiNames(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    // ----- what the session hands to the clipboard -----

    [Fact]
    public void CopiesTheCommittedResult()
    {
        var session = new CalculatorSession();
        session.Digit('6');
        session.Multiply();
        session.Digit('7');
        session.Evaluate();
        Assert.Equal("42", session.ResultText());
    }

    [Fact]
    public void CopiesTheDisplayedFormOfBothModes()
    {
        // √2 shows as the exact radical in S mode and as digits in D mode; the clipboard follows
        // the display rather than picking one of them.
        var session = new CalculatorSession();
        session.Sqrt();
        session.Digit('2');
        session.Evaluate();
        Assert.Equal("√2", session.ResultText());

        session.ToggleDisplayMode();
        Assert.Equal("1.414213562", session.ResultText());
    }

    [Fact]
    public void CopiesASymbolicResult()
    {
        // d/dX of X³ with an empty point box is an expression in X, not a number.
        var session = new CalculatorSession();
        session.Derivative();
        session.Variable();
        session.Cube();
        session.Evaluate();
        Assert.Equal("3X^2", session.ResultText());
    }

    [Fact]
    public void CopiesTheLivePreview()
    {
        var session = new CalculatorSession();
        session.Digit('8');
        session.Add();
        session.Digit('1');
        Assert.Equal("9", session.ResultText());
    }

    [Fact]
    public void AnErrorCopiesNothing()
    {
        var session = new CalculatorSession();
        session.Digit('1');
        session.Divide();
        session.Digit('0');
        session.Evaluate();
        Assert.NotNull(session.Error);
        Assert.Null(session.ResultText());
    }

    [Fact]
    public void AnIncompleteExpressionCopiesNothing()
    {
        var session = new CalculatorSession();
        session.Digit('1');
        session.Add();
        Assert.Null(session.ResultRow());
        Assert.Null(session.ResultText());
    }

    [Fact]
    public void AnEmptyDisplayCopiesItsZero()
    {
        Assert.Equal("0", new CalculatorSession().ResultText());
    }

    [Fact]
    public void EveryNodeKindHasATextForm()
    {
        // A result row only ever holds numbers, fractions, radicals and exponents, but the renderer
        // is used on whole rows, so nothing in the editor's vocabulary may fall through silently.
        var row = new MathRow();
        row.Add(new FractionNode());
        row.Add(new RootNode(withIndex: false));
        row.Add(new RootNode(withIndex: true));
        row.Add(new PowerNode());
        row.Add(new Exp10Node());
        row.Add(new LogBaseNode());
        row.Add(new AbsNode());
        row.Add(new SumNode(isProduct: false));
        row.Add(new SumNode(isProduct: true));
        row.Add(new DerivativeNode());
        row.Add(new IntegralNode());
        foreach (var node in row.Items)
        {
            var single = new MathRow();
            single.Add(node.Clone());
            Assert.NotEqual("", RowText.ToText(single));
        }
    }

    // ----- a flattened fraction or radical must not bind to its neighbours -----

    [Theory]
    [InlineData("frac(2,3)^(X)", "(2/3)^X")]
    [InlineData("frac(2,3)^(X)ln(frac(2,3))", "(2/3)^X*ln(2/3)")]
    [InlineData("2frac(2,3)", "2(2/3)")]              // not 22/3
    [InlineData("frac(1,2)π", "(1/2)π")]              // not 1/(2π)
    [InlineData("8/frac(1,2)", "8/(1/2)")]
    [InlineData("frac(1,2)!", "(1/2)!")]
    [InlineData("frac(1,2)+frac(1,3)", "1/2+1/3")]    // sums and signs need nothing
    [InlineData("-frac(1,2)", "-1/2")]
    [InlineData("3*frac(1,2)", "3*1/2")]
    [InlineData("sin(frac(1,2))", "sin(1/2)")]
    public void AFractionIsBracketedNextToATighterNeighbour(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("sqrt(2)π", "(√2)π")]                 // not √(2π)
    [InlineData("2sqrt(3)π", "2(√3)π")]
    [InlineData("sqrt(2)^(X)", "(√2)^X")]
    [InlineData("sqrt(2+3)^(2)", "(√(2+3))^2")]
    [InlineData("sqrt(2)sqrt(3)", "(√2)√3")]
    [InlineData("2sqrt(3)+3", "2√3+3")]
    [InlineData("sqrt(2)*π", "√2*π")]
    [InlineData("frac(sqrt(3)π,2)", "((√3)π)/2")]
    public void ARadicalIsBracketedInFrontOfAnotherFactor(string expression, string expected)
        => Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("e^(X)X+e^(X)", "e^X*X+e^X")]         // e^XX is another expression
    [InlineData("2^(X)X ln(2)+2^(X)", "2^X*Xln(2)+2^X")]
    [InlineData("X^(2)ln(X)", "X^2*ln(X)")]
    [InlineData("2^(3)π", "2^3*π")]
    [InlineData("X^(2)(X+1)", "X^2(X+1)")]            // brackets keep apart what they follow
    [InlineData("X^(-1)X", "X^(-1)X")]
    [InlineData("X^(2)+1", "X^2+1")]
    [InlineData("X^(2)*3", "X^2*3")]
    public void AnExponentEndsBeforeTheNextFactor(string expression, string expected)
        => Assert.Equal(expected, Text(expression));
}
