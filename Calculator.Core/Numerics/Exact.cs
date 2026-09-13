using System.Globalization;
using System.Numerics;
using System.Text;

namespace Calculator.Core.Numerics;

/// <summary>One term of an <see cref="Exact"/> value: Coefficient · √Radicand · π^PiPower.</summary>
public readonly record struct ExactTerm(BigRational Coefficient, BigInteger Radicand, int PiPower)
{
    public bool IsRational => Radicand.IsOne && PiPower == 0;

    public double ToDouble()
    {
        double v = Coefficient.ToDouble();
        if (!Radicand.IsOne) v *= Math.Sqrt((double)Radicand);
        if (PiPower != 0) v *= Math.Pow(Math.PI, PiPower);
        return v;
    }
}

/// <summary>
/// A symbolic number of the form Σ qᵢ·√rᵢ·π^kᵢ with rational qᵢ and square-free rᵢ — the
/// "natural display" subset a scientific calculator shows exactly (fractions, surds, multiples
/// of π). Operations that leave this set return null so the caller can fall back to a double.
/// Instances are immutable and kept canonical (sorted, like terms merged, no zero terms), so
/// structural equality is value equality.
/// </summary>
public sealed class Exact : IEquatable<Exact>
{
    public static readonly Exact Zero = new(Array.Empty<ExactTerm>());
    public static readonly Exact One = FromRational(BigRational.One);
    public static readonly Exact Pi = new(new[] { new ExactTerm(BigRational.One, BigInteger.One, 1) });

    // Complexity guards: past these the value is still correct but no longer worth keeping
    // exact (it can never be displayed symbolically and BigInteger growth would become costly).
    private const int MaxTerms = 8;
    private const int MaxDigits = 40;
    private const int MaxPiPower = 6;

    private readonly ExactTerm[] _terms;

    private Exact(ExactTerm[] canonicalTerms) => _terms = canonicalTerms;

    public IReadOnlyList<ExactTerm> Terms => _terms;

    public static Exact FromRational(BigRational r)
        => r.IsZero ? Zero : new Exact(new[] { new ExactTerm(r, BigInteger.One, 0) });

    public static Exact FromInteger(BigInteger n) => FromRational(new BigRational(n));

    /// <summary>√n for a non-negative integer n, simplified (√12 → 2√3). Null when n is too large to factor.</summary>
    public static Exact? Sqrt(BigInteger n)
    {
        if (n.Sign < 0) throw new MathErrorException("Square root of a negative number");
        if (n.IsZero) return Zero;
        if (!IntegerMath.TrySquarefreeDecompose(n, out var square, out var free)) return null;
        return new Exact(new[] { new ExactTerm(new BigRational(square), free, 0) });
    }

    public static Exact FromTerms(IEnumerable<ExactTerm> terms)
    {
        var merged = new Dictionary<(int, BigInteger), BigRational>();
        foreach (var t in terms)
        {
            if (t.Coefficient.IsZero) continue;
            var key = (t.PiPower, t.Radicand);
            merged[key] = merged.TryGetValue(key, out var existing) ? existing + t.Coefficient : t.Coefficient;
        }
        var list = merged
            .Where(kv => !kv.Value.IsZero)
            .Select(kv => new ExactTerm(kv.Value, kv.Key.Item2, kv.Key.Item1))
            .OrderBy(t => t.PiPower)
            .ThenBy(t => t.Radicand)
            .ToArray();
        return list.Length == 0 ? Zero : new Exact(list);
    }

    public bool IsZero => _terms.Length == 0;
    public bool IsRational => IsZero || (_terms.Length == 1 && _terms[0].IsRational);
    public BigRational? AsRational => IsZero ? BigRational.Zero : IsRational ? _terms[0].Coefficient : null;
    public bool IsInteger => AsRational is { IsInteger: true };

    /// <summary>Sign of the value. Exact for single terms; numeric for sums of surds.</summary>
    public int Sign
    {
        get
        {
            if (IsZero) return 0;
            if (_terms.Length == 1) return _terms[0].Coefficient.Sign;
            return Math.Sign(ToDouble());
        }
    }

    public bool IsWithinBounds
    {
        get
        {
            if (_terms.Length > MaxTerms) return false;
            foreach (var t in _terms)
            {
                if (t.PiPower > MaxPiPower) return false;
                if (IntegerMath.DigitCount(t.Coefficient.Numerator) > MaxDigits) return false;
                if (IntegerMath.DigitCount(t.Coefficient.Denominator) > MaxDigits) return false;
                if (IntegerMath.DigitCount(t.Radicand) > MaxDigits) return false;
            }
            return true;
        }
    }

    public double ToDouble()
    {
        double sum = 0;
        foreach (var t in _terms) sum += t.ToDouble();
        return sum;
    }

    // ----- arithmetic -----

    public static Exact operator +(Exact a, Exact b) => FromTerms(a._terms.Concat(b._terms));
    public static Exact operator -(Exact a) => FromTerms(a._terms.Select(t => t with { Coefficient = -t.Coefficient }));
    public static Exact operator -(Exact a, Exact b) => a + (-b);

    public static Exact operator *(Exact a, Exact b)
    {
        var products = new List<ExactTerm>(a._terms.Length * b._terms.Length);
        foreach (var x in a._terms)
            foreach (var y in b._terms)
                products.Add(MultiplyTerms(x, y));
        return FromTerms(products);
    }

