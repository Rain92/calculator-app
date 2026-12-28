using Calculator.Core.Display;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;

namespace Calculator.Core.Symbolic;

/// <summary>
/// Draws an <see cref="Expr"/> as a <see cref="MathRow"/>, so a symbolic result gets the same
/// fraction bars, radicals and superscripts as typed input. Brackets are added only where the
/// parser would otherwise read the row back differently.
/// </summary>
public static class ExprRenderer
{
    // Bracket if a child binds more loosely than its slot allows.
    private const int PrecedenceAdd = 1;
    private const int PrecedenceMultiply = 2;
    private const int PrecedenceNegate = 3;
    private const int PrecedencePower = 4;
    private const int PrecedenceAtom = 5;

    public static MathRow ToRow(Expr e)
    {
        var row = new MathRow();
        Render(e, row, PrecedenceAdd);
        return row;
    }

    private static int Precedence(Expr e) => e switch
    {
        NumberExpr n when n.Value.IsNegative => PrecedenceNegate,
        // m×10ⁿ is a product to look at: squared without brackets it reads as m×10^(n²).
        NumberExpr n => IsWrittenWithExponent(n.Value) ? PrecedenceMultiply : PrecedenceAtom,
        UnaryExpr { Op: UnaryOp.Negate } => PrecedenceNegate,
        UnaryExpr { Op: UnaryOp.Factorial } => PrecedencePower,
        BinaryExpr { Op: BinaryOp.Add or BinaryOp.Subtract } => PrecedenceAdd,
        BinaryExpr { Op: BinaryOp.Multiply } => PrecedenceMultiply,
        BinaryExpr { Op: BinaryOp.Permutation or BinaryOp.Combination } => PrecedenceMultiply,
        BinaryExpr { Op: BinaryOp.Power } => PrecedencePower,
        // A fraction, a radical and a function all carry their own delimiters.
        _ => PrecedenceAtom,
    };

    private static void Render(Expr e, MathRow row, int minimum)
    {
        if (Precedence(e) >= minimum)
        {
            Emit(e, row);
            return;
        }
        row.Add(SymbolNode.Operator(SymbolKind.OpenParen));
        Emit(e, row);
        row.Add(SymbolNode.Operator(SymbolKind.CloseParen));
    }

    private static void Emit(Expr e, MathRow row)
    {
        switch (e)
        {
            case NumberExpr n:
                EmitNumber(n.Value, row);
                break;

            case ConstantExpr c:
                row.Add(c.Kind switch
                {
                    ConstantKind.Pi => SymbolNode.Pi(),
                    ConstantKind.E => SymbolNode.Euler(),
                    _ => SymbolNode.Ans(),
                });
                break;

            case VariableExpr:
                row.Add(SymbolNode.Variable());
                break;

            case UnaryExpr { Op: UnaryOp.Negate } u:
                // A product needs no brackets after a minus: the parser reads "−ab" as (−a)b,
                // which is the same number. A sum does.
                row.Add(SymbolNode.Operator(SymbolKind.Minus));
                Render(u.Operand, row, PrecedenceMultiply);
                break;

            case UnaryExpr { Op: UnaryOp.Factorial } u:
                Render(u.Operand, row, PrecedenceAtom);
                row.Add(SymbolNode.Operator(SymbolKind.Factorial));
                break;

            case BinaryExpr { Op: BinaryOp.Add } b:
                Render(b.Left, row, PrecedenceAdd);
                EmitAddedTerm(b.Right, row);
                break;

            case BinaryExpr { Op: BinaryOp.Subtract } b:
                Render(b.Left, row, PrecedenceAdd);
                row.Add(SymbolNode.Operator(SymbolKind.Minus));
                Render(b.Right, row, PrecedenceMultiply);
                break;

            case BinaryExpr { Op: BinaryOp.Multiply } b:
            {
                // However the product happens to be nested, it is one chain of factors: without
                // this, 2·(X·cos(X²)) picks up brackets it does not need.
                var factors = new List<Expr>();
                Flatten(b, factors);
                Render(factors[0], row, PrecedenceMultiply);
                for (int i = 1; i < factors.Count; i++) EmitFactor(factors[i], row);
                break;
            }

            case BinaryExpr { Op: BinaryOp.Divide } b:
            {
                var fraction = new FractionNode();
                Render(b.Left, fraction.Numerator, PrecedenceAdd);
                Render(b.Right, fraction.Denominator, PrecedenceAdd);
                row.Add(fraction);
                break;
            }

            case BinaryExpr { Op: BinaryOp.Power } b:
            {
                Render(b.Left, row, PrecedenceAtom);
                var power = new PowerNode();
                Render(b.Right, power.Exponent, PrecedenceAdd);
                row.Add(power);
                break;
            }

            case BinaryExpr b:
                Render(b.Left, row, PrecedenceAtom);
                row.Add(SymbolNode.Operator(b.Op == BinaryOp.Permutation
                    ? SymbolKind.Permutation
                    : SymbolKind.Combination));
                Render(b.Right, row, PrecedenceAtom);
                break;

            case FunctionExpr { Function: FunctionKind.Abs } f:
            {
                var abs = new AbsNode();
                Render(f.Argument, abs.Content, PrecedenceAdd);
                row.Add(abs);
                break;
            }

            case FunctionExpr f:
                // The opening bracket is part of the function symbol; the closing one is not.
                row.Add(SymbolNode.Func(f.Function));
                Render(f.Argument, row, PrecedenceAdd);
                row.Add(SymbolNode.Operator(SymbolKind.CloseParen));
                break;

            case RootExpr r:
            {
                var root = new RootNode(withIndex: r.Index is not null);
                if (r.Index is not null) Render(r.Index, root.Index!, PrecedenceAdd);
                Render(r.Radicand, root.Radicand, PrecedenceAdd);
                row.Add(root);
                break;
            }

            case LogBaseExpr l:
            {
                var log = new LogBaseNode();
                Render(l.Base, log.Base, PrecedenceAdd);
                Render(l.Argument, log.Argument, PrecedenceAdd);
                row.Add(log);
                break;
            }

            case SumExpr s:
            {
                var sum = new SumNode(s.IsProduct);
                Render(s.Lower, sum.Lower, PrecedenceAdd);
                Render(s.Upper, sum.Upper, PrecedenceAdd);
                Render(s.Body, sum.Body, PrecedenceAdd);
                row.Add(sum);
                break;
            }

            case IntegralExpr i:
            {
                var integral = new IntegralNode();
                // An indefinite integral leaves its bound boxes empty, the way it was typed.
                if (i.Lower is not null) Render(i.Lower, integral.Lower, PrecedenceAdd);
                if (i.Upper is not null) Render(i.Upper, integral.Upper, PrecedenceAdd);
                Render(i.Integrand, integral.Integrand, PrecedenceAdd);
                row.Add(integral);
                break;
            }

            case DerivativeExpr d:
            {
                var derivative = new DerivativeNode();
                if (d.Point is not null) Render(d.Point, derivative.Point, PrecedenceAdd);
                Render(d.Body, derivative.Body, PrecedenceAdd);
                row.Add(derivative);
                break;
            }

            default:
                row.Add(SymbolNode.PlainText("?"));
                break;
        }
    }

