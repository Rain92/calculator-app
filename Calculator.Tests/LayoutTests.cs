using Calculator.Core.Display;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Layout;
using Xunit;

namespace Calculator.Tests;

/// <summary>Geometry of the 2D layout: bars and vinculums span their content, nesting shrinks, carets exist.</summary>
public class LayoutTests
{
    /// <summary>Monospace stand-in: every glyph is 0.55 em wide.</summary>
    private sealed class FakeMeasurer : ITextMeasurer
    {
        public double MeasureWidth(string text, double fontSize) => text.Length * fontSize * 0.55;
    }

    private static LayoutResult Layout(string text, double size = 20) => MathLayout.Layout(MathText.Parse(text), size, new FakeMeasurer());
    private static LayoutResult Layout(MathRow row, double size = 20) => MathLayout.Layout(row, size, new FakeMeasurer());

    [Fact]
    public void PlainRowIsOneLineOfText()
    {
        var r = Layout("12+3");
        var texts = r.Commands.OfType<TextCommand>().ToList();
        Assert.Equal(4, texts.Count);
        Assert.All(texts, t => Assert.Equal(20, t.FontSize));
        Assert.All(texts, t => Assert.Equal(r.Baseline, t.Baseline, 6));
        Assert.True(r.Height < 20 && r.Height > 10);
        Assert.Equal(5, r.Carets.Count);
        Assert.True(r.Carets.Select(c => c.X).SequenceEqual(r.Carets.Select(c => c.X).OrderBy(x => x)));
    }

    [Fact]
    public void FractionBarSpansTheWiderPartAndChildrenAreSmaller()
    {
        var r = Layout("frac(1,123)");
        var bar = Assert.Single(r.Commands.OfType<LineCommand>());
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var numerator = texts.Single(t => t.Baseline < bar.Y1);
        var denominator = texts.Where(t => t.Baseline > bar.Y1).ToList();
        Assert.Equal("1", numerator.Text);

        Assert.Equal(3, denominator.Count);
        Assert.All(texts, t => Assert.True(t.FontSize < 20));
        Assert.True(numerator.Baseline < bar.Y1, $"numerator baseline {numerator.Baseline} sits above the bar {bar.Y1}");
        double denLeft = denominator.Min(t => t.X);
        double denRight = denominator.Max(t => t.X) + new FakeMeasurer().MeasureWidth("1", denominator[0].FontSize);
        Assert.True(bar.X1 <= denLeft && bar.X2 >= denRight, $"bar [{bar.X1},{bar.X2}] covers the whole denominator [{denLeft},{denRight}]");
        Assert.True(bar.X2 - bar.X1 > denRight - denLeft, $"bar {bar.X2 - bar.X1} is wider than the text {denRight - denLeft}");
        // numerator centred over the bar
        double barMid = (bar.X1 + bar.X2) / 2;
        double numMid = numerator.X + new FakeMeasurer().MeasureWidth("1", numerator.FontSize) / 2;
        Assert.Equal(barMid, numMid, 3);
    }

    [Fact]
    public void RootVinculumCoversTheRadicand()
    {
        var r = Layout("sqrt(123)");
        var sign = Assert.Single(r.Commands.OfType<PolylineCommand>());
        var texts = r.Commands.OfType<TextCommand>().ToList();
        double digitSize = texts[0].FontSize;
        double right = texts.Max(t => t.X) + new FakeMeasurer().MeasureWidth("3", digitSize);
        var vinculum = sign.Points[^1];
        Assert.True(vinculum.X >= right, "vinculum reaches past the last digit");
        Assert.True(vinculum.Y < texts.Min(t => t.Baseline) - 0.72 * digitSize, "vinculum lies above the digits");
        Assert.All(texts, t => Assert.True(t.X > sign.Points[0].X, "digits start right of the sign"));
        // The radicand is drawn a little smaller than the surrounding text, but not as small as a script.
        Assert.All(texts, t => Assert.InRange(t.FontSize, 17, 19.9));
    }

    [Fact]
    public void RootGrowsWithTallContent()
    {
        var small = Layout("sqrt(2)");
        var tall = Layout("sqrt(frac(1,2))");
        double Height(LayoutResult r) { var p = r.Commands.OfType<PolylineCommand>().Single().Points; return p.Max(q => q.Y) - p.Min(q => q.Y); }
        Assert.True(Height(tall) > Height(small) * 1.5);
        Assert.True(tall.Height > small.Height);
    }

    [Fact]
    public void NthRootIndexIsSmallAndTopLeft()
    {
        var r = Layout("root(3,8)");
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var index = texts.Single(t => t.Text == "3");
        var radicand = texts.Single(t => t.Text == "8");
        Assert.True(index.FontSize < radicand.FontSize);
        Assert.True(index.X < radicand.X);
        Assert.True(index.Baseline < radicand.Baseline);
    }

