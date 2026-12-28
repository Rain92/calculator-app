using Calculator.Core.Editing;
using Calculator.Core.Evaluation;
using Calculator.Core.Numerics;
using static Calculator.Core.Symbolic.ExprMath;

namespace Calculator.Core.Symbolic;

/// <summary>
/// ∫f dX as an expression — best effort, and deliberately so. Differentiation is total: every
/// elementary function has an elementary derivative. Integration is not — ∫ℯ^(-X²) and ∫sin(X)/X
/// have no elementary antiderivative at all, and the complete algorithm (Risch) is research-grade
/// and unimplemented even in the large systems. So this is the classical table-and-rules method:
/// linearity, the power rule, a table of standard forms, substitution, and integration by parts.
/// It covers what anyone actually types into a calculator and answers null for the rest, which
/// the caller turns into a Math ERROR rather than a wrong answer.
/// </summary>
internal sealed class Integrator
{
    /// <summary>By parts and substitution both recurse; polynomials shrink, but loops must not.</summary>
    private const int MaxDepth = 5;

    /// <summary>Total rule applications, so a pathological integrand cannot hang a keypress.</summary>
    private const int MaxSteps = 600;

    /// <summary>
    /// By parts and substitution multiply the size of the integrand at every level, and a rule
    /// applied to 5000 nodes takes far longer than one applied to 10 — ∫X³·3^X/2^X stayed within
    /// MaxSteps and took five seconds to fail. An integrand that has grown this large is not on the
    /// way to an answer anyone could read.
    /// </summary>
    private const int MaxNodes = 200;

    private readonly Simplifier _simplifier;
    private readonly Differentiator _differentiator;
    private readonly bool _useRadians;
    private int _steps;

    public Integrator(Simplifier simplifier, Differentiator differentiator, bool useRadians)
    {
        _simplifier = simplifier;
        _differentiator = differentiator;
        _useRadians = useRadians;
    }

    /// <summary>The antiderivative, or null when no closed form was found.</summary>
    public Expr? Integrate(Expr integrand)
    {
        _steps = 0;
        try
        {
            return Integrate(_simplifier.Simplify(integrand), 0);
        }
        catch (CalculatorException)
        {
            // A rule that divided by zero on the way is a rule that did not apply.
            return null;
        }
    }

    private Expr? Integrate(Expr f, int depth)
    {
        if (depth > MaxDepth || ++_steps > MaxSteps || IsLargerThan(f, MaxNodes)) return null;

        // ∫c dX = cX.
        if (!ContainsVariable(f)) return Mul(f, Variable);

        switch (f)
        {
            case UnaryExpr { Op: UnaryOp.Negate } negated:
                return Integrate(negated.Operand, depth) is { } inner ? Neg(inner) : null;

            case BinaryExpr { Op: BinaryOp.Add or BinaryOp.Subtract } sum:
            {
                // Linearity. Both halves have to succeed: half an antiderivative is no answer.
                var left = Integrate(sum.Left, depth);
                var right = Integrate(sum.Right, depth);
                return left is null || right is null ? null : new BinaryExpr(sum.Op, left, right);
            }

            case RootExpr root:
            {
                // A radical is a power, and the power rule covers both spellings. Only the
                // exponent is simplified: simplifying the whole power would canonicalise
                // x^(1/n) straight back into a radical and spin.
                var exponent = _simplifier.Simplify(Div(One, root.Index ?? Num(2)));
                return Integrate(Pow(root.Radicand, exponent), depth);
            }
        }

        // Constant factors come out of the integral.
        var (constant, rest) = SplitConstantFactor(f);
        if (constant is not null)
            return Integrate(rest, depth) is { } integrated ? _simplifier.Simplify(Mul(constant, integrated)) : null;

        if (StandardForm(f) is { } standard) return standard;

        if (f is BinaryExpr { Op: BinaryOp.Divide } quotient && !ContainsVariable(quotient.Left)
            && Reciprocal(quotient.Left, quotient.Right) is { } reciprocal) return reciprocal;

        if (Substitution(f, depth) is { } substituted) return substituted;

        // Over an exponential the numerator stays together: by parts it comes out shorter.
        bool algebraic = f is BinaryExpr { Op: BinaryOp.Divide } over
                         && IsPolynomial(over.Right is RootExpr bottom ? bottom.Radicand : over.Right);
        return algebraic
            ? TermByTerm(f, depth) ?? ByParts(f, depth)
            : ByParts(f, depth) ?? TermByTerm(f, depth);
    }

