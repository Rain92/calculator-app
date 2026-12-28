using System.Diagnostics;
using System.Numerics;
using Calculator.Core.Editing;
using Calculator.Core.Numerics;
using Calculator.Core.Symbolic;

namespace Calculator.Core.Evaluation;

/// <summary>Turns an <see cref="Expr"/> into a <see cref="Value"/>, exact where possible.</summary>
public sealed partial class Evaluator
{
    /// <param name="timeLimit">
    /// How long the evaluation may take before it is abandoned with a <see cref="WorkLimitException"/>;
    /// null for as long as the work budgets allow. Only loops are timed: nothing else takes long.
    /// </param>
    public Evaluator(bool useRadians, Value? answer = null, TimeSpan? timeLimit = null)
    {
        UseRadians = useRadians;
        Answer = answer ?? Value.Zero;
        _deadline = timeLimit is { } limit
            ? Stopwatch.GetTimestamp() + (long)(limit.TotalSeconds * Stopwatch.Frequency)
            : long.MaxValue;
    }

    public bool UseRadians { get; }
    public Value Answer { get; }

    /// <summary>True when the evaluation was abandoned because its time was up.</summary>
    public bool TimedOut { get; private set; }

    private readonly long _deadline;

    /// <summary>Current value of X; set only while an integrand is being sampled.</summary>
    private Value? _variable;

    /// <summary>Convenience: parse and evaluate an editor row in one step.</summary>
    public Value Evaluate(MathRow row) => Evaluate(RowParser.Parse(row));

