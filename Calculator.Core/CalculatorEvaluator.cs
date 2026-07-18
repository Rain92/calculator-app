using System.Text.RegularExpressions;

namespace Calculator.Core;

/// <summary>
/// The pure, UI-independent side of the calculator: expression evaluation,
/// implicit-multiplication insertion, factorial handling, rounding and number
/// formatting. Everything here is a pure function of its inputs (no MAUI types),
/// which is what makes it unit-testable on a headless host.
/// </summary>
public static class CalculatorEvaluator
{
    // Rounding precision to eliminate floating point noise.
    private const int RoundingDigits = 12;

    public static double EvaluateExpression(string expr, bool useRadians)
    {
        if (string.IsNullOrWhiteSpace(expr))
            return 0;

        // Handle factorial
        expr = ProcessFactorials(expr, useRadians);

        // Insert implicit multiplication
        expr = InsertImplicitMultiplication(expr);

        // Evaluate using recursive descent parser (constants π and ℯ handled directly by parser)
        var parser = new ExpressionParser(expr, useRadians);
        double result = parser.Parse();

        // Round to eliminate floating point noise
        return RoundResult(result);
    }

    public static double RoundResult(double value)
    {
        if (value == 0) return 0;
        if (double.IsNaN(value) || double.IsInfinity(value)) return value;

        // If the value is extremely small, treat it as zero (floating point noise from trig etc.)
        if (Math.Abs(value) < 1e-14)
            return 0;

        // Round to N significant digits to eliminate floating point noise
        double magnitude = Math.Floor(Math.Log10(Math.Abs(value))) + 1;
        double scale = Math.Pow(10, RoundingDigits - magnitude);
        return Math.Round(value * scale) / scale;
    }

    public static string InsertImplicitMultiplication(string expr)
    {
        // Insert '*' for implicit multiplication at token boundaries:
        //   2sin(...) -> 2*sin(...        2(...) -> 2*(...        2π -> 2*π
        //   )2 -> )*2   )sin -> )*sin   )( -> )*(   )π -> )*π
        //   π2 -> π*2   πe -> π*ℯ
        //
        // This is token-aware: it walks whole tokens (numbers, function names,
        // constants, parens) so it never inserts '*' INSIDE a token. The previous
        // char-by-char version treated the digit '0' in 'log10(' as a number followed
        // by '(', producing 'log10*(' and breaking every Log call.
        var result = new System.Text.StringBuilder();
        int n = expr.Length;
        int i = 0;

        static bool IsConstant(char c) => c == 'π' || c == 'ℯ';

        while (i < n)
        {
            char c = expr[i];

            // Number token: digits/dots, plus an optional scientific-notation E[+/-]digits.
            if (char.IsDigit(c) || c == '.')
            {
                int start = i;
                while (i < n && (char.IsDigit(expr[i]) || expr[i] == '.')) i++;
                if (i < n && (expr[i] == 'E' || expr[i] == 'e'))
                {
                    int j = i + 1;
                    if (j < n && (expr[j] == '+' || expr[j] == '-')) j++;
                    if (j < n && char.IsDigit(expr[j]))
                    {
                        while (j < n && char.IsDigit(expr[j])) j++;
                        i = j;
                    }
                }
                result.Append(expr.AsSpan(start, i - start));
                if (i < n && (expr[i] == '(' || char.IsLetter(expr[i]) || IsConstant(expr[i])))
                    result.Append('*');
                continue;
            }

            // Function-name token: letters, and — importantly — any digits that follow
            // when the run is immediately followed by '(' (so 'log10(' stays together as
            // a single function name rather than being split into 'log' + number '10').
            if (char.IsLetter(c) && !IsConstant(c))
            {
                int start = i;
                while (i < n && char.IsLetter(expr[i]) && !IsConstant(expr[i])) i++;
                if (i < n && char.IsDigit(expr[i]))
                {
                    while (i < n && char.IsDigit(expr[i])) i++;
                }
                result.Append(expr.AsSpan(start, i - start));
                continue;
            }

            // Close paren: implicit '*' before a following digit/letter/'('/constant.
            if (c == ')')
            {
                result.Append(')');
                i++;
                if (i < n && (char.IsDigit(expr[i]) || char.IsLetter(expr[i]) || expr[i] == '(' || IsConstant(expr[i])))
                    result.Append('*');
                continue;
            }

            // Constant (π / ℯ): implicit '*' before a following digit/letter/'('/constant.
            if (IsConstant(c))
            {
                result.Append(c);
                i++;
                if (i < n && (char.IsDigit(expr[i]) || expr[i] == '(' || char.IsLetter(expr[i]) || IsConstant(expr[i])))
                    result.Append('*');
                continue;
            }

            // Everything else (operators, '(', ',', '^', '!', 'E') — pass through.
            result.Append(c);
            i++;
        }
        return result.ToString();
    }