    /// <summary>
    /// (p+q)/D as p/D + q/D: (X+1)/(1−X²) is a substitution plus a standard form, and neither on
    /// its own.
    /// </summary>
    private Expr? TermByTerm(Expr f, int depth)
    {
        if (f is not BinaryExpr { Op: BinaryOp.Divide, Left: BinaryExpr { Op: BinaryOp.Add or BinaryOp.Subtract } sum } quotient)
            return null;
        var left = Integrate(_simplifier.Simplify(Div(sum.Left, quotient.Right)), depth + 1);
        if (left is null) return null;
        var right = Integrate(_simplifier.Simplify(Div(sum.Right, quotient.Right)), depth + 1);
        return right is null ? null : _simplifier.Simplify(new BinaryExpr(sum.Op, left, right));
    }

    // ----- angle mode -----

    // In degree mode sin(X) means sin(πX/180), so integrating one multiplies by the reciprocal
    // 180/π. The other direction applies where the *antiderivative* is an inverse trig function,
    // which answers in degrees and so has to be scaled back down by π/180. Getting either wrong
    // is silent: the shape looks right and only the number is off.
    private Expr FromAngle(Expr e) => _useRadians ? e : Div(e, DegreeFactor);

    private Expr ToAngle(Expr e) => _useRadians ? e : Mul(e, DegreeFactor);

    // ----- constant factors -----

    private (Expr? Constant, Expr Remainder) SplitConstantFactor(Expr f)
    {
        var numerator = new List<Expr>();
        var denominator = new List<Expr>();
        FlattenProduct(f, false, numerator, denominator);

        List<Expr> constantTop = new(), variableTop = new(), constantBottom = new(), variableBottom = new();
        foreach (var e in numerator) (ContainsVariable(e) ? variableTop : constantTop).Add(e);
        foreach (var e in denominator) (ContainsVariable(e) ? variableBottom : constantBottom).Add(e);
        if (variableTop.Count == 0 && variableBottom.Count == 0) return (null, f);

        Expr constant = constantBottom.Count == 0
            ? Product(constantTop)
            : Div(Product(constantTop), Product(constantBottom));
        if (IsOne(_simplifier.Simplify(constant))) return (null, f);

        Expr remainder = variableBottom.Count == 0
            ? Product(variableTop)
            : Div(Product(variableTop), Product(variableBottom));
        return (constant, _simplifier.Simplify(remainder));
    }

    // ----- standard forms, with a linear argument -----

    /// <summary>
    /// ∫g(u)dX where u = aX+b, which is G(u)/a. Linearity of u is tested by differentiating it:
    /// u is linear exactly when u' has no X left in it.
    /// </summary>
    private Expr? StandardForm(Expr f)
    {
        var (inner, primitive) = Primitive(f);
        if (inner is null || primitive is null) return null;
        var slope = _simplifier.Simplify(_differentiator.Differentiate(inner));
        if (ContainsVariable(slope) || IsZero(slope)) return null;
        return _simplifier.Simplify(Div(primitive, slope));
    }

    private (Expr? Inner, Expr? Primitive) Primitive(Expr f)
    {
        switch (f)
        {
            case VariableExpr:
                return (f, Div(Pow(f, Num(2)), Num(2)));

            case BinaryExpr { Op: BinaryOp.Power, Right: NumberExpr exponent } power when ContainsVariable(power.Left):
            {
                var u = power.Left;
                if (exponent.Value == new BigRational(-1)) return (u, LnAbs(u));
                var raised = exponent.Value + BigRational.One;
                return (u, Div(Pow(u, Num(raised)), Num(raised)));
            }

            // aᵘ, where only the exponent moves.
            case BinaryExpr { Op: BinaryOp.Power } exponential
                when !ContainsVariable(exponential.Left) && ContainsVariable(exponential.Right):
                return (exponential.Right, Div(f, Fn(FunctionKind.Ln, exponential.Left)));

            case FunctionExpr function when FunctionPrimitive(function.Function, function.Argument) is { } primitive:
                return (function.Argument, primitive);
        }
        return (null, null);
    }

