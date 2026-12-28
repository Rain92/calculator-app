using System.Text;

namespace Calculator.Core.Editing;

/// <summary>
/// A lossless text form of an editor tree, for storing it: the typed expression has to survive
/// Android taking the process away. <see cref="Evaluation.MathText"/> is no substitute. It is made
/// to be read, and what it writes is not always what it reads back: "XX" becomes an unknown name,
/// and (5²)³ becomes 5^(2³).
/// <para>
/// One character per symbol. A template is its letter followed by its boxes in cursor order, each
/// in braces, so ▢/2 is "/{}{2}".
/// </para>
/// </summary>
public static class RowCodec
{
    private const string Symbols = "+-*:%PC!(),piaX";

    private static readonly SymbolKind[] SymbolKinds =
    {
        SymbolKind.Plus, SymbolKind.Minus, SymbolKind.Times, SymbolKind.Divide, SymbolKind.Percent,
        SymbolKind.Permutation, SymbolKind.Combination, SymbolKind.Factorial, SymbolKind.OpenParen,
        SymbolKind.CloseParen, SymbolKind.Comma, SymbolKind.Pi, SymbolKind.Euler, SymbolKind.Ans, SymbolKind.Variable,
    };

    public static string Encode(MathRow row)
    {
        var sb = new StringBuilder();
        Write(row, sb);
        return sb.ToString();
    }

    private static void Write(MathRow row, StringBuilder sb)
    {
        foreach (var node in row.Items)
        {
            if (node is SymbolNode s)
            {
                if (s.Kind is SymbolKind.Digit or SymbolKind.DecimalPoint) sb.Append(s.Text);
                else if (s.Kind == SymbolKind.Function) sb.Append('f').Append((char)('A' + (int)s.Function));
                else if (Array.IndexOf(SymbolKinds, s.Kind) is var i and >= 0) sb.Append(Symbols[i]);
                else throw new ArgumentException($"'{s.Text}' cannot be stored", nameof(row));
                continue;
            }
            sb.Append(node switch
            {
                FractionNode => '/',
                RootNode { Index: null } => 'r',
                RootNode => 'n',
                PowerNode => '^',
                Exp10Node => 'E',
                LogBaseNode => 'l',
                AbsNode => '|',
                IntegralNode => 'I',
                SumNode { IsProduct: true } => 'M',
                SumNode => 'S',
                DerivativeNode => 'D',
                _ => throw new ArgumentException($"{node.GetType().Name} cannot be stored", nameof(row)),
            });
            foreach (var box in node.ChildRows)
            {
                sb.Append('{');
                Write(box, sb);
                sb.Append('}');
            }
        }
    }

    /// <summary>Reads back what <see cref="Encode"/> wrote; a <see cref="FormatException"/> for anything else.</summary>
    public static MathRow Decode(string text)
    {
        var row = new MathRow();
        int position = 0;
        Read(text, ref position, row, depth: 0);
        if (position != text.Length) throw new FormatException($"Unexpected '}}' at {position}");
        return row;
    }

    private static void Read(string text, ref int position, MathRow row, int depth)
    {
        if (depth > MathEditor.MaxNesting + 1) throw new FormatException("Nested too deeply");
        while (position < text.Length && text[position] != '}')
        {
            char c = text[position++];
            if (char.IsAsciiDigit(c)) { row.Add(SymbolNode.Digit(c)); continue; }
            if (c == '.') { row.Add(SymbolNode.Point()); continue; }
            if (c == 'f')
            {
                int function = position < text.Length ? text[position++] - 'A' : -1;
                if (!Enum.IsDefined((FunctionKind)function)) throw new FormatException("Unknown function");
                row.Add(SymbolNode.Func((FunctionKind)function));
                continue;
            }
            if (Symbols.IndexOf(c) is var i and >= 0)
            {
                row.Add(SymbolKinds[i] switch
                {
                    SymbolKind.Pi => SymbolNode.Pi(),
                    SymbolKind.Euler => SymbolNode.Euler(),
                    SymbolKind.Ans => SymbolNode.Ans(),
                    SymbolKind.Variable => SymbolNode.Variable(),
                    var kind => SymbolNode.Operator(kind),
                });
                continue;
            }
            MathNode node = c switch
            {
                '/' => new FractionNode(),
                'r' => new RootNode(withIndex: false),
                'n' => new RootNode(withIndex: true),
                '^' => new PowerNode(),
                'E' => new Exp10Node(),
                'l' => new LogBaseNode(),
                '|' => new AbsNode(),
                'I' => new IntegralNode(),
                'M' => new SumNode(isProduct: true),
                'S' => new SumNode(isProduct: false),
                'D' => new DerivativeNode(),
                _ => throw new FormatException($"Unexpected '{c}' at {position - 1}"),
            };
            foreach (var box in node.ChildRows)
            {
                Expect(text, ref position, '{');
                Read(text, ref position, box, depth + 1);
                Expect(text, ref position, '}');
            }
            row.Add(node);
        }
    }

    private static void Expect(string text, ref int position, char c)
    {
        if (position >= text.Length || text[position] != c) throw new FormatException($"Expected '{c}' at {position}");
        position++;
    }
}
