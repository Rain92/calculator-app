using System.Numerics;
using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using static Calculator.Core.Symbolic.ExprMath;

namespace Calculator.Core.Symbolic;

/// <summary>
/// Rewrites an expression into the one a person would have written. This is what stands between
/// a correct derivative and a usable one: the raw product rule turns X²+3X into
/// "2·X^(2−1)·1 + (0·X + 3·1)", which is right and unreadable. Terms and factors are collected,
/// numbers are folded, and identities (×1, +0, ^1) disappear, leaving "2X+3".
/// </summary>
internal sealed class Simplifier
{
    /// <summary>A folded constant still has to be readable; 200! is exact but not worth inlining.</summary>
    private const int MaxFoldDigits = 20;

    /// <summary>Bound on n in a folded bⁿ, so (10^9)^(10^9) cannot be built by accident.</summary>
    private const int MaxFoldPower = 4000;

    private readonly bool _useRadians;
    private readonly Value _answer;

    // What TryFold found out, null for "does not fold". The passes come back to the same constants
    // over and over, and a constant can be a Σ over thousands of terms.
    private readonly Dictionary<Expr, Expr?> _folded = new();

    public Simplifier(bool useRadians, Value answer)
    {
        _useRadians = useRadians;
        _answer = answer;
    }

    public Expr Simplify(Expr e)
    {
        // A subtree with no free X is a number whenever the exact engine can produce one. Reusing
        // the evaluator here is what turns sin(π/6) into 1/2 and 6/4 into 3/2 for free, with
        // exactly the arithmetic "=" would have used.
        if (e is not NumberExpr && !ContainsVariable(e) && TryFold(e, out var folded)) return folded;

        return e switch
        {
            BinaryExpr { Op: BinaryOp.Add or BinaryOp.Subtract } => SimplifySum(e),
            BinaryExpr { Op: BinaryOp.Multiply or BinaryOp.Divide } => SimplifyProduct(e),
            BinaryExpr { Op: BinaryOp.Power } p => SimplifyPower(Simplify(p.Left), Simplify(p.Right)),
            UnaryExpr { Op: UnaryOp.Negate } => SimplifyProduct(e),
            UnaryExpr u => new UnaryExpr(u.Op, Simplify(u.Operand)),
            BinaryExpr b => new BinaryExpr(b.Op, Simplify(b.Left), Simplify(b.Right)),
            // ℯ is not representable exactly, so the evaluator cannot fold this one; without the
            // rule d/dX(ℯ^X) comes out as "ℯ^X·ln(ℯ)".
            FunctionExpr { Function: FunctionKind.Ln, Argument: ConstantExpr { Kind: ConstantKind.E } } => One,
            FunctionExpr f => new FunctionExpr(f.Function, Simplify(f.Argument)),
            RootExpr r => SimplifyRoot(new RootExpr(r.Index is null ? null : Simplify(r.Index), Simplify(r.Radicand))),
            LogBaseExpr l => new LogBaseExpr(Simplify(l.Base), Simplify(l.Argument)),
            SumExpr s => new SumExpr(s.IsProduct, Simplify(s.Lower), Simplify(s.Upper), Simplify(s.Body)),
            IntegralExpr i => new IntegralExpr(
                i.Lower is null ? null : Simplify(i.Lower),
                i.Upper is null ? null : Simplify(i.Upper),
                Simplify(i.Integrand)),
            DerivativeExpr d => new DerivativeExpr(d.Point is null ? null : Simplify(d.Point), Simplify(d.Body)),
            _ => e,
        };
    }

    private bool TryFold(Expr e, out Expr folded)
    {
        if (!_folded.TryGetValue(e, out var known))
        {
            known = Fold(e, out var result) ? result : null;
            _folded[e] = known;
        }
        folded = known ?? e;
        return known is not null;
    }

