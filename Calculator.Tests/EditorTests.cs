using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Xunit;
using static Calculator.Tests.TestHelpers;

namespace Calculator.Tests;

/// <summary>Cursor navigation, template insertion, fraction wrapping and backspace on the tree editor.</summary>
public class EditorTests
{
    private static MathEditor Typed(string digits)
    {
        var e = new MathEditor();
        foreach (char c in digits) Type(e, c);
        return e;
    }

    private static void Type(MathEditor e, char c)
    {
        switch (c)
        {
            case '+': e.Insert(SymbolNode.Operator(SymbolKind.Plus)); break;
            case '-': e.Insert(SymbolNode.Operator(SymbolKind.Minus)); break;
            case '*': e.Insert(SymbolNode.Operator(SymbolKind.Times)); break;
            case '(': e.Insert(SymbolNode.Operator(SymbolKind.OpenParen)); break;
            case ')': e.Insert(SymbolNode.Operator(SymbolKind.CloseParen)); break;
            case '.': e.Insert(SymbolNode.Point()); break;
            case '/': e.InsertFraction(); break;
            case '>': e.MoveRight(); break;
            case '<': e.MoveLeft(); break;
            case 'B': e.Backspace(); break;
            case 's': { var r = new RootNode(false); e.InsertTemplate(r, r.Radicand); break; }
            default: e.Insert(SymbolNode.Digit(c)); break;
        }
    }

    [Fact]
    public void InsertBuildsRowInOrder() => Assert.Equal("2+3", Text(Typed("2+3")));

    [Fact]
    public void CursorMovesBetweenSymbols()
    {
        var e = Typed("2+3");
        Type(e, '<'); Type(e, '<'); Type(e, '*'); Type(e, '>'); Type(e, '4');
        Assert.Equal("2*+43", Text(e));
    }

    [Fact]
    public void InsertAtStartPrepends()
    {
        var e = Typed("3<2");
        Assert.Equal("23", Text(e));
    }

    [Fact]
    public void BackspaceRemovesSymbol()
    {
        var e = Typed("2+3B");
        Assert.Equal("2+", Text(e));
        Assert.Equal(2, e.Cursor.Index);
    }

    [Fact]
    public void FunctionSymbolIsAtomic()
    {
        var e = new MathEditor();
        e.Insert(SymbolNode.Func(FunctionKind.Log10));
        Assert.Equal("log10(", Text(e));
        e.Backspace();
        Assert.True(e.IsEmpty);
    }

    // ----- fractions -----

    [Fact]
    public void DivideWrapsPrecedingOperandIntoNumerator()
    {
        var e = Typed("2/3");
        Assert.Equal("frac(2,3)", Text(e));
    }

    [Fact]
    public void DivideWrapsWholeProductChain_TheDisplayExample()
    {
        // 2 √ 3 ▶ ÷ 3 ▶ + 6 ÷ 3 √ 3   →   2√3/3 + 6/(3√3)
        var e = Typed("2s3>/3>+6/3s3");
        Assert.Equal("frac(2sqrt(3),3)+frac(6,3sqrt(3))", Text(e));
        var value = new Evaluator(true).Evaluate(e.Root);
        Assert.Equal("4/3√3", value.Exact!.ToString());
    }

    [Fact]
    public void DivideWithNothingOnLeftInsertsEmptyFractionInNumerator()
    {
        var e = Typed("/");
        Assert.Equal("frac(▢,▢)", Text(e));
        Type(e, '1'); Type(e, '>'); Type(e, '2');
        Assert.Equal("frac(1,2)", Text(e));
    }

    [Fact]
    public void DivideStopsAtAdditiveOperator()
    {
        Assert.Equal("1+frac(2,▢)", Text(Typed("1+2/")));
        Assert.Equal("1-frac(2,▢)", Text(Typed("1-2/")));
    }