    public static string ProcessFactorials(string expr, bool useRadians)
    {
        // A factorial is '!' preceded by a "factorial argument": either a balanced
        // (...) group (so '(3)!' and '(2+1)!' work) or a numeric literal (including
        // scientific notation). We match and replace ONE factorial at a time, then
        // re-scan, so nested '!!' resolves innermost-first ((3!)! = 6! = 720).
        //
        // The argument is evaluated through the full pipeline, then we require it to
        // be a non-negative integer — non-integer factorials (2.5!) and negative
        // factorials ((-1)!) throw instead of silently producing garbage.
        string argPattern =
            @"(?<arg>" +
            @"\((?:[^()]|\((?<Depth>)|\)(?<-Depth>))*(?(Depth)(?!))\)" + // balanced parens group
            @"|" +
            @"[\d.]+(?:[eE][-+]?\d+)?" +                                  // a number literal
            @")(?<op>!)";
        var fac = new Regex(argPattern);
        while (fac.IsMatch(expr))
        {
            expr = fac.Replace(expr, match =>
            {
                string arg = match.Groups["arg"].Value;
                double val;
                try { val = EvaluateExpression(arg, useRadians); }
                catch { throw new FormatException("Invalid factorial argument"); }

                double rounded = Math.Round(val);
                if (val < 0 || Math.Abs(val - rounded) > 1e-12)
                    throw new FormatException("Factorial requires a non-negative integer");

                return Factorial((int)rounded).ToString("G15", System.Globalization.CultureInfo.InvariantCulture);
            }, 1);
        }
        return expr;
    }

    public static double Factorial(int n)
    {
        if (n < 0) throw new ArgumentException("Negative factorial");
        if (n <= 1) return 1;
        double result = 1;
        for (int i = 2; i <= n; i++)
            result *= i;
        return result;
    }

    // Permutations: nPr = n! / (n-r)!. Both arguments must be non-negative integers with r ≤ n.
    // Mirrors factorial's strictness (non-integer / negative / r>n → FormatException) so the
    // user gets a Math ERROR rather than a silently wrong result.
    public static double Permutation(double n, double r)
    {
        int ni = RequireNonNegativeInteger(n, nameof(n));
        int ri = RequireNonNegativeInteger(r, nameof(r));
        if (ri > ni) throw new FormatException("nPr requires r ≤ n");
        return Factorial(ni) / Factorial(ni - ri);
    }

    // Combinations: nCr = n! / (r! (n-r)!). Same integer/range constraints as nPr.
    public static double Combination(double n, double r)
    {
        int ni = RequireNonNegativeInteger(n, nameof(n));
        int ri = RequireNonNegativeInteger(r, nameof(r));
        if (ri > ni) throw new FormatException("nCr requires r ≤ n");
        return Factorial(ni) / (Factorial(ri) * Factorial(ni - ri));
    }

    private static int RequireNonNegativeInteger(double value, string name)
    {
        if (value < 0) throw new FormatException($"{name} must be non-negative");
        double rounded = Math.Round(value);
        if (Math.Abs(value - rounded) > 1e-12)
            throw new FormatException($"{name} must be an integer");
        return (int)rounded;
    }

    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value)) return "Math ERROR";
        if (double.IsInfinity(value)) return "Math ERROR";

        // Round for display
        value = RoundResult(value);

        if (value == 0) return "0";
        if (Math.Abs(value) < 1e15 && Math.Abs(value) > 1e-10 && value == Math.Truncate(value))
            return ((long)value).ToString();
        if (Math.Abs(value) < 1e15 && Math.Abs(value) > 1e-10)
            return value.ToString("G10");
        return value.ToString("G10");
    }
}