    private bool Fold(Expr e, out Expr folded)
    {
        folded = e;
        try
        {
            var value = new Evaluator(_useRadians, _answer).Evaluate(e);
            // Only a rational folds: √2 and π are exact too, but they have no NumberExpr to
            // become, and they read better left as they were written.
            if (value.Exact?.AsRational is not { } r) return false;
            if (IntegerMath.DigitCount(r.Numerator) > MaxFoldDigits) return false;
            if (IntegerMath.DigitCount(r.Denominator) > MaxFoldDigits) return false;
            folded = Num(r);
            return true;
        }
        catch (CalculatorException)
        {
            return false;
        }
    }

    // ----- sums -----

    /// <summary>Flattens nested +/−/negation into (coefficient × term) pairs and adds them up.</summary>
    private Expr SimplifySum(Expr root)
    {
        var coefficients = new Dictionary<Expr, BigRational>();
        var order = new List<Expr>();
        var constant = BigRational.Zero;

        void Collect(Expr node, BigRational sign)
        {
            switch (node)
            {
                case BinaryExpr { Op: BinaryOp.Add } a:
                    Collect(a.Left, sign);
                    Collect(a.Right, sign);
                    return;
                case BinaryExpr { Op: BinaryOp.Subtract } s:
                    Collect(s.Left, sign);
                    Collect(s.Right, -sign);
                    return;
                case UnaryExpr { Op: UnaryOp.Negate } n:
                    Collect(n.Operand, -sign);
                    return;
            }

            var simplified = Simplify(node);
            // Simplifying a term can expose a sum of its own — 1·(X−1) loses its ×1 and becomes
            // one — so re-enter and let its parts join this sum. Without it the quotient rule on
            // (X+1)/(X−1) leaves "X−1−(X+1)" standing where −2 belongs. Record equality stops
            // the re-entry after a single step.
            if (simplified != node
                && simplified is BinaryExpr { Op: BinaryOp.Add or BinaryOp.Subtract } or UnaryExpr { Op: UnaryOp.Negate })
            {
                Collect(simplified, sign);
                return;
            }

            var (coefficient, term) = SplitCoefficient(simplified);
            coefficient *= sign;
            if (term is null)
            {
                constant += coefficient;
                return;
            }
            if (coefficients.TryGetValue(term, out var have)) coefficients[term] = have + coefficient;
            else
            {
                coefficients[term] = coefficient;
                order.Add(term);
            }
        }

        Collect(root, BigRational.One);

        // Positive terms lead, so d/dX(sinX·cosX) reads "cos(X)²−sin(X)²" instead of opening
        // with a minus sign. Within each group the order terms were first seen is kept.
        var ordered = new List<Expr>();
        foreach (var term in order) if (!coefficients[term].IsZero && !coefficients[term].IsNegative) ordered.Add(term);
        foreach (var term in order) if (coefficients[term].IsNegative) ordered.Add(term);

        // The constant goes last ("2X+1", not "1+2X") — unless every term is negative, where
        // leading with it turns "−X²+1" into the "1−X²" anyone would have written.
        bool constantLeads = !constant.IsZero && !constant.IsNegative
                             && ordered.Count > 0 && coefficients[ordered[0]].IsNegative;

        Expr? result = constantLeads ? Num(constant) : null;
        foreach (var term in ordered)
        {
            var piece = Scale(term, coefficients[term]);
            result = result is null ? piece : Add(result, piece);
        }
        if (result is null) return Num(constant);
        return constant.IsZero || constantLeads ? result : Add(result, Num(constant));
    }