    private Expr? FunctionPrimitive(FunctionKind function, Expr u) => function switch
    {
        FunctionKind.Sin => FromAngle(Neg(Fn(FunctionKind.Cos, u))),
        FunctionKind.Cos => FromAngle(Fn(FunctionKind.Sin, u)),
        FunctionKind.Tan => FromAngle(Neg(LnAbs(Fn(FunctionKind.Cos, u)))),

        // The inverse functions integrate by parts to u·f(u) minus an algebraic piece. Only that
        // piece needs the degree factor — the other half already carries it inside f.
        FunctionKind.Asin => Add(Mul(u, Fn(FunctionKind.Asin, u)), FromAngle(Sqrt(Sub(One, Pow(u, Num(2)))))),
        FunctionKind.Acos => Sub(Mul(u, Fn(FunctionKind.Acos, u)), FromAngle(Sqrt(Sub(One, Pow(u, Num(2)))))),
        FunctionKind.Atan => Sub(Mul(u, Fn(FunctionKind.Atan, u)),
            FromAngle(Div(Fn(FunctionKind.Ln, Add(Pow(u, Num(2)), One)), Num(2)))),

        FunctionKind.Sinh => Fn(FunctionKind.Cosh, u),
        FunctionKind.Cosh => Fn(FunctionKind.Sinh, u),
        FunctionKind.Tanh => Fn(FunctionKind.Ln, Fn(FunctionKind.Cosh, u)),
        FunctionKind.Asinh => Sub(Mul(u, Fn(FunctionKind.Asinh, u)), Sqrt(Add(Pow(u, Num(2)), One))),
        FunctionKind.Acosh => Sub(Mul(u, Fn(FunctionKind.Acosh, u)), Sqrt(Sub(Pow(u, Num(2)), One))),
        FunctionKind.Atanh => Add(Mul(u, Fn(FunctionKind.Atanh, u)),
            Div(Fn(FunctionKind.Ln, Sub(One, Pow(u, Num(2)))), Num(2))),

        FunctionKind.Exp => Fn(FunctionKind.Exp, u),
        FunctionKind.Ln => Sub(Mul(u, Fn(FunctionKind.Ln, u)), u),
        FunctionKind.Log10 => Div(Sub(Mul(u, Fn(FunctionKind.Ln, u)), u), Fn(FunctionKind.Ln, Num(10))),

        // u|u|/2 differentiates back to |u| on both sides of zero.
        FunctionKind.Abs => Div(Mul(u, Fn(FunctionKind.Abs, u)), Num(2)),

        _ => null,
    };

    // ----- c / D -----

    private Expr? Reciprocal(Expr numerator, Expr denominator)
    {
        // 1/u for a linear u is ln|u|/u'.
        var slope = _simplifier.Simplify(_differentiator.Differentiate(denominator));
        if (!ContainsVariable(slope) && !IsZero(slope))
            return _simplifier.Simplify(Div(Mul(numerator, LnAbs(denominator)), slope));

        // c/uⁿ is c·u⁻ⁿ, which the power rule already knows how to do.
        if (denominator is BinaryExpr { Op: BinaryOp.Power, Right: NumberExpr exponent } power
            && StandardForm(Pow(power.Left, Num(-exponent.Value))) is { } asPower)
            return _simplifier.Simplify(Mul(numerator, asPower));

        foreach (var (inner, primitive) in ReciprocalForms(denominator))
        {
            var innerSlope = _simplifier.Simplify(_differentiator.Differentiate(inner));
            if (ContainsVariable(innerSlope) || IsZero(innerSlope)) continue;
            return _simplifier.Simplify(Div(Mul(numerator, primitive), innerSlope));
        }
        return null;
    }

