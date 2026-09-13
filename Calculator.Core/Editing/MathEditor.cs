namespace Calculator.Core.Editing;

/// <summary>
/// Cursor-based editing of a <see cref="MathRow"/> document: insertion, template insertion,
/// linear cursor traversal that dives into and out of template boxes, and backspace.
/// Pure state — no UI types — so the exact key flows are unit-testable.
/// </summary>
public sealed class MathEditor
{
    public MathEditor()
    {
        Root = new MathRow();
        Cursor = new Cursor(Root, 0);
    }

    public MathRow Root { get; private set; }
    public Cursor Cursor { get; private set; }
    public bool IsEmpty => Root.IsEmpty;

    public void Clear()
    {
        Root = new MathRow();
        Cursor = new Cursor(Root, 0);
    }

    /// <summary>Insert a node at the cursor and step past it.</summary>
    public void Insert(MathNode node)
    {
        Cursor.Row.Insert(Cursor.Index, node);
        Cursor = new Cursor(Cursor.Row, Cursor.Index + 1);
    }

    /// <summary>
    /// Insert a structural node and put the cursor at the start of <paramref name="enter"/>
    /// (one of the node's rows) so typing fills that box. Null leaves the cursor after the node.
    /// </summary>
    public void InsertTemplate(MathNode node, MathRow? enter)
    {
        Insert(node);
        if (enter is not null)
        {
            if (!node.ChildRows.Contains(enter)) throw new ArgumentException("Row does not belong to the node", nameof(enter));
            Cursor = new Cursor(enter, 0);
        }
    }

    /// <summary>
    /// The ÷ key: build a fraction. Everything to the left of the cursor that binds at least as
    /// tightly as division (back to the previous +, −, comma or unclosed opening bracket) becomes
    /// the numerator, and the cursor lands in the denominator — so "2√3 ÷" produces the fraction
    /// 2√3 over an empty box. With nothing suitable on the left an empty fraction is inserted
    /// and the cursor goes into the numerator.
    /// </summary>
    public void InsertFraction()
    {
        var row = Cursor.Row;
        int end = Cursor.Index;
        int start = FindOperandStart(row, end);

        var fraction = new FractionNode();
        if (start < end && !(row[end - 1] is SymbolNode last && (last.IsBinaryOperator || last.IsOpener || last.Kind == SymbolKind.Comma)))
        {
            for (int i = start; i < end; i++)
                fraction.Numerator.Add(row.Detach(start));
            row.Insert(start, fraction);
            Cursor = new Cursor(fraction.Denominator, 0);
        }
        else
        {
            row.Insert(end, fraction);
            Cursor = new Cursor(fraction.Numerator, 0);
        }
    }

    // Walk backwards from `end` over a multiplicative chain, respecting bracket nesting.
    private static int FindOperandStart(MathRow row, int end)
    {
        int depth = 0;
        int k = end;
        while (k > 0)
        {
            if (row[k - 1] is SymbolNode sym)
            {
                if (sym.Kind == SymbolKind.CloseParen) depth++;
                else if (sym.IsOpener)
                {
                    if (depth == 0) break;
                    depth--;
                }
                else if (depth == 0 && sym.Kind is SymbolKind.Plus or SymbolKind.Minus or SymbolKind.Comma)
                    break;
            }
            k--;
        }
        return k;
    }

    // ----- cursor movement -----

    public void MoveRight()
    {
        var (row, i) = Cursor;
        if (i < row.Count)
        {
            var node = row[i];
            Cursor = node.HasChildRows ? new Cursor(node.ChildRows[0], 0) : new Cursor(row, i + 1);
            return;
        }
        if (row.Owner is not { } owner) return; // end of document
        var rows = owner.ChildRows;
        int idx = IndexOfRow(rows, row);
        if (idx + 1 < rows.Count)
            Cursor = new Cursor(rows[idx + 1], 0);
        else
            Cursor = new Cursor(owner.Parent!, owner.Parent!.IndexOf(owner) + 1);
    }

    public void MoveLeft()
    {
        var (row, i) = Cursor;
        if (i > 0)
        {
            var node = row[i - 1];
            if (node.HasChildRows)
            {
                var last = node.ChildRows[^1];
                Cursor = new Cursor(last, last.Count);
            }
            else
                Cursor = new Cursor(row, i - 1);
            return;
        }
        if (row.Owner is not { } owner) return; // start of document
        var rows = owner.ChildRows;
        int idx = IndexOfRow(rows, row);
        if (idx > 0)
            Cursor = new Cursor(rows[idx - 1], rows[idx - 1].Count);
        else
            Cursor = new Cursor(owner.Parent!, owner.Parent!.IndexOf(owner));
    }

    private static int IndexOfRow(IReadOnlyList<MathRow> rows, MathRow row)
    {
        for (int i = 0; i < rows.Count; i++)
            if (ReferenceEquals(rows[i], row)) return i;
        throw new InvalidOperationException("Row is not a child of its owner");
    }

    public void MoveToEnd() => Cursor = new Cursor(Root, Root.Count);
    public void MoveToStart() => Cursor = new Cursor(Root, 0);

    /// <summary>Place the cursor at an arbitrary position (e.g. from a tap); ignored if the row is foreign.</summary>
    public void SetCursor(Cursor cursor)
    {
        if (!cursor.Row.IsWithin(Root)) return;
        Cursor = new Cursor(cursor.Row, Math.Clamp(cursor.Index, 0, cursor.Row.Count));
    }

    /// <summary>Every legal cursor position, in traversal order (used by tests and hit-testing).</summary>
    public IEnumerable<Cursor> AllCursorPositions()
    {
        foreach (var row in Root.DescendantRows())
            for (int i = 0; i <= row.Count; i++)
                yield return new Cursor(row, i);
    }

    // ----- deletion -----

    /// <summary>
    /// DEL: remove the symbol before the cursor. A template before the cursor is removed only
    /// when all its boxes are empty; otherwise the cursor moves into its last box so the next DEL
    /// eats content instead of silently destroying a whole sub-expression. At the start of a box
    /// the cursor steps out in front of the template (removing it if it is entirely empty).
    /// </summary>
    public void Backspace()
    {
        var (row, i) = Cursor;
        if (i > 0)
        {
            var node = row[i - 1];
            if (!node.HasChildRows || node.AllRowsEmpty)
            {
                row.Detach(i - 1);
                Cursor = new Cursor(row, i - 1);
            }
            else
            {
                var last = node.ChildRows[^1];
                Cursor = new Cursor(last, last.Count);
            }
            return;
        }

        if (row.Owner is not { } owner) return;
        var parent = owner.Parent!;
        int ownerIndex = parent.IndexOf(owner);
        if (owner.AllRowsEmpty)
            parent.Detach(ownerIndex);
        Cursor = new Cursor(parent, ownerIndex);
    }
}
