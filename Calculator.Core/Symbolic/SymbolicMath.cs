using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;

namespace Calculator.Core.Symbolic;

/// <summary>
/// Symbolic evaluation: d/dX with its point box left empty differentiates instead of sampling,
/// and ∫ with both bound boxes left empty antidifferentiates instead of quadrature. Either way
/// the answer is an expression in X rather than a number.
/// </summary>
public static class SymbolicMath
{
    /// <summary>True when the expression asks for a derivative with no point, or an integral with no bounds.</summary>
    public static bool IsIndefinite(Expr e) => e switch
    {
        DerivativeExpr d => d.Point is null || IsIndefinite(d.Point) || IsIndefinite(d.Body),
        IntegralExpr i => i.Lower is null || i.Upper is null
                          || IsIndefinite(i.Lower) || IsIndefinite(i.Upper) || IsIndefinite(i.Integrand),
        UnaryExpr u => IsIndefinite(u.Operand),
        BinaryExpr b => IsIndefinite(b.Left) || IsIndefinite(b.Right),
        FunctionExpr f => IsIndefinite(f.Argument),
        RootExpr r => (r.Index is not null && IsIndefinite(r.Index)) || IsIndefinite(r.Radicand),
        LogBaseExpr l => IsIndefinite(l.Base) || IsIndefinite(l.Argument),
        SumExpr s => IsIndefinite(s.Lower) || IsIndefinite(s.Upper) || IsIndefinite(s.Body),
        _ => false,
    };

    /// <summary>
    /// Replaces every indefinite derivative and integral with its result and simplifies the whole
    /// tree. The answer is a number when nothing depending on X survived, and an expression
    /// otherwise.
    /// </summary>
    public static Expr Resolve(Expr e, bool useRadians, Value answer)
    {
        var simplifier = new Simplifier(useRadians, answer);
        var differentiator = new Differentiator(useRadians);
        var integrator = new Integrator(simplifier, differentiator, useRadians);
        return simplifier.Simplify(Expand(e, simplifier, differentiator, integrator));
    }

    /// <summary>
    /// True for a constant that is written with nothing but numbers, π, ℯ and elementary functions,
    /// such as ln(2)+1/2. A Σ, a definite ∫ or d/dX, or Ans is not an answer but still a question.
    /// </summary>
    public static bool IsClosedForm(Expr e) => e switch
    {
        NumberExpr => true,
        ConstantExpr c => c.Kind != ConstantKind.Ans,
        VariableExpr or SumExpr or IntegralExpr or DerivativeExpr => false,
        _ => ExprMath.Children(e).All(IsClosedForm),
    };

    /// <summary>Convenience for the UI: resolve an editor row straight into a result row.</summary>
    public static MathRow ResolveToRow(MathRow row, bool useRadians, Value answer)
        => ExprRenderer.ToRow(Resolve(RowParser.Parse(row), useRadians, answer));

    private static Expr Expand(Expr e, Simplifier simplifier, Differentiator differentiator, Integrator integrator)
    {
        Expr Recurse(Expr child) => Expand(child, simplifier, differentiator, integrator);

        return e switch
        {
            // Simplify the body before differentiating: the rules stay small, and a nested d/dx
            // has already been expanded by the time the outer one reaches it.
            DerivativeExpr { Point: null } d => differentiator.Differentiate(simplifier.Simplify(Recurse(d.Body))),
            DerivativeExpr d => new DerivativeExpr(Recurse(d.Point!), Recurse(d.Body)),

            // Unlike differentiation this can genuinely fail — most elementary functions have no
            // elementary antiderivative — and saying so is better than answering something wrong.
            IntegralExpr { Lower: null } i => integrator.Integrate(simplifier.Simplify(Recurse(i.Integrand)))
                ?? throw new MathErrorException("No elementary antiderivative"),
            IntegralExpr i => new IntegralExpr(Recurse(i.Lower!), Recurse(i.Upper!), Recurse(i.Integrand)),

            UnaryExpr u => new UnaryExpr(u.Op, Recurse(u.Operand)),
            BinaryExpr b => new BinaryExpr(b.Op, Recurse(b.Left), Recurse(b.Right)),
            FunctionExpr f => new FunctionExpr(f.Function, Recurse(f.Argument)),
            RootExpr r => new RootExpr(r.Index is null ? null : Recurse(r.Index), Recurse(r.Radicand)),
            LogBaseExpr l => new LogBaseExpr(Recurse(l.Base), Recurse(l.Argument)),
            SumExpr s => new SumExpr(s.IsProduct, Recurse(s.Lower), Recurse(s.Upper), Recurse(s.Body)),
            _ => e,
        };
    }
}
