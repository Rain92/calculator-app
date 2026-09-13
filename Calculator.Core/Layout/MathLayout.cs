using Calculator.Core.Editing;

namespace Calculator.Core.Layout;

public sealed class LayoutOptions
{
    public static readonly LayoutOptions Default = new();

    /// <summary>Font scale of fraction numerators/denominators relative to their parent.</summary>
    public double FractionScale { get; init; } = 0.85;
    /// <summary>Font scale of superscripts and subscripts.</summary>
    public double ScriptScale { get; init; } = 0.62;
    /// <summary>Font scale of the index of an n-th root.</summary>
    public double RootIndexScale { get; init; } = 0.55;
    /// <summary>Font scale of a radicand relative to the text around the root sign.</summary>
    public double RootScale { get; init; } = 0.92;
    /// <summary>Nested content never shrinks below this size.</summary>
    public double MinFontSize { get; init; } = 9;
}

/// <summary>
/// Two-dimensional layout of an editor tree in the style of a "natural display" calculator:
/// stacked fractions with a bar spanning the wider part, radicals whose vinculum covers the whole
/// radicand, raised superscripts, parentheses stretched to their content, and nested content
/// drawn smaller. Output is a flat list of drawing primitives plus one caret slot per cursor
/// position, all relative to the top-left corner of the layout.
/// </summary>
public static class MathLayout
{
    // Glyph box metrics as fractions of the font size. Digits sit on the baseline and reach
    // roughly 72 % of the em up; letters with descenders (g, p, y) reach 20 % down.
    private const double GlyphAscent = 0.72;
    private const double GlyphDescent = 0.05;
    private const double DescenderDepth = 0.2;

    public static LayoutResult Layout(MathRow row, double fontSize, ITextMeasurer measurer, LayoutOptions? options = null)
    {
        var engine = new Engine(measurer, options ?? LayoutOptions.Default);
        var box = engine.LayoutRow(row, fontSize);
        var commands = new List<DrawCommand>();
        var carets = new List<CaretSlot>();
        box.Emit(0, box.Ascent, commands, carets);
        return new LayoutResult(box.Width, box.Ascent + box.Descent, box.Ascent, commands, carets);
    }

    /// <summary>A laid-out fragment with its origin at (left, baseline).</summary>
    private sealed class Box
    {
        public double Width;
        public double Ascent;   // extent above the baseline (positive)
        public double Descent;  // extent below the baseline (positive)
        public readonly List<(Box Child, double Dx, double Dy)> Children = new();
        public readonly List<DrawCommand> Commands = new();
        public readonly List<CaretSlot> Carets = new();

        public double Height => Ascent + Descent;

        public void Emit(double x, double y, List<DrawCommand> commands, List<CaretSlot> carets)
        {
            foreach (var c in Commands) commands.Add(Translate(c, x, y));
            foreach (var c in Carets) carets.Add(new CaretSlot(c.Cursor, c.X + x, c.Top + y, c.Bottom + y));
            foreach (var (child, dx, dy) in Children) child.Emit(x + dx, y + dy, commands, carets);
        }

        private static DrawCommand Translate(DrawCommand c, double x, double y) => c switch
        {
            TextCommand t => t with { X = t.X + x, Baseline = t.Baseline + y },
            LineCommand l => l with { X1 = l.X1 + x, Y1 = l.Y1 + y, X2 = l.X2 + x, Y2 = l.Y2 + y },
            PolylineCommand p => p with { Points = p.Points.Select(pt => new LayoutPoint(pt.X + x, pt.Y + y)).ToArray() },
            RectCommand r => r with { X = r.X + x, Y = r.Y + y },
            ParenCommand p => p with { X = p.X + x, Top = p.Top + y },
            IntegralSignCommand s => s with { X = s.X + x, Top = s.Top + y },
            _ => throw new ArgumentOutOfRangeException(nameof(c)),
        };
    }

    private sealed class Engine
    {
        private readonly ITextMeasurer _measurer;
        private readonly LayoutOptions _options;