    [Fact]
    public void DivideRespectsBrackets()
    {
        Assert.Equal("frac((1+2),▢)", Text(Typed("(1+2)/")));
        Assert.Equal("(1+frac(2,▢)", Text(Typed("(1+2/")));
        var e = new MathEditor();
        e.Insert(SymbolNode.Func(FunctionKind.Sin));
        Type(e, '3'); Type(e, '0'); Type(e, '/');
        Assert.Equal("sin(frac(30,▢)", Text(e));
    }

    [Fact]
    public void DivideAfterOperatorDoesNotWrap()
    {
        Assert.Equal("2*frac(▢,▢)", Text(Typed("2*/")));
    }

    [Fact]
    public void DivideChainsLeftAssociatively()
    {
        var e = Typed("2/3>/4");
        Assert.Equal("frac(frac(2,3),4)", Text(e));
        Assert.Equal(1.0 / 6, new Evaluator(true).Evaluate(e.Root).ToDouble(), 12);
    }

    // ----- traversal through templates -----

    [Fact]
    public void RightTraversesNumeratorThenDenominatorThenExits()
    {
        var e = Typed("1/2");
        var frac = (FractionNode)e.Root[0];
        e.MoveToStart();
        e.MoveRight();
        Assert.Equal(new Cursor(frac.Numerator, 0), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(frac.Numerator, 1), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(frac.Denominator, 0), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(frac.Denominator, 1), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(e.Root, 1), e.Cursor);
        e.MoveRight();
        Assert.Equal(new Cursor(e.Root, 1), e.Cursor); // end of document
    }

    [Fact]
    public void LeftTraversesDenominatorThenNumeratorThenExits()
    {
        var e = Typed("1/2");
        var frac = (FractionNode)e.Root[0];
        e.MoveToEnd();
        e.MoveLeft();
        Assert.Equal(new Cursor(frac.Denominator, 1), e.Cursor);
        e.MoveLeft(); e.MoveLeft();
        Assert.Equal(new Cursor(frac.Numerator, 1), e.Cursor);
        e.MoveLeft(); e.MoveLeft();
        Assert.Equal(new Cursor(e.Root, 0), e.Cursor);
    }

    [Fact]
    public void TypingAfterExitingFractionLandsAfterIt()
    {
        var e = Typed("1/2>+3");
        Assert.Equal("frac(1,2)+3", Text(e));
    }

    // ----- backspace around templates -----

    [Fact]
    public void BackspaceOnEmptyFractionRemovesIt()
    {
        var e = Typed("/");
        e.Backspace();               // at numerator start, all boxes empty → gone
        Assert.True(e.IsEmpty);
    }

    [Fact]
    public void BackspaceAfterFilledFractionRemovesTheWholeFraction()
    {
        var e = Typed("3+1/2>");
        e.Backspace();
        Assert.Equal("3+", Text(e));
        Assert.Equal(new Cursor(e.Root, 2), e.Cursor);
    }

    [Fact]
    public void BackspaceAfterFilledCompositesRemovesThem()
    {
        foreach (var text in new[] { "sqrt(2)", "root(3,8)", "logbase(2,8)", "2^(3)", "1E(3)", "abs(-1)", "integral(0,1,X)", "sum(1,3,X)", "deriv(1,X)" })
        {
            var e = new MathEditor();
            e.Load(MathText.Parse(text));     // cursor at the end, after the composite
            e.Backspace();
            Assert.True(e.Root.Count < MathText.Parse(text).Count, $"{text}: composite not removed");
            Assert.Equal(new Cursor(e.Root, e.Root.Count), e.Cursor);
        }
    }

    [Fact]
    public void BackspaceAtStartOfABoxStepsIntoTheBoxOnItsLeft()
    {
        var e = Typed("1/2");
        e.MoveLeft();                // denominator start
        e.Backspace();               // → end of the numerator, exactly where ◀ would go
        var fraction = (FractionNode)e.Root[0];
        Assert.Equal(new Cursor(fraction.Numerator, 1), e.Cursor);
        Assert.Equal("frac(1,2)", Text(e));
    }