    /// <summary>The denominators whose reciprocal has a name: 1+u², √(1−u²), cos²u and friends.</summary>
    private IEnumerable<(Expr Inner, Expr Primitive)> ReciprocalForms(Expr denominator)
    {
        if (denominator is BinaryExpr { Op: BinaryOp.Power, Left: FunctionExpr squared, Right: NumberExpr two }
            && two.Value == new BigRational(2))
        {
            var u = squared.Argument;
            switch (squared.Function)
            {
                case FunctionKind.Cos:
                    yield return (u, FromAngle(Fn(FunctionKind.Tan, u)));
                    break;
                case FunctionKind.Sin:
                    yield return (u, FromAngle(Neg(Div(Fn(FunctionKind.Cos, u), Fn(FunctionKind.Sin, u)))));
                    break;
                case FunctionKind.Cosh:
                    yield return (u, Fn(FunctionKind.Tanh, u));
                    break;
            }
        }

        if (denominator is RootExpr { Index: null } root)
        {
            foreach (var u in SquaredBases(root.Radicand))
            {
                if (!TryQuadratic(root.Radicand, u, out var c, out var k)) continue;
                // √(c + k·u²) = √|c| · √(1 ∓ w²) with w = √(|k/c|)·u.
                if (c.Sign > 0 && k.Sign < 0)
                {
                    var w = Rescale(u, -k / c);
                    yield return (w, Div(ToAngle(Fn(FunctionKind.Asin, w)), Sqrt(Num(c))));
                }
                else if (c.Sign > 0 && k.Sign > 0)
                {
                    var w = Rescale(u, k / c);
                    yield return (w, Div(Fn(FunctionKind.Asinh, w), Sqrt(Num(c))));
                }
                else if (c.Sign < 0 && k.Sign > 0)
                {
                    // ln|√k·u + √(k·u²+c)| rather than acosh(w), which is only defined for w ≥ 1:
                    // the integrand exists to the left of −1 just as well.
                    var rootOfK = Sqrt(Num(k));
                    yield return (u, Div(LnAbs(Add(Mul(rootOfK, u), denominator)), rootOfK));
                }
            }
            yield break;
        }

        foreach (var u in SquaredBases(denominator))
        {
            if (!TryQuadratic(denominator, u, out var c, out var k)) continue;
            // c + k·u² = c·(1 ± w²) with w = √(|k/c|)·u.
            if (c.Sign > 0 && k.Sign > 0)
            {
                var w = Rescale(u, k / c);
                yield return (w, Div(ToAngle(Fn(FunctionKind.Atan, w)), Num(c)));
            }
            else if (c.Sign > 0 && k.Sign < 0)
            {
                // 1/(p²−q²u²) up to a factor, and ln|(p+qu)/(p−qu)|/2pq covers both sides of ±p/q.
                // atanh(qu/p) is the same thing, but only between them.
                var ratio = c / -k;
                Expr p = Sqrt(Num(new BigRational(ratio.Numerator))), q = Sqrt(Num(new BigRational(ratio.Denominator)));
                var scale = c / new BigRational(ratio.Numerator);
                yield return (u, Div(LnAbs(Div(Add(p, Mul(q, u)), Sub(p, Mul(q, u)))), Mul(Num(scale * 2), Mul(p, q))));
            }
        }
    }

    /// <summary>
    /// Reads a denominator as c + k·u² with c and k plain numbers. Extraction rather than pattern
    /// matching: blanking u² out leaves c, and what is left over u² is k. That is the difference
    /// between handling 1/(X²+1) and handling 1/(4X²+1) and 1/(X²+4) as well. The result is
    /// verified by reassembling it, so a denominator that is not a quadratic in u is rejected.
    /// </summary>
    private bool TryQuadratic(Expr e, Expr u, out BigRational constant, out BigRational coefficient)
    {
        constant = BigRational.Zero;
        coefficient = BigRational.Zero;
        var square = Pow(u, Num(2));
        try
        {
            var c = _simplifier.Simplify(Replace(e, square, Zero));
            var k = _simplifier.Simplify(Div(Sub(e, c), square));
            if (c is not NumberExpr number || k is not NumberExpr scale || scale.Value.IsZero) return false;
            if (!Matches(e, Add(Mul(k, square), c))) return false;
            constant = number.Value;
            coefficient = scale.Value;
            return true;
        }
        catch (CalculatorException)
        {
            return false;
        }
    }

    /// <summary>√ratio·u — the substitution that turns c + k·u² into a multiple of 1 ± w².</summary>
    private static Expr Rescale(Expr u, BigRational ratio) => Mul(Sqrt(Num(ratio)), u);

    private bool Matches(Expr actual, Expr expected)
    {
        try
        {
            return IsZero(_simplifier.Simplify(Sub(actual, expected)));
        }
        catch (CalculatorException)
        {
            return false;
        }
    }

    private static IEnumerable<Expr> SquaredBases(Expr e)
    {
        if (e is BinaryExpr { Op: BinaryOp.Power, Right: NumberExpr n } power
            && n.Value == new BigRational(2) && ContainsVariable(power.Left))
            yield return power.Left;

        foreach (var child in Children(e))
            foreach (var found in SquaredBases(child))
                yield return found;
    }

    // ----- substitution -----

