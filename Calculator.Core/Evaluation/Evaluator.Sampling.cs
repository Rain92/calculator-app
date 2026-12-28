using Calculator.Core.Editing;
using Calculator.Core.Numerics;

namespace Calculator.Core.Evaluation;

/// <summary>
/// The integrand of a numeric integral (or the late terms of a very long sum) in double arithmetic. A quadrature takes thousands
/// of samples and adds them up as doubles anyway, so the 34 digits of a <see cref="Value"/> would make
/// it 20 times slower and no better.
/// </summary>
public sealed partial class Evaluator
{
    /// <summary>
    /// The value of a prepared body (see <see cref="Prepare"/>) at X = x. Where doubles have no answer —
    /// X² above 10³⁰⁸, 0/0, a function outside its domain — the regular evaluation decides whether
    /// there is one, and reports it if there is not.
    /// </summary>
    private double Sample(Expr body, double x)
    {
        double value = Approximate(body, x);
        return double.IsFinite(value) ? value : EvaluateAt(body, x);
    }

    private double EvaluateAt(Expr e, double x)
    {
        _variable = Value.FromReal((Real)x);
        return Evaluate(e).ToDouble();
    }

    /// <summary>
    /// The value in double arithmetic, or something that is not finite. An operand that is not finite
    /// makes the result NaN: 1/(1/X) at 0 is undefined, not 0.
    /// </summary>
    private double Approximate(Expr e, double x)
    {
        switch (e)
        {
            case VariableExpr: return x;
            case KnownExpr k: return k.Approximation;
            case UnaryExpr { Op: UnaryOp.Negate } n: return -Approximate(n.Operand, x);

            case BinaryExpr { Op: not (BinaryOp.Permutation or BinaryOp.Combination) } b:
            {
                double left = Approximate(b.Left, x), right = Approximate(b.Right, x);
                if (!double.IsFinite(left) || !double.IsFinite(right)) return double.NaN;
                return b.Op switch
                {
                    BinaryOp.Add => left + right,
                    BinaryOp.Subtract => left - right,
                    BinaryOp.Multiply => left * right,
                    BinaryOp.Divide => left / right,
                    _ => Power(left, right, (b.Right as KnownExpr)?.Value),
                };
            }

            case FunctionExpr f:
            {
                double argument = Approximate(f.Argument, x);
                return double.IsFinite(argument) ? Function(f.Function, argument) : double.NaN;
            }

            case RootExpr { Index: null } r:
                return Math.Sqrt(Approximate(r.Radicand, x));

            case RootExpr { Index: KnownExpr index } r when index.Value.TryGetInteger(out var n) && n >= 1 && n <= 512:
            {
                double radicand = Approximate(r.Radicand, x);
                if (!double.IsFinite(radicand)) return double.NaN;
                double root = n == 3 ? Math.Cbrt(Math.Abs(radicand)) : Math.Pow(Math.Abs(radicand), 1 / (double)n);
                return radicand >= 0 ? root : n.IsEven ? double.NaN : -root;
            }

            case LogBaseExpr l:
                return Math.Log(Approximate(l.Argument, x)) / Math.Log(Approximate(l.Base, x));   // base 1: ±∞

            default:
                return EvaluateAt(e, x);   // counts, and loops inside the loop
        }
    }

    private static double Power(double @base, double exponent, Value? known)
    {
        // a^(p/q) with an odd q is real for a negative a, which Math.Pow does not know.
        if (@base < 0 && known?.Exact?.AsRational is { IsInteger: false } r && !r.Denominator.IsEven)
            return r.Numerator.IsEven ? Math.Pow(-@base, exponent) : -Math.Pow(-@base, exponent);
        return Math.Pow(@base, exponent);
    }

    private double Function(FunctionKind fn, double x) => fn switch
    {
        FunctionKind.Sin => UseRadians ? Math.Sin(x) : SineOfDegrees(x, 0),
        FunctionKind.Cos => UseRadians ? Math.Cos(x) : SineOfDegrees(x, 1),
        FunctionKind.Tan => UseRadians ? Math.Tan(x) : SineOfDegrees(x, 0) / SineOfDegrees(x, 1),
        FunctionKind.Asin => FromRadians(Math.Asin(x)),
        FunctionKind.Acos => FromRadians(Math.Acos(x)),
        FunctionKind.Atan => FromRadians(Math.Atan(x)),
        FunctionKind.Sinh => Math.Sinh(x),
        FunctionKind.Cosh => Math.Cosh(x),
        FunctionKind.Tanh => Math.Tanh(x),
        FunctionKind.Asinh => Math.Asinh(x),
        FunctionKind.Acosh => Math.Acosh(x),
        FunctionKind.Atanh => Math.Atanh(x),
        FunctionKind.Log10 => Math.Log10(x),
        FunctionKind.Ln => Math.Log(x),
        FunctionKind.Exp => Math.Exp(x),
        FunctionKind.Abs => Math.Abs(x),
        _ => double.NaN,
    };

    private double FromRadians(double angle) => UseRadians ? angle : angle * 180 / Math.PI;

    /// <summary>sin of an angle in degrees plus a number of quarter turns, reduced before it is converted.</summary>
    private static double SineOfDegrees(double degrees, int quarterTurns)
    {
        double withinTurn = Math.IEEERemainder(degrees, 360);   // exact, unlike a division
        double turns = Math.Round(withinTurn / 90);
        double rest = (withinTurn - 90 * turns) * (Math.PI / 180);
        return (((int)turns + quarterTurns + 4) % 4) switch
        {
            0 => Math.Sin(rest),
            1 => Math.Cos(rest),
            2 => -Math.Sin(rest),
            _ => -Math.Cos(rest),
        };
    }
}