    /// <summary>Peels the rational coefficient off a term; a null term means the whole thing was a number.</summary>
    private static (BigRational Coefficient, Expr? Term) SplitCoefficient(Expr e)
    {
        switch (e)
        {
            case NumberExpr n:
                return (n.Value, null);
            case UnaryExpr { Op: UnaryOp.Negate } u:
            {
                var (c, t) = SplitCoefficient(u.Operand);
                return (-c, t);
            }
            case BinaryExpr { Op: BinaryOp.Multiply, Left: NumberExpr left } m:
            {
                var (c, t) = SplitCoefficient(m.Right);
                return (left.Value * c, t);
            }
            case BinaryExpr { Op: BinaryOp.Divide, Right: NumberExpr right } d:
            {
                var (c, t) = SplitCoefficient(d.Left);
                return (c / right.Value, t);
            }
            default:
                return (BigRational.One, e);
        }
    }

    /// <summary>coefficient × term, written the way it should read: X, −X, 3X, −frac(3X,2).</summary>
    private static Expr Scale(Expr term, BigRational coefficient)
    {
        if (coefficient.IsOne) return term;
        var magnitude = coefficient.Abs();
        Expr scaled = magnitude.Numerator.IsOne ? term : Mul(Num(magnitude.Numerator), term);
        if (!magnitude.Denominator.IsOne) scaled = Div(scaled, Num(magnitude.Denominator));
        return coefficient.IsNegative ? Neg(scaled) : scaled;
    }

    // ----- products -----

    /// <summary>
    /// Flattens nested ×/÷/negation into base→exponent pairs, so X·X² collects to X³ and
    /// anything over itself cancels. Factors with a negative exponent become the denominator.
    /// </summary>
    private Expr SimplifyProduct(Expr root)
    {
        var coefficient = BigRational.One;
        var exponents = new Dictionary<Expr, BigRational>();
        var order = new List<Expr>();
        bool zero = false;

        void Collect(Expr node, bool inverted)
        {
            switch (node)
            {
                case BinaryExpr { Op: BinaryOp.Multiply } m:
                    Collect(m.Left, inverted);
                    Collect(m.Right, inverted);
                    return;
                case BinaryExpr { Op: BinaryOp.Divide } d:
                    Collect(d.Left, inverted);
                    Collect(d.Right, !inverted);
                    return;
                case UnaryExpr { Op: UnaryOp.Negate } n:
                    coefficient = -coefficient;
                    Collect(n.Operand, inverted);
                    return;
            }

            var simplified = Simplify(node);
            // Simplifying a factor can expose a product of its own ((2X)³ distributes); re-enter
            // so its factors join this one's. Record equality stops that after a single step.
            if (simplified != node
                && simplified is BinaryExpr { Op: BinaryOp.Multiply or BinaryOp.Divide } or UnaryExpr { Op: UnaryOp.Negate })
            {
                Collect(simplified, inverted);
                return;
            }

            if (simplified is NumberExpr number)
            {
                if (number.Value.IsZero)
                {
                    if (inverted) throw new MathErrorException("Division by zero");
                    zero = true;
                }
                else coefficient = inverted ? coefficient / number.Value : coefficient * number.Value;
                return;
            }

            var (factorBase, exponent) = SplitPower(simplified);
            if (inverted) exponent = -exponent;
            if (exponents.TryGetValue(factorBase, out var have)) exponents[factorBase] = have + exponent;
            else
            {
                exponents[factorBase] = exponent;
                order.Add(factorBase);
            }
        }

        Collect(root, inverted: false);

        // |f|² = f² as long as the exponent is even, so f takes the place of |f| here, where it can
        // still meet the other powers of f. Left to SimplifyPower below, the |2X|² that the quotient
        // rule makes of 1/|2X| came back as 4X² and no longer cancelled against anything.
        for (int i = 0; i < order.Count; i++)
        {
            var even = exponents[order[i]];
            if (order[i] is not FunctionExpr { Function: FunctionKind.Abs } absolute || even.IsZero || !IsEvenInteger(even)) continue;
            exponents[order[i]] = BigRational.Zero;
            Collect(Pow(absolute.Argument, Num(even.Abs())), inverted: even.IsNegative);
        }
        if (zero) return Zero;

        // f² = |f|², so an even power of f cancels against |f| below the bar: X²/|X| is |X|.
        foreach (var factorBase in order)
        {
            if (factorBase is not FunctionExpr { Function: FunctionKind.Abs } abs || exponents[factorBase].Sign >= 0) continue;
            if (!exponents.TryGetValue(abs.Argument, out var even) || even.Sign <= 0 || !IsEvenInteger(even)) continue;
            exponents[factorBase] += even;
            exponents[abs.Argument] = BigRational.Zero;
        }

        var numerator = new List<Expr>();
        var denominator = new List<Expr>();
        foreach (var factorBase in order)
        {
            var exponent = exponents[factorBase];
            if (exponent.IsZero) continue;
            (exponent.Sign > 0 ? numerator : denominator).Add(SimplifyPower(factorBase, Num(exponent.Abs())));
        }
        Sort(numerator);
        Sort(denominator);

        bool negative = coefficient.IsNegative;
        var scale = coefficient.Abs();
        Expr top = Combine(scale.Numerator, numerator);
        Expr result = denominator.Count == 0 && scale.Denominator.IsOne
            ? top
            : Div(top, Combine(scale.Denominator, denominator));
        if (!negative) return result;
        // A negative *number* is one NumberExpr, not a negated one: leaving it as Neg(1) makes
        // every "is this a plain number?" test downstream answer no for exactly the negative half.
        return result is NumberExpr plain ? Num(-plain.Value) : Neg(result);
    }

