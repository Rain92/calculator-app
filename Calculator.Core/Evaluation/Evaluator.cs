using Calculator.Core.Editing;
using Calculator.Core.Numerics;

namespace Calculator.Core.Evaluation;

/// <summary>Turns an <see cref="Expr"/> into a <see cref="Value"/>, exact where possible.</summary>
public sealed class Evaluator
{
    public Evaluator(bool useRadians, Value? answer = null)
    {
        UseRadians = useRadians;
        Answer = answer ?? Value.Zero;
    }

    public bool UseRadians { get; }
    public Value Answer { get; }

    /// <summary>Current value of X; set only while an integrand is being sampled.</summary>
    private Value? _variable;

    /// <summary>Convenience: parse and evaluate an editor row in one step.</summary>
    public Value Evaluate(MathRow row) => Evaluate(RowParser.Parse(row));

    public Value Evaluate(Expr expr) => expr switch
    {
        NumberExpr n => Value.FromRational(n.Value),
        ConstantExpr c => c.Kind switch
        {
            ConstantKind.Pi => Value.Pi,
            ConstantKind.E => Value.E,
            ConstantKind.Ans => Answer,
            _ => throw new ArgumentOutOfRangeException(nameof(expr)),
        },
        UnaryExpr u => u.Op switch
        {
            UnaryOp.Negate => -Evaluate(u.Operand),
            UnaryOp.Factorial => Value.Factorial(Evaluate(u.Operand)),
            _ => throw new ArgumentOutOfRangeException(nameof(expr)),
        },
        BinaryExpr b => EvaluateBinary(b),
        FunctionExpr f => EvaluateFunction(f.Function, Evaluate(f.Argument)),
        RootExpr r => r.Index is null
            ? Value.Sqrt(Evaluate(r.Radicand))
            : Value.NthRoot(Evaluate(r.Index), Evaluate(r.Radicand)),
        LogBaseExpr l => Value.LogBase(Evaluate(l.Base), Evaluate(l.Argument)),
        VariableExpr => _variable ?? throw new MathErrorException("X is only defined inside an integral"),
        IntegralExpr i => Integrate(i),
        _ => throw new ArgumentOutOfRangeException(nameof(expr)),
    };

    private Value Integrate(IntegralExpr integral)
    {
        double lower = Evaluate(integral.Lower).ToDouble();
        double upper = Evaluate(integral.Upper).ToDouble();
        var saved = _variable;
        try
        {
            double result = NumericIntegration.Integrate(x =>
            {
                _variable = Value.FromDouble(x);
                return Evaluate(integral.Integrand).ToDouble();
            }, lower, upper);
            return Value.FromDouble(result);
        }
        finally
        {
            _variable = saved;
        }
    }

    private Value EvaluateBinary(BinaryExpr b)
    {
        var left = Evaluate(b.Left);
        var right = Evaluate(b.Right);
        return b.Op switch
        {
            BinaryOp.Add => left + right,
            BinaryOp.Subtract => left - right,
            BinaryOp.Multiply => left * right,
            BinaryOp.Divide => left / right,
            BinaryOp.Modulo => Value.Modulo(left, right),
            BinaryOp.Power => Value.Power(left, right),
            BinaryOp.Permutation => Value.Permutation(left, right),
            BinaryOp.Combination => Value.Combination(left, right),
            _ => throw new ArgumentOutOfRangeException(nameof(b)),
        };
    }

    private Value EvaluateFunction(FunctionKind fn, Value x) => fn switch
    {
        FunctionKind.Sin => Value.Sin(x, UseRadians),
        FunctionKind.Cos => Value.Cos(x, UseRadians),
        FunctionKind.Tan => Value.Tan(x, UseRadians),
        FunctionKind.Asin => Value.Asin(x, UseRadians),
        FunctionKind.Acos => Value.Acos(x, UseRadians),
        FunctionKind.Atan => Value.Atan(x, UseRadians),
        FunctionKind.Sinh => Value.Sinh(x),
        FunctionKind.Cosh => Value.Cosh(x),
        FunctionKind.Tanh => Value.Tanh(x),
        FunctionKind.Asinh => Value.Asinh(x),
        FunctionKind.Acosh => Value.Acosh(x),
        FunctionKind.Atanh => Value.Atanh(x),
        FunctionKind.Log10 => Value.Log10(x),
        FunctionKind.Ln => Value.Ln(x),
        FunctionKind.Exp => Value.Exp(x),
        FunctionKind.Abs => Value.Abs(x),
        _ => throw new ArgumentOutOfRangeException(nameof(fn)),
    };
}