    [Fact]
    public void RepeatedBackspaceEmptiesAndThenRemovesATemplate()
    {
        // Stepping straight out in front of the template left no way to delete it at all: the
        // fraction below never changed however often DEL was pressed, and the cube root deleted
        // the "7" in front of it instead of itself.
        foreach (var (build, expected) in new (Action<MathEditor>, string)[]
                 {
                     (e => e.InsertFraction(), "frac(7,▢)"),
                     (e => { var r = new RootNode(withIndex: true); r.Index!.Add(SymbolNode.Digit('3')); e.InsertTemplate(r, r.Radicand); }, "7root(3,▢)"),
                     (e => { var r = new RootNode(withIndex: false); e.InsertTemplate(r, r.Radicand); }, "7sqrt(▢)"),
                 })
        {
            var e = Typed("7");
            build(e);
            Assert.Equal(expected, Text(e));
            for (int i = 0; i < 4 && !e.IsEmpty; i++) e.Backspace();
            Assert.True(e.IsEmpty, $"{expected}: DEL never removed the template");
        }
    }

    [Fact]
    public void NestingIsBounded()
    {
        // Parser and layout both recurse once per level, and a stack overflow cannot be caught.
        var e = new MathEditor();
        for (int i = 0; i < MathEditor.MaxNesting + 20; i++)
        {
            var root = new RootNode(withIndex: false);
            e.InsertTemplate(root, root.Radicand);
        }
        int depth = 0;
        for (var row = e.Cursor.Row; row.ParentRow is not null; row = row.ParentRow) depth++;
        Assert.Equal(MathEditor.MaxNesting, depth);
    }

    // ----- templates -----

    [Fact]
    public void SqrtTemplate()
    {
        var e = Typed("s");
        Assert.Equal("sqrt(▢)", Text(e));
        Type(e, '2');
        Assert.Equal("sqrt(2)", Text(e));
        Type(e, '>'); Type(e, '+'); Type(e, '1');
        Assert.Equal("sqrt(2)+1", Text(e));
    }

    [Fact]
    public void NthRootTemplateFillsIndexThenRadicand()
    {
        var e = new MathEditor();
        var root = new RootNode(withIndex: true);
        e.InsertTemplate(root, root.Index);
        Type(e, '3'); Type(e, '>'); Type(e, '8');
        Assert.Equal("root(3,8)", Text(e));
        Assert.Equal(2.0, new Evaluator(true).Evaluate(e.Root).ToDouble());
    }

    [Fact]
    public void NthRootMultiDigitIndex()
    {
        var e = new MathEditor();
        var root = new RootNode(withIndex: true);
        e.InsertTemplate(root, root.Index);
        Type(e, '1'); Type(e, '0'); Type(e, '>');
        foreach (char c in "1024") Type(e, c);
        Assert.Equal("root(10,1024)", Text(e));
        Assert.Equal(2.0, new Evaluator(true).Evaluate(e.Root).ToDouble());
    }

    [Fact]
    public void LogBaseTemplate()
    {
        var e = new MathEditor();
        var log = new LogBaseNode();
        e.InsertTemplate(log, log.Base);
        Assert.Equal("logbase(▢,▢)", Text(e));
        Type(e, '2'); Type(e, '>'); Type(e, '8');
        Assert.Equal("logbase(2,8)", Text(e));
        Assert.Equal(3.0, new Evaluator(true).Evaluate(e.Root).ToDouble());
    }

    [Fact]
    public void LogBaseCanBeFilledValueFirst()
    {
        var e = new MathEditor();
        var log = new LogBaseNode();
        e.InsertTemplate(log, log.Base);
        Type(e, '>'); Type(e, '8'); Type(e, '<'); Type(e, '<'); Type(e, '2');
        Assert.Equal("logbase(2,8)", Text(e));
    }