    [Fact]
    public void SuperscriptIsRaisedAndSmaller()
    {
        var r = Layout("2^(3)");
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var b = texts.Single(t => t.Text == "2");
        var e = texts.Single(t => t.Text == "3");
        Assert.True(e.FontSize < b.FontSize);
        Assert.True(e.Baseline < b.Baseline - 0.3 * 20);
        Assert.True(e.X > b.X);
    }

    [Fact]
    public void ParenthesesStretchToContent()
    {
        double ParenHeight(string text) => Layout(text).Commands.OfType<ParenCommand>().First().Height;
        Assert.True(ParenHeight("(frac(1,2))") > ParenHeight("(1)") * 1.5);
        var r = Layout("(frac(1,2))");
        var parens = r.Commands.OfType<ParenCommand>().ToList();
        Assert.Equal(2, parens.Count);
        Assert.True(parens[0].IsOpen);
        Assert.False(parens[1].IsOpen);
        Assert.Equal(parens[0].Height, parens[1].Height, 6);
    }

    [Fact]
    public void FunctionBracketStretchesToo()
    {
        var r = Layout("sin(frac(1,2))");
        var parens = r.Commands.OfType<ParenCommand>().ToList();
        Assert.Equal(2, parens.Count);
        Assert.True(parens[0].Height > 20);
        Assert.Contains(r.Commands.OfType<TextCommand>(), t => t.Text == "sin");
    }

    [Fact]
    public void EmptyBoxesDrawPlaceholders()
    {
        var row = new MathRow();
        row.Add(new FractionNode());
        var r = Layout(row);
        var boxes = r.Commands.OfType<RectCommand>().ToList();
        Assert.Equal(2, boxes.Count);
        Assert.All(boxes, b => Assert.True(b.Dim));
        Assert.Equal(4, r.Carets.Count); // two in the root row, one per empty box
    }

    [Fact]
    public void CaretsExistForEveryCursorPositionAndAreStackedForFractions()
    {
        var row = MathText.Parse("frac(1,2)");
        var r = Layout(row);
        var frac = (FractionNode)row[0];
        Assert.Equal(6, r.Carets.Count);
        var num = r.FindCaret(new Cursor(frac.Numerator, 0))!;
        var den = r.FindCaret(new Cursor(frac.Denominator, 0))!;
        var root = r.FindCaret(new Cursor(row, 0))!;
        Assert.True(num.Bottom <= den.Top, "numerator caret sits above the denominator caret");
        Assert.True(root.Top <= num.Top && root.Bottom >= den.Bottom, "root caret spans the whole fraction");
    }

    [Fact]
    public void NearestCaretHitTestingPicksTheRightBox()
    {
        var row = MathText.Parse("frac(1,2)");
        var r = Layout(row);
        var frac = (FractionNode)row[0];
        var num = r.FindCaret(new Cursor(frac.Numerator, 1))!;
        var den = r.FindCaret(new Cursor(frac.Denominator, 1))!;
        var hitNum = r.NearestCaret(num.X + 0.5, (num.Top + num.Bottom) / 2)!;
        var hitDen = r.NearestCaret(den.X + 0.5, (den.Top + den.Bottom) / 2)!;
        Assert.Same(frac.Numerator, hitNum.Cursor.Row);
        Assert.Same(frac.Denominator, hitDen.Cursor.Row);
    }

    [Fact]
    public void ExactResultLaysOutWithoutErrors()
    {
        var value = new Evaluator(false).Evaluate(MathText.Parse("sin(15)+frac(π,3)"));
        var r = Layout(ValueFormatter.ToRow(value, decimalMode: false), 30);
        Assert.True(r.Width > 0 && r.Height > 0);
        Assert.Contains(r.Commands, c => c is LineCommand);
        Assert.Contains(r.Commands, c => c is PolylineCommand);
        Assert.All(r.Commands.OfType<TextCommand>(), t => Assert.True(double.IsFinite(t.X) && double.IsFinite(t.Baseline)));
    }

    [Fact]
    public void Exp10RendersAsTimesTenWithSuperscript()
    {
        var r = Layout(ValueFormatter.DecimalRow((Real)2.5e18));
        var texts = r.Commands.OfType<TextCommand>().ToList();
        var label = texts.Single(t => t.Text == "×10");
        var exponent = texts.Where(t => t.X > label.X + 1).ToList();
        Assert.NotEmpty(exponent);
        Assert.All(exponent, t => Assert.True(t.FontSize < label.FontSize && t.Baseline < label.Baseline));
    }