    private static void Flatten(Expr e, List<Expr> factors)
    {
        if (e is BinaryExpr { Op: BinaryOp.Multiply } m)
        {
            Flatten(m.Left, factors);
            Flatten(m.Right, factors);
        }
        else factors.Add(e);
    }

    /// <summary>A term added to a sum: a negative one is written with "−", not "+ −".</summary>
    private static void EmitAddedTerm(Expr term, MathRow row)
    {
        switch (term)
        {
            case UnaryExpr { Op: UnaryOp.Negate } negated:
                row.Add(SymbolNode.Operator(SymbolKind.Minus));
                Render(negated.Operand, row, PrecedenceMultiply);
                return;
            case NumberExpr { Value.IsNegative: true } n:
                row.Add(SymbolNode.Operator(SymbolKind.Minus));
                EmitNumber(-n.Value, row);
                return;
            default:
                row.Add(SymbolNode.Operator(SymbolKind.Plus));
                Render(term, row, PrecedenceMultiply);
                return;
        }
    }

    /// <summary>
    /// A factor after another: juxtaposition where it reads unambiguously (2X, Xcos(X)), and an
    /// explicit × only where the two would otherwise run together into one number.
    /// </summary>
    private static void EmitFactor(Expr factor, MathRow row)
    {
        var scratch = new MathRow();
        Render(factor, scratch, PrecedencePower);
        if (scratch.Count > 0 && scratch[0] is SymbolNode { Kind: SymbolKind.Digit or SymbolKind.DecimalPoint })
            row.Add(SymbolNode.Operator(SymbolKind.Times));
        while (!scratch.IsEmpty) row.Add(scratch.Detach(0));
    }

    /// <summary>True for a number too long to write out, which is shown as m×10ⁿ instead.</summary>
    private static bool IsWrittenWithExponent(BigRational value)
    {
        if (IntegerMath.DigitCount(value.Numerator) <= NumberFormat.PlainIntegerDigits
            && IntegerMath.DigitCount(value.Denominator) <= NumberFormat.PlainIntegerDigits) return false;
        var row = new MathRow();
        EmitDecimal(value, row);
        return row.Items.Any(node => node is Exp10Node);
    }

    private static void EmitNumber(BigRational value, MathRow row)
    {
        if (value.IsNegative)
        {
            row.Add(SymbolNode.Operator(SymbolKind.Minus));
            value = -value;
        }

        if (value.IsInteger)
        {
            EmitInteger(value, row);
            return;
        }

        // A rational shows as a fraction, the same shape the user would have typed.
        if (IntegerMath.DigitCount(value.Numerator) <= NumberFormat.PlainIntegerDigits
            && IntegerMath.DigitCount(value.Denominator) <= NumberFormat.PlainIntegerDigits)
        {
            var fraction = new FractionNode();
            EmitInteger(value.Numerator, fraction.Numerator);
            EmitInteger(value.Denominator, fraction.Denominator);
            row.Add(fraction);
            return;
        }
        EmitDecimal(value, row);
    }

    private static void EmitInteger(BigRational value, MathRow row)
    {
        if (IntegerMath.DigitCount(value.Numerator) > NumberFormat.PlainIntegerDigits)
        {
            EmitDecimal(value, row);
            return;
        }
        foreach (char c in value.Numerator.ToString()) row.Add(SymbolNode.Digit(c));
    }

    private static void EmitInteger(System.Numerics.BigInteger value, MathRow row)
    {
        foreach (char c in value.ToString()) row.Add(SymbolNode.Digit(c));
    }

    /// <summary>Too long to write out: fall back to the decimal form results already use.</summary>
    private static void EmitDecimal(BigRational value, MathRow row)
    {
        var decimalRow = ValueFormatter.DecimalRow(Value.FromRational(value));
        while (!decimalRow.IsEmpty) row.Add(decimalRow.Detach(0));
    }
}
