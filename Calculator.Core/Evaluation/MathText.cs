using System.Text;
using Calculator.Core.Editing;

namespace Calculator.Core.Evaluation;

/// <summary>
/// Linear text form of an editor tree, used by tests and debugging: "2+3*4", "sqrt(2)",
/// "nthroot(3,8)", "frac(1,2)", "2^3", "1.5E-2", "logbase(2,8)", "npr(8,2)", "50%",
/// "sum(1,10,X)", "prod(1,5,X)", "deriv(2,X^2)", "integral(0,1,X)". The app itself
/// never goes through text — buttons build the tree directly — but a readable round-trip makes
/// the parser and editor easy to assert against.
/// </summary>
public static class MathText
{
    private static readonly Dictionary<string, FunctionKind> Functions = new(StringComparer.Ordinal)
    {
        ["sin"] = FunctionKind.Sin, ["cos"] = FunctionKind.Cos, ["tan"] = FunctionKind.Tan,
        ["asin"] = FunctionKind.Asin, ["acos"] = FunctionKind.Acos, ["atan"] = FunctionKind.Atan,
        ["sinh"] = FunctionKind.Sinh, ["cosh"] = FunctionKind.Cosh, ["tanh"] = FunctionKind.Tanh,
        ["asinh"] = FunctionKind.Asinh, ["acosh"] = FunctionKind.Acosh, ["atanh"] = FunctionKind.Atanh,
        ["log10"] = FunctionKind.Log10, ["log"] = FunctionKind.Log10, ["ln"] = FunctionKind.Ln,
        ["exp"] = FunctionKind.Exp, ["abs"] = FunctionKind.Abs,
    };

    public static MathRow Parse(string text)
    {
        var row = new MathRow();
        new Reader(text).ParseInto(row);
        return row;
    }

    private sealed class Reader
    {
        private readonly string _s;
        private int _i;

        public Reader(string s) => _s = s;

        private char? Peek(int ahead = 0) => _i + ahead < _s.Length ? _s[_i + ahead] : null;

        public void ParseInto(MathRow row)
        {
            while (_i < _s.Length)
            {
                char c = _s[_i];
                if (char.IsWhiteSpace(c)) { _i++; continue; }
                // The writer spells an empty box "▢"; reading it back leaves the box empty, which
                // is what makes "deriv(▢,X^2)" round-trip as an indefinite derivative.
                if (c == '▢') { _i++; continue; }
                if (char.IsAsciiDigit(c)) { row.Add(SymbolNode.Digit(c)); _i++; continue; }
                switch (c)
                {
                    case '.': row.Add(SymbolNode.Point()); _i++; continue;
                    case '+': row.Add(SymbolNode.Operator(SymbolKind.Plus)); _i++; continue;
                    case '-': case '−': row.Add(SymbolNode.Operator(SymbolKind.Minus)); _i++; continue;
                    case '*': case '×': row.Add(SymbolNode.Operator(SymbolKind.Times)); _i++; continue;
                    case '/': case '÷': row.Add(SymbolNode.Operator(SymbolKind.Divide)); _i++; continue;
                    case '%': row.Add(SymbolNode.Operator(SymbolKind.Percent)); _i++; continue;
                    case '!': row.Add(SymbolNode.Operator(SymbolKind.Factorial)); _i++; continue;
                    case '(': row.Add(SymbolNode.Operator(SymbolKind.OpenParen)); _i++; continue;
                    case ')': row.Add(SymbolNode.Operator(SymbolKind.CloseParen)); _i++; continue;
                    case ',': row.Add(SymbolNode.Operator(SymbolKind.Comma)); _i++; continue;
                    case 'π': row.Add(SymbolNode.Pi()); _i++; continue;
                    case 'ℯ': row.Add(SymbolNode.Euler()); _i++; continue;
                    // The writer emits these as bare "P" and "C" (5P2), which the identifier path
                    // below would read as the name "P2". No function name starts with a capital.
                    case 'P': row.Add(SymbolNode.Operator(SymbolKind.Permutation)); _i++; continue;
                    case 'C': row.Add(SymbolNode.Operator(SymbolKind.Combination)); _i++; continue;
                    case '^':
                        _i++;
                        var power = new PowerNode();
                        ParseExponentInto(power.Exponent);
                        row.Add(power);
                        continue;
                    case 'E' when Peek(1) == '(':
                    {
                        _i++;
                        var args = ParseArguments(1);
                        var node = new Exp10Node();
                        args[0].MoveInto(node.Exponent);
                        row.Add(node);
                        continue;
                    }
                    case 'E' when Peek(1) is { } n1 && (char.IsAsciiDigit(n1) || ((n1 == '+' || n1 == '-') && Peek(2) is { } n2 && char.IsAsciiDigit(n2))):
                        _i++;
                        var exp10 = new Exp10Node();
                        if (Peek() == '-') { exp10.Exponent.Add(SymbolNode.Operator(SymbolKind.Minus)); _i++; }
                        else if (Peek() == '+') _i++;
                        while (Peek() is { } d && char.IsAsciiDigit(d)) { exp10.Exponent.Add(SymbolNode.Digit(d)); _i++; }
                        row.Add(exp10);
                        continue;
                }
                if (char.IsLetter(c))
                {
                    ParseIdentifier(row);
                    continue;
                }
                throw new FormatException($"Unexpected character '{c}' at {_i}");
            }
        }

