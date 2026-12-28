using System.Text;
using Calculator.Core.Editing;

namespace Calculator.Core.Display;

/// <summary>
/// Flattens a displayed row into one line of plain text for the clipboard: "2.154700538",
/// "2.43E18", "(2√3+3)/3", "3X^2".
/// <para>
/// This is the readable counterpart of <see cref="Evaluation.MathText"/>, which exists for tests
/// and spells everything as a function call ("frac(1,2)"). Here the two-dimensional structure
/// collapses into the notation people type into other apps instead: ASCII for every operator that
/// has an ASCII form (− → -, × → *, the fraction bar → /, a superscript → ^, ×10ⁿ → E), and the
/// glyph itself for the ones that do not (√, π). Brackets are added wherever flattening would
/// otherwise change the reading — √2 over 2 becomes "(√2)/2", not "√2/2", and √2 times π becomes
/// "(√2)π", not "√2π".
/// </para>
/// </summary>
public static class RowText
{
    public static string ToText(MathRow row)
    {
        var sb = new StringBuilder();
        Write(row, sb);
        return sb.ToString();
    }

    private static void Write(MathRow row, StringBuilder sb)
    {
        for (int i = 0; i < row.Count; i++)
        {
            bool bracketed = BindsToNeighbour(row, i);
            if (bracketed) sb.Append('(');
            WriteNode(row[i], sb);
            if (bracketed) sb.Append(')');
            if (RunsIntoNext(row, i)) sb.Append('*');
        }
    }

    /// <summary>
    /// True when an exponent without brackets of its own is followed by another factor. On the
    /// display the superscript ends where the line continues; flattened, ℯ^X·X reads "e^XX".
    /// </summary>
    private static bool RunsIntoNext(MathRow row, int index)
        => row[index] is PowerNode power && IsSelfContained(power.Exponent)
           && index + 1 < row.Count && StartsFactor(row[index + 1])
           && row[index + 1] is not SymbolNode { Kind: SymbolKind.OpenParen };

    /// <summary>
    /// True when a node whose bar or vinculum showed where it ends would run into the node next to
    /// it: the power in (2/3)^X would take only the 3, the 2 in 2(2/3) would make it 22/3.
    /// </summary>
    private static bool BindsToNeighbour(MathRow row, int index)
    {
        var previous = index > 0 ? row[index - 1] : null;
        var next = index + 1 < row.Count ? row[index + 1] : null;
        return row[index] switch
        {
            FractionNode => EndsFactor(previous) || previous is SymbolNode { Kind: SymbolKind.Divide }
                            || StartsFactor(next) || IsPostfix(next),
            // A bracketed radicand already shows where it ends, except to an exponent.
            RootNode { Index: null } r => IsPostfix(next) || (StartsFactor(next) && IsSelfContained(r.Radicand)),
            _ => false,
        };
    }

    /// <summary>True when something written directly after this node multiplies it, or is taken apart by it (P, C).</summary>
    private static bool EndsFactor(MathNode? node) => node switch
    {
        null => false,
        SymbolNode s => s.Kind is SymbolKind.Permutation or SymbolKind.Combination
                        || !(s.IsBinaryOperator || s.IsOpener || s.Kind == SymbolKind.Comma),
        _ => true,
    };

    /// <summary>True when this node, written directly after another, multiplies it.</summary>
    private static bool StartsFactor(MathNode? node) => node switch
    {
        null or PowerNode or Exp10Node => false,
        SymbolNode s => s.IsOpener || s.Kind is SymbolKind.Digit or SymbolKind.DecimalPoint or SymbolKind.Pi
            or SymbolKind.Euler or SymbolKind.Ans or SymbolKind.Variable,
        _ => true,
    };

    /// <summary>True when this node applies to exactly the one before it.</summary>
    private static bool IsPostfix(MathNode? node)
        => node is PowerNode or Exp10Node
            or SymbolNode { Kind: SymbolKind.Factorial or SymbolKind.Percent or SymbolKind.Permutation or SymbolKind.Combination };

