using System.Numerics;

namespace Calculator.Core.Numerics;

/// <summary>Integer number theory helpers used to keep radicals in simplest form.</summary>
public static class IntegerMath
{
    // Trial division bound. Anything left after removing all primes below this is either prime,
    // a perfect square, or (if small enough) a product of at most two large primes.
    private const int TrialLimit = 10_007;
    private static readonly BigInteger TrialLimitCubed = BigInteger.Pow(TrialLimit, 3);
    private static readonly uint[] TrialPrimes = PrimesUpTo(TrialLimit);

    private static uint[] PrimesUpTo(int limit)
    {
        var composite = new bool[limit + 1];
        var primes = new List<uint>();
        for (int p = 2; p <= limit; p++)
        {
            if (composite[p]) continue;
            primes.Add((uint)p);
            for (long multiple = (long)p * p; multiple <= limit; multiple += p) composite[multiple] = true;
        }
        return primes.ToArray();
    }

    public static int DigitCount(BigInteger n)
    {
        n = BigInteger.Abs(n);
        if (n.IsZero) return 1;
        int count = 0;
        // Estimate via bit length, then correct — BigInteger.Log10 is not exact near powers of ten.
        int estimate = Math.Max(1, (int)(n.GetBitLength() * 0.30103));
        var pow = BigInteger.Pow(10, estimate - 1);
        count = estimate;
        while (pow > n) { pow /= 10; count--; }
        while (pow * 10 <= n) { pow *= 10; count++; }
        return count;
    }

    public static BigInteger Lcm(BigInteger a, BigInteger b)
    {
        if (a.IsZero || b.IsZero) return BigInteger.Zero;
        return BigInteger.Abs(a * b) / BigInteger.GreatestCommonDivisor(a, b);
    }

    /// <summary>Floor of the k-th root of n (n ≥ 0, k ≥ 1), computed exactly via Newton iteration.</summary>
    public static BigInteger IntegerRoot(BigInteger n, int k)
    {
        if (n.Sign < 0) throw new ArgumentOutOfRangeException(nameof(n));
        if (k < 1) throw new ArgumentOutOfRangeException(nameof(k));
        if (n.IsZero || n.IsOne || k == 1) return n;

        // Initial guess from bit length: 2^ceil(bits/k) is ≥ the true root.
        long bits = n.GetBitLength();
        var x = BigInteger.One << (int)((bits + k - 1) / k);
        while (true)
        {
            // x_{i+1} = ((k-1)·x + n / x^(k-1)) / k — monotone decreasing from above.
            var next = ((k - 1) * x + n / BigInteger.Pow(x, k - 1)) / k;
            if (next >= x) return x;
            x = next;
        }
    }

    public static bool IsPerfectPower(BigInteger n, int k, out BigInteger root)
    {
        root = BigInteger.Zero;
        if (n.Sign < 0)
        {
            if (k % 2 == 0) return false;
            if (!IsPerfectPower(-n, k, out var r)) return false;
            root = -r;
            return true;
        }
        var candidate = IntegerRoot(n, k);
        if (BigInteger.Pow(candidate, k) != n) return false;
        root = candidate;
        return true;
    }

    /// <summary>
    /// Write n = square² · free with free square-free. Returns false when n is too large to
    /// factor safely (the caller then treats the value as inexact rather than stalling).
    /// </summary>
    public static bool TrySquarefreeDecompose(BigInteger n, out BigInteger square, out BigInteger free)
    {
        square = BigInteger.One;
        free = BigInteger.One;
        if (n.Sign <= 0) return false;
        if (n.IsOne) return true;

        var m = n;
        int next = 0;
        for (; next < TrialPrimes.Length && m > ulong.MaxValue; next++)
        {
            uint p = TrialPrimes[next];
            int e = 0;
            while ((m % p).IsZero) { m /= p; e++; }
            if (e >= 2) square *= BigInteger.Pow(p, e / 2);
            if (e % 2 == 1) free *= p;
        }

        // The same loop on machine words. Nearly every radicand gets here straight away, and this
        // runs for every √ in every term of a Σ.
        bool exhausted = false; // true when m < p² for the last p tried (so m is 1 or prime)
        if (m <= ulong.MaxValue)
        {
            ulong small = (ulong)m;
            for (; next < TrialPrimes.Length; next++)
            {
                ulong p = TrialPrimes[next];
                if (p * p > small) { exhausted = true; break; }
                int e = 0;
                while (small % p == 0) { small /= p; e++; }
                if (e >= 2) square *= BigInteger.Pow(p, e / 2);
                if (e % 2 == 1) free *= p;
            }
            m = small;
        }

        if (m.IsOne) return true;
        if (exhausted)
        {
            free *= m; // a single prime
            return true;
        }

        // m has no prime factor below TrialLimit.
        var r = IntegerRoot(m, 2);
        if (r * r == m)
        {
            square *= r;
            return true;
        }
        if (m < TrialLimitCubed)
        {
            // At most two prime factors and not a square ⇒ square-free.
            free *= m;
            return true;
        }
        return false;
    }
}