    /// <summary>
    /// Derivative-divides: if f/u' depends on X only through u, then ∫f dX is ∫(f/u')du. The test
    /// is structural — blank every u out of the quotient and see whether any X is left behind.
    /// This is what finds ∫Xℯ^(X²) and ∫sin(X)cos(X), which no table can hold.
    /// </summary>
    private Expr? Substitution(Expr f, int depth)
    {
        foreach (var inner in SubstitutionCandidates(f))
        {
            Expr derivative, quotient;
            try
            {
                derivative = _simplifier.Simplify(_differentiator.Differentiate(inner));
                if (IsZero(derivative)) continue;
                quotient = _simplifier.Simplify(Div(f, derivative));
            }
            catch (CalculatorException)
            {
                continue;
            }

            if (ContainsVariable(Replace(quotient, inner, One))) continue;

            var integrated = Integrate(_simplifier.Simplify(Replace(quotient, inner, Variable)), depth + 1);
            if (integrated is null) continue;
            return _simplifier.Simplify(Replace(integrated, Variable, inner));
        }
        return null;
    }

    private static List<Expr> SubstitutionCandidates(Expr f)
    {
        var found = new List<Expr>();

        void Collect(Expr e)
        {
            // X itself is no substitution, and a bare number carries nothing to substitute for.
            if (e is not (VariableExpr or NumberExpr or ConstantExpr) && ContainsVariable(e) && !found.Contains(e))
                found.Add(e);
            foreach (var child in Children(e)) Collect(child);
        }

        Collect(f);
        found.Remove(f);   // substituting the whole integrand for itself is not progress
        return found;
    }

    // ----- integration by parts -----

    /// <summary>
    /// ∫u·v' = u·v − ∫u'·v, with u chosen by the LIATE order. Each round differentiates u, so a
    /// polynomial factor shrinks and the recursion ends; anything that comes back to where it
    /// started (∫ℯ^X sin X, which needs solving for the integral itself) runs into the depth
    /// bound and is reported as having no closed form rather than looping.
    /// </summary>
    private Expr? ByParts(Expr f, int depth)
    {
        var numerator = new List<Expr>();
        var denominator = new List<Expr>();
        FlattenProduct(f, false, numerator, denominator);

        var factors = new List<Expr>(numerator);
        if (denominator.Count > 0) factors.Add(Div(One, Product(denominator)));
        if (factors.Count < 2) return null;

        factors.Sort((a, b) => Liate(a).CompareTo(Liate(b)));

        // Only the two best choices of u are tried: past that the search costs more than it finds.
        for (int k = 0; k < Math.Min(2, factors.Count); k++)
        {
            var u = factors[k];
            var others = new List<Expr>(factors);
            others.RemoveAt(k);

            try
            {
                var v = Integrate(_simplifier.Simplify(Product(others)), depth + 1);
                if (v is null) continue;
                var remainder = _simplifier.Simplify(Mul(_simplifier.Simplify(_differentiator.Differentiate(u)), v));
                var integratedRemainder = Integrate(remainder, depth + 1);
                if (integratedRemainder is null) continue;
                return _simplifier.Simplify(Sub(Mul(u, v), integratedRemainder));
            }
            catch (CalculatorException)
            {
                // ignored: this split did not work out, try the other one
            }
        }
        return null;
    }

    /// <summary>LIATE: logarithm, inverse trig, algebraic, trig, exponential — best u first.</summary>
    private static int Liate(Expr e) => e switch
    {
        FunctionExpr { Function: FunctionKind.Ln or FunctionKind.Log10 } => 0,
        FunctionExpr
        {
            Function: FunctionKind.Asin or FunctionKind.Acos or FunctionKind.Atan
            or FunctionKind.Asinh or FunctionKind.Acosh or FunctionKind.Atanh
        } => 1,
        // A whole polynomial, not just X and its powers: (X²+3X)·ℯ^(2X) is over in two rounds when
        // the polynomial is differentiated, and drags cubic terms along when it is integrated.
        _ when ContainsVariable(e) && IsPolynomial(e) => 2,
        BinaryExpr { Op: BinaryOp.Power, Left: VariableExpr } => 2,
        FunctionExpr
        {
            Function: FunctionKind.Sin or FunctionKind.Cos or FunctionKind.Tan
            or FunctionKind.Sinh or FunctionKind.Cosh or FunctionKind.Tanh
        } => 3,
        FunctionExpr { Function: FunctionKind.Exp } => 4,
        BinaryExpr { Op: BinaryOp.Power } => 4,
        // A constant belongs in dv, never in u.
        NumberExpr or ConstantExpr => 9,
        _ => 5,
    };
}