        public Engine(ITextMeasurer measurer, LayoutOptions options)
        {
            _measurer = measurer;
            _options = options;
        }

        private double Scaled(double fontSize, double scale) => Math.Max(fontSize * scale, _options.MinFontSize);

        // ----- rows -----

        public Box LayoutRow(MathRow row, double s)
        {
            if (row.IsEmpty) return Placeholder(row, s);

            int n = row.Count;
            var parts = new Box[n];

            // Pass 1: everything except superscripts (which need the final height of what precedes them).
            for (int i = 0; i < n; i++)
            {
                parts[i] = row[i] switch
                {
                    SymbolNode sym => LayoutSymbol(sym, s),
                    FractionNode f => LayoutFraction(f, s),
                    RootNode r => LayoutRoot(r, s),
                    LogBaseNode l => LayoutLogBase(l, s),
                    IntegralNode integral => LayoutIntegral(integral, s),
                    AbsNode abs => LayoutAbs(abs, s),
                    PowerNode or Exp10Node => null!,
                    var other => throw new ArgumentOutOfRangeException(nameof(row), other.GetType().Name),
                };
            }

            // Pass 2: stretch matched brackets to the content between them.
            StretchParens(row, parts, s);

            // Pass 3: superscripts, raised according to the (now final) height of their base.
            double prevAscent = GlyphAscent * s;
            for (int i = 0; i < n; i++)
            {
                switch (row[i])
                {
                    case PowerNode p:
                        parts[i] = LayoutSuperscript(p.Exponent, s, prevAscent);
                        break;
                    case Exp10Node e:
                        parts[i] = LayoutExp10(e, s);
                        break;
                    default:
                        prevAscent = parts[i].Ascent;
                        break;
                }
            }

            // Pass 4: horizontal placement with operator spacing; collect caret x positions.
            var box = new Box();
            var caretXs = new double[n + 1];
            double x = 0, ascent = GlyphAscent * s, descent = GlyphDescent * s;
            for (int i = 0; i < n; i++)
            {
                var (before, after) = OperatorGaps(row, i, s);
                x += before;
                caretXs[i] = x;
                box.Children.Add((parts[i], x, 0));
                x += parts[i].Width + after;
                ascent = Math.Max(ascent, parts[i].Ascent);
                descent = Math.Max(descent, parts[i].Descent);
            }
            caretXs[n] = x;

            box.Width = x;
            box.Ascent = ascent;
            box.Descent = descent;
            for (int i = 0; i <= n; i++)
                box.Carets.Add(new CaretSlot(new Cursor(row, i), caretXs[i], -ascent, descent));
            return box;
        }

        private static Box Placeholder(MathRow row, double s)
        {
            double h = 0.68 * s, w = 0.5 * s, pad = 0.08 * s;
            var box = new Box { Width = w + 2 * pad, Ascent = GlyphAscent * s, Descent = GlyphDescent * s };
            box.Commands.Add(new RectCommand(pad, -h, w, h, Math.Max(1, 0.05 * s), Dim: true));
            box.Carets.Add(new CaretSlot(new Cursor(row, 0), pad + w / 2, -box.Ascent, box.Descent));
            return box;
        }

        private static (double Before, double After) OperatorGaps(MathRow row, int i, double s)
        {
            if (row[i] is not SymbolNode sym) return (0, 0);
            switch (sym.Kind)
            {
                case SymbolKind.Plus:
                case SymbolKind.Minus:
                {
                    bool unary = i == 0 || row[i - 1] is SymbolNode { IsBinaryOperator: true } or SymbolNode { IsOpener: true } or SymbolNode { Kind: SymbolKind.Comma };
                    return unary ? (0, 0.02 * s) : (0.14 * s, 0.14 * s);
                }
                case SymbolKind.Times:
                case SymbolKind.Divide:
                case SymbolKind.Modulo:
                    return (0.14 * s, 0.14 * s);
                case SymbolKind.Permutation:
                case SymbolKind.Combination:
                    return (0.08 * s, 0.08 * s);
                case SymbolKind.Comma:
                    return (0, 0.1 * s);
                default:
                    return (0, 0);
            }
        }