    [Fact]
    public void AdjacentSuperscriptsAreStackedNotSideBySide()
    {
        // "2 x² x²" is (2²)², a different number from 2²². Both used to be laid out from the same
        // baseline — the second exponent never saw the first — so they drew pixel-identically.
        var stacked = Layout("2^(2)^(2)");
        var single = Layout("2^(22)");
        var outer = stacked.Commands.OfType<TextCommand>().OrderBy(t => t.X).ToList();
        Assert.Equal(3, outer.Count);
        Assert.True(outer[2].Baseline < outer[1].Baseline - 1, "the second exponent sits above the first");
        Assert.True(outer[2].FontSize < outer[1].FontSize, "the second exponent is drawn smaller");
        Assert.True(stacked.Height > single.Height, "the stacked form is taller than 2²²");
    }

    [Fact]
    public void RootIndexIsReachableByTouch()
    {
        // The index box started at dx = 0, exactly where the enclosing row's caret sits, so the
        // tie in NearestCaret always resolved outwards and the index could not be tapped into.
        var row = MathText.Parse("root(3,8)");
        var r = Layout(row);
        var index = (RootNode)row[0];
        var slot = r.FindCaret(new Cursor(index.Index!, 0))!;
        var outside = r.FindCaret(new Cursor(row, 0))!;
        Assert.True(slot.X > outside.X, "the index caret is distinct from the caret in front of the radical");
        var hit = r.NearestCaret(slot.X, (slot.Top + slot.Bottom) / 2)!;
        Assert.Same(index.Index, hit.Cursor.Row);
    }

    [Fact]
    public void NestedFractionsKeepShrinkingButNotBelowMinimum()
    {
        var r = Layout("frac(1,frac(1,frac(1,frac(1,frac(1,2)))))", 12);
        var sizes = r.Commands.OfType<TextCommand>().Select(t => t.FontSize).Distinct().OrderByDescending(s => s).ToList();
        Assert.True(sizes.Count >= 2);
        Assert.True(sizes.Min() >= LayoutOptions.Default.MinFontSize - 1e-9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public void DeeplyNestedContentIsMadeToFitTheHeight(int levels)
    {
        // 1+1/(1+1/(…)): the nested rows stop shrinking at MinFontSize, so scaling the root font
        // alone left the innermost denominators below the bottom edge.
        string text = "1";
        for (int i = 0; i < levels; i++) text = $"1+frac(1,{text})";
        var row = MathText.Parse(text);
        var (layout, fontSize) = MathLayout.LayoutToFit(row, 26, double.PositiveInfinity, 73, new FakeMeasurer());
        Assert.InRange(layout.Height, 0, 73 * 1.01);
        Assert.InRange(fontSize, 1, 26);
        Assert.All(layout.Carets, c => Assert.InRange(c.Bottom, 0, layout.Height + 0.01));
    }

    [Fact]
    public void ContentThatFitsKeepsItsFontSize()
    {
        var (_, fontSize) = MathLayout.LayoutToFit(MathText.Parse("12+3"), 26, 300, 73, new FakeMeasurer());
        Assert.Equal(26, fontSize);
    }

    [Fact]
    public void AWideRowStaysReadableAndOverflowsInstead()
    {
        var row = MathText.Parse(new string('8', 200));
        var (layout, fontSize) = MathLayout.LayoutToFit(row, 26, 300, 73, new FakeMeasurer());
        Assert.Equal(8, fontSize);
        Assert.True(layout.Width > 300);
    }

    [Theory]
    [InlineData("frac(2X^(2)sin(X)+X^(2)ln(X)cos(X)+X sin(X),(cos(X)+X^(3)+sqrt(X))^(2))", 309)]
    [InlineData("frac(X^(3)exp(X),ln(2))-frac(3X^(2)exp(X),ln(2)^(2))+6(X exp(X)-exp(X))", 361)]
    [InlineData("2^(3)^(3)^(3)+X^(2)X^(2)X^(2)X^(2)X^(2)X^(2)X^(2)X^(2)", 200)]
    public void ARowOfSmallPrintIsMadeToFitTheWidth(string text, double width)
    {
        // The exponents stopped shrinking at MinFontSize, one round of scaling was not enough, and
        // the beginning of the result was cut off.
        var (layout, fontSize) = MathLayout.LayoutToFit(MathText.Parse(text), 36, width, 80, new FakeMeasurer());
        Assert.InRange(layout.Width, 0, width * 1.01);
        Assert.InRange(layout.Height, 0, 80 * 1.01);
        Assert.InRange(fontSize, 8, 36);
        Assert.All(layout.Commands.OfType<TextCommand>(), t => Assert.True(t.FontSize >= 5.99, $"{t.Text} at {t.FontSize}"));
    }
}