/// <summary>
/// Recursive descent expression parser with implicit multiplication and scientific functions.
/// </summary>
public class ExpressionParser
{
    private readonly string _expr;
    private int _pos;
    private readonly bool _useRadians;

    public ExpressionParser(string expr, bool useRadians)
    {
        _expr = expr.Replace(" ", "");
        _pos = 0;
        _useRadians = useRadians;
    }

    public double Parse()
    {
        double result = ParseAddSubtract();
        if (_pos < _expr.Length)
            throw new FormatException($"Unexpected character at position {_pos}: '{_expr[_pos]}'");
        return result;
    }

    private double ParseAddSubtract()
    {
        double left = ParseMultiplyDivide();
        while (_pos < _expr.Length)
        {
            char op = _expr[_pos];
            if (op != '+' && op != '-') break;
            _pos++;
            double right = ParseMultiplyDivide();
            left = op == '+' ? left + right : left - right;
        }
        return left;
    }

    private double ParseMultiplyDivide()
    {
        double left = ParsePower();
        while (_pos < _expr.Length)
        {
            char op = _expr[_pos];
            if (op != '*' && op != '/' && op != '%') break;
            _pos++;
            double right = ParsePower();
            left = op switch
            {
                '*' => left * right,
                '/' => left / right,
                '%' => left % right,
                _ => left
            };
        }
        return left;
    }

    private double ParsePower()
    {
        double baseVal = ParseUnary();
        if (_pos < _expr.Length && _expr[_pos] == '^')
        {
            _pos++;
            // Right-associative: 2^3^2 parses as 2^(3^2) = 512. Recursing here (rather
            // than calling ParseUnary for the exponent) is what lets the exponent itself
            // contain another '^'. The base still goes through ParseUnary so a leading
            // sign like 2^-1 is handled by ParseUnary's recursion into ParsePrimary.
            double exp = ParsePower();
            return Math.Pow(baseVal, exp);
        }
        return baseVal;
    }

    private double ParseUnary()
    {
        if (_pos < _expr.Length && _expr[_pos] == '-')
        {
            _pos++;
            return -ParseUnary();
        }
        if (_pos < _expr.Length && _expr[_pos] == '+')
        {
            _pos++;
            return ParseUnary();
        }
        return ParsePrimary();
    }

    private double ParsePrimary()
    {
        if (_pos < _expr.Length && _expr[_pos] == '(')
        {
            _pos++;
            double result = ParseAddSubtract();
            if (_pos < _expr.Length && _expr[_pos] == ')')
                _pos++;
            return result;
        }

        // Two-argument functions
        if (TryParseTwoArgFunction("logbase", out double lbBase, out double lbVal))
            return Math.Log(lbVal, lbBase);
        if (TryParseTwoArgFunction("nthroot", out double nthN, out double nthVal))
            return Math.Pow(nthVal, 1.0 / nthN);
        if (TryParseTwoArgFunction("npr", out double nprN, out double nprR))
            return CalculatorEvaluator.Permutation(nprN, nprR);
        if (TryParseTwoArgFunction("ncr", out double ncrN, out double ncrR))
            return CalculatorEvaluator.Combination(ncrN, ncrR);

        // Single-argument functions - order matters (longer prefixes first)
        if (TryParseFunction("asinh", out double asinhR)) return Math.Asinh(asinhR);
        if (TryParseFunction("acosh", out double acoshR)) return Math.Acosh(acoshR);
        if (TryParseFunction("atanh", out double atanhR)) return Math.Atanh(atanhR);
        if (TryParseFunction("asin", out double asinR))
            return _useRadians ? Math.Asin(asinR) : Math.Asin(asinR) * 180.0 / Math.PI;
        if (TryParseFunction("acos", out double acosR))
            return _useRadians ? Math.Acos(acosR) : Math.Acos(acosR) * 180.0 / Math.PI;
        if (TryParseFunction("atan", out double atanR))
            return _useRadians ? Math.Atan(atanR) : Math.Atan(atanR) * 180.0 / Math.PI;
        if (TryParseFunction("sinh", out double sinhR)) return Math.Sinh(sinhR);
        if (TryParseFunction("cosh", out double coshR)) return Math.Cosh(coshR);
        if (TryParseFunction("tanh", out double tanhR)) return Math.Tanh(tanhR);
        if (TryParseFunction("sin", out double sinR))
        {
            double angle = _useRadians ? sinR : sinR * Math.PI / 180.0;
            return RoundTrig(Math.Sin(angle));
        }
        if (TryParseFunction("cos", out double cosR))
        {
            double angle = _useRadians ? cosR : cosR * Math.PI / 180.0;
            return RoundTrig(Math.Cos(angle));
        }
        if (TryParseFunction("tan", out double tanR))
        {
            double angle = _useRadians ? tanR : tanR * Math.PI / 180.0;
            return RoundTrig(Math.Tan(angle));
        }
        if (TryParseFunction("log10", out double log10R)) return Math.Log10(log10R);
        if (TryParseFunction("sqrt", out double sqrtR)) return Math.Sqrt(sqrtR);
        if (TryParseFunction("cbrt", out double cbrtR)) return Math.Cbrt(cbrtR);
        if (TryParseFunction("abs", out double absR)) return Math.Abs(absR);
        if (TryParseFunction("exp", out double expR)) return Math.Exp(expR);
        if (TryParseFunction("ln", out double lnR)) return Math.Log(lnR);

        // 10^
        if (_pos + 3 <= _expr.Length && _expr.Substring(_pos, 3) == "10^")
        {
            _pos += 3;
            return Math.Pow(10, ParseUnary());
        }

        // Constants
        if (_pos < _expr.Length && _expr[_pos] == 'π')
        {
            _pos++;
            return Math.PI;
        }
        if (_pos < _expr.Length && _expr[_pos] == 'ℯ')
        {
            _pos++;
            return Math.E;
        }

        return ParseNumber();
    }

