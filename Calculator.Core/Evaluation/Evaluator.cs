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
            ? Value.Sqrt(AffordableRadicand(Evaluate(r.Radicand)))
            : Value.NthRoot(Evaluate(r.Index), AffordableRadicand(Evaluate(r.Radicand))),
        LogBaseExpr l => Value.LogBase(Evaluate(l.Base), Evaluate(l.Argument)),
        VariableExpr => _variable ?? throw new MathErrorException("X is only defined inside an integral"),
        IntegralExpr i => Integrate(i),
        SumExpr s => Sum(s),
        DerivativeExpr d => Differentiate(d),
        _ => throw new ArgumentOutOfRangeException(nameof(expr)),
    };

    // Beyond this many terms a sum switches to double arithmetic (exact rationals would grow huge
    // denominators).
    private const int ExactSumTerms = 2000;

    // Every loop in one evaluation draws on this single budget, which is what keeps live preview
    // responsive: a per-Σ limit let nested Σ multiply their allowances to 4×10¹⁰ iterations, and
    // Preview() runs synchronously on the UI thread on every keypress with no way to abort.
    private const int MaxWorkUnits = 200_000;

    private int _work = MaxWorkUnits;

    private void ChargeWork()
    {
        if (--_work < 0) throw new WorkLimitException();
    }

    // An exact root has to factor its radicand, which costs far more than the one unit a loop
    // iteration is charged: ΣΣ√(X+10¹²) stayed inside MaxWorkUnits and still ran for 12 seconds.
    // Roots therefore draw on a budget of their own, and once it is spent they are taken in double
    // arithmetic — the same step down from exact every other operation makes when it has to.
    private const int MaxExactRootWork = 10_000;

    private int _exactRootWork = MaxExactRootWork;

    private Value AffordableRadicand(Value radicand)
    {
        if (radicand.Exact?.AsRational is not { } r) return radicand;
        long bits = r.Numerator.GetBitLength() + r.Denominator.GetBitLength();
        if (bits <= 27) return radicand;             // below 10⁴ squared: a few divisions
        int cost = bits <= 64 ? 1 : 8 + (int)(bits / 32);   // big-integer divisions, by length
        if (_exactRootWork >= cost)
        {
            _exactRootWork -= cost;
            return radicand;
        }
        double approximation = radicand.ToDouble();
        if (double.IsFinite(approximation) && approximation != 0) return Value.FromDouble(approximation);
        for (; cost > 0; cost--) ChargeWork();       // out of a double's range: exact or nothing
        return radicand;
    }

    private Value Sum(SumExpr sum)
    {
        if (!Evaluate(sum.Lower).TryGetInteger(out var from) || !Evaluate(sum.Upper).TryGetInteger(out var to))
            throw new MathErrorException("Σ bounds must be integers");
        var terms = to - from + 1;
        if (terms > _work) throw new WorkLimitException();

        bool exact = terms <= ExactSumTerms;
        var saved = _variable;
        try
        {
            var acc = sum.IsProduct ? Value.One : Value.Zero;
            for (var k = from; k <= to; k++)
            {
                ChargeWork();
                _variable = exact ? Value.FromRational(new BigRational(k)) : Value.FromDouble((double)k);
                var term = Evaluate(sum.Body);
                acc = sum.IsProduct ? acc * term : acc + term;
            }
            return acc;
        }
        finally
        {
            _variable = saved;
        }
    }

    private Value Differentiate(DerivativeExpr derivative)
    {
        // No point to sample at: this one is for the symbolic pass, and the live preview shows
        // nothing for it — a half-typed point box must not flash a derivative on every keystroke.
        if (derivative.Point is null) throw new IncompleteExpressionException("d/dx has no point");
        double point = Evaluate(derivative.Point).ToDouble();
        var saved = _variable;
        try
        {
            double result = NumericDifferentiation.Derivative(x =>
            {
                ChargeWork();
                _variable = Value.FromDouble(x);
                return Evaluate(derivative.Body).ToDouble();
            }, point);
            return Value.FromDouble(result);
        }
        finally
        {
            _variable = saved;
        }
    }

    private Value Integrate(IntegralExpr integral)
    {
        // No bounds: this one is for the symbolic pass. Preview shows nothing for it, so a
        // half-typed bound box cannot flash an antiderivative on every keystroke.
        if (integral.Lower is null || integral.Upper is null)
            throw new IncompleteExpressionException("∫ has no bounds");
        double lower = Evaluate(integral.Lower).ToDouble();
        double upper = Evaluate(integral.Upper).ToDouble();
        var saved = _variable;
        try
        {
            double result = NumericIntegration.Integrate(x =>
            {
                ChargeWork();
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
            // A fractional exponent is a root, and costs what a root costs.
            BinaryOp.Power => Value.Power(right.Exact?.AsRational is { IsInteger: false } ? AffordableRadicand(left) : left, right),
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
