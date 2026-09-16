using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using static Calculator.Core.Symbolic.ExprMath;

namespace Calculator.Core.Symbolic;

/// <summary>
/// d/dX of an expression, as an expression. Unlike integration this is total and mechanical —
/// every elementary function has an elementary derivative — so the only failures are the
/// constructs that have no derivative at all (x!, nPr, Σ, ∫).
/// </summary>
internal sealed class Differentiator
{
    private readonly bool _useRadians;

    public Differentiator(bool useRadians) => _useRadians = useRadians;

    public Expr Differentiate(Expr e)
    {
        // Anything without a free X is a constant, which covers numbers, π, ℯ, Ans, and whole
        // subtrees such as sum(1,5,3) in one rule.
        if (!ContainsVariable(e)) return Zero;

        switch (e)
        {
            case VariableExpr:
                return One;

            case UnaryExpr { Op: UnaryOp.Negate } u:
                return Neg(Differentiate(u.Operand));

            case UnaryExpr { Op: UnaryOp.Factorial }:
                throw new MathErrorException("x! has no derivative");

            case BinaryExpr b:
                return DifferentiateBinary(b);

            case FunctionExpr f:
                return Mul(OuterDerivative(f.Function, f.Argument), Differentiate(f.Argument));

            case RootExpr r:
            {
                var index = r.Index ?? Num(2);
                if (ContainsVariable(index)) throw new MathErrorException("A root index may not contain X");
                return Differentiate(Pow(r.Radicand, Div(One, index)));
            }

            case LogBaseExpr l:
                // log_b(a) = ln a / ln b, and the quotient rule covers a variable base too.
                return Differentiate(Div(Fn(FunctionKind.Ln, l.Argument), Fn(FunctionKind.Ln, l.Base)));

            case SumExpr s:
                throw new MathErrorException(s.IsProduct ? "Π has no derivative" : "Σ has no derivative");

            case IntegralExpr:
                throw new MathErrorException("∫ has no derivative");

            case DerivativeExpr:
                throw new MathErrorException("d/dx has no derivative");

            default:
                throw new MathErrorException("This cannot be differentiated");
        }
    }

    private Expr DifferentiateBinary(BinaryExpr b) => b.Op switch
    {
        BinaryOp.Add => Add(Differentiate(b.Left), Differentiate(b.Right)),
        BinaryOp.Subtract => Sub(Differentiate(b.Left), Differentiate(b.Right)),
        BinaryOp.Multiply => Add(Mul(Differentiate(b.Left), b.Right), Mul(b.Left, Differentiate(b.Right))),
        BinaryOp.Divide => Div(
            Sub(Mul(Differentiate(b.Left), b.Right), Mul(b.Left, Differentiate(b.Right))),
            Pow(b.Right, Num(2))),
        BinaryOp.Power => DifferentiatePower(b.Left, b.Right),
        BinaryOp.Permutation => throw new MathErrorException("nPr has no derivative"),
        BinaryOp.Combination => throw new MathErrorException("nCr has no derivative"),
        _ => throw new MathErrorException("This cannot be differentiated"),
    };

    private Expr DifferentiatePower(Expr f, Expr g)
    {
        bool baseHasX = ContainsVariable(f);
        bool exponentHasX = ContainsVariable(g);

        // The plain power rule: n·fⁿ⁻¹·f'.
        if (!exponentHasX) return Mul(Mul(g, Pow(f, Sub(g, One))), Differentiate(f));

        // A constant base: f^g·ln(f)·g'.
        if (!baseHasX) return Mul(Mul(Pow(f, g), Fn(FunctionKind.Ln, f)), Differentiate(g));

        // X in both places (X^X) needs logarithmic differentiation — the power rule is wrong here.
        return Mul(Pow(f, g), Add(
            Mul(Differentiate(g), Fn(FunctionKind.Ln, f)),
            Div(Mul(g, Differentiate(f)), f)));
    }

    /// <summary>
    /// In degree mode sin(x) means sin(x·π/180), so every trig derivative picks up π/180 — and the
    /// inverse functions, which answer in degrees, pick up 180/π instead. The hyperbolic family
    /// ignores the angle unit, exactly as it does when evaluated.
    /// </summary>
    private Expr Angle(Expr e) => _useRadians ? e : Mul(e, DegreeFactor);

    private Expr InverseAngle(Expr e) => _useRadians ? e : Div(e, DegreeFactor);

    /// <summary>The outer factor of the chain rule: f'(u), still to be multiplied by u'.</summary>
    private Expr OuterDerivative(FunctionKind function, Expr u) => function switch
    {
        FunctionKind.Sin => Angle(Fn(FunctionKind.Cos, u)),
        FunctionKind.Cos => Neg(Angle(Fn(FunctionKind.Sin, u))),
        FunctionKind.Tan => Angle(Div(One, Pow(Fn(FunctionKind.Cos, u), Num(2)))),

        FunctionKind.Asin => InverseAngle(Div(One, Sqrt(Sub(One, Pow(u, Num(2)))))),
        FunctionKind.Acos => InverseAngle(Neg(Div(One, Sqrt(Sub(One, Pow(u, Num(2))))))),
        FunctionKind.Atan => InverseAngle(Div(One, Add(One, Pow(u, Num(2))))),

        FunctionKind.Sinh => Fn(FunctionKind.Cosh, u),
        FunctionKind.Cosh => Fn(FunctionKind.Sinh, u),
        FunctionKind.Tanh => Div(One, Pow(Fn(FunctionKind.Cosh, u), Num(2))),
        FunctionKind.Asinh => Div(One, Sqrt(Add(Pow(u, Num(2)), One))),
        FunctionKind.Acosh => Div(One, Sqrt(Sub(Pow(u, Num(2)), One))),
        FunctionKind.Atanh => Div(One, Sub(One, Pow(u, Num(2)))),

        FunctionKind.Ln => Div(One, u),
        FunctionKind.Log10 => Div(One, Mul(u, Fn(FunctionKind.Ln, Num(10)))),
        FunctionKind.Exp => Fn(FunctionKind.Exp, u),

        // |u|' = u/|u| away from zero, which is how the sign function is spelled without one.
        FunctionKind.Abs => Div(u, Fn(FunctionKind.Abs, u)),

        _ => throw new MathErrorException("This function cannot be differentiated"),
    };
}