    private static ExactTerm MultiplyTerms(ExactTerm x, ExactTerm y)
    {
        // √r₁·√r₂ = g·√((r₁/g)(r₂/g)) with g = gcd(r₁, r₂); both inputs are square-free, so the
        // remaining radicand is square-free too.
        var g = BigInteger.GreatestCommonDivisor(x.Radicand, y.Radicand);
        var radicand = (x.Radicand / g) * (y.Radicand / g);
        var coef = x.Coefficient * y.Coefficient * new BigRational(g);
        return new ExactTerm(coef, radicand, x.PiPower + y.PiPower);
    }

    /// <summary>a / b, or null when the quotient leaves the representable set.</summary>
    public static Exact? TryDivide(Exact a, Exact b)
    {
        if (b.IsZero) throw new MathErrorException("Division by zero");
        if (a.IsZero) return Zero;

        if (b._terms.Length == 1)
        {
            var d = b._terms[0];
            var result = new List<ExactTerm>(a._terms.Length);
            foreach (var t in a._terms)
            {
                int pi = t.PiPower - d.PiPower;
                if (pi < 0) return null; // 1/π is not representable
                // √rₜ / √r_d = √(rₜ·r_d) / r_d
                var g = BigInteger.GreatestCommonDivisor(t.Radicand, d.Radicand);
                var radicand = (t.Radicand / g) * (d.Radicand / g);
                var coef = t.Coefficient / d.Coefficient * new BigRational(g, d.Radicand);
                result.Add(new ExactTerm(coef, radicand, pi));
            }
            return FromTerms(result);
        }

        if (b._terms.Length == 2 && b._terms[0].PiPower == b._terms[1].PiPower)
        {
            // Rationalise with the conjugate: (t₁ + t₂)(t₁ − t₂) = t₁² − t₂², a single term.
            var conjugate = FromTerms(new[] { b._terms[0], b._terms[1] with { Coefficient = -b._terms[1].Coefficient } });
            var denominator = b * conjugate;
            if (denominator._terms.Length != 1) return null;
            return TryDivide(a * conjugate, denominator);
        }

        return null;
    }

    /// <summary>√a, or null when the result would be a nested radical. Throws for negative a.</summary>
    public static Exact? TrySqrt(Exact a)
    {
        if (a.IsZero) return Zero;
        if (a.Sign < 0) throw new MathErrorException("Square root of a negative number");
        if (a._terms.Length != 1) return null;
        var t = a._terms[0];
        if (t.PiPower != 0 || !t.Radicand.IsOne) return null;
        // √(p/q) = √(p·q) / q
        var pq = t.Coefficient.Numerator * t.Coefficient.Denominator;
        var root = Sqrt(pq);
        if (root == null) return null;
        return TryDivide(root, FromInteger(t.Coefficient.Denominator));
    }

    /// <summary>a^k for a non-negative integer k, or null when the result grows out of bounds.</summary>
    public static Exact? TryPowInt(Exact a, int k)
    {
        if (k < 0) throw new ArgumentOutOfRangeException(nameof(k));
        var result = One;
        var square = a;
        while (k > 0)
        {
            if ((k & 1) == 1)
            {
                result *= square;
                if (!result.IsWithinBounds) return null;
            }
            k >>= 1;
            if (k > 0)
            {
                square *= square;
                if (!square.IsWithinBounds) return null;
            }
        }
        return result;
    }

    /// <summary>The exact n-th root of a non-negative rational, or null if it is irrational.</summary>
    public static Exact? TryNthRoot(Exact a, int n)
    {
        if (n < 1) throw new ArgumentOutOfRangeException(nameof(n));
        if (a.IsZero) return Zero;
        if (a.AsRational is not { } r) return null;
        if (r.IsNegative) throw new MathErrorException("Root of a negative number");
        if (!IntegerMath.IsPerfectPower(r.Numerator, n, out var num)) return null;
        if (!IntegerMath.IsPerfectPower(r.Denominator, n, out var den)) return null;
        return FromRational(new BigRational(num, den));
    }

    // ----- equality -----

    public bool Equals(Exact? other)
    {
        if (other is null || other._terms.Length != _terms.Length) return false;
        for (int i = 0; i < _terms.Length; i++)
            if (!_terms[i].Equals(other._terms[i])) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is Exact e && Equals(e);

    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach (var t in _terms) h.Add(t);
        return h.ToHashCode();
    }

    /// <summary>Debug/test representation, e.g. "1/2 + 2√3 − 1/4π".</summary>
    public override string ToString()
    {
        if (IsZero) return "0";
        var sb = new StringBuilder();
        for (int i = 0; i < _terms.Length; i++)
        {
            var t = _terms[i];
            var c = t.Coefficient;
            if (i > 0) sb.Append(c.IsNegative ? " - " : " + ");
            else if (c.IsNegative) sb.Append('-');
            var mag = c.Abs();
            bool hasSymbol = !t.Radicand.IsOne || t.PiPower != 0;
            if (!mag.IsOne || !hasSymbol)
                sb.Append(mag.ToString());
            if (!t.Radicand.IsOne) sb.Append('√').Append(t.Radicand.ToString(CultureInfo.InvariantCulture));
            if (t.PiPower == 1) sb.Append('π');
            else if (t.PiPower > 1) sb.Append("π^").Append(t.PiPower.ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