    /// <summary>
    /// Splits f^n and ⁿ√f into (f, n), recursively — (√X)² has to come back as X¹, not as √X
    /// squared, or a quotient rule over √X leaves "√X²·√X" standing in the denominator.
    /// </summary>
    private static (Expr Base, BigRational Exponent) SplitPower(Expr e)
    {
        switch (e)
        {
            case BinaryExpr { Op: BinaryOp.Power, Right: NumberExpr n } p:
            {
                var (inner, exponent) = SplitPower(p.Left);
                return NestPower(inner, exponent, n.Value);
            }
            case RootExpr { Index: null } r:
            {
                var (inner, exponent) = SplitPower(r.Radicand);
                return NestPower(inner, exponent, new BigRational(1, 2));
            }
            case RootExpr { Index: NumberExpr i } r when i.Value.IsInteger && i.Value.Sign > 0:
            {
                var (inner, exponent) = SplitPower(r.Radicand);
                return NestPower(inner, exponent, i.Value.Reciprocal());
            }
            default:
                return (e, BigRational.One);
        }
    }

    /// <summary>
    /// (f^inner)^outer as a single power. The exponents multiply, but an even power has already
    /// thrown the sign of f away, and if the product is not even as well the base has to be |f|:
    /// √(X²) is |X|, and calling it X gave d/dX √(X²) = 1 for negative X too.
    /// </summary>
    private static (Expr Base, BigRational Exponent) NestPower(Expr f, BigRational inner, BigRational outer)
    {
        var exponent = inner * outer;
        bool signLost = inner.Numerator.IsEven && !exponent.Numerator.IsEven && !IsNonNegative(f);
        return (signLost ? Fn(FunctionKind.Abs, f) : f, exponent);
    }

    private static bool IsEvenInteger(BigRational r) => r.IsInteger && r.Numerator.IsEven;

    /// <summary>True when f cannot be negative by its form alone, so |f| would only be clutter.</summary>
    private static bool IsNonNegative(Expr f) => f switch
    {
        NumberExpr n => !n.Value.IsNegative,
        ConstantExpr { Kind: ConstantKind.Pi or ConstantKind.E } => true,
        FunctionExpr { Function: FunctionKind.Abs or FunctionKind.Exp or FunctionKind.Cosh } => true,
        RootExpr { Index: null } => true,
        _ => false,
    };