        // ----- symbols -----

        private Box LayoutSymbol(SymbolNode sym, double s) => sym.Kind switch
        {
            SymbolKind.OpenParen => MakeParen(true, s, GlyphAscent * s, GlyphDescent * s),
            SymbolKind.CloseParen => MakeParen(false, s, GlyphAscent * s, GlyphDescent * s),
            SymbolKind.Function => MakeFunction(sym, s, GlyphAscent * s, GlyphDescent * s),
            _ => TextBox(sym.Text, s),
        };

        private Box TextBox(string text, double s, bool dim = false)
        {
            var box = new Box
            {
                Width = _measurer.MeasureWidth(text, s),
                Ascent = GlyphAscent * s,
                Descent = (text.Any(c => "gjpqy".Contains(c)) ? DescenderDepth : GlyphDescent) * s,
            };
            box.Commands.Add(new TextCommand(text, 0, 0, s, dim));
            return box;
        }

        private static Box MakeParen(bool isOpen, double s, double contentAscent, double contentDescent)
        {
            double pad = 0.06 * s;
            double ascent = contentAscent + pad, descent = contentDescent + pad;
            double height = ascent + descent;
            double width = Math.Max(0.24 * s, 0.26 * s + 0.05 * (height - 0.83 * s));
            double sidePad = 0.05 * s;
            var box = new Box { Width = width + 2 * sidePad, Ascent = ascent, Descent = descent };
            box.Commands.Add(new ParenCommand(sidePad, -ascent, width, height, Math.Max(1.0, 0.065 * s), isOpen));
            return box;
        }

        private Box MakeFunction(SymbolNode fn, double s, double contentAscent, double contentDescent)
        {
            var name = TextBox(fn.Text, s);
            var paren = MakeParen(true, s, contentAscent, contentDescent);
            var box = new Box
            {
                Width = name.Width + 0.02 * s + paren.Width,
                Ascent = Math.Max(name.Ascent, paren.Ascent),
                Descent = Math.Max(name.Descent, paren.Descent),
            };
            box.Children.Add((name, 0, 0));
            box.Children.Add((paren, name.Width + 0.02 * s, 0));
            return box;
        }

        private void StretchParens(MathRow row, Box?[] parts, double s)
        {
            var open = new Stack<int>();
            for (int i = 0; i < row.Count; i++)
            {
                if (row[i] is not SymbolNode sym) continue;
                if (sym.IsOpener) { open.Push(i); continue; }
                if (sym.Kind != SymbolKind.CloseParen || open.Count == 0) continue;

                int j = open.Pop();
                double ascent = GlyphAscent * s, descent = GlyphDescent * s;
                for (int k = j + 1; k < i; k++)
                {
                    if (parts[k] is null) continue; // superscripts are laid out later; their base already counts
                    ascent = Math.Max(ascent, parts[k]!.Ascent);
                    descent = Math.Max(descent, parts[k]!.Descent);
                }
                parts[i] = MakeParen(false, s, ascent, descent);
                parts[j] = row[j] is SymbolNode { Kind: SymbolKind.Function } fn
                    ? MakeFunction(fn, s, ascent, descent)
                    : MakeParen(true, s, ascent, descent);
            }
        }

        // ----- structures -----

        private Box LayoutFraction(FractionNode f, double s)
        {
            double cs = Scaled(s, _options.FractionScale);
            var num = LayoutRow(f.Numerator, cs);
            var den = LayoutRow(f.Denominator, cs);

            double thickness = Math.Max(1.2, 0.06 * s);
            double axis = 0.36 * s;    // height of the bar above the baseline (centre of a digit)
            double gap = 0.1 * s;
            double padX = 0.12 * s;
            double width = Math.Max(num.Width, den.Width) + 2 * padX;

            double numDy = -axis - thickness / 2 - gap - num.Descent;
            double denDy = -axis + thickness / 2 + gap + den.Ascent;

            var box = new Box
            {
                Width = width,
                Ascent = -numDy + num.Ascent,
                Descent = denDy + den.Descent,
            };
            box.Children.Add((num, (width - num.Width) / 2, numDy));
            box.Children.Add((den, (width - den.Width) / 2, denDy));
            box.Commands.Add(new LineCommand(0.03 * s, -axis, width - 0.03 * s, -axis, thickness));
            return box;
        }