    public Value Evaluate(Expr expr) => expr switch
    {
        KnownExpr k => k.Value,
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

    // Beyond this many terms a sum switches to decimal arithmetic (exact rationals would grow huge
    // denominators).
    private const int ExactSumTerms = 2000;

    // Every loop in one evaluation draws on this single budget, which is what keeps live preview
    // responsive: a per-Σ limit let nested Σ multiply their allowances to 4×10¹⁰ iterations, and
    // Preview() runs synchronously on the UI thread on every keypress with no way to abort.
    private const int MaxWorkUnits = 200_000;

    private int _work = MaxWorkUnits;

    private void ChargeWork(int units = 1)
    {
        _work -= units;
        if (_work < 0) throw new WorkLimitException();
        if (_deadline == long.MaxValue || Stopwatch.GetTimestamp() < _deadline) return;
        TimedOut = true;
        throw new WorkLimitException("Out of time");
    }

    // ----- the price of exactness -----

    // The work budget counts iterations, and an iteration can cost anything: adding two fractions
    // with 3000-bit denominators takes 50 times as long as adding 1/2 and 1/3. So exact operations
    // draw on a budget in units of roughly a microsecond, and once it is spent the evaluation goes
    // on in decimal arithmetic, where every operation costs the same fraction of that.
    private const int MaxExactWork = 400_000;

    private int _exactWork = MaxExactWork;

    /// <summary>
    /// Makes sure an operation on these operands can be afforded: pays for it while the budget
    /// lasts, and otherwise turns the operands into decimals.
    /// </summary>
    private void Afford(ref Value a, ref Value b, int cost)
    {
        if (cost == 0) return;
        if (_exactWork >= cost)
        {
            _exactWork -= cost;
            return;
        }
        a = a.Approximate();
        b = b.Approximate();
    }

    /// <summary>What an exact sum, product or quotient costs; nothing when one operand is a decimal already.</summary>
    private static int ArithmeticCost(Value a, Value b)
    {
        if (a.Exact is not { } x || b.Exact is not { } y) return 0;
        if (x.AsRational is { } p && y.AsRational is { } q) return 1 + (int)((Bits(p) + Bits(q)) / 512);
        return 1 + x.Terms.Count * y.Terms.Count;
    }

    private static int PowerCost(Value @base, Value exponent)
    {
        if (@base.Exact is not { } x || exponent.Exact is null) return 0;
        if (x.AsRational is null) return 4 * x.Terms.Count * x.Terms.Count;
        double resultBits = Math.Min(Exact.MaxRationalBits, Bits(x.AsRational.Value) * Math.Abs(exponent.ToDouble()));
        return 1 + (int)(resultBits / 512);
    }

    // Decimals in turn take some 0.7 µs per operation, 50 times as long as doubles. That is nothing for a
    // calculation, but not for 200,000 terms of a long formula: past this many operations in Σ and Π
    // the remaining terms are worked out in doubles.
    private const int MaxDecimalWork = 1_000_000;

    private int _decimalWork = MaxDecimalWork;

    /// <summary>The number of operations it takes to evaluate a prepared body once.</summary>
    private static int Operations(Expr body)
        => body is KnownExpr or IntegralExpr or SumExpr or DerivativeExpr ? 1 : 1 + ExprMath.Children(body).Sum(Operations);

    private static long Bits(BigRational r) => BigInteger.Abs(r.Numerator).GetBitLength() + r.Denominator.GetBitLength();

    private Value Arrangements(Value n, Value r, bool ordered)
    {
        double count = Math.Min(r.ToDouble(), ordered ? double.MaxValue : n.ToDouble() - r.ToDouble());
        int cost = 1 + (int)Math.Clamp(count / 8, 0, 1000);
        if (_exactWork >= cost) _exactWork -= cost;
        else if (Value.ApproximateArrangements(n, r, ordered) is { } approximation) return approximation;
        else ChargeWork(cost);
        return ordered ? Value.Permutation(n, r) : Value.Combination(n, r);
    }

    // ----- loops -----

    /// <summary>A part of a loop body whose value is the same in every iteration.</summary>
    private sealed record KnownExpr(Value Value) : Expr
    {
        public double Approximation { get; } = Value.ToDouble();
    }

    /// <summary>
    /// Evaluates everything in a loop body that does not depend on X, once, before the loop starts.
    /// Otherwise the (1+0.05/12)³⁶⁰ in an integrand is raised to its power again at every sample,
    /// and ΣΣ runs its inner sum as often as the outer one has terms. A part that is undefined
    /// stays as it is and is reported when, and if, it is reached.
    /// </summary>
    private Expr Prepare(Expr body)
    {
        if (body is KnownExpr or VariableExpr) return body;
        if (!ExprMath.ContainsVariable(body))
        {
            try
            {
                return new KnownExpr(Evaluate(body));
            }
            catch (CalculatorException e) when (e is not WorkLimitException)
            {
                return body;
            }
        }
        return body switch
        {
            UnaryExpr u => new UnaryExpr(u.Op, Prepare(u.Operand)),
            BinaryExpr b => new BinaryExpr(b.Op, Prepare(b.Left), Prepare(b.Right)),
            FunctionExpr f => new FunctionExpr(f.Function, Prepare(f.Argument)),
            RootExpr r => new RootExpr(r.Index is null ? null : Prepare(r.Index), Prepare(r.Radicand)),
            LogBaseExpr l => new LogBaseExpr(Prepare(l.Base), Prepare(l.Argument)),
            _ => body,   // a loop inside the loop binds its own X and prepares its own body
        };
    }

    // An exact root has to factor its radicand, which costs far more than the one unit a loop
    // iteration is charged: ΣΣ√(X+10¹²) stayed inside MaxWorkUnits and still ran for 12 seconds.
    // Roots therefore draw on a budget of their own, and once it is spent they are taken in decimal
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
        return radicand.Approximate();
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
            var body = terms.Sign > 0 ? Prepare(sum.Body) : sum.Body;
            bool outOfRange = false;
            int operations = Operations(body);
            for (var k = from; k <= to; k++)
            {
                ChargeWork();
                bool affordable = _decimalWork >= operations;
                if (affordable) _decimalWork -= operations;
                _variable = exact ? Value.FromRational(new BigRational(k)) : Value.FromReal(RealMath.FromInteger(k));
                var term = Term(body, affordable ? null : (double)k, ref outOfRange);
                Afford(ref acc, ref term, ArithmeticCost(acc, term));
                acc = sum.IsProduct ? acc * term : acc + term;
            }
            return acc;
        }
        finally
        {
            _variable = saved;
        }
    }

    /// <summary>
    /// One term of a Σ or Π. The parts of a term can leave the range of every number type while the
    /// term itself is perfectly ordinary, or negligible: 2ˣ/3ˣ, or 1/X!, for an X in the ten thousands.
    /// From the first such term on, the terms are worked out through logarithms.
    /// </summary>
    /// <param name="quick">The value of X when doubles have to do.</param>
    private Value Term(Expr body, double? quick, ref bool outOfRange)
    {
        if (!outOfRange)
        {
            try
            {
                return quick is { } x ? Value.FromReal((Real)Sample(body, x)) : Evaluate(body);
            }
            catch (MathErrorException) when (body is BinaryExpr or UnaryExpr)
            {
                var term = ThroughLogarithms(body);   // throws in turn when the term is simply undefined
                outOfRange = true;
                return term;
            }
        }
        return ThroughLogarithms(body);
    }

    private Value ThroughLogarithms(Expr body)
    {
        var (sign, log) = SignAndLog(body);
        return sign == 0 ? Value.Zero : Value.FromReal(sign * Real.Exp(log));
    }

    /// <summary>Sign and ln|value| of an expression, without ever forming the value of a product, quotient, power or factorial.</summary>
    private (int Sign, Real Log) SignAndLog(Expr e)
    {
        switch (e)
        {
            case UnaryExpr { Op: UnaryOp.Negate } n:
            {
                var (sign, log) = SignAndLog(n.Operand);
                return (-sign, log);
            }

            case UnaryExpr { Op: UnaryOp.Factorial } f when Evaluate(f.Operand).TryGetInteger(out var count) && count.Sign >= 0:
                return (1, Value.LogFactorial(count));

            case BinaryExpr { Op: BinaryOp.Multiply } m:
            {
                var (a, b) = (SignAndLog(m.Left), SignAndLog(m.Right));
                return a.Sign * b.Sign == 0 ? (0, Real.NegativeInfinity) : (a.Sign * b.Sign, a.Log + b.Log);
            }

            case BinaryExpr { Op: BinaryOp.Divide } d:
            {
                var (a, b) = (SignAndLog(d.Left), SignAndLog(d.Right));
                if (b.Sign == 0) throw new MathErrorException("Division by zero");
                return a.Sign == 0 ? a : (a.Sign * b.Sign, a.Log - b.Log);
            }

            case BinaryExpr { Op: BinaryOp.Add or BinaryOp.Subtract } s:
            {
                var (a, b) = (SignAndLog(s.Left), SignAndLog(s.Right));
                if (s.Op == BinaryOp.Subtract) b.Sign = -b.Sign;
                if (a.Sign == 0) return b;
                if (b.Sign == 0) return a;
                var larger = Real.Max(a.Log, b.Log);
                var scaled = a.Sign * Real.Exp(a.Log - larger) + b.Sign * Real.Exp(b.Log - larger);
                return scaled == Real.Zero ? (0, Real.NegativeInfinity) : (Real.Sign(scaled), larger + Real.Log(Real.Abs(scaled)));
            }

            case BinaryExpr { Op: BinaryOp.Power } p:
            {
                var (sign, log) = SignAndLog(p.Left);
                var exponent = Evaluate(p.Right);
                if (sign > 0) return (1, log * exponent.ToReal());
                if (sign < 0 && exponent.TryGetInteger(out var n)) return (n.IsEven ? 1 : -1, log * exponent.ToReal());
                break;
            }
        }
        return Value.SignAndLog(Evaluate(e));
    }

    private Value Differentiate(DerivativeExpr derivative)
    {
        // No point to sample at: this one is for the symbolic pass, and the live preview shows
        // nothing for it — a half-typed point box must not flash a derivative on every keystroke.
        if (derivative.Point is null) throw new IncompleteExpressionException("d/dx has no point");
        var point = Evaluate(derivative.Point).ToReal();
        var saved = _variable;
        try
        {
            var body = Prepare(derivative.Body);
            int cost = 1 + Operations(body) / 8;   // no doubles here to fall back on
            return Value.FromReal(NumericDifferentiation.Derivative(x =>
            {
                ChargeWork(cost);
                _variable = Value.FromReal(x);
                return Evaluate(body).ToReal();
            }, point, Precision(body)));
        }
        finally
        {
            _variable = saved;
        }
    }

    /// <summary>
    /// To what fraction of itself the value of a body that depends on X is known: an integral in it is
    /// only as good as the doubles it was calculated with, and a derivative as what has been left of it.
    /// </summary>
    private static double Precision(Expr body)
    {
        double worst = body switch
        {
            KnownExpr => 0,
            IntegralExpr => NumericIntegration.Epsilon,
            DerivativeExpr d => NumericDifferentiation.ResultPrecision(Precision(d.Body)),
            _ => NumericDifferentiation.DecimalPrecision,
        };
        foreach (var child in ExprMath.Children(body)) worst = Math.Max(worst, Precision(child));
        return worst;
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
            var integrand = Prepare(integral.Integrand);
            double result = NumericIntegration.Integrate(x =>
            {
                ChargeWork();
                return Sample(integrand, x);
            }, lower, upper, out double error);
            // The integral inside a d/dx or another ∫ is one sample of many: rounded, it would be noisier.
            return saved is null ? Value.FromMeasured(result, error) : Value.FromReal((Real)result);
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
        if (b.Op is BinaryOp.Add or BinaryOp.Subtract or BinaryOp.Multiply or BinaryOp.Divide)
            Afford(ref left, ref right, ArithmeticCost(left, right));
        else if (b.Op is BinaryOp.Power)
        {
            // Only the base gives way: (−8)^(1/3) is real because the exponent is exactly 1/3.
            var exponent = right;
            Afford(ref left, ref exponent, PowerCost(left, right));
        }
        return b.Op switch
        {
            BinaryOp.Add => left + right,
            BinaryOp.Subtract => left - right,
            BinaryOp.Multiply => left * right,
            BinaryOp.Divide => left / right,
            // A fractional exponent is a root, and costs what a root costs.
            BinaryOp.Power => Value.Power(right.Exact?.AsRational is { IsInteger: false } ? AffordableRadicand(left) : left, right),
            BinaryOp.Permutation => Arrangements(left, right, ordered: true),
            BinaryOp.Combination => Arrangements(left, right, ordered: false),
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
