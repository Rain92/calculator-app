namespace Calculator.Core.Editing;

/// <summary>
/// The structured, editable form of what the user types. A document is a <see cref="MathRow"/>
/// (a horizontal sequence of nodes); structural nodes such as fractions own further rows.
/// This tree is what gets laid out in two dimensions and what the parser turns into an AST —
/// there is no intermediate text form.
/// </summary>
public abstract class MathNode
{
    public MathRow? Parent { get; internal set; }

    /// <summary>Editable sub-rows in cursor traversal order (numerator before denominator, ...).</summary>
    public virtual IReadOnlyList<MathRow> ChildRows => Array.Empty<MathRow>();

    public bool HasChildRows => ChildRows.Count > 0;

    /// <summary>True for a structural node whose every box is still empty.</summary>
    public bool AllRowsEmpty => ChildRows.All(r => r.IsEmpty);

    /// <summary>Deep copy without a parent.</summary>
    public abstract MathNode Clone();
}

public sealed class MathRow
{
    private readonly List<MathNode> _items = new();

    public MathRow(MathNode? owner = null) => Owner = owner;

    /// <summary>The structural node this row belongs to; null for the document root.</summary>
    public MathNode? Owner { get; }

    public int Count => _items.Count;
    public bool IsEmpty => _items.Count == 0;
    public MathNode this[int index] => _items[index];
    public IReadOnlyList<MathNode> Items => _items;

    public void Insert(int index, MathNode node)
    {
        if (node.Parent is not null) throw new InvalidOperationException("Node already belongs to a row");
        node.Parent = this;
        _items.Insert(index, node);
    }

    public void Add(MathNode node) => Insert(_items.Count, node);

    public MathNode Detach(int index)
    {
        var node = _items[index];
        _items.RemoveAt(index);
        node.Parent = null;
        return node;
    }

    public void Clear()
    {
        foreach (var n in _items) n.Parent = null;
        _items.Clear();
    }

    public int IndexOf(MathNode node) => _items.IndexOf(node);

    /// <summary>The row containing <see cref="Owner"/>, i.e. one level up; null at the root.</summary>
    public MathRow? ParentRow => Owner?.Parent;

    public bool IsWithin(MathRow root)
    {
        for (MathRow? r = this; r is not null; r = r.ParentRow)
            if (ReferenceEquals(r, root)) return true;
        return false;
    }

    /// <summary>A detached deep copy of this row.</summary>
    public MathRow Clone()
    {
        var copy = new MathRow();
        CloneInto(copy);
        return copy;
    }

    /// <summary>Copy this row's items (cloned) into <paramref name="target"/>.</summary>
    public void CloneInto(MathRow target)
    {
        foreach (var n in _items) target.Add(n.Clone());
    }

    /// <summary>All rows in this subtree, depth-first, starting with this one.</summary>
    public IEnumerable<MathRow> DescendantRows()
    {
        yield return this;
        foreach (var n in _items)
            foreach (var child in n.ChildRows)
                foreach (var r in child.DescendantRows())
                    yield return r;
    }
}

public enum SymbolKind
{
    Digit,
    DecimalPoint,
    Plus,
    Minus,
    Times,
    Divide,      // inline ÷ (the ÷ key builds a fraction, but the parser and tests support this too)
    Percent,     // postfix: x% = x/100
    Permutation, // nPr, shown as "P"
    Combination, // nCr, shown as "C"
    Factorial,
    OpenParen,
    CloseParen,
    Comma,
    Pi,
    Euler,
    Ans,
    Variable,    // the integration variable X
    Function,    // "sin" etc. — the opening parenthesis is part of the symbol and drawn stretched
    Text,        // display-only text (error messages)
}

public enum FunctionKind
{
    Sin, Cos, Tan, Asin, Acos, Atan,
    Sinh, Cosh, Tanh, Asinh, Acosh, Atanh,
    Log10, Ln, Exp, Abs,
}

/// <summary>An atomic glyph-level element: digit, operator, constant, function name, ...</summary>
public sealed class SymbolNode : MathNode
{
    private SymbolNode(SymbolKind kind, string text, FunctionKind function = default)
    {
        Kind = kind;
        Text = text;
        Function = function;
    }

