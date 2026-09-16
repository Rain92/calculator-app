using System.Globalization;
using System.Numerics;
using Calculator.Core.Editing;
using Calculator.Core.Numerics;

namespace Calculator.Core.Display;

/// <summary>
/// Builds the (read-only) expression tree that renders a result: the exact symbolic form
/// "(2√3 + 3)/3" for S mode, or the decimal "2.154700538" for D mode. Both go through the same
/// layout engine as the input, so results get real fraction bars and radicals too.
/// </summary>
public static class ValueFormatter
{
    /// <summary>Symbolic form is only offered when every integer in it is short enough to read.</summary>
    public const int MaxExactDigits = 10;
    public const int MaxExactTerms = 4;

    public static MathRow ToRow(Value value, bool decimalMode)
    {
        if (!decimalMode && value.Exact is { } exact && CanShowExact(exact))
            return ExactRow(exact);
        return DecimalRow(value);
    }

    public static MathRow TextRow(string text)
    {
        var row = new MathRow();
        row.Add(SymbolNode.PlainText(text));
        return row;
    }

    /// <summary>
    /// Decimal form of a value. An exact rational is formatted from the rational itself, so a
    /// 14-digit integer keeps all of its digits and 200! still gets a mantissa and an exponent
    /// instead of the "Math ERROR" its (infinite) double approximation would produce.
    /// </summary>
    public static MathRow DecimalRow(Value value)
        => TextToRow(value.Exact?.AsRational is { } rational
            ? NumberFormat.FormatExact(rational)
            : NumberFormat.FormatDecimal(value.ToDouble()));

    /// <summary>Decimal form: digits, and "×10ⁿ" for E notation (2.43×10¹⁸ instead of 2.43E+18).</summary>
    public static MathRow DecimalRow(double value) => TextToRow(NumberFormat.FormatDecimal(value));

    private static MathRow TextToRow(string text)
    {
        var row = new MathRow();
        if (text == "Math ERROR") { row.Add(SymbolNode.PlainText(text)); return row; }

        int e = text.IndexOfAny(new[] { 'E', 'e' });
        string mantissa = e < 0 ? text : text[..e];
        AppendDecimalText(row, mantissa);
        if (e >= 0)
        {
            var exp10 = new Exp10Node();
            string exponent = text[(e + 1)..].TrimStart('+');
            bool negative = exponent.StartsWith('-');
            exponent = exponent.TrimStart('-').TrimStart('0');
            if (exponent.Length == 0) exponent = "0";
            if (negative) exp10.Exponent.Add(SymbolNode.Operator(SymbolKind.Minus));
            AppendDigits(exp10.Exponent, exponent);
            row.Add(exp10);
        }
        return row;
    }

    private static void AppendDecimalText(MathRow row, string text)
    {
        foreach (char c in text)
        {
            if (c == '-') row.Add(SymbolNode.Operator(SymbolKind.Minus));
            else if (c == '.') row.Add(SymbolNode.Point());
            else row.Add(SymbolNode.Digit(c));
        }
    }

    private static void AppendDigits(MathRow row, string digits)
    {
        foreach (char c in digits) row.Add(SymbolNode.Digit(c));
    }

    private static void AppendInteger(MathRow row, BigInteger n)
        => AppendDigits(row, BigInteger.Abs(n).ToString(CultureInfo.InvariantCulture));

    public static bool CanShowExact(Exact exact)
    {
        if (exact.IsZero) return true;
        if (exact.Terms.Count > MaxExactTerms) return false;
        var common = CommonDenominator(exact);
        if (IntegerMath.DigitCount(common) > MaxExactDigits) return false;
        foreach (var t in exact.Terms)
        {
            var n = t.Coefficient * new BigRational(common);
            if (IntegerMath.DigitCount(n.Numerator) > MaxExactDigits) return false;
            if (IntegerMath.DigitCount(t.Radicand) > MaxExactDigits) return false;
        }
        return true;
    }

    private static BigInteger CommonDenominator(Exact exact)
    {
        BigInteger lcm = BigInteger.One;
        foreach (var t in exact.Terms) lcm = IntegerMath.Lcm(lcm, t.Coefficient.Denominator);
        return lcm;
    }

    /// <summary>
    /// Layout of an exact value: a leading "−" if every term is negative, then all terms over
    /// one common denominator (as a fraction when it is not 1). Each term is "n√r π^k" with the
    /// coefficient omitted when it is 1 and a symbol follows.
    /// </summary>
    public static MathRow ExactRow(Exact exact)
    {
        var row = new MathRow();
        if (exact.IsZero)
        {
            row.Add(SymbolNode.Digit('0'));
            return row;
        }

        var terms = exact.Terms;
        var common = CommonDenominator(exact);
        // A leading "−" in front of the whole value is only unambiguous when the value is a single
        // term or a fraction (the bar groups the numerator): −(√6+√2)/4 is fine, but "−1+√2" for
        // −1−√2 would read wrong, so multi-term sums keep their signs per term.
        if (terms.All(t => t.Coefficient.IsNegative) && (terms.Count == 1 || !common.IsOne))
        {
            row.Add(SymbolNode.Operator(SymbolKind.Minus));
            exact = -exact;
            terms = exact.Terms;
        }
        FractionNode? fraction = common.IsOne ? null : new FractionNode();
        var numerator = fraction?.Numerator ?? row;

        for (int i = 0; i < terms.Count; i++)
        {
            var t = terms[i];
            var n = (t.Coefficient * new BigRational(common)).Numerator;
            if (n.Sign < 0) numerator.Add(SymbolNode.Operator(SymbolKind.Minus));
            else if (i > 0) numerator.Add(SymbolNode.Operator(SymbolKind.Plus));

            bool hasSymbol = !t.Radicand.IsOne || t.PiPower > 0;
            if (!hasSymbol || !BigInteger.Abs(n).IsOne) AppendInteger(numerator, n);
            if (!t.Radicand.IsOne)
            {
                var root = new RootNode(withIndex: false);
                AppendInteger(root.Radicand, t.Radicand);
                numerator.Add(root);
            }
            if (t.PiPower > 0)
            {
                numerator.Add(SymbolNode.Pi());
                if (t.PiPower > 1)
                {
                    var power = new PowerNode();
                    AppendInteger(power.Exponent, t.PiPower);
                    numerator.Add(power);
                }
            }
        }

        if (fraction is not null)
        {
            AppendInteger(fraction.Denominator, common);
            row.Add(fraction);
        }
        return row;
    }
}