        private void ParseIdentifier(MathRow row)
        {
            int start = _i;
            while (Peek() is { } ch && (char.IsLetterOrDigit(ch))) _i++;
            string name = _s[start.._i];

            switch (name)
            {
                case "Ans": row.Add(SymbolNode.Ans()); return;
                case "X": row.Add(SymbolNode.Variable()); return;
                case "sum": case "prod":
                {
                    var args = ParseArguments(3);
                    var sum = new SumNode(isProduct: name == "prod");
                    args[0].MoveInto(sum.Lower);
                    args[1].MoveInto(sum.Upper);
                    args[2].MoveInto(sum.Body);
                    row.Add(sum);
                    return;
                }
                case "deriv":
                {
                    var args = ParseArguments(2);
                    var d = new DerivativeNode();
                    args[0].MoveInto(d.Point);
                    args[1].MoveInto(d.Body);
                    row.Add(d);
                    return;
                }
                case "integral":
                {
                    var args = ParseArguments(3);
                    var integral = new IntegralNode();
                    args[0].MoveInto(integral.Lower);
                    args[1].MoveInto(integral.Upper);
                    args[2].MoveInto(integral.Integrand);
                    row.Add(integral);
                    return;
                }
                case "e": row.Add(SymbolNode.Euler()); return;
                case "pi": row.Add(SymbolNode.Pi()); return;
                case "abs":
                {
                    var args = ParseArguments(1);
                    var abs = new AbsNode();
                    args[0].MoveInto(abs.Content);
                    row.Add(abs);
                    return;
                }
                case "sqrt":
                {
                    var args = ParseArguments(1);
                    var root = new RootNode(withIndex: false);
                    args[0].MoveInto(root.Radicand);
                    row.Add(root);
                    return;
                }
                case "cbrt":
                {
                    var args = ParseArguments(1);
                    var root = new RootNode(withIndex: true);
                    root.Index!.Add(SymbolNode.Digit('3'));
                    args[0].MoveInto(root.Radicand);
                    row.Add(root);
                    return;
                }
                case "nthroot": case "root":
                {
                    var args = ParseArguments(2);
                    var root = new RootNode(withIndex: true);
                    args[0].MoveInto(root.Index!);
                    args[1].MoveInto(root.Radicand);
                    row.Add(root);
                    return;
                }
                case "logbase":
                {
                    var args = ParseArguments(2);
                    var log = new LogBaseNode();
                    args[0].MoveInto(log.Base);
                    args[1].MoveInto(log.Argument);
                    row.Add(log);
                    return;
                }
                case "frac":
                {
                    var args = ParseArguments(2);
                    var frac = new FractionNode();
                    args[0].MoveInto(frac.Numerator);
                    args[1].MoveInto(frac.Denominator);
                    row.Add(frac);
                    return;
                }
                case "npr": case "ncr":
                {
                    var args = ParseArguments(2);
                    row.Add(SymbolNode.Operator(SymbolKind.OpenParen));
                    args[0].MoveInto(row);
                    row.Add(SymbolNode.Operator(SymbolKind.CloseParen));
                    row.Add(SymbolNode.Operator(name == "npr" ? SymbolKind.Permutation : SymbolKind.Combination));
                    row.Add(SymbolNode.Operator(SymbolKind.OpenParen));
                    args[1].MoveInto(row);
                    row.Add(SymbolNode.Operator(SymbolKind.CloseParen));
                    return;
                }
            }

            if (Functions.TryGetValue(name, out var fn))
            {
                if (Peek() != '(') throw new FormatException($"Expected '(' after {name}");
                _i++; // the opening bracket is part of the function symbol
                row.Add(SymbolNode.Func(fn));
                return;
            }
            throw new FormatException($"Unknown identifier '{name}'");
        }