    private static void WriteNode(MathNode node, StringBuilder sb)
    {
        switch (node)
        {
            case SymbolNode s:
                sb.Append(SymbolText(s));
                break;

            case FractionNode f:
                WriteGrouped(f.Numerator, sb);
                sb.Append('/');
                WriteGrouped(f.Denominator, sb);
                break;

            case RootNode r when r.Index is null:
                sb.Append('√');
                WriteGrouped(r.Radicand, sb);
                break;

            // No infix spelling of ⁿ√ survives flattening ("3√8" reads as 3×√8), so the index
            // form keeps the function call.
            case RootNode r:
                sb.Append("root(");
                Write(r.Index!, sb);
                sb.Append(',');
                Write(r.Radicand, sb);
                sb.Append(')');
                break;

            case PowerNode p:
                sb.Append('^');
                WriteGrouped(p.Exponent, sb);
                break;

            // "E" only stands alone in front of a signed run of digits; anything else (which a
            // result never holds, but an expression can) gets brackets so it cannot merge with
            // what follows.
            case Exp10Node e:
            {
                string exponent = ToText(e.Exponent);
                sb.Append('E');
                if (IsSignedInteger(exponent)) sb.Append(exponent);
                else sb.Append('(').Append(exponent).Append(')');
                break;
            }

            case LogBaseNode l:
                sb.Append("log(");
                Write(l.Base, sb);
                sb.Append(',');
                Write(l.Argument, sb);
                sb.Append(')');
                break;

            case AbsNode a:
                sb.Append("abs(");
                Write(a.Content, sb);
                sb.Append(')');
                break;

            case SumNode sum:
                sb.Append(sum.IsProduct ? "prod(" : "sum(");
                Write(sum.Lower, sb);
                sb.Append(',');
                Write(sum.Upper, sb);
                sb.Append(',');
                Write(sum.Body, sb);
                sb.Append(')');
                break;

            case DerivativeNode d:
                sb.Append("d/dX(");
                Write(d.Body, sb);
                sb.Append(')');
                if (!d.Point.IsEmpty)
                {
                    sb.Append("|X=");
                    WriteGrouped(d.Point, sb);
                }
                break;

            case IntegralNode i:
                sb.Append("integral(");
                Write(i.Lower, sb);
                sb.Append(',');
                Write(i.Upper, sb);
                sb.Append(',');
                Write(i.Integrand, sb);
                sb.Append(')');
                break;
        }
    }

    /// <summary>Writes a sub-row, in brackets unless it reads the same without them.</summary>
    private static void WriteGrouped(MathRow row, StringBuilder sb)
    {
        if (IsSelfContained(row))
        {
            Write(row, sb);
            return;
        }
        sb.Append('(');
        Write(row, sb);
        sb.Append(')');
    }

    /// <summary>
    /// True when the row cannot bind to a neighbouring operator: a single constant or variable, or
    /// an unsigned number. Everything else — a sum, a product, a signed value, a nested fraction —
    /// needs brackets.
    /// </summary>
    private static bool IsSelfContained(MathRow row)
    {
        if (row.IsEmpty) return true;
        if (row.Count == 1 && row[0] is SymbolNode single)
            return single.Kind is SymbolKind.Digit or SymbolKind.Pi or SymbolKind.Euler
                or SymbolKind.Variable or SymbolKind.Ans;
        return row.Items.All(n => n is SymbolNode { Kind: SymbolKind.Digit or SymbolKind.DecimalPoint });
    }

    private static bool IsSignedInteger(string text)
    {
        string digits = text.StartsWith('-') ? text[1..] : text;
        return digits.Length > 0 && digits.All(char.IsAsciiDigit);
    }

    private static string SymbolText(SymbolNode s) => s.Kind switch
    {
        SymbolKind.Minus => "-",
        SymbolKind.Times => "*",
        SymbolKind.Divide => "/",
        SymbolKind.Function => FunctionText(s.Function),
        _ => s.Text,
    };

    /// <summary>ASCII function names: the display's "sin⁻¹" is "asin", and the bracket is part of the symbol.</summary>
    private static string FunctionText(FunctionKind f) => f switch
    {
        FunctionKind.Asin => "asin(",
        FunctionKind.Acos => "acos(",
        FunctionKind.Atan => "atan(",
        FunctionKind.Asinh => "asinh(",
        FunctionKind.Acosh => "acosh(",
        FunctionKind.Atanh => "atanh(",
        FunctionKind.Log10 => "log(",
        FunctionKind.Abs => "abs(",
        _ => SymbolNode.FunctionName(f) + "(",
    };
}
