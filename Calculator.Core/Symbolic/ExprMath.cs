using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;

namespace Calculator.Core.Symbolic;

/// <summary>
/// Constructors and predicates shared by the symbolic passes. <see cref="Expr"/> is a record
/// tree, so structural equality and hashing come for free — which is what lets the simplifier
/// collect like terms with a plain dictionary.
/// </summary>
internal static class ExprMath
{
    public static readonly Expr Zero = new NumberExpr(BigRational.Zero);
    public static readonly Expr One = new NumberExpr(BigRational.One);

    public static Expr Num(BigRational r) => new NumberExpr(r);
    public static Expr Num(int n) => new NumberExpr(new BigRational(n));

    public static Expr Add(Expr a, Expr b) => new BinaryExpr(BinaryOp.Add, a, b);
    public static Expr Sub(Expr a, Expr b) => new BinaryExpr(BinaryOp.Subtract, a, b);
    public static Expr Mul(Expr a, Expr b) => new BinaryExpr(BinaryOp.Multiply, a, b);
    public static Expr Div(Expr a, Expr b) => new BinaryExpr(BinaryOp.Divide, a, b);
    public static Expr Pow(Expr a, Expr b) => new BinaryExpr(BinaryOp.Power, a, b);
    public static Expr Neg(Expr a) => new UnaryExpr(UnaryOp.Negate, a);
    public static Expr Fn(FunctionKind f, Expr a) => new FunctionExpr(f, a);
    public static Expr Sqrt(Expr a) => new RootExpr(null, a);

    /// <summary>π/180: the chain-rule factor the trig functions pick up in degree mode.</summary>
    public static Expr DegreeFactor => Div(new ConstantExpr(ConstantKind.Pi), Num(180));

    public static bool IsNumber(Expr e, out BigRational value)
    {
        if (e is NumberExpr n) { value = n.Value; return true; }
        value = BigRational.Zero;
        return false;
    }

    public static bool IsZero(Expr e) => e is NumberExpr { Value.IsZero: true };
    public static bool IsOne(Expr e) => e is NumberExpr { Value.IsOne: true };

    /// <summary>
    /// True when X occurs *free*. Σ, Π and ∫ bind X in their body, so only their bounds count,
    /// and a definite derivative binds it in its body but not in its point — which is exactly
    /// what makes "sum(1,5,X)" a constant the simplifier may fold to 15.
    /// </summary>
    public static bool ContainsVariable(Expr e) => e switch
    {
        VariableExpr => true,
        NumberExpr or ConstantExpr => false,
        UnaryExpr u => ContainsVariable(u.Operand),
        BinaryExpr b => ContainsVariable(b.Left) || ContainsVariable(b.Right),
        FunctionExpr f => ContainsVariable(f.Argument),
        RootExpr r => (r.Index is not null && ContainsVariable(r.Index)) || ContainsVariable(r.Radicand),
        LogBaseExpr l => ContainsVariable(l.Base) || ContainsVariable(l.Argument),
        SumExpr s => ContainsVariable(s.Lower) || ContainsVariable(s.Upper),
        IntegralExpr i => ContainsVariable(i.Lower) || ContainsVariable(i.Upper),
        DerivativeExpr d => d.Point is not null && ContainsVariable(d.Point),
        _ => false,
    };

    /// <summary>
    /// A canonical string for one expression, used only to order the factors of a product so the
    /// output is stable ("2Xcos(X)", never "2cos(X)X" on one run and the reverse on the next).
    /// </summary>
    public static string Key(Expr e)
    {
        var sb = new System.Text.StringBuilder();
        AppendKey(e, sb);
        return sb.ToString();
    }

    private static void AppendKey(Expr e, System.Text.StringBuilder sb)
    {
        switch (e)
        {
            case NumberExpr n: sb.Append('#').Append(n.Value); break;
            case ConstantExpr c: sb.Append('$').Append(c.Kind); break;
            case VariableExpr: sb.Append('X'); break;
            case UnaryExpr u: sb.Append('u').Append(u.Op).Append('('); AppendKey(u.Operand, sb); sb.Append(')'); break;
            case BinaryExpr b:
                sb.Append('b').Append(b.Op).Append('(');
                AppendKey(b.Left, sb); sb.Append(',');
                AppendKey(b.Right, sb); sb.Append(')');
                break;
            case FunctionExpr f: sb.Append('f').Append(f.Function).Append('('); AppendKey(f.Argument, sb); sb.Append(')'); break;
            case RootExpr r:
                sb.Append("r(");
                if (r.Index is not null) AppendKey(r.Index, sb);
                sb.Append(','); AppendKey(r.Radicand, sb); sb.Append(')');
                break;
            case LogBaseExpr l:
                sb.Append("l("); AppendKey(l.Base, sb); sb.Append(','); AppendKey(l.Argument, sb); sb.Append(')');
                break;
            default: sb.Append('?').Append(e.GetType().Name); break;
        }
    }

    /// <summary>
    /// Sort rank for a product's factors, so constants lead and functions trail: 2πXcos(X).
    /// A power ranks by its base, keeping X and X² adjacent.
    /// </summary>
    public static int Rank(Expr e) => e switch
    {
        NumberExpr => 0,
        ConstantExpr => 1,
        VariableExpr => 2,
        BinaryExpr { Op: BinaryOp.Power } p => Rank(p.Left),
        _ => 3,
    };
}