        // Reads "(a, b, ...)" with balanced nesting and parses each argument into its own row.
        private List<MathRow> ParseArguments(int expected)
        {
            if (Peek() != '(') throw new FormatException("Expected '('");
            _i++;
            var args = new List<MathRow>();
            int depth = 0;
            int start = _i;
            while (true)
            {
                if (_i >= _s.Length) throw new FormatException("Unterminated argument list");
                char c = _s[_i];
                if (c == '(') depth++;
                else if (c == ')')
                {
                    if (depth == 0)
                    {
                        args.Add(Parse(_s[start.._i]));
                        _i++;
                        break;
                    }
                    depth--;
                }
                else if (c == ',' && depth == 0)
                {
                    args.Add(Parse(_s[start.._i]));
                    start = _i + 1;
                }
                _i++;
            }
            if (args.Count != expected) throw new FormatException($"Expected {expected} arguments, got {args.Count}");
            return args;
        }

        // Exponent after '^': a sign, then a bracketed group or a single token (number, constant,
        // function call); a following '^' nests right-associatively (2^3^2 = 2^(3^2)).
        private void ParseExponentInto(MathRow exponent)
        {
            if (Peek() == '-' || Peek() == '+')
            {
                if (Peek() == '-') exponent.Add(SymbolNode.Operator(SymbolKind.Minus));
                _i++;
            }
            string atom;
            if (Peek() == '(')
            {
                int close = FindMatchingParen(_i);
                atom = _s[(_i + 1)..close];
                _i = close + 1;
            }
            else
            {
                int start = _i;
                while (Peek() is { } ch && (char.IsLetterOrDigit(ch) || ch == '.' || ch == 'π' || ch == 'ℯ')) _i++;
                if (Peek() == '(')
                {
                    int close = FindMatchingParen(_i);
                    _i = close + 1;
                }
                atom = _s[start.._i];
            }
            new Reader(atom).ParseInto(exponent);
            if (Peek() == '^')
            {
                _i++;
                var nested = new PowerNode();
                ParseExponentInto(nested.Exponent);
                exponent.Add(nested);
            }
        }

        private int FindMatchingParen(int openIndex)
        {
            int depth = 0;
            for (int j = openIndex; j < _s.Length; j++)
            {
                if (_s[j] == '(') depth++;
                else if (_s[j] == ')' && --depth == 0) return j;
            }
            throw new FormatException("Unbalanced parentheses");
        }
    }

    private static void MoveInto(this MathRow source, MathRow target)
    {
        while (!source.IsEmpty) target.Add(source.Detach(0));
    }

    // ----- serialisation -----

    public static string ToText(MathRow row)
    {
        var sb = new StringBuilder();
        Write(row, sb);
        return sb.ToString();
    }

    private static void Write(MathRow row, StringBuilder sb)
    {
        if (row.IsEmpty) { sb.Append('▢'); return; }
        foreach (var node in row.Items)
        {
            switch (node)
            {
                case SymbolNode s:
                    sb.Append(SymbolText(s));
                    break;
                case FractionNode f:
                    sb.Append("frac("); Write(f.Numerator, sb); sb.Append(','); Write(f.Denominator, sb); sb.Append(')');
                    break;
                case RootNode r when r.Index is null:
                    sb.Append("sqrt("); Write(r.Radicand, sb); sb.Append(')');
                    break;
                case RootNode r:
                    sb.Append("root("); Write(r.Index!, sb); sb.Append(','); Write(r.Radicand, sb); sb.Append(')');
                    break;
                case PowerNode p:
                    sb.Append("^("); Write(p.Exponent, sb); sb.Append(')');
                    break;
                case Exp10Node e:
                    sb.Append("E("); Write(e.Exponent, sb); sb.Append(')');
                    break;
                case LogBaseNode l:
                    sb.Append("logbase("); Write(l.Base, sb); sb.Append(','); Write(l.Argument, sb); sb.Append(')');
                    break;
                case AbsNode a:
                    sb.Append("abs("); Write(a.Content, sb); sb.Append(')');
                    break;
                case SumNode sum:
                    sb.Append(sum.IsProduct ? "prod(" : "sum("); Write(sum.Lower, sb); sb.Append(','); Write(sum.Upper, sb); sb.Append(','); Write(sum.Body, sb); sb.Append(')');
                    break;
                case DerivativeNode d:
                    sb.Append("deriv("); Write(d.Point, sb); sb.Append(','); Write(d.Body, sb); sb.Append(')');
                    break;
                case IntegralNode i:
                    sb.Append("integral("); Write(i.Lower, sb); sb.Append(','); Write(i.Upper, sb); sb.Append(','); Write(i.Integrand, sb); sb.Append(')');
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(row), node.GetType().Name);
            }
        }
    }

    private static string SymbolText(SymbolNode s) => s.Kind switch
    {
        SymbolKind.Minus => "-",
        SymbolKind.Times => "*",
        SymbolKind.Divide => "/",
        SymbolKind.Function => Functions.First(kv => kv.Value == s.Function && kv.Key != "log").Key + "(",
        _ => s.Text,
    };
}