        private Box LayoutRoot(RootNode r, double s)
        {
            var rad = LayoutRow(r.Radicand, Scaled(s, _options.RootScale));
            double thickness = Math.Max(1.1, 0.055 * s);
            double padV = 0.14 * s, padR = 0.12 * s;

            double contentAscent = Math.Max(rad.Ascent, GlyphAscent * s * _options.RootScale);
            double contentDescent = Math.Max(rad.Descent, GlyphDescent * s);
            double vinculumY = -(contentAscent + padV);
            double bottom = contentDescent + 0.06 * s;
            double height = bottom - vinculumY;
            double signWidth = Math.Max(0.5 * s, 0.5 * s + 0.12 * (height - 0.95 * s));

            Box? index = null;
            double indexDy = 0, signX = 0;
            if (r.Index is not null)
            {
                index = LayoutRow(r.Index, Scaled(s, _options.RootIndexScale));
                indexDy = vinculumY + 0.45 * height - index.Descent;
                signX = Math.Max(0, index.Width - 0.25 * signWidth);
            }

            double radX = signX + signWidth + padR;
            double width = radX + rad.Width + 0.1 * s;

            var box = new Box
            {
                Width = width,
                Ascent = Math.Max(-vinculumY + thickness, index is null ? 0 : -indexDy + index.Ascent),
                Descent = bottom,
            };
            if (index is not null) box.Children.Add((index, 0, indexDy));
            box.Children.Add((rad, radX, 0));
            box.Commands.Add(new PolylineCommand(new[]
            {
                new LayoutPoint(signX, vinculumY + 0.5 * height),
                new LayoutPoint(signX + 0.22 * signWidth, vinculumY + 0.6 * height),
                new LayoutPoint(signX + 0.5 * signWidth, bottom),
                new LayoutPoint(signX + signWidth, vinculumY),
                new LayoutPoint(width - 0.02 * s, vinculumY),
            }, thickness));
            return box;
        }

        private Box LayoutSuperscript(MathRow exponent, double s, double baseAscent)
        {
            var exp = LayoutRow(exponent, Scaled(s, _options.ScriptScale));
            double raise = Math.Max(0.42 * s, baseAscent - 0.35 * s);
            var box = new Box
            {
                Width = exp.Width + 0.06 * s,
                Ascent = raise + exp.Ascent,
                Descent = Math.Max(GlyphDescent * s, exp.Descent - raise),
            };
            box.Children.Add((exp, 0.03 * s, -raise));
            return box;
        }

        private Box LayoutExp10(Exp10Node e, double s)
        {
            var label = TextBox("×10", s);
            var sup = LayoutSuperscript(e.Exponent, s, label.Ascent);
            double gap = 0.08 * s;
            var box = new Box
            {
                Width = gap + label.Width + sup.Width,
                Ascent = Math.Max(label.Ascent, sup.Ascent),
                Descent = Math.Max(label.Descent, sup.Descent),
            };
            box.Children.Add((label, gap, 0));
            box.Children.Add((sup, gap + label.Width, 0));
            return box;
        }

        /// <summary>|content| — two bars stretched to the content, like brackets.</summary>
        private Box LayoutAbs(AbsNode node, double s)
        {
            var content = LayoutRow(node.Content, s);
            double pad = 0.06 * s;
            double ascent = Math.Max(content.Ascent, GlyphAscent * s) + pad;
            double descent = Math.Max(content.Descent, GlyphDescent * s) + pad;
            double thickness = Math.Max(1.0, 0.065 * s);
            double barGap = 0.12 * s;
            double barX1 = 0.08 * s;
            double contentX = barX1 + thickness + barGap;
            double barX2 = contentX + content.Width + barGap;
            var box = new Box { Width = barX2 + thickness + 0.08 * s, Ascent = ascent, Descent = descent };
            box.Commands.Add(new LineCommand(barX1 + thickness / 2, -ascent, barX1 + thickness / 2, descent, thickness));
            box.Commands.Add(new LineCommand(barX2 + thickness / 2, -ascent, barX2 + thickness / 2, descent, thickness));
            box.Children.Add((content, contentX, 0));
            return box;
        }