    private bool TryParseFunction(string name, out double result)
    {
        result = 0;
        if (_pos + name.Length + 1 <= _expr.Length &&
            _expr.Substring(_pos, name.Length + 1) == name + "(")
        {
            _pos += name.Length + 1;
            result = ParseAddSubtract();
            if (_pos < _expr.Length && _expr[_pos] == ')')
                _pos++;
            return true;
        }
        return false;
    }

    private bool TryParseTwoArgFunction(string name, out double arg1, out double arg2)
    {
        arg1 = 0;
        arg2 = 0;
        if (_pos + name.Length + 1 <= _expr.Length &&
            _expr.Substring(_pos, name.Length + 1) == name + "(")
        {
            _pos += name.Length + 1;
            arg1 = ParseAddSubtract();
            if (_pos < _expr.Length && _expr[_pos] == ',')
                _pos++;
            else
                throw new FormatException($"Expected comma in {name}");
            arg2 = ParseAddSubtract();
            if (_pos < _expr.Length && _expr[_pos] == ')')
                _pos++;
            return true;
        }
        return false;
    }

    private double ParseNumber()
    {
        int start = _pos;

        while (_pos < _expr.Length && (char.IsDigit(_expr[_pos]) || _expr[_pos] == '.'))
            _pos++;

        // Scientific notation E
        if (_pos < _expr.Length && (_expr[_pos] == 'E' || _expr[_pos] == 'e'))
        {
            _pos++;
            if (_pos < _expr.Length && (_expr[_pos] == '+' || _expr[_pos] == '-'))
                _pos++;
            while (_pos < _expr.Length && char.IsDigit(_expr[_pos]))
                _pos++;
        }

        if (_pos == start)
            throw new FormatException($"Expected number at position {_pos}");

        string numStr = _expr[start.._pos];
        if (double.TryParse(numStr, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double val))
            return val;

        throw new FormatException($"Invalid number: {numStr}");
    }

    /// <summary>
    /// Rounds trig results to eliminate floating-point noise.
    /// Values very close to zero (like sin(π)) become exactly 0.
    /// Other values are rounded to 14 significant digits.
    /// </summary>
    private static double RoundTrig(double value)
    {
        if (Math.Abs(value) < 1e-14)
            return 0.0;
        // Round to 14 significant digits
        double magnitude = Math.Floor(Math.Log10(Math.Abs(value))) + 1;
        double scale = Math.Pow(10, 14 - magnitude);
        return Math.Round(value * scale) / scale;
    }
}