    /// <summary>A root that comes out even is no longer a root: √(X⁴) = X², √(X²) = |X|.</summary>
    private Expr SimplifyRoot(RootExpr root)
    {
        var (radicand, exponent) = SplitPower(root);
        return exponent.IsInteger && exponent.Sign > 0 ? SimplifyPower(radicand, Num(exponent)) : root;
    }

    /// <summary>Constants lead and functions trail, so a product reads 2πXcos(X) every time.</summary>
    private static void Sort(List<Expr> factors)
        => factors.Sort((a, b) =>
        {
            int rank = Rank(a).CompareTo(Rank(b));
            return rank != 0 ? rank : string.CompareOrdinal(Key(a), Key(b));
        });

    private static Expr Combine(BigInteger scalar, List<Expr> factors)
    {
        if (factors.Count == 0) return Num(new BigRational(scalar));
        Expr product = factors[0];
        for (int i = 1; i < factors.Count; i++) product = Mul(product, factors[i]);
        return scalar.IsOne ? product : Mul(Num(new BigRational(scalar)), product);
    }

    // ----- powers -----

    private Expr SimplifyPower(Expr b, Expr e)
    {
        if (IsZero(e)) return One;
        if (IsOne(e)) return b;
        if (IsOne(b)) return One;
        if (IsZero(b))
        {
            // TryFold has already swallowed the evaluator's own complaint about 0⁻¹ by now.
            if (IsNumber(e, out var negative) && negative.IsNegative) throw new MathErrorException("Division by zero");
            return Zero;
        }

        if (IsNumber(b, out var numericBase) && IsNumber(e, out var numericExponent)
            && numericExponent.IsInteger && numericExponent.TryGetInt32(out int power)
            && Math.Abs(power) <= MaxFoldPower)
        {
            var value = numericBase.Pow(power);
            if (IntegerMath.DigitCount(value.Numerator) <= MaxFoldDigits
                && IntegerMath.DigitCount(value.Denominator) <= MaxFoldDigits) return Num(value);
        }

        // (f^a)^b = f^(ab) whenever both exponents are plain numbers, give or take the sign of f.
        if (b is BinaryExpr { Op: BinaryOp.Power, Right: NumberExpr inner } nested && IsNumber(e, out var outer))
        {
            var (combinedBase, combined) = NestPower(nested.Left, inner.Value, outer);
            return SimplifyPower(combinedBase, Num(combined));
        }

        // |f|² = f².
        if (b is FunctionExpr { Function: FunctionKind.Abs } absolute && IsNumber(e, out var even) && IsEvenInteger(even))
            return SimplifyPower(absolute.Argument, e);

        // (ab)ⁿ = aⁿbⁿ holds for every integer n, so (2X)³ collects into 8X³.
        if (IsNumber(e, out var integral) && integral.IsInteger
            && b is BinaryExpr { Op: BinaryOp.Multiply or BinaryOp.Divide })
            return SimplifyProduct(Distribute(b, integral));

        // f^(1/n) is a root, which is how it was typed and how it should come back: the
        // differentiator works in powers, but "1/(2√X)" beats "1/(2X^(1/2))" on the display.
        if (IsNumber(e, out var unit) && unit.Numerator.IsOne && !unit.Denominator.IsOne
            && unit.Denominator <= 99)
            return unit.Denominator == 2
                ? new RootExpr(null, b)
                : new RootExpr(Num(new BigRational(unit.Denominator)), b);

        return Pow(b, e);
    }

    private static Expr Distribute(Expr product, BigRational exponent) => product switch
    {
        BinaryExpr { Op: BinaryOp.Multiply } m => Mul(Distribute(m.Left, exponent), Distribute(m.Right, exponent)),
        BinaryExpr { Op: BinaryOp.Divide } d => Div(Distribute(d.Left, exponent), Distribute(d.Right, exponent)),
        _ => Pow(product, Num(exponent)),
    };
}