        /// <summary>
        /// ∫ with the upper bound hugging the top hook and the lower bound the bottom hook, both in
        /// script size, then the integrand at full size and a trailing "dx". The sign grows with
        /// the integrand and with the stacked height of the two bounds.
        /// </summary>
        private Box LayoutIntegral(IntegralNode node, double s)
        {
            var integrand = LayoutRow(node.Integrand, s);
            double scriptSize = Scaled(s, _options.ScriptScale);
            var upper = LayoutRow(node.Upper, scriptSize);
            var lower = LayoutRow(node.Lower, scriptSize);
            var dx = TextBox("dx", s);

            double contentAscent = Math.Max(integrand.Ascent, GlyphAscent * s);
            double contentDescent = Math.Max(integrand.Descent, GlyphDescent * s);
            double height = Math.Max(1.7 * s, contentAscent + contentDescent + 0.6 * s);
            height = Math.Max(height, (upper.Height + lower.Height + 0.2 * s) / 0.9);

            // Centre the sign slightly above the baseline so it wraps digit-height content evenly.
            double top = -(0.5 * height + 0.3 * s);
            double bottom = top + height;
            double signWidth = 0.3 * s + 0.1 * height;
            double thickness = Math.Max(1.4, 0.075 * s);

            double limitsX = signWidth + 0.06 * s;
            double upperDy = top + 0.05 * height + upper.Ascent;          // upper bound's top at the sign's top
            double lowerDy = bottom - 0.05 * height - lower.Descent;      // lower bound's bottom at the sign's bottom
            double limitsWidth = Math.Max(upper.Width, lower.Width);
            double integrandX = limitsX + limitsWidth + 0.15 * s;
            double dxX = integrandX + integrand.Width + 0.12 * s;

            var box = new Box
            {
                Width = dxX + dx.Width + 0.04 * s,
                Ascent = Math.Max(-top + thickness, Math.Max(-upperDy + upper.Ascent, integrand.Ascent)),
                Descent = Math.Max(bottom + thickness, Math.Max(lowerDy + lower.Descent, integrand.Descent)),
            };
            box.Commands.Add(new IntegralSignCommand(0, top, signWidth, height, thickness));
            box.Children.Add((upper, limitsX, upperDy));
            box.Children.Add((lower, limitsX, lowerDy));
            box.Children.Add((integrand, integrandX, 0));
            box.Children.Add((dx, dxX, 0));
            return box;
        }

        private Box LayoutLogBase(LogBaseNode l, double s)
        {
            var label = TextBox("log", s);
            var sub = LayoutRow(l.Base, Scaled(s, _options.ScriptScale));
            double subDy = 0.28 * s;
            var arg = LayoutRow(l.Argument, s);
            var open = MakeParen(true, s, arg.Ascent, arg.Descent);
            var close = MakeParen(false, s, arg.Ascent, arg.Descent);

            double x = 0;
            var box = new Box();
            box.Children.Add((label, x, 0)); x += label.Width + 0.02 * s;
            box.Children.Add((sub, x, subDy)); x += sub.Width + 0.04 * s;
            box.Children.Add((open, x, 0)); x += open.Width;
            box.Children.Add((arg, x, 0)); x += arg.Width;
            box.Children.Add((close, x, 0)); x += close.Width;

            box.Width = x;
            box.Ascent = Math.Max(label.Ascent, open.Ascent);
            box.Descent = Math.Max(subDy + sub.Descent, Math.Max(label.Descent, open.Descent));
            return box;
        }
    }
}