    public SymbolKind Kind { get; }
    public string Text { get; }
    public FunctionKind Function { get; }

    public static SymbolNode Digit(char c)
    {
        if (!char.IsAsciiDigit(c)) throw new ArgumentOutOfRangeException(nameof(c));
        return new SymbolNode(SymbolKind.Digit, c.ToString());
    }

    public static SymbolNode Point() => new(SymbolKind.DecimalPoint, ".");
    public static SymbolNode Pi() => new(SymbolKind.Pi, "π");
    public static SymbolNode Euler() => new(SymbolKind.Euler, "e");
    public static SymbolNode Ans() => new(SymbolKind.Ans, "Ans");
    public static SymbolNode Variable() => new(SymbolKind.Variable, "X");
    public static SymbolNode PlainText(string text) => new(SymbolKind.Text, text);

    public static SymbolNode Operator(SymbolKind kind) => kind switch
    {
        SymbolKind.Plus => new(kind, "+"),
        SymbolKind.Minus => new(kind, "−"),
        SymbolKind.Times => new(kind, "×"),
        SymbolKind.Divide => new(kind, "÷"),
        SymbolKind.Percent => new(kind, "%"),
        SymbolKind.Permutation => new(kind, "P"),
        SymbolKind.Combination => new(kind, "C"),
        SymbolKind.Factorial => new(kind, "!"),
        SymbolKind.OpenParen => new(kind, "("),
        SymbolKind.CloseParen => new(kind, ")"),
        SymbolKind.Comma => new(kind, ","),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not an operator kind"),
    };

    public static SymbolNode Func(FunctionKind function) => new(SymbolKind.Function, FunctionName(function), function);

    public static string FunctionName(FunctionKind f) => f switch
    {
        FunctionKind.Sin => "sin",
        FunctionKind.Cos => "cos",
        FunctionKind.Tan => "tan",
        FunctionKind.Asin => "sin⁻¹",
        FunctionKind.Acos => "cos⁻¹",
        FunctionKind.Atan => "tan⁻¹",
        FunctionKind.Sinh => "sinh",
        FunctionKind.Cosh => "cosh",
        FunctionKind.Tanh => "tanh",
        FunctionKind.Asinh => "sinh⁻¹",
        FunctionKind.Acosh => "cosh⁻¹",
        FunctionKind.Atanh => "tanh⁻¹",
        FunctionKind.Log10 => "log",
        FunctionKind.Ln => "ln",
        FunctionKind.Exp => "exp",
        FunctionKind.Abs => "Abs",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    public bool IsBinaryOperator => Kind is SymbolKind.Plus or SymbolKind.Minus or SymbolKind.Times
        or SymbolKind.Divide or SymbolKind.Permutation or SymbolKind.Combination;

    /// <summary>Opens a parenthesised group that a later ")" closes.</summary>
    public bool IsOpener => Kind is SymbolKind.OpenParen or SymbolKind.Function;

    public override MathNode Clone() => new SymbolNode(Kind, Text, Function);

    public override string ToString() => Text;
}

/// <summary>Numerator over denominator with a horizontal bar.</summary>
public sealed class FractionNode : MathNode
{
    public FractionNode()
    {
        Numerator = new MathRow(this);
        Denominator = new MathRow(this);
    }

    public MathRow Numerator { get; }
    public MathRow Denominator { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Numerator, Denominator };

    public override MathNode Clone()
    {
        var copy = new FractionNode();
        Numerator.CloneInto(copy.Numerator);
        Denominator.CloneInto(copy.Denominator);
        return copy;
    }
}

/// <summary>√ (Index == null) or ⁿ√ with an editable index box.</summary>
public sealed class RootNode : MathNode
{
    public RootNode(bool withIndex)
    {
        Index = withIndex ? new MathRow(this) : null;
        Radicand = new MathRow(this);
    }

    public MathRow? Index { get; }
    public MathRow Radicand { get; }
    public override IReadOnlyList<MathRow> ChildRows => Index is null ? new[] { Radicand } : new[] { Index, Radicand };

