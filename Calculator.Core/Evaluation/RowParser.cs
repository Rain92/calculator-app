using Calculator.Core.Editing;
using Calculator.Core.Numerics;

namespace Calculator.Core.Evaluation;

/// <summary>
/// Recursive-descent parser from the editor tree to an <see cref="Expr"/>. Precedence, lowest first:
/// + − · explicit × ÷ · juxtaposition (implicit ×, binds tighter: 1÷2π = 1/(2π)) · unary ± ·
/// nPr nCr · postfix (!, superscripts, ×10ⁿ) · primaries. Missing closing brackets at the end
/// are tolerated, as on a physical calculator.
/// </summary>
public static class RowParser
{
    // Every bracket and every template box costs one level of recursion, and a
    // StackOverflowException cannot be caught — a few thousand nested "(" (holding the key down is
    // enough) used to terminate the process outright, with no error path at all.
    private const int MaxDepth = 256;

    public static Expr Parse(MathRow row) => Parse(row, 0);

    private static Expr Parse(MathRow row, int depth)
    {
        if (depth > MaxDepth) throw new MathErrorException("Expression is nested too deeply");
        if (row.IsEmpty) throw new IncompleteExpressionException();
        var p = new Parser(row, depth);
        var expr = p.ParseExpression();
        p.ExpectEnd();
        return expr;
    }

    private sealed class Parser
    {
        private readonly MathRow _row;
        private readonly int _depth;
        private int _pos;
        private int _brackets;   // levels opened by "(" or a function inside this row

        public Parser(MathRow row, int depth)
        {
            _row = row;
            _depth = depth;
        }

        /// <summary>Parse one of this node's boxes, one level deeper.</summary>
        private Expr Child(MathRow row) => Parse(row, _depth + _brackets + 1);

        private void OpenBracket()
        {
            if (_depth + ++_brackets > MaxDepth) throw new MathErrorException("Expression is nested too deeply");
        }

        private MathNode? Peek => _pos < _row.Count ? _row[_pos] : null;
        private SymbolNode? PeekSymbol => Peek as SymbolNode;
        private bool AtEnd => _pos >= _row.Count;

        private bool PeekIs(SymbolKind kind) => PeekSymbol?.Kind == kind;

        public void ExpectEnd()
        {
            if (AtEnd) return;
            if (PeekIs(SymbolKind.CloseParen)) throw new SyntaxErrorException("Unmatched ')'");
            throw new SyntaxErrorException($"Unexpected '{Peek}'");
        }

        public Expr ParseExpression() => ParseAdditive();

        private Expr ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (PeekIs(SymbolKind.Plus) || PeekIs(SymbolKind.Minus))
            {
                var op = PeekSymbol!.Kind == SymbolKind.Plus ? BinaryOp.Add : BinaryOp.Subtract;
                _pos++;
                left = new BinaryExpr(op, left, ParseMultiplicative());
            }
            return left;
        }

        private Expr ParseMultiplicative()
        {
            var left = ParseJuxtaposition();
            while (PeekIs(SymbolKind.Times) || PeekIs(SymbolKind.Divide))
            {
                var op = PeekSymbol!.Kind == SymbolKind.Times ? BinaryOp.Multiply : BinaryOp.Divide;
                _pos++;
                left = new BinaryExpr(op, left, ParseJuxtaposition());
            }
            return left;
        }

        private Expr ParseJuxtaposition()
        {
            var left = ParseUnary();
            while (CanStartPrimary(Peek))
                left = new BinaryExpr(BinaryOp.Multiply, left, ParsePermComb());
            return left;
        }

        private static bool CanStartPrimary(MathNode? node) => node switch
        {
            SymbolNode s => s.Kind is SymbolKind.Digit or SymbolKind.DecimalPoint or SymbolKind.Pi
                or SymbolKind.Euler or SymbolKind.Ans or SymbolKind.Variable or SymbolKind.OpenParen or SymbolKind.Function,
            FractionNode or RootNode or LogBaseNode or IntegralNode or AbsNode or SumNode or DerivativeNode => true,
            _ => false,
        };

        private Expr ParseUnary()
        {
            if (PeekIs(SymbolKind.Minus))
            {
                _pos++;
                return new UnaryExpr(UnaryOp.Negate, ParseUnary());
            }
            if (PeekIs(SymbolKind.Plus))
            {
                _pos++;
                return ParseUnary();
            }
            return ParsePermComb();
        }

        private Expr ParsePermComb()
        {
            var left = ParsePostfix();
            while (PeekIs(SymbolKind.Permutation) || PeekIs(SymbolKind.Combination))
            {
                var op = PeekSymbol!.Kind == SymbolKind.Permutation ? BinaryOp.Permutation : BinaryOp.Combination;
                _pos++;
                left = new BinaryExpr(op, left, ParsePostfix());
            }
            return left;
        }