    [Fact]
    public void PowerTemplate()
    {
        var e = Typed("2");
        var p = new PowerNode();
        e.InsertTemplate(p, p.Exponent);
        Type(e, '3');
        Assert.Equal("2^(3)", Text(e));
        Type(e, '>'); Type(e, '+'); Type(e, '1');
        Assert.Equal("2^(3)+1", Text(e));
        Assert.Equal(9.0, new Evaluator(true).Evaluate(e.Root).ToDouble());
    }

    [Fact]
    public void Exp10Template()
    {
        var e = Typed("1");
        var x = new Exp10Node();
        e.InsertTemplate(x, x.Exponent);
        Type(e, '3');
        Assert.Equal("1E(3)", Text(e));
        Assert.Equal(1000.0, new Evaluator(true).Evaluate(e.Root).ToDouble());
    }

    [Fact]
    public void AllCursorPositionsCoverEveryBox()
    {
        var e = Typed("1/2");
        Assert.Equal(6, e.AllCursorPositions().Count()); // root: 2, numerator: 2, denominator: 2
    }

    [Fact]
    public void SetCursorIgnoresForeignRows()
    {
        var e = Typed("12");
        e.SetCursor(new Cursor(new MathRow(), 0));
        Assert.Equal(new Cursor(e.Root, 2), e.Cursor);
        e.SetCursor(new Cursor(e.Root, 99));
        Assert.Equal(2, e.Cursor.Index);
    }

    [Fact]
    public void TextRoundTrip()
    {
        const string text = "frac(2sqrt(3),3)+root(3,8)-logbase(2,8)*2^(3)+1E(-2)+sin(π)";
        Assert.Equal(text, Text(MathText.Parse(text)));
    }
}

public class AbsoluteValueTests
{
    [Theory]
    [InlineData("abs(-5)", 5)]
    [InlineData("abs(5)", 5)]
    [InlineData("abs(2-7)", 5)]
    [InlineData("2abs(-3)", 6)]
    [InlineData("abs(frac(-1,2))", 0.5)]
    public void AbsEvaluates(string expr, double expected) => Assert.Equal(expected, TestHelpers.Eval(expr), 10);

    [Fact]
    public void AbsStaysExact() => Assert.Equal("√2", TestHelpers.Exact("abs(-sqrt(2))"));

    [Fact]
    public void AbsTemplateRoundTripsAndEdits()
    {
        var s = new Calculator.Core.CalculatorSession();
        s.Abs(); s.Subtract(); s.Digit('3'); s.Right(); s.Add(); s.Digit('1');
        Assert.Equal("abs(-3)+1", TestHelpers.Text(s.Editor));
        s.Evaluate();
        Assert.Equal("4", TestHelpers.Text(s.ResultRow()!));
        Assert.Equal("abs(-3)+1", TestHelpers.Text(Calculator.Core.Evaluation.MathText.Parse("abs(-3)+1")));
    }

    [Fact]
    public void AbsBarsStretchToContent()
    {
        var measurer = new StubMeasurer();
        double BarHeight(string text)
        {
            var r = Calculator.Core.Layout.MathLayout.Layout(Calculator.Core.Evaluation.MathText.Parse(text), 20, measurer);
            var bars = r.Commands.OfType<Calculator.Core.Layout.LineCommand>().Where(l => l.X1 == l.X2).ToList();
            Assert.Equal(2, bars.Count);
            Assert.Equal(bars[0].Y2 - bars[0].Y1, bars[1].Y2 - bars[1].Y1, 6);
            Assert.True(bars[0].X1 < bars[1].X1);
            return bars[0].Y2 - bars[0].Y1;
        }
        Assert.True(BarHeight("abs(frac(1,2))") > BarHeight("abs(1)") * 1.5);
    }

    private sealed class StubMeasurer : Calculator.Core.Layout.ITextMeasurer
    {
        public double MeasureWidth(string text, double fontSize) => text.Length * fontSize * 0.55;
    }
}