    public override MathNode Clone()
    {
        var copy = new RootNode(Index is not null);
        Index?.CloneInto(copy.Index!);
        Radicand.CloneInto(copy.Radicand);
        return copy;
    }
}

/// <summary>A superscript exponent applied to whatever precedes it in the row (x², x⁻¹, xⁿ).</summary>
public sealed class PowerNode : MathNode
{
    public PowerNode() => Exponent = new MathRow(this);

    public MathRow Exponent { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Exponent };

    public override MathNode Clone()
    {
        var copy = new PowerNode();
        Exponent.CloneInto(copy.Exponent);
        return copy;
    }
}

/// <summary>Scientific-notation suffix "×10ⁿ" applied to the preceding number.</summary>
public sealed class Exp10Node : MathNode
{
    public Exp10Node() => Exponent = new MathRow(this);

    public MathRow Exponent { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Exponent };

    public override MathNode Clone()
    {
        var copy = new Exp10Node();
        Exponent.CloneInto(copy.Exponent);
        return copy;
    }
}

/// <summary>log with an editable subscript base: log₍base₎(argument).</summary>
public sealed class LogBaseNode : MathNode
{
    public LogBaseNode()
    {
        Base = new MathRow(this);
        Argument = new MathRow(this);
    }

    public MathRow Base { get; }
    public MathRow Argument { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Base, Argument };

    public override MathNode Clone()
    {
        var copy = new LogBaseNode();
        Base.CloneInto(copy.Base);
        Argument.CloneInto(copy.Argument);
        return copy;
    }
}

/// <summary>Absolute value |x| drawn with bars stretched to the content.</summary>
public sealed class AbsNode : MathNode
{
    public AbsNode() => Content = new MathRow(this);

    public MathRow Content { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Content };

    public override MathNode Clone()
    {
        var copy = new AbsNode();
        Content.CloneInto(copy.Content);
        return copy;
    }
}

/// <summary>
/// Definite integral ∫ₐᵇ f(X) dX. Cursor order follows the calculator convention: the integrand
/// is filled first, then the lower and upper bounds.
/// </summary>
public sealed class IntegralNode : MathNode
{
    public IntegralNode()
    {
        Integrand = new MathRow(this);
        Lower = new MathRow(this);
        Upper = new MathRow(this);
    }

    public MathRow Integrand { get; }
    public MathRow Lower { get; }
    public MathRow Upper { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Integrand, Lower, Upper };

    public override MathNode Clone()
    {
        var copy = new IntegralNode();
        Integrand.CloneInto(copy.Integrand);
        Lower.CloneInto(copy.Lower);
        Upper.CloneInto(copy.Upper);
        return copy;
    }
}

/// <summary>
/// Σ (or Π) over the integer variable X from Lower to Upper of Body. Cursor order: body, lower, upper.
/// </summary>
public sealed class SumNode : MathNode
{
    public SumNode(bool isProduct)
    {
        IsProduct = isProduct;
        Body = new MathRow(this);
        Lower = new MathRow(this);
        Upper = new MathRow(this);
    }

    public bool IsProduct { get; }
    public MathRow Body { get; }
    public MathRow Lower { get; }
    public MathRow Upper { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Body, Lower, Upper };

    public override MathNode Clone()
    {
        var copy = new SumNode(IsProduct);
        Body.CloneInto(copy.Body);
        Lower.CloneInto(copy.Lower);
        Upper.CloneInto(copy.Upper);
        return copy;
    }
}

/// <summary>d/dx of Body evaluated at X = Point. Cursor order: body, point.</summary>
public sealed class DerivativeNode : MathNode
{
    public DerivativeNode()
    {
        Body = new MathRow(this);
        Point = new MathRow(this);
    }

    public MathRow Body { get; }
    public MathRow Point { get; }
    public override IReadOnlyList<MathRow> ChildRows => new[] { Body, Point };

    public override MathNode Clone()
    {
        var copy = new DerivativeNode();
        Body.CloneInto(copy.Body);
        Point.CloneInto(copy.Point);
        return copy;
    }
}

/// <summary>An insertion point: between items <c>Index-1</c> and <c>Index</c> of <see cref="Row"/>.</summary>
public readonly record struct Cursor(MathRow Row, int Index);