        private Expr ParsePostfix()
        {
            var expr = ParsePrimary();
            while (true)
            {
                switch (Peek)
                {
                    case SymbolNode { Kind: SymbolKind.Factorial }:
                        _pos++;
                        expr = new UnaryExpr(UnaryOp.Factorial, expr);
                        break;
                    case SymbolNode { Kind: SymbolKind.Percent }:
                        _pos++;
                        expr = new BinaryExpr(BinaryOp.Divide, expr, new NumberExpr(new BigRational(100)));
                        break;
                    case PowerNode power:
                        _pos++;
                        expr = new BinaryExpr(BinaryOp.Power, expr, Child(power.Exponent));
                        break;
                    case Exp10Node exp10:
                        _pos++;
                        var ten = new NumberExpr(new BigRational(10));
                        expr = new BinaryExpr(BinaryOp.Multiply, expr, new BinaryExpr(BinaryOp.Power, ten, Child(exp10.Exponent)));
                        break;
                    default:
                        return expr;
                }
            }
        }

        private Expr ParsePrimary()
        {
            var node = Peek;
            switch (node)
            {
                case null:
                    throw new IncompleteExpressionException();

                case SymbolNode { Kind: SymbolKind.Digit or SymbolKind.DecimalPoint }:
                    return ParseNumber();

                case SymbolNode { Kind: SymbolKind.Pi }:
                    _pos++;
                    return new ConstantExpr(ConstantKind.Pi);

                case SymbolNode { Kind: SymbolKind.Euler }:
                    _pos++;
                    return new ConstantExpr(ConstantKind.E);

                case SymbolNode { Kind: SymbolKind.Ans }:
                    _pos++;
                    return new ConstantExpr(ConstantKind.Ans);

                case SymbolNode { Kind: SymbolKind.Variable }:
                    _pos++;
                    return new VariableExpr();

                case SymbolNode { Kind: SymbolKind.OpenParen }:
                    _pos++;
                    OpenBracket();
                    var inner = ParseExpression();
                    _brackets--;
                    ConsumeCloseParen();
                    return inner;

                case SymbolNode { Kind: SymbolKind.Function } fn:
                    _pos++;
                    OpenBracket();
                    var arg = ParseExpression();
                    _brackets--;
                    ConsumeCloseParen();
                    return new FunctionExpr(fn.Function, arg);

                case FractionNode f:
                    _pos++;
                    return new BinaryExpr(BinaryOp.Divide, Child(f.Numerator), Child(f.Denominator));

                case RootNode r:
                    _pos++;
                    return new RootExpr(r.Index is null ? null : Child(r.Index), Child(r.Radicand));

                case LogBaseNode l:
                    _pos++;
                    return new LogBaseExpr(Child(l.Base), Child(l.Argument));

                case IntegralNode integral:
                    _pos++;
                    // Both bounds empty means "antidifferentiate". One empty bound is just an
                    // unfinished expression, and Child() reports it as one.
                    return integral.Lower.IsEmpty && integral.Upper.IsEmpty
                        ? new IntegralExpr(null, null, Child(integral.Integrand))
                        : new IntegralExpr(Child(integral.Lower), Child(integral.Upper), Child(integral.Integrand));

                case AbsNode abs:
                    _pos++;
                    return new FunctionExpr(FunctionKind.Abs, Child(abs.Content));

                case SumNode sum:
                    _pos++;
                    return new SumExpr(sum.IsProduct, Child(sum.Lower), Child(sum.Upper), Child(sum.Body));

                case DerivativeNode d:
                    _pos++;
                    // An empty point box means "differentiate", not "incomplete": d/dX with
                    // nowhere to evaluate is the symbolic form.
                    return new DerivativeExpr(d.Point.IsEmpty ? null : Child(d.Point), Child(d.Body));

                case SymbolNode { Kind: SymbolKind.CloseParen }:
                    // "()" or "(+)" style holes are still being typed; anything else is a real error.
                    throw _pos > 0 && _row[_pos - 1] is SymbolNode { IsOpener: true }
                        ? new IncompleteExpressionException()
                        : new SyntaxErrorException("Unexpected ')'");

                case SymbolNode { Kind: SymbolKind.Text } t:
                    throw new SyntaxErrorException($"'{t.Text}' is not an expression");

                default:
                    throw new SyntaxErrorException($"Unexpected '{node}'");
            }
        }

        private void ConsumeCloseParen()
        {
            if (AtEnd) return; // implicit close at end of input
            if (PeekIs(SymbolKind.CloseParen))
            {
                _pos++;
                return;
            }
            throw new SyntaxErrorException($"Expected ')' before '{Peek}'");
        }

        private Expr ParseNumber()
        {
            var text = new System.Text.StringBuilder();
            int points = 0;
            while (Peek is SymbolNode { Kind: SymbolKind.Digit or SymbolKind.DecimalPoint } s)
            {
                if (s.Kind == SymbolKind.DecimalPoint) points++;
                text.Append(s.Text);
                _pos++;
            }
            if (points > 1) throw new SyntaxErrorException("Number has more than one decimal point");
            if (text.Length == 1 && points == 1) throw new IncompleteExpressionException("Lone decimal point");
            return new NumberExpr(BigRational.Parse(text.ToString()));
        }
    }
}
